using System;
using System.IO;
using Meta.XR.EnvironmentDepth;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Meta;

namespace CivilXR.Editor
{
    public static class ProjectTools
    {
        const string Folder="Assets/CivilXR/Scenes";
        const string Target=Folder+"/Quest.unity";
        static bool OpenOrCreate(string path)
        {
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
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
            if(!OpenOrCreate(Target)) return;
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
            var depthSettings=new SerializedObject(env);
            depthSettings.FindProperty("_removeHands").boolValue=true;
            depthSettings.ApplyModifiedPropertiesWithoutUndo();
            new GameObject("Pavement Inspector").AddComponent<PavementApp>();
            PlayerSettings.companyName="CivilXR";
            PlayerSettings.productName="CivilXR Pavement Inspector";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.civilxr.pavementinspector");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.Vulkan});
            var config=OVRProjectConfig.CachedProjectConfig;
            config.sceneSupport=OVRProjectConfig.FeatureSupport.Required;
            config.insightPassthroughSupport=OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(),Target);
            AssetDatabase.SaveAssets();
            Debug.Log("Quest scene created. Check OpenXR and Meta Project Setup before building.");
        }
        [MenuItem("CivilXR/Build development APK")]
        public static void Build()
        {
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android || !File.Exists(Target))
                throw new InvalidOperationException("Activate Android and run Prepare Quest first.");
            var xr=OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if(!xr || xr.GetFeature<AROcclusionFeature>()?.enabled!=true ||
                xr.GetFeature<ARSessionFeature>()?.enabled!=true)
                throw new InvalidOperationException("Enable OpenXR for Android, Meta Quest Session and Occlusion first.");
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory("Builds");
            EditorUserBuildSettings.buildAppBundle=false;
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{Target},target=BuildTarget.Android,
                locationPathName="Builds/CivilXR-dev.apk", options=BuildOptions.Development
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Build failed. See Unity console.");
        }
    }
}
