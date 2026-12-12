#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using MujocoQuest.QuestInput;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Endpoint = MujocoQuest.QuestInput.QuestSmokeRig.Endpoint;

namespace MujocoQuest.Tests
{
    public sealed class QuestInputTests
    {
        const float PositionTolerance = 0.00001f;
        const float QuaternionDotTolerance = 0.000001f;
        static readonly UTF8Encoding Utf8 = new(false, true);

        static readonly (string wire, string control)[] LeftButtons =
        {
            ("thumbstickClick", "thumbstickClicked"), ("thumbstickTouch", "thumbstickTouched"),
            ("triggerTouch", "triggerTouched"), ("thumbrestTouch", "thumbrestTouched"),
            ("x", "primaryButton"), ("xTouch", "primaryTouched"), ("y", "secondaryButton"),
            ("yTouch", "secondaryTouched"), ("menu", "menu"),
        };

        static readonly (string wire, string control)[] RightButtons =
        {
            ("thumbstickClick", "thumbstickClicked"), ("thumbstickTouch", "thumbstickTouched"),
            ("triggerTouch", "triggerTouched"), ("thumbrestTouch", "thumbrestTouched"),
            ("a", "primaryButton"), ("aTouch", "primaryTouched"), ("b", "secondaryButton"),
            ("bTouch", "secondaryTouched"),
        };

        Scene scene;
        QuestSmokeRig rig;

        readonly struct Sample
        {
            public readonly Pose Pose;
            public readonly int Mask;
            public readonly bool Tracked;
            public readonly Vector2 Stick;
            public readonly float Trigger, Grip;
            public readonly string[] Buttons;

            public Sample(Vector3 position, Quaternion rotation, int mask = 3, bool tracked = true,
                Vector2 stick = default, float trigger = 0, float grip = 0, params string[] buttons)
            {
                Pose = new Pose(position, rotation);
                Mask = mask;
                Tracked = tracked;
                Stick = stick;
                Trigger = trigger;
                Grip = grip;
                Buttons = buttons;
            }
        }

        readonly struct AppState
        {
            public readonly Pose ActionPose, AppliedPose;
            public readonly int Mask;
            public readonly bool Tracked, Select, Activate;
            public readonly Vector2 Stick;
            public readonly float Trigger, Grip;
            public readonly string[] Buttons;

            public AppState(Endpoint endpoint, (string wire, string control)[] buttons)
            {
                ActionPose = new Pose(endpoint.Position.ReadValue<Vector3>(), endpoint.Rotation.ReadValue<Quaternion>());
                AppliedPose = new Pose(endpoint.Target.localPosition, endpoint.Target.localRotation);
                Mask = endpoint.TrackingState.ReadValue<int>();
                Tracked = endpoint.IsTracked.IsPressed();
                var interactor = endpoint.Interactor;
                Select = interactor != null && interactor.selectInput.ReadIsPerformed();
                Activate = interactor != null && interactor.activateInput.ReadIsPerformed();
                Trigger = interactor == null ? 0 : interactor.activateInput.ReadValue();
                Grip = interactor == null ? 0 : interactor.selectInput.ReadValue();
                Stick = endpoint.Stick?.ReadValue<Vector2>() ?? Vector2.zero;
                Buttons = buttons == null ? Array.Empty<string>() : buttons
                    .Where(pair => endpoint.GetButton(Enum.GetValues(typeof(Endpoint.Button)).Cast<Endpoint.Button>()
                        .Single(button => endpoint.GetButton(button).name == pair.control)).IsPressed())
                    .Select(pair => pair.wire).ToArray();
            }
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            LocalQuestInput.Disable();
            if (scene.IsValid() && scene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(scene);
        }

        IEnumerator Load()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MujocoSmoke.ScenePath,
                new LoadSceneParameters(LoadSceneMode.Additive));
            scene = SceneManager.GetSceneByPath(MujocoSmoke.ScenePath);
            Assert.That(LocalQuestInput.DiscoveryPath, Is.Null, "Loading the scene must not start the listener.");
        }

        void Enable()
        {
            LocalQuestInput.Enable();
            rig = LocalQuestInput.Rig;
        }

