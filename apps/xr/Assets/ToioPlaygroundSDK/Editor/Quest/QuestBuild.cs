using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace toio.Playground.Editor
{
    // Only the explicit Quest commands change the host project's Android configuration.
    public static class QuestBuild
    {
        const BuildTargetGroup Android = BuildTargetGroup.Android;

        [MenuItem("Tools/toio/Quest/Configure Android")]
        public static void Configure()
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

            if (!EditorBuildSettings.TryGetConfigObject<XRGeneralSettingsPerBuildTarget>(
                    XRGeneralSettings.k_SettingsKey, out var settings))
            {
                if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            }
            if (!settings.HasManagerSettingsForBuildTarget(Android))
                settings.CreateDefaultManagerSettingsForBuildTarget(Android);
            var general = settings.SettingsForBuildTarget(Android);
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(settings);
            if (!XRPackageMetadataStore.AssignLoader(general.Manager, typeof(OpenXRLoader).FullName, Android))
                throw new BuildFailedException("OpenXR loader could not be assigned to Android.");

            FeatureHelpers.RefreshFeatures(Android);
            foreach (var id in new[] {
                "com.unity.openxr.feature.metaquest",
                "com.meta.openxr.feature.metaxr",
                "com.unity.openxr.feature.input.oculustouch",
                "com.unity.openxr.feature.input.metaquestplus"
            })
            {
                var feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(Android, id);
                if (!feature) throw new BuildFailedException($"Missing Android OpenXR feature {id}.");
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }

            var config = OVRProjectConfig.CachedProjectConfig;
            config.targetDeviceTypes = new() { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S };
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.HandsOnly;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
            config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);
            // Let Meta create or update the host project's own launcher manifest.
            OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(true);
            ConfigureBluetoothAndActivity();
            AssetDatabase.SaveAssets();
            Debug.Log("Quest 3 / 3S configured.");
        }

        static void ConfigureBluetoothAndActivity()
        {
            // The Quest build targets API 32 or newer. No location permission is needed.
            const string path = "Assets/Plugins/Android/AndroidManifest.xml";
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var manifest = XDocument.Load(path);
            void AddIfMissing(string element, string name, XAttribute extra = null)
            {
                if (!manifest.Root.Elements(element).Any(x => (string)x.Attribute(android + "name") == name))
                    manifest.Root.AddFirst(new XElement(element, new XAttribute(android + "name", name), extra));
            }
            AddIfMissing("uses-permission", "android.permission.BLUETOOTH_SCAN",
                new XAttribute(android + "usesPermissionFlags", "neverForLocation"));
            AddIfMissing("uses-permission", "android.permission.BLUETOOTH_CONNECT");
            AddIfMissing("uses-permission", "android.permission.INTERNET");
            AddIfMissing("uses-feature", "android.hardware.bluetooth_le", new XAttribute(android + "required", true));

            var activity = manifest.Descendants("activity").Single(node =>
                (string)node.Attribute(android + "name") == "com.unity3d.player.UnityPlayerGameActivity");
            activity.SetAttributeValue(android + "theme", "@style/BaseUnityGameActivityTheme");
            var library = activity.Elements("meta-data").FirstOrDefault(node =>
                (string)node.Attribute(android + "name") == "android.app.lib_name");
            if (library == null)
            {
                library = new XElement("meta-data", new XAttribute(android + "name", "android.app.lib_name"));
                activity.Add(library);
            }
            library.SetAttributeValue(android + "value", "game");
            manifest.Save(path);
            AssetDatabase.ImportAsset(path);
        }

        [MenuItem("Tools/toio/Quest/Build APK")]
        public static void Build() => BuildApk("Builds/ToioPlayground.apk", BuildOptions.None);

        [MenuItem("Tools/toio/Quest/Build Fast APK")]
        public static void BuildFast() => BuildApk("Builds/ToioPlayground-Dev.apk",
            BuildOptions.Development | BuildOptions.CompressWithLz4);

        static void BuildApk(string output, BuildOptions options)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.Log("Switching to Android. Run the same Quest build command again after the switch.");
                EditorUserBuildSettings.SwitchActiveBuildTargetAsync(Android, BuildTarget.Android);
                return;
            }
            var active = SceneManager.GetActiveScene();
            bool useActive = active.IsValid() && active.isLoaded && System.Array.Exists(active.GetRootGameObjects(),
                root => root.GetComponentInChildren<ToioMRSetup>(true));
            if (useActive && active.isDirty && !Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string scenePath = useActive ? active.path : PlaygroundSetup.ScenePath;
            if (!File.Exists(scenePath))
                throw new BuildFailedException("Save the playground scene or create one from Tools > toio > Setup.");

            Debug.Log($"Building {scenePath} for Quest");
            Configure();
            Directory.CreateDirectory("Builds");
            bool wasBundle = EditorUserBuildSettings.buildAppBundle;
            try
            {
                EditorUserBuildSettings.buildAppBundle = false;
                var player = new BuildPlayerOptions {
                    scenes = new[] { scenePath },
                    target = BuildTarget.Android,
                    locationPathName = output,
                    options = options
                };
                RunBuild(player, WriteApk);
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = wasBundle;
            }
        }

        static void WriteApk(BuildPlayerOptions options)
        {
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Quest build " + report.summary.result);
            Debug.Log($"Built {Path.GetFullPath(options.locationPathName)} in {report.summary.totalTime.TotalSeconds:F1}s.");
        }

        // Use the same native compiler settings for local APKs and Unity's Patch and Run.
        public static void RunBuild(BuildPlayerOptions options, System.Action<BuildPlayerOptions> build)
        {
            var target = NamedBuildTarget.Android;
            if (options.target != BuildTarget.Android || (options.options & BuildOptions.Development) == 0 ||
                PlayerSettings.GetScriptingBackend(target) != ScriptingImplementation.IL2CPP)
            {
                build(options);
                return;
            }

            var generation = PlayerSettings.GetIl2CppCodeGeneration(target);
            var compiler = PlayerSettings.GetIl2CppCompilerConfiguration(target);
            try
            {
                Debug.Log("Fast Quest development build. Use Build APK for runtime performance testing.");
                PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
                PlayerSettings.SetIl2CppCompilerConfiguration(target, Il2CppCompilerConfiguration.Debug);
                build(options);
            }
            finally
            {
                PlayerSettings.SetIl2CppCompilerConfiguration(target, compiler);
                PlayerSettings.SetIl2CppCodeGeneration(target, generation);
                // Meta saves PlayerSettings during the build. Persist the restored values too.
                AssetDatabase.SaveAssets();
            }
        }
    }
}
