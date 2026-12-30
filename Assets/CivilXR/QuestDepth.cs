using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Meta.XR.EnvironmentDepth;

namespace CivilXR
{
    // Optional alternate sensors can stream stage-space points through PavementApp.Observe.
    public sealed class QuestDepth : MonoBehaviour
    {
        EnvironmentDepthManager source;
        PavementApp app;
        Texture previous;
        ComputeShader kernel;
        ComputeBuffer points;
        AsyncGPUReadbackRequest request;
        bool busy,ready;
        float next,lastAccepted,logDue;
        int accepted,duplicates;
        readonly DepthFrameGate frameGate=new DepthFrameGate();
        [StructLayout(LayoutKind.Sequential)]
        struct DepthSample { public Vector4 positionAndRange, rawAndReserved; }
        public string Status {get;private set;}="Waiting for depth";
        public void Connect(PavementApp target,EnvironmentDepthManager depth)
        {
            app=target; source=depth;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
                UnityEngine.Android.Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission);
#endif
            kernel=Resources.Load<ComputeShader>("SurveyDepth");
            ready=kernel!=null && SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback;
            if(!ready) Status="GPU depth path unavailable";
            lastAccepted=Time.unscaledTime;
        }
        // LateUpdate sees the preceding onBeforeRender texture and its matching matrices.
        // Do not pair a delayed readback with a newer head pose.
        void LateUpdate()
        {
            if(!app || !app.Scanning) {lastAccepted=Time.unscaledTime;return;}
            if(!ready) {Unavailable("GPU depth path unavailable");return;}
            if(!source || !source.enabled || !source.IsDepthAvailable)
            {Unavailable("Check Scene permission / OpenXR depth");return;}
            if(busy) {if(Time.unscaledTime-lastAccepted>2) Unavailable("Depth readback stalled");return;}
            if(Time.unscaledTime<next) return;
            var tex=Shader.GetGlobalTexture("_EnvironmentDepthTexture");
            if(!tex || tex.dimension!=TextureDimension.Tex2DArray) {Unavailable("Waiting for stereo depth");return;}
            // In Core SDK 85 OpenXR, descriptors are updated only on a new
            // native swapchain texture. Do not pair reused texels with new poses.
            if(previous==tex) {Unavailable("Waiting for next depth texture");return;}
            var matrices=Shader.GetGlobalMatrixArray("_EnvironmentDepthReprojectionMatrices");
            if(matrices==null || matrices.Length==0 || !(Mathf.Abs(matrices[0].determinant)>=1e-8f))
            {Unavailable("Invalid depth projection");return;}
            int stride=app.Precise?1:2;
            int nx=(tex.width+stride-1)/stride, ny=(tex.height+stride-1)/stride;
            int size=nx*ny;
            if(points==null || points.count!=size)
            {
                points?.Release();
                points=new ComputeBuffer(size,sizeof(float)*8);
            }
            var inverse=matrices[0].inverse;
            // In SDK 85's perspective projection the camera center maps to
            // clip (0,0,d,0). Inverting (0,0,1,0) recovers the depth camera at
            // capture, not the newer headset pose used for rendering.
            Vector4 center=inverse*new Vector4(0,0,1,0);
            if(!(Mathf.Abs(center.w)>1e-6f)) {Unavailable("Invalid depth camera center");return;}
            var at=new Vector3(center.x,center.y,center.z)/center.w;
            if(!(at.y>=.6f && at.y<=2.6f) || float.IsNaN(at.x) || float.IsNaN(at.z) ||
                float.IsInfinity(at.x) || float.IsInfinity(at.z))
            {Unavailable("Verify floor origin");return;}
            kernel.SetTexture(0,"_Raw",tex);
            kernel.SetBuffer(0,"_Points",points);
            kernel.SetMatrix("_InverseVP",inverse);
            kernel.SetVector("_Eye",at);
            kernel.SetInt("_Width",tex.width); kernel.SetInt("_Height",tex.height);
            kernel.SetInt("_Stride",stride);
            kernel.Dispatch(0,(nx+7)/8,(ny+7)/8,1);
            busy=true; previous=tex; next=Time.unscaledTime+.12f;
            int epoch=app.Epoch, width=tex.width, height=tex.height;
            var frame=app.transform.worldToLocalMatrix;
            float started=Time.realtimeSinceStartup;
            request=AsyncGPUReadback.Request(points,read=>
            {
                busy=false;
                if(!this || !app || !app.Scanning || epoch!=app.Epoch) return;
                if(read.hasError) {Unavailable("Depth readback failed");return;}
                var array=read.GetData<DepthSample>();
                ulong hash=DepthFrameGate.Start(width,height,stride);
                for(int i=0;i<array.Length;i++) hash=DepthFrameGate.Add(hash,array[i].rawAndReserved.x);
                if(!frameGate.Accept(hash))
                {duplicates++;Unavailable("Waiting for distinct depth content");return;}
                int valid=0;
                for(int i=0;i<array.Length;i++)
                {
                    Vector4 q=array[i].positionAndRange;
                    if(q.w<=0) continue;
                    Vector3 p=frame.MultiplyPoint3x4(new Vector3(q.x,q.y,q.z));
                    if(app.Observe(p.x,p.y,p.z,q.w,(at.y-q.y)/q.w)) valid++;
                }
                if(valid==0) {Unavailable("No usable depth points");return;}
                app.EndFrame();
                accepted++;lastAccepted=Time.unscaledTime;
                float ms=1000*(Time.realtimeSinceStartup-started);
                Status=$"Depth active | {valid} points | {ms:F1} ms";
                if(Time.unscaledTime>=logDue)
                {
                    Debug.Log($"CivilXR depth: accepted={accepted}, duplicate={duplicates}, validPoints={valid}, readbackAndFusionMs={ms:F1}");
                    logDue=Time.unscaledTime+5;
                }
            });
        }
        void Unavailable(string reason)
        {
            Status=reason;
            if(app && app.Scanning && Time.unscaledTime-lastAccepted>2)
                app.SensorInterrupted(reason);
        }
        void OnDestroy()
        {
            ready=false;
            if(busy) request.WaitForCompletion();
            points?.Release(); points=null;
        }
    }
}