        [UnityTest]
        public IEnumerator SocketAndIndependentDeviceEventsMatchEveryFrame()
        {
            var frames = Script();
            var socketFrames = new AppState[frames.Length][];
            yield return Load();
            Enable();
            var client = new Client();
            var describe = client.Exchange("describe");
            yield return Await(describe);
            Assert.That(Result(describe)["leftButtons"].Values<string>(), Is.EquivalentTo(LeftButtons.Select(pair => pair.wire)));
            Assert.That(Result(describe)["rightButtons"].Values<string>(), Is.EquivalentTo(RightButtons.Select(pair => pair.wire)));

            for (int i = 0; i < frames.Length; i++)
            {
                var set = client.Exchange("set_input", new JObject { ["input"] = Payload(frames[i]) });
                yield return Await(set);
                var result = Result(set);
                socketFrames[i] = Capture();
                for (int j = 0; j < frames[i].Length; j++)
                    AssertWire(result[new[] { "hmd", "left", "right" }[j]], socketFrames[i][j], j != 0);
            }

            yield return Unload();
            yield return Load();
            using var directRig = new QuestSmokeRig(scene);
            rig = directRig;
            using var direct = new VirtualQuest(directRig);
            var applied = Capture().Select(value => value.AppliedPose).ToArray();
            for (int i = 0; i < frames.Length; i++)
            {
                var frame = frames[i];
                QueueDirect(direct.Head, frame[0], null, invertQuaternion: i == 3);
                QueueDirect(direct.Left, frame[1], LeftButtons, invertQuaternion: i == 3);
                QueueDirect(direct.Right, frame[2], RightButtons, invertQuaternion: i == 3);
                yield return null;
                var reference = Capture();
                for (int j = 0; j < frame.Length; j++)
                {
                    var sample = frame[j];
                    applied[j] = new Pose((sample.Mask & 1) != 0 ? sample.Pose.position : applied[j].position,
                        (sample.Mask & 2) != 0 ? sample.Pose.rotation : applied[j].rotation);
                    AssertExpected(reference[j], sample, applied[j], $"direct frame {i}, endpoint {j}");
                    AssertExpected(socketFrames[i][j], sample, applied[j], $"socket frame {i}, endpoint {j}");
                    AssertPose(socketFrames[i][j].ActionPose, reference[j].ActionPose);
                    AssertPose(socketFrames[i][j].AppliedPose, reference[j].AppliedPose);
                }
            }
        }

        [UnityTest]
        public IEnumerator SocketGripSelectsAndTriggerActivatesARealXriInteractable()
        {
            yield return Load();
            Enable();
            var client = new Client();
            var frame = Script()[0];
            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(target, scene);
            target.transform.SetPositionAndRotation(frame[2].Pose.position, frame[2].Pose.rotation);
            target.transform.localScale = Vector3.one * 0.04f;
            target.AddComponent<Rigidbody>().isKinematic = true;
            var grab = target.AddComponent<XRGrabInteractable>();
            grab.interactionManager = rig.Manager;
            int activations = 0;
            grab.activated.AddListener(_ => activations++);

            var input = Payload(frame);
            var hover = client.Exchange("set_input", new JObject { ["input"] = input.DeepClone() });
            yield return Await(hover);
            Assert.That((bool)Result(hover)["right"]["select"], Is.False);
            yield return WaitUntil(() => rig.Right.Interactor.hasHover, "XRI hover at the injected right-hand pose");

            input["right"]["grip"] = 0.875f;
            var select = client.Exchange("set_input", new JObject { ["input"] = input.DeepClone() });
            yield return Await(select);
            Assert.That((bool)Result(select)["right"]["select"], Is.True);
            yield return WaitUntil(() => rig.Right.Interactor.interactablesSelected.Contains(grab), "XRI grab selection");

            input["right"]["trigger"] = 0.75f;
            var activate = client.Exchange("set_input", new JObject { ["input"] = input.DeepClone() });
            yield return Await(activate);
            Assert.That((bool)Result(activate)["right"]["activate"], Is.True);
            Assert.That(activations, Is.EqualTo(1));

            var release = client.Exchange("set_input", new JObject { ["input"] = Payload(frame) });
            yield return Await(release);
            Assert.That((bool)Result(release)["right"]["select"], Is.False);
            yield return WaitUntil(() => !rig.Right.Interactor.hasSelection, "XRI grab release");
        }

