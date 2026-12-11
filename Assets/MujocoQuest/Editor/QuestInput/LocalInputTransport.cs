using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MujocoQuest.QuestInput
{
    internal sealed class ApiError : Exception
    {
        public readonly string Code;
        public ApiError(string code, string message) : base(message) => Code = code;
    }

    internal sealed class LocalInputTransport : IDisposable
    {
        public const int Version = 1;
        public const int MaxLineBytes = 8192;
        const int IoMs = 2500;
        const int ResultMs = 5000;
        const int UnixUserReadWriteExecute = 0x1c0;
        const string PublishingFile = "publishing";
        const string Source = "program_api";
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly Regex JsonLexeme = new(
            "\\G(?:[ \\t\\r\\n]+|\"(?:[^\"\\\\\\x00-\\x1f]|\\\\(?:[\"\\\\/bfnrt]|u[0-9a-fA-F]{4}))*\"|" +
            "(?:-?(?:0|[1-9][0-9]*)(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?|true|false|null)(?=[ \\t\\r\\n,}\\]]|\\z)|[{}\\[\\]:,])",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly object gate = new();
        readonly string directory;
        readonly string token;
        readonly Thread worker;
        TcpClient peer;
        Call pending;
        bool stopping;

        public string DiscoveryPath { get; }
        public bool Running => worker.IsAlive;

        internal sealed class Call
        {
            public readonly JObject Request;
            public readonly TaskCompletionSource<JObject> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource<bool> Closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Call(JObject request) => Request = request;
        }

        public LocalInputTransport()
        {
            var random = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(random);
            token = Convert.ToBase64String(random);
            directory = Path.Combine(Path.GetTempPath(), $"mujoco-quest-input-{Guid.NewGuid():N}");
            DiscoveryPath = Path.Combine(directory, "agent.json");
            CreatePrivateDirectory(directory);
            try
            {
                listener.Start(1);
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var discovery = new JObject { ["version"] = Version, ["port"] = port, ["token"] = token };
                string initialPath = Path.Combine(directory, PublishingFile);
                File.WriteAllText(initialPath, discovery.ToString(Formatting.None), Utf8);
                File.Move(initialPath, DiscoveryPath);
                worker = new Thread(Serve) { IsBackground = true, Name = "MuJoCo Quest input server" };
                worker.Start();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        [DllImport("libc", SetLastError = true)]
        static extern int mkdir(string path, int mode);

        static void CreatePrivateDirectory(string path)
        {
            if (Path.DirectorySeparatorChar == '\\')
                Directory.CreateDirectory(path);
            else if (mkdir(path, UnixUserReadWriteExecute) != 0)
                throw new IOException("Could not create the private Quest input discovery directory.");
        }

        public Call Take()
        {
            lock (gate)
            {
                var call = pending;
                pending = null;
                return call;
            }
        }

        void Serve()
        {
            while (true)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (SocketException) { return; }
                catch (InvalidOperationException) { return; }

                using (client)
                {
                    lock (gate)
                    {
                        if (stopping)
                            return;
                        peer = client;
                    }
                    try { Exchange(client); }
                    catch (IOException) {}
                    catch (SocketException) {}
                    catch (ObjectDisposedException) {}
                    finally
                    {
                        lock (gate)
                            peer = null;
                    }
                }
            }
        }

        void Exchange(TcpClient client)
        {
            client.SendTimeout = IoMs;
            using var stream = client.GetStream();
            Call call = null;
            try
            {
                JObject response;
                try
                {
                    var request = ReadRequest(client, stream);
                    if (request["version"]?.Type != JTokenType.Integer || request["version"].ToString() != Version.ToString())
                        throw new ApiError("version", "Expected protocol version 1.");
                    if (request["token"]?.Type != JTokenType.String || !TokenMatches((string)request["token"]))
                        throw new ApiError("unauthorized", "A current local discovery token is required.");
                    request.Remove("token");
                    call = new Call(request);
                    lock (gate)
                    {
                        if (stopping)
                            return;
                        pending = call;
                    }

                    if (!call.Reply.Task.Wait(ResultMs))
                    {
                        lock (gate)
                        {
                            if (pending == call)
                                pending = null;
                        }
                        throw new ApiError("deadline", "The Editor did not respond; observe before retrying a mutation.");
                    }
                    response = call.Reply.Task.Result;
                }
                catch (ApiError e) { response = Failure(e.Code, e.Message); }

                var bytes = Utf8.GetBytes(response.ToString(Formatting.None) + "\n");
                if (bytes.Length > MaxLineBytes + 1)
                    bytes = Utf8.GetBytes(Failure("response_too_large", "Response exceeded the byte limit.").ToString(Formatting.None) + "\n");
                stream.Write(bytes, 0, bytes.Length);
            }
            finally { call?.Closed.TrySetResult(true); }
        }

        bool TokenMatches(string candidate)
        {
            if (candidate.Length != token.Length)
                return false;
            int difference = 0;
            for (int i = 0; i < token.Length; i++)
                difference |= candidate[i] ^ token[i];
            return difference == 0;
        }

        static JObject ReadRequest(TcpClient client, NetworkStream stream)
        {
            var timer = Stopwatch.StartNew();
            var bytes = new byte[MaxLineBytes + 1];
            int length = 0;
            while (length < bytes.Length)
            {
                int remaining = IoMs - (int)timer.ElapsedMilliseconds;
                if (remaining <= 0)
                    throw new ApiError("deadline", "Request line exceeded the read deadline.");
                client.ReceiveTimeout = remaining;
                int read = stream.Read(bytes, length, bytes.Length - length);
                if (read == 0)
                    throw new ApiError("invalid_json", "Expected a newline-terminated request.");
                int newline = Array.IndexOf(bytes, (byte)'\n', length, read);
                if (newline >= 0)
                    return ParseObject(bytes, newline);
                length += read;
            }
            throw new ApiError("request_too_large", "Request exceeds 8192 UTF-8 bytes before LF.");
        }

        static JObject ParseObject(byte[] bytes, int length)
        {
            try
            {
                string line = Utf8.GetString(bytes, 0, length);
                int end = 0;
                char last = '\0';
                foreach (Match lexeme in JsonLexeme.Matches(line))
                {
                    if (lexeme.Index != end)
                        throw new JsonReaderException();
                    end += lexeme.Length;
                    char first = line[lexeme.Index];
                    if (first == ' ' || first == '\r' || first == '\n' || first == '\t')
                        continue;
                    if (last == ',' && (first == '}' || first == ']' || first == ','))
                        throw new JsonReaderException();
                    last = first;
                }
                if (end != line.Length)
                    throw new JsonReaderException();
                using var reader = new JsonTextReader(new StringReader(line)) { DateParseHandling = DateParseHandling.None, MaxDepth = 12 };
                var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read() || result.Descendants().Any(value => value.Type == JTokenType.Undefined ||
                    value.Type == JTokenType.Float && !double.IsFinite(value.Value<double>())))
                    throw new JsonReaderException();
                return result;
            }
            catch (Exception e) when (e is JsonException || e is DecoderFallbackException || e is RegexMatchTimeoutException)
            {
                throw new ApiError("invalid_json", "Expected one strict UTF-8 JSON object with finite numbers.");
            }
        }

        public static JObject Success(JObject result) => new()
        {
            ["version"] = Version, ["source"] = Source, ["ok"] = true, ["result"] = result
        };

        public static JObject Failure(string code, string message) => new()
        {
            ["version"] = Version, ["source"] = Source, ["ok"] = false,
            ["error"] = new JObject { ["code"] = code, ["message"] = message }
        };

        public void Dispose()
        {
            lock (gate)
            {
                if (stopping)
                    return;
                stopping = true;
                pending?.Reply.TrySetResult(Failure("canceled", "The input server was disabled."));
                pending = null;
                peer?.Close();
                listener.Stop();
            }
            File.Delete(DiscoveryPath);
            File.Delete(Path.Combine(directory, PublishingFile));
            if (Directory.Exists(directory))
                Directory.Delete(directory);
        }
    }
}
