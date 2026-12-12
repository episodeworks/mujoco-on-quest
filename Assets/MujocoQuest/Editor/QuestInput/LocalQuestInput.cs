using System;
using System.Collections;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: InternalsVisibleTo("MujocoQuest.Tests.PlayMode")]

namespace MujocoQuest.QuestInput
{
    [InitializeOnLoad]
    public static class LocalQuestInput
    {
        const string BatchPending = "MujocoQuest.QuestInput.BatchPending";
        const string BatchExiting = "MujocoQuest.QuestInput.BatchExiting";
        const double StartupDeadlineSeconds = 30;
        static InputRun current;
        static double startupDeadline;

        public static string DiscoveryPath => current?.Transport.DiscoveryPath;
        internal static QuestSmokeRig Rig => current?.Rig;

        static LocalQuestInput()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.quitting += Disable;
            AssemblyReloadEvents.beforeAssemblyReload += Disable;
            SceneManager.sceneUnloaded += scene =>
            {
                if (current != null && current.Scene == scene)
                    Disable();
            };
            if (SessionState.GetBool(BatchPending, false))
                WaitForSmoke();
        }

        [MenuItem("MuJoCo Quest/Local Quest Input/Enable in Playing Smoke Scene")]
        public static void Enable() => Enable(FindSmoke(), false);

        static MujocoSmoke FindSmoke()
        {
            var scene = SceneManager.GetSceneByPath(MujocoSmoke.ScenePath);
            if (!EditorApplication.isPlaying || !scene.isLoaded)
                return null;
            return scene.GetRootGameObjects().Select(root => root.GetComponent<MujocoSmoke>())
                .FirstOrDefault(smoke => smoke != null && smoke.isActiveAndEnabled);
        }

        static void Enable(MujocoSmoke smoke, bool ownsBatchEditor)
        {
            if (current != null)
                return;
            if (smoke == null)
                throw new InvalidOperationException("Play the MuJoCo smoke scene before enabling the Quest input server.");
            current = new InputRun(smoke, ownsBatchEditor);
            Debug.Log($"[Quest Input] Discovery: {DiscoveryPath}");
        }

        [MenuItem("MuJoCo Quest/Local Quest Input/Disable")]
        public static void Disable()
        {
            var run = current;
            current = null;
            run?.Dispose();
        }