        [UnityTest]
        public IEnumerator SocketAdvancesExactlyTheRequestedNativeSteps()
        {
            yield return Load();
            var smoke = scene.GetRootGameObjects().Select(root => root.GetComponent<MujocoSmoke>()).Single(value => value != null);
            yield return WaitUntil(() => smoke.Steps > 0, "automatic stepping before enable");
            int initialSteps = smoke.Steps;
            double initialSeconds = smoke.SimulatedSeconds;

            Enable();
            var client = new Client();
            var describe = client.Exchange("describe");
            yield return Await(describe);
            Assert.That((int)Result(describe)["maxSteps"], Is.EqualTo(64));
            var start = client.Exchange("observe");
            yield return Await(start);
            var before = Result(start)["native"];
            Assert.That((int)before["steps"], Is.EqualTo(initialSteps));
            Assert.That((double)before["seconds"], Is.EqualTo(initialSeconds));
            Assert.That((double)before["stepSeconds"], Is.GreaterThan(0));

            for (int i = 0; i < 4; i++)
                yield return new WaitForFixedUpdate();
            var set = client.Exchange("set_input", new JObject { ["input"] = Payload(Script()[0]) });
            yield return Await(set);
            Assert.That(JToken.DeepEquals(Result(set)["native"], before), Is.True, "FixedUpdate and set_input must not step.");

            const int count = 17;
            var advance = client.Exchange("advance", new JObject { ["steps"] = count });
            yield return Await(advance);
            var after = Result(advance)["native"];
            double expected = (double)before["seconds"] + count * (double)before["stepSeconds"];
            Assert.That((int)after["steps"], Is.EqualTo(initialSteps + count));
            Assert.That((double)after["seconds"], Is.EqualTo(expected).Within(1e-12));
            var beforeBox = ReadPose(before["bodies"]["Box"]);
            var afterBox = ReadPose(after["bodies"]["Box"]);
            Assert.That(afterBox.position.y, Is.GreaterThan(0.07f));
            Assert.That(afterBox.position.y, Is.LessThan(beforeBox.position.y));
            AssertPose(afterBox, new Pose(Vector3.up * afterBox.position.y, Quaternion.identity));

            var invalid = new[]
            {
                new JObject { ["steps"] = 0 },
                new JObject { ["steps"] = 65 },
                new JObject(),
                new JObject { ["steps"] = 1.0 },
                new JObject { ["steps"] = 1, ["seconds"] = 0.02 },
            };
            foreach (var fields in invalid)
            {
                var rejected = client.Exchange("advance", fields);
                yield return Await(rejected);
                AssertError(rejected, "invalid_request");
                var observation = client.Exchange("observe");
                yield return Await(observation);
                Assert.That(JToken.DeepEquals(Result(observation)["native"], after), Is.True, $"Native state after rejecting {fields}");
            }

            var disable = client.Exchange("disable");
            yield return Await(disable);
            Assert.That((bool)Result(disable)["disabled"], Is.True);
            yield return WaitUntil(() => smoke.Steps > (int)after["steps"], "automatic stepping after disable");
            Assert.That(smoke.SimulatedSeconds, Is.GreaterThan(expected));
        }

        [UnityTest]
        public IEnumerator MalformedAndUnsupportedRequestsLeaveTheSocketUsable()
        {
            yield return Load();
            var simulator = SimulatedDeviceLifecycleManager.instance;
            if (simulator == null)
            {
                var fixture = new GameObject("XRI simulator lifecycle");
                SceneManager.MoveGameObjectToScene(fixture, scene);
                simulator = fixture.AddComponent<SimulatedDeviceLifecycleManager>();
            }
            Assert.That(simulator.removeOtherHMDDevices, Is.True);
            Enable();
            var client = new Client();
            var badJson = client.Raw("{\"version\":1,\"op\":");
            yield return Await(badJson);
            AssertError(badJson, "invalid_json");
            var trailingComma = client.Raw("{\"version\":1,}");
            yield return Await(trailingComma);
            AssertError(trailingComma, "invalid_json");
            var oversized = client.Raw(new string(' ', 8193));
            yield return Await(oversized);
            AssertError(oversized, "request_too_large");
            var unauthorized = client.Raw("{\"version\":1,\"token\":\"not-a-discovery-token\",\"op\":\"observe\"}");
            yield return Await(unauthorized);
            AssertError(unauthorized, "unauthorized");

            var invalid = new[]
            {
                ("left.buttons", (JToken)new JArray("gripTouch"), "unsupported_control"),
                ("left.buttons", new JArray("a"), "unsupported_control"),
                ("right.buttons", new JArray("menu"), "unsupported_control"),
                ("left.pose.trackingMask", new JValue(4), "invalid_request"),
                ("hmd.rotation", new JArray(0, 0, 0, 0), "invalid_request"),
                ("hmd.position", new JArray(101, 0, 0), "invalid_request"),
                ("right.grip", new JValue(1.25), "invalid_request"),
            };
            foreach (var (path, value, error) in invalid)
            {
                var frame = Payload(Script()[0]);
                frame.SelectToken(path).Replace(value);
                var rejected = client.Exchange("set_input", new JObject { ["input"] = frame });
                yield return Await(rejected);
                AssertError(rejected, error);
                Assert.That(rig.Head.IsTracked.IsPressed(), Is.False, "Rejected snapshots must not queue partial input.");
            }

            var valid = client.Exchange("set_input", new JObject { ["input"] = Payload(Script()[0]) });
            yield return Await(valid);
            Assert.That((bool)Result(valid)["hmd"]["pose"]["tracked"], Is.True);

            var observation = client.Exchange("observe");
            yield return Await(observation);
            Assert.That(JToken.DeepEquals(Result(observation), Result(valid)), Is.True);

            string discovery = LocalQuestInput.DiscoveryPath;
            var disable = client.Exchange("disable");
            yield return Await(disable);
            Assert.That((bool)Result(disable)["disabled"], Is.True);
            yield return WaitUntil(() => !File.Exists(discovery) && rig.Manager == null, "input rig and discovery cleanup");
        }

