using System;
using System.Collections.Generic;
using System.IO;
using Meta.XR.EnvironmentDepth;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.Meta;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace CivilXR.Editor
{
    public static class ProjectTools
    {
        const string Folder="Assets/CivilXR/Scenes";
        const string Target=Folder+"/Quest.unity";
        const string DefaultApk="Builds/CivilXR-dev.apk";
        const string MetaOpenXrFeatureSetId="com.unity.openxr.featureset.meta";
        const string MetaXrCoreFeatureSetId="com.meta.openxr.featureset.metaxr";
        const string MetaXrCoreFeatureId="com.meta.openxr.feature.metaxr";

        static bool OpenOrCreate(string path)
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            if(AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
            {
                EditorSceneManager.OpenScene(path);
                return false;
            }
            if(!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/CivilXR","Scenes");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            return true;
        }
        [MenuItem("CivilXR/Open desktop fixture")]
        public static void Demo()
        {
            string path=Folder+"/Fixture.unity";
            if(!OpenOrCreate(path)) return;
            new GameObject("Pavement Inspector").AddComponent<PavementApp>();
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(),path);
        }
        [MenuItem("CivilXR/Prepare Quest")]
        public static void Prepare()
        {
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)
                throw new InvalidOperationException("Switch the active build profile to Android first.");
            ConfigureQuestProject();
            if(OpenOrCreate(Target))
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab");
                if(!prefab) throw new InvalidOperationException("Install the pinned Meta XR Core package.");
                var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var manager=go.GetComponent<OVRManager>();
                manager.isInsightPassthroughEnabled=true;
                manager.trackingOriginType=OVRManager.TrackingOrigin.Stage;
                PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
                foreach(var cam in go.GetComponentsInChildren<Camera>(true))
                {
                    cam.clearFlags=CameraClearFlags.SolidColor;
                    cam.backgroundColor=Color.clear;
                    cam.nearClipPlane=.08f;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(cam);
                }
                var passthrough=go.AddComponent<OVRPassthroughLayer>();
                passthrough.overlayType=OVROverlay.OverlayType.Underlay;
                var env=go.AddComponent<EnvironmentDepthManager>();
                env.OcclusionShadersMode=OcclusionShadersMode.None;
                // Public setter confirmed in pinned Meta XR Core 85.
                env.RemoveHands=true;
                new GameObject("Pavement Inspector").AddComponent<PavementApp>();
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(),Target);
            }
            EnsureSceneInBuildSettings(Target);
            OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(silentMode:true);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Quest scene and Android OpenXR/Meta settings prepared.");
        }
        [MenuItem("CivilXR/Build development APK")]
        public static void Build() => BuildApk(DefaultApk);

        // Single-step entry point for headless / GameCI builds.
        public static void BuildCI()
        {
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android &&
               !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android))
                throw new InvalidOperationException("Failed to switch active build target to Android.");
            Prepare();
            BuildApk(ResolveBuildPath(DefaultApk));
        }

        static void ConfigureQuestProject()
        {
            PlayerSettings.companyName="CivilXR";
            PlayerSettings.productName="CivilXR Pavement Inspector";
            PlayerSettings.colorSpace=ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.civilxr.pavementinspector");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.Vulkan});
            EnsureNewInputSystem();

            var config=OVRProjectConfig.CachedProjectConfig;
            config.targetDeviceTypes=new List<OVRProjectConfig.DeviceType>
            {
                OVRProjectConfig.DeviceType.Quest3,
                OVRProjectConfig.DeviceType.Quest3S
            };
            config.sceneSupport=OVRProjectConfig.FeatureSupport.Required;
            config.insightPassthroughSupport=OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);

            ConfigureAndroidOpenXR();
        }

        static void EnsureNewInputSystem()
        {
            var settingsAssets=AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if(settingsAssets==null || settingsAssets.Length==0) return;
            var so=new SerializedObject(settingsAssets[0]);
            var prop=so.FindProperty("activeInputHandler");
            if(prop!=null && prop.intValue!=1)
            {
                prop.intValue=1; // New Input System Package
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static void ConfigureAndroidOpenXR()
        {
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey,out XRGeneralSettingsPerBuildTarget perTarget);
            if(!perTarget)
            {
                if(!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets","XR");
                perTarget=ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget,"Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey,perTarget,true);
            }
            if(!perTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if(!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            var general=perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart=true;
            EditorUtility.SetDirty(general);

            var manager=perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            string loaderName=typeof(OpenXRLoader).FullName;
            if(!XRPackageMetadataStore.IsLoaderAssigned(loaderName,BuildTargetGroup.Android))
            {
                if(!XRPackageMetadataStore.AssignLoader(manager,loaderName,BuildTargetGroup.Android))
                    throw new InvalidOperationException("Failed to assign OpenXRLoader for Android.");
            }
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();

            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            OpenXRFeatureSetManager.InitializeFeatureSets();
            EnableFeatureSet(BuildTargetGroup.Android,MetaOpenXrFeatureSetId);
            EnableFeatureSet(BuildTargetGroup.Android,MetaXrCoreFeatureSetId);
            OpenXRFeatureSetManager.SetFeaturesFromEnabledFeatureSets(BuildTargetGroup.Android);
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);

            var xr=OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if(!xr) throw new InvalidOperationException("OpenXRSettings for Android could not be initialized.");
            xr.renderMode=OpenXRSettings.RenderMode.SinglePassInstanced;

            EnableFeature<MetaQuestFeature>(xr);
            EnableFeature<ARSessionFeature>(xr);
            EnableFeature<AROcclusionFeature>(xr);
            EnableFeature<OculusTouchControllerProfile>(xr);
            EnableFeature<MetaQuestTouchPlusControllerProfile>(xr);
            var metaXr=FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android,MetaXrCoreFeatureId);
            if(metaXr) metaXr.enabled=true;

            EditorUtility.SetDirty(xr);
            AssetDatabase.SaveAssets();
        }

        static void EnableFeatureSet(BuildTargetGroup group,string featureSetId)
        {
            var fs=OpenXRFeatureSetManager.GetFeatureSetWithId(group,featureSetId);
            if(fs!=null) fs.isEnabled=true;
        }

        static void EnableFeature<T>(OpenXRSettings xr) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
        {
            var feature=xr.GetFeature<T>();
            if(feature) feature.enabled=true;
        }

        static void EnsureSceneInBuildSettings(string scenePath)
        {
            var scenes=new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if(!scenes.Exists(s=>s.path==scenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(scenePath,true));
                EditorBuildSettings.scenes=scenes.ToArray();
            }
        }

        static string ResolveBuildPath(string fallback)
        {
            var args=Environment.GetCommandLineArgs();
            for(int i=0;i<args.Length-1;i++)
            {
                if(args[i]=="-customBuildPath" && !string.IsNullOrWhiteSpace(args[i+1]))
                {
                    string p=args[i+1];
                    return p.EndsWith(".apk",StringComparison.OrdinalIgnoreCase)?p:p+".apk";
                }
            }
            return fallback;
        }

        static void BuildApk(string outputPath)
        {
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android || !File.Exists(Target))
                throw new InvalidOperationException("Activate Android and run Prepare Quest first.");
            var xr=OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if(!xr || xr.GetFeature<AROcclusionFeature>()?.enabled!=true ||
                xr.GetFeature<ARSessionFeature>()?.enabled!=true)
                throw new InvalidOperationException("Enable OpenXR for Android, Meta Quest Session and Occlusion first.");
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string dir=Path.GetDirectoryName(outputPath);
            if(!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            EditorUserBuildSettings.buildAppBundle=false;
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{Target},target=BuildTarget.Android,
                locationPathName=outputPath, options=BuildOptions.Development
            });
            if(result.summary.result!=BuildResult.Succeeded)
                throw new InvalidOperationException($"Build failed ({result.summary.result}). See Unity console.");
            Debug.Log("Quest APK built at "+outputPath);
        }
    }
}
