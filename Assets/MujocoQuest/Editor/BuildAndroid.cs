using System;
using System.IO;
using System.Linq;
using Mujoco;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.OpenXR;

namespace MujocoQuest.EditorTools
{
    public static class BuildAndroid
    {
        public const string ApkPath = "Builds/mujoco-unity-quest.apk";
        const string MacPlugin = "Assets/Plugins/macOS/mujoco.dylib";
        const string AndroidPlugin = "Assets/Plugins/Android/arm64-v8a/libmujoco.so";

        [MenuItem("MuJoCo Quest/Create MuJoCo Smoke Scene")]
        public static void CreateSmokeScene()
        {
            ConfigureNativePlugins();
            bool additive = !Application.isBatchMode;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                additive ? NewSceneMode.Additive : NewSceneMode.Single);
            try
            {
                SceneManager.SetActiveScene(scene);
                var root = new GameObject("MuJoCo Smoke");
                var geometry = new GameObject("Geometry");
                geometry.transform.SetParent(root.transform, false);
                geometry.SetActive(false);
                var ground = new GameObject("Ground").AddComponent<MjGeom>();
                ground.transform.SetParent(geometry.transform, false);
                ground.ShapeType = MjShapeComponent.ShapeTypes.Plane;
                CreateVisual(ground.transform, new Vector3(2, 0.02f, 2), new Vector3(0, -0.01f, 0));

                var box = new GameObject("Box").AddComponent<MjBody>();
                box.transform.SetParent(geometry.transform, false);
                box.transform.position = Vector3.up * 0.5f;
                var joint = new GameObject("Free Joint").AddComponent<MjFreeJoint>();
                joint.transform.SetParent(box.transform, false);
                var geom = new GameObject("Box Geometry").AddComponent<MjGeom>();
                geom.transform.SetParent(box.transform, false);
                geom.ShapeType = MjShapeComponent.ShapeTypes.Box;
                geom.Box.Extents = Vector3.one * MujocoSmoke.BoxHalfSize;
                CreateVisual(box.transform, geom.Box.Extents * 2, Vector3.zero);
                root.AddComponent<MujocoSmoke>().Configure(geometry, box, joint);

                var camera = new GameObject("Camera").AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0.8f, -1.4f);
                camera.transform.LookAt(Vector3.up * 0.2f);
                var light = new GameObject("Light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(50, -30, 0);

                if (!EditorSceneManager.SaveScene(scene, MujocoSmoke.ScenePath))
                    throw new InvalidOperationException($"Could not save {MujocoSmoke.ScenePath}.");
            }
            finally
            {
                if (additive)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("MuJoCo Quest/Build MuJoCo Smoke APK")]
        public static void BuildSmokeApk()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new InvalidOperationException("Select Android or pass -buildTarget Android.");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MujocoSmoke.ScenePath) == null)
                throw new InvalidOperationException("Run MuJoCo Quest/Create MuJoCo Smoke Scene first.");
            if (!AndroidExternalToolsSettings.sdkRootPath.Contains("/PlaybackEngines/AndroidPlayer/SDK") ||
                !AndroidExternalToolsSettings.ndkRootPath.Contains("/PlaybackEngines/AndroidPlayer/NDK") ||
                !AndroidExternalToolsSettings.jdkRootPath.Contains("/PlaybackEngines/AndroidPlayer/OpenJDK"))
                throw new InvalidOperationException("Use the Unity-installed Android SDK, NDK and OpenJDK.");

            var target = NamedBuildTarget.Android;
            if (PlayerSettings.GetScriptingBackend(target) != ScriptingImplementation.IL2CPP ||
                PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64 ||
                PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel32)
                throw new InvalidOperationException("Smoke requires IL2CPP, ARM64 only and Android API 32 or later. Apply Quest Settings.");
            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (xr == null || !xr.InitManagerOnStart || !xr.Manager.activeLoaders.Any(loader => loader is OpenXRLoader) ||
                FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, "com.unity.openxr.feature.metaquest")?.enabled != true)
                throw new InvalidOperationException("Smoke requires the Android OpenXR loader and Meta Quest Support. Apply Quest Settings.");

            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            bool buildBundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                EditorUserBuildSettings.buildAppBundle = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target = BuildTarget.Android,
                    scenes = new[] { MujocoSmoke.ScenePath },
                    locationPathName = ApkPath,
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException($"MuJoCo smoke APK build: {report.summary.result}.");
                Debug.Log($"[MuJoCo] apk={ApkPath} bytes={new FileInfo(ApkPath).Length}");
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = buildBundle;
            }
        }

        static void CreateVisual(Transform parent, Vector3 size, Vector3 position)
        {
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(parent, false);
            visual.transform.localPosition = position;
            visual.transform.localScale = size;
        }

        static void ConfigureNativePlugins()
        {
            var mac = ConfigurePlugin(MacPlugin, BuildTarget.StandaloneOSX, inEditor: true);
            mac.SetEditorData("OS", "OSX");
            mac.SetEditorData("CPU", "AnyCPU");
            mac.SetPlatformData(BuildTarget.StandaloneOSX, "CPU", "AnyCPU");
            mac.SaveAndReimport();

            var android = ConfigurePlugin(AndroidPlugin, BuildTarget.Android, inEditor: false);
            android.SetPlatformData(BuildTarget.Android, "CPU", "ARM64");
            android.SaveAndReimport();
        }

        static PluginImporter ConfigurePlugin(string path, BuildTarget target, bool inEditor)
        {
            var importer = AssetImporter.GetAtPath(path) as PluginImporter
                ?? throw new InvalidOperationException($"Missing native plug-in: {path}");
            importer.ClearSettings();
            importer.SetCompatibleWithAnyPlatform(false);
            importer.SetCompatibleWithEditor(inEditor);
            importer.SetCompatibleWithPlatform(target, true);
            return importer;
        }
    }
}