        static Sample[][] Script()
        {
            var q = Quaternion.Euler(12, -35, 6);
            var q2 = Quaternion.Euler(-25, 14, 38);
            var head = new Vector3(0, 1.625f, 0.125f);
            var left = new Vector3(-0.25f, 1.25f, 0.375f);
            var right = new Vector3(0.375f, 1.125f, 0.5f);
            return new[]
            {
                new[] { new Sample(head, q), new Sample(left, q2), new Sample(right, q) },
                new[] { new Sample(head + Vector3.right * 0.125f, q2),
                    new Sample(left + Vector3.forward * 0.125f, q, 3, true, new Vector2(-0.375f, 0.25f), 0.75f, 0.125f,
                        "thumbstickClick", "thumbstickTouch", "triggerTouch", "x", "xTouch", "menu"),
                    new Sample(right + Vector3.up * 0.125f, q2, 3, true, new Vector2(0.5f, -0.875f), 0.125f, 0.875f,
                        "thumbstickClick", "thumbstickTouch", "triggerTouch", "a", "aTouch") },
                new[] { new Sample(head, q, 2, false),
                    new Sample(left, q2, 1, true, new Vector2(0.25f, -0.5f), 0.25f, 1, "y", "yTouch", "thumbrestTouch"),
                    new Sample(right, q, 0, false, new Vector2(-1, 1), 1, 0.25f, "b", "bTouch", "thumbrestTouch") },
                new[] { new Sample(head, q2), new Sample(left, q), new Sample(right, q2) },
            };
        }

        AppState[] Capture() => new[] { new AppState(rig.Head, null), new AppState(rig.Left, LeftButtons),
            new AppState(rig.Right, RightButtons) };

        static void QueueDirect(InputDevice device, Sample sample, (string wire, string control)[] buttons, bool invertQuaternion)
        {
            using var buffer = StateEvent.From(device, out var evt);
            void Write<T>(string path, T value) where T : struct =>
                ((InputControl<T>)device[path]).WriteValueIntoEvent(value, evt);
            bool head = buttons == null;
            var q = sample.Pose.rotation;
            Write(head ? "centerEyePosition" : "devicePosition", sample.Pose.position);
            Write(head ? "centerEyeRotation" : "deviceRotation", invertQuaternion ? new Quaternion(-q.x, -q.y, -q.z, -q.w) : q);
            Write("trackingState", sample.Mask);
            Write("isTracked", sample.Tracked ? 1f : 0f);
            if (!head)
            {
                Write("thumbstick", sample.Stick);
                Write("trigger", sample.Trigger);
                Write("grip", sample.Grip);
                foreach (var (wire, control) in buttons)
                    Write(control, sample.Buttons.Contains(wire) ? 1f : 0f);
            }
            InputSystem.QueueEvent(evt);
        }

        static JObject Payload(Sample[] frame)
        {
            JObject PosePayload(Sample value)
            {
                var p = value.Pose.position;
                var q = value.Pose.rotation;
                return new JObject { ["position"] = new JArray(p.x, p.y, p.z), ["rotation"] = new JArray(q.x, q.y, q.z, q.w),
                    ["trackingMask"] = value.Mask, ["tracked"] = value.Tracked };
            }

            JObject Hand(Sample value) => new()
            {
                ["pose"] = PosePayload(value), ["thumbstick"] = new JArray(value.Stick.x, value.Stick.y),
                ["trigger"] = value.Trigger, ["grip"] = value.Grip, ["buttons"] = new JArray(value.Buttons),
            };
            return new JObject { ["hmd"] = PosePayload(frame[0]), ["left"] = Hand(frame[1]), ["right"] = Hand(frame[2]) };
        }

