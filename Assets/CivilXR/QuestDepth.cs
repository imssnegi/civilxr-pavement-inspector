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
        Transform eye;
        ComputeShader kernel;
        ComputeBuffer points;
        AsyncGPUReadbackRequest request;
        bool busy,ready;
        float next, lastNew;
        Texture previous;
        public string Status {get;private set;}="Waiting for depth";
        public void Connect(PavementApp target,Transform head,EnvironmentDepthManager depth)
        {
            app=target; eye=head; source=depth;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(OVRPermissionsRequester.ScenePermission))
                UnityEngine.Android.Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission);
#endif
            kernel=Resources.Load<ComputeShader>("SurveyDepth");
            ready=kernel!=null && SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback;
            if(!ready) Status="GPU depth path unavailable";
            lastNew=Time.unscaledTime;
        }
        // LateUpdate sees the preceding onBeforeRender texture and its matching matrices.
        // Do not pair a delayed readback with a newer head pose.
        void LateUpdate()
        {
            if(!ready || !app || !app.Scanning) return;
            if(!source || !source.enabled || !source.IsDepthAvailable)
            {
                Status="Check Scene permission / OpenXR depth";
                previous=null;
                return;
            }
            if(busy) return;
            var tex=Shader.GetGlobalTexture("_EnvironmentDepthTexture");
            if(!tex || tex.dimension!=TextureDimension.Tex2DArray) {Status="Waiting for stereo depth";return;}
            if(previous==tex)
            {
                if(Time.unscaledTime-lastNew>2) Status="Waiting for a new depth frame";
                return;
            }
            previous=tex; lastNew=Time.unscaledTime;
            if(Time.unscaledTime<next) return;
            var matrices=Shader.GetGlobalMatrixArray("_EnvironmentDepthReprojectionMatrices");
            if(matrices==null || matrices.Length==0 || Mathf.Abs(matrices[0].determinant)<1e-8f) return;
            int stride=app.Precise?1:2;
            int nx=(tex.width+stride-1)/stride, ny=(tex.height+stride-1)/stride;
            int size=nx*ny;
            if(points==null || points.count!=size)
            {
                points?.Release();
                points=new ComputeBuffer(size,sizeof(float)*4);
            }
            var at=eye.position;
            if(at.y<.6f || at.y>2.6f) {Status="Verify floor origin";return;}
            kernel.SetTexture(0,"_Raw",tex);
            kernel.SetBuffer(0,"_Points",points);
            kernel.SetMatrix("_InverseVP",matrices[0].inverse);
            kernel.SetVector("_Eye",at);
            kernel.SetInt("_Width",tex.width); kernel.SetInt("_Height",tex.height);
            kernel.SetInt("_Stride",stride);
            kernel.Dispatch(0,(nx+7)/8,(ny+7)/8,1);
            busy=true; next=Time.unscaledTime+.12f;
            int epoch=app.Epoch;
            request=AsyncGPUReadback.Request(points,read=>
            {
                busy=false;
                if(!this || !app || !app.Scanning || epoch!=app.Epoch) return;
                if(read.hasError) {Status="Depth readback failed";return;}
                var array=read.GetData<Vector4>();
                var frame=app.transform.worldToLocalMatrix;
                for(int i=0;i<array.Length;i++)
                {
                    Vector4 q=array[i];
                    if(q.w<=0) continue;
                    Vector3 p=frame.MultiplyPoint3x4(new Vector3(q.x,q.y,q.z));
                    app.Observe(p.x,p.y,p.z,q.w,(at.y-q.y)/q.w);
                }
                app.EndFrame();
                Status="Depth active";
            });
        }
        void OnDestroy()
        {
            ready=false;
            if(busy) request.WaitForCompletion();
            points?.Release(); points=null;
        }
    }
}