        public static void StartBatch()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("StartBatch requires a batch Editor outside Play mode.");
            EditorSceneManager.OpenScene(MujocoSmoke.ScenePath);
            SessionState.SetBool(BatchPending, true);
            WaitForSmoke();
            EditorApplication.EnterPlaymode();
        }

        static void WaitForSmoke()
        {
            startupDeadline = EditorApplication.timeSinceStartup + StartupDeadlineSeconds;
            EditorApplication.update -= EnableWhenReady;
            EditorApplication.update += EnableWhenReady;
        }

        static void EnableWhenReady()
        {
            var smoke = FindSmoke();
            if (smoke != null && smoke.NativeReady)
            {
                EditorApplication.update -= EnableWhenReady;
                SessionState.EraseBool(BatchPending);
                try { Enable(smoke, true); }
                catch (Exception error)
                {
                    Debug.LogError($"[Quest Input] Could not start the input server ({error.GetType().Name}).\n{error.StackTrace}");
                    EditorApplication.Exit(1);
                }
            }
            else if (EditorApplication.timeSinceStartup > startupDeadline)
            {
                SessionState.EraseBool(BatchPending);
                Debug.LogError("[Quest Input] The smoke scene did not initialize MuJoCo in Play mode.");
                EditorApplication.Exit(1);
            }
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
                Disable();
            if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(BatchExiting, false))
            {
                SessionState.EraseBool(BatchExiting);
                EditorApplication.Exit(0);
            }
        }

        sealed class InputRun : IDisposable
        {
            public QuestSmokeRig Rig { get; }
            readonly MujocoSmoke smoke;
            readonly VirtualQuest quest;
            readonly Coroutine loop;
            readonly bool ownsBatchEditor;
            public Scene Scene { get; }
            public readonly LocalInputTransport Transport;
            LocalInputTransport.Call inFlight;
            bool disposed;

            public InputRun(MujocoSmoke smoke, bool ownsBatchEditor)
            {
                this.smoke = smoke;
                this.ownsBatchEditor = ownsBatchEditor;
                Scene = smoke.gameObject.scene;
                Rig = new QuestSmokeRig(Scene);
                try
                {
                    quest = new VirtualQuest(Rig);
                    smoke.SetManualClock(true);
                    Transport = new LocalInputTransport();
                    loop = Rig.Manager.StartCoroutine(Run());
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            IEnumerator Run()
            {
                while (!disposed)
                {
                    yield return null;
                    if (!Transport.Running)
                    {
                        Debug.LogError("[Quest Input] The local listener stopped.");
                        Disable();
                        yield break;
                    }
                    if (!smoke.NativeReady)
                        continue;
                    inFlight = Transport.Take();
                    if (inFlight == null)
                        continue;

                    string op = null;
                    try
                    {
                        op = QuestInputProtocol.Operation(inFlight.Request);
                        switch (op)
                        {
                            case "set_input": QuestInputProtocol.SetInput(inFlight.Request, quest); break;
                            case "advance": smoke.AdvanceNative(QuestInputProtocol.AdvanceSteps(inFlight.Request)); break;
                        }
                    }
                    catch (ApiError error)
                    {
                        inFlight.Reply.TrySetResult(LocalInputTransport.Failure(error.Code, error.Message));
                        inFlight = null;
                        continue;
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning($"[Quest Input] Operation failed ({error.GetType().Name}).\n{error.StackTrace}");
                        inFlight.Reply.TrySetResult(LocalInputTransport.Failure("internal_error", "The operation failed."));
                        inFlight = null;
                        continue;
                    }

                    if (op == "set_input")
                        yield return null;
                    if (disposed)
                        yield break;

                    try
                    {
                        var result = op switch
                        {
                            "describe" => QuestInputProtocol.Describe(),
                            "disable" => new Newtonsoft.Json.Linq.JObject { ["disabled"] = true },
                            _ => QuestInputProtocol.Observe(smoke, Rig),
                        };
                        inFlight.Reply.TrySetResult(LocalInputTransport.Success(result));
                    }
                    catch (Exception)
                    {
                        inFlight.Reply.TrySetResult(LocalInputTransport.Failure("internal_error", "The observation failed."));
                    }

                    if (op == "disable")
                    {
                        while (!inFlight.Closed.Task.IsCompleted)
                            yield return null;
                        Disable();
                        if (ownsBatchEditor)
                        {
                            SessionState.SetBool(BatchExiting, true);
                            EditorApplication.ExitPlaymode();
                        }
                        yield break;
                    }
                    inFlight = null;
                }
            }

            public void Dispose()
            {
                if (disposed)
                    return;
                disposed = true;
                if (Rig.Manager != null && loop != null)
                    Rig.Manager.StopCoroutine(loop);
                if (smoke != null)
                    smoke.SetManualClock(false);
                inFlight?.Reply.TrySetResult(LocalInputTransport.Failure("canceled", "The input server was disabled."));
                try { Transport?.Dispose(); }
                finally
                {
                    try { quest?.Dispose(); }
                    finally { Rig.Dispose(); }
                }
            }
        }
    }

    public sealed class QuestInputPlayerExclusion : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (CompilationPipeline.GetAssemblies(AssembliesType.Player).Any(
                assembly => assembly.name == typeof(LocalQuestInput).Assembly.GetName().Name))
                throw new BuildFailedException("The Quest input server must not be a player assembly.");
            Debug.Log($"[Quest Input] Player compilation excludes {typeof(LocalQuestInput).Assembly.GetName().Name}.");
        }
    }
}