        static void AssertExpected(AppState actual, Sample expected, Pose applied, string context)
        {
            AssertPose(actual.ActionPose, expected.Pose, context);
            AssertPose(actual.AppliedPose, applied, context);
            Assert.That(actual.Mask, Is.EqualTo(expected.Mask), context);
            Assert.That(actual.Tracked, Is.EqualTo(expected.Tracked), context);
            Assert.That(actual.Stick, Is.EqualTo(expected.Stick), context);
            Assert.That(actual.Grip, Is.EqualTo(expected.Grip), context);
            Assert.That(actual.Trigger, Is.EqualTo(expected.Trigger), context);
            Assert.That(actual.Select, Is.EqualTo(expected.Grip >= 0.5f), context);
            Assert.That(actual.Activate, Is.EqualTo(expected.Trigger >= 0.5f), context);
            Assert.That(actual.Buttons, Is.EquivalentTo(expected.Buttons), context);
        }

        static void AssertWire(JToken wire, AppState actual, bool hand)
        {
            AssertPose(ReadPose(wire["pose"]), actual.ActionPose);
            AssertPose(ReadPose(wire["applied"]), actual.AppliedPose);
            Assert.That((bool)wire["pose"]["tracked"], Is.EqualTo(actual.Tracked));
            Assert.That((int)wire["pose"]["trackingMask"], Is.EqualTo(actual.Mask));
            if (!hand)
                return;
            Assert.That((float)wire["grip"], Is.EqualTo(actual.Grip));
            Assert.That((float)wire["trigger"], Is.EqualTo(actual.Trigger));
            Assert.That((bool)wire["select"], Is.EqualTo(actual.Select));
            Assert.That((bool)wire["activate"], Is.EqualTo(actual.Activate));
            Assert.That((float)wire["thumbstick"][0], Is.EqualTo(actual.Stick.x));
            Assert.That((float)wire["thumbstick"][1], Is.EqualTo(actual.Stick.y));
            Assert.That(wire["buttons"].Values<string>(), Is.EquivalentTo(actual.Buttons));
        }

        static Pose ReadPose(JToken token)
        {
            var p = token["position"];
            var q = token["rotation"];
            return new Pose(new Vector3((float)p[0], (float)p[1], (float)p[2]),
                new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]));
        }

        static void AssertPose(Pose actual, Pose expected, string context = "")
        {
            Assert.That(Vector3.Distance(actual.position, expected.position), Is.LessThanOrEqualTo(PositionTolerance), context);
            Assert.That(Quaternion.Dot(actual.rotation, actual.rotation), Is.EqualTo(1).Within(QuaternionDotTolerance), context);
            Assert.That(Mathf.Abs(Quaternion.Dot(actual.rotation, expected.rotation)), Is.GreaterThanOrEqualTo(1 - QuaternionDotTolerance),
                context);
        }

        static IEnumerator WaitUntil(Func<bool> done, string context)
        {
            float deadline = Time.realtimeSinceStartup + 10;
            while (!done() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(done(), Is.True, context);
        }

        static IEnumerator Await(Task task) => WaitUntil(() => task.IsCompleted, "socket reply");

        static JObject Result(Task<JObject> query)
        {
            var reply = query.GetAwaiter().GetResult();
            Assert.That((string)reply["source"], Is.EqualTo("program_api"));
            Assert.That((bool)reply["ok"], Is.True, (string)reply["error"]?["code"]);
            return (JObject)reply["result"];
        }

        static void AssertError(Task<JObject> query, string code)
        {
            var reply = query.GetAwaiter().GetResult();
            Assert.That((bool)reply["ok"], Is.False);
            Assert.That((string)reply["error"]["code"], Is.EqualTo(code));
        }

        sealed class Client
        {
            readonly int port;
            readonly string token;

            public Client()
            {
                var discovery = JObject.Parse(File.ReadAllText(LocalQuestInput.DiscoveryPath));
                port = (int)discovery["port"];
                token = (string)discovery["token"];
            }

            public Task<JObject> Exchange(string operation, JObject args = null)
            {
                var request = args ?? new JObject();
                request["version"] = 1;
                request["token"] = token;
                request["op"] = operation;
                return Raw(request.ToString(Formatting.None));
            }

            public Task<JObject> Raw(string line) => Task.Run(() =>
            {
                using var client = new TcpClient(AddressFamily.InterNetwork) { ReceiveTimeout = 8000, SendTimeout = 2000 };
                client.Connect(IPAddress.Loopback, port);
                using var stream = client.GetStream();
                byte[] bytes = Utf8.GetBytes(line + "\n");
                stream.Write(bytes, 0, bytes.Length);
                using var reader = new StreamReader(stream, Utf8);
                return JObject.Parse(reader.ReadLine());
            });
        }
    }
}
#endif
