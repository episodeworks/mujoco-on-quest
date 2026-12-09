using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace MujocoQuest.EditorTools
{
    /// <summary>
    /// Android player settings for Meta Quest 3 / 3S and the OpenXR setup for Android and Standalone (Link):
    /// OpenXR loader, the "Meta Quest" OpenXR feature group, and the Touch / Touch Plus controller profiles.
    /// Safe to run again. Batchmode: -executeMethod MujocoQuest.EditorTools.QuestProjectSettings.Apply
    /// </summary>
    public static class QuestProjectSettings
    {
        public const string ApplicationId = "com.episodeworks.mujocoquest";

        const AndroidSdkVersions MinSdk = (AndroidSdkVersions)32;
        const AndroidSdkVersions TargetSdk = (AndroidSdkVersions)34;

        const int InputSystemPackageOnly = 1;
        const string OpenXRLoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
        const string MetaQuestFeatureSetId = "com.unity.openxr.featureset.meta";
        const string XRSettingsFolder = "Assets/XR";
        const string XRSettingsAssetPath = XRSettingsFolder + "/XRGeneralSettingsPerBuildTarget.asset";

        static readonly BuildTargetGroup[] OpenXRTargets = { BuildTargetGroup.Android, BuildTargetGroup.Standalone };
        static readonly string[] ControllerProfileIds =
        {
            OculusTouchControllerProfile.featureId,
            MetaQuestTouchPlusControllerProfile.featureId,
        };

        [MenuItem("MuJoCo Quest/Apply Quest Settings")]
        public static void Apply()
        {
            ApplyAndroidPlayerSettings();
            SetActiveInputHandler(InputSystemPackageOnly);

            var xrSettings = LoadOrCreateXRSettings();
            foreach (var group in OpenXRTargets)
                EnableOpenXR(xrSettings, group);

            AssetDatabase.SaveAssets();
            Debug.Log("[MujocoQuest] Quest settings applied: Android IL2CPP ARM64, Vulkan, min API 32, target API 34, " +
                      "OpenXR + Meta Quest feature group + Touch / Touch Plus profiles on Android and Standalone.");
        }

        static void ApplyAndroidPlayerSettings()
        {
            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "Episodeworks";
            PlayerSettings.productName = "MuJoCo Unity Quest";
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = MinSdk;
            PlayerSettings.Android.targetSdkVersion = TargetSdk;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        }

        /// <summary>Player setting "Active Input Handling" (0 = Input Manager, 1 = Input System package, 2 = both); no public API.</summary>
        static void SetActiveInputHandler(int value)
        {
            var playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault()
                ?? throw new InvalidOperationException("ProjectSettings/ProjectSettings.asset could not be loaded.");
            var serialized = new SerializedObject(playerSettings);
            var property = serialized.FindProperty("activeInputHandler")
                ?? throw new InvalidOperationException("Player setting activeInputHandler was not found.");
            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static XRGeneralSettingsPerBuildTarget LoadOrCreateXRSettings()
        {
            var guid = AssetDatabase.FindAssets($"t:{nameof(XRGeneralSettingsPerBuildTarget)}").FirstOrDefault();
            var settings = guid != null
                ? AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guid))
                : CreateXRSettings();
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, settings, true);
            return settings;
        }

        static XRGeneralSettingsPerBuildTarget CreateXRSettings()
        {
            AssetFolders.Ensure(XRSettingsFolder);
            var settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, XRSettingsAssetPath);
            return settings;
        }

        static void EnableOpenXR(XRGeneralSettingsPerBuildTarget xrSettings, BuildTargetGroup group)
        {
            if (!xrSettings.HasManagerSettingsForBuildTarget(group))
                xrSettings.CreateDefaultManagerSettingsForBuildTarget(group);
            if (!XRPackageMetadataStore.AssignLoader(xrSettings.ManagerSettingsForBuildTarget(group), OpenXRLoaderType, group))
                throw new InvalidOperationException($"Could not assign the OpenXR loader for {group}.");

            FeatureHelpers.RefreshFeatures(group);
            var metaQuest = OpenXRFeatureSetManager.GetFeatureSetWithId(group, MetaQuestFeatureSetId)
                ?? throw new InvalidOperationException($"OpenXR feature group {MetaQuestFeatureSetId} is missing for {group}; is com.unity.xr.meta-openxr installed?");
            metaQuest.isEnabled = true;
            OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(group);

            foreach (var featureId in ControllerProfileIds)
            {
                var profile = FeatureHelpers.GetFeatureWithIdForBuildTarget(group, featureId)
                    ?? throw new InvalidOperationException($"OpenXR feature {featureId} is missing for {group}.");
                profile.enabled = true;
            }
        }
    }
}
