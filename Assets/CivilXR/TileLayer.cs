using UnityEngine;
using UnityEngine.Rendering;

namespace CivilXR
{
    // Independent cells avoid color interpolation across voids and across steps.
    public sealed class TileLayer
    {
        readonly Mesh mesh;
        readonly Material ink;
        readonly Vector3[] pos;
        readonly Vector4[] bands;
        readonly Color[] colors;
        readonly Color[] palette=new Color[7];
        public readonly bool[] enabled={true,true,true,true,true,true,true};
        public bool defectsOnly;
        public TileLayer(Transform origin,Survey s)
        {
            for(int i=0;i<7;i++)
            {
                ColorUtility.TryParseHtmlString("#"+Inspector.Hex[i],out var color);
                palette[i]=QualitySettings.activeColorSpace==ColorSpace.Linear?color.linear:color;
            }
            var surface=new GameObject("Inspection cells");
            surface.transform.SetParent(origin,false);
            var filter=surface.AddComponent<MeshFilter>();
            var renderer=surface.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
            mesh=new Mesh{indexFormat=IndexFormat.UInt32}; mesh.MarkDynamic();
            pos=new Vector3[s.Size*4]; bands=new Vector4[pos.Length];colors=new Color[pos.Length];
            var tris=new int[s.Size*6];
            for(int i=0;i<s.Size;i++)
            {
                float x=s.X(i%s.W),z=s.Z(i/s.W),h=s.Cell*.5f;
                int k=i*4,t=i*6;
                pos[k]=new Vector3(x-h,0,z-h);pos[k+1]=new Vector3(x-h,0,z+h);
                pos[k+2]=new Vector3(x+h,0,z+h);pos[k+3]=new Vector3(x+h,0,z-h);
                tris[t]=k;tris[t+1]=k+1;tris[t+2]=k+2;tris[t+3]=k;tris[t+4]=k+2;tris[t+5]=k+3;
            }
            mesh.vertices=pos; mesh.colors=colors; mesh.SetUVs(0,bands); mesh.triangles=tris;
            mesh.bounds=new Bounds(new Vector3(0,0,s.H*s.Cell/2),new Vector3(s.W*s.Cell,3,s.H*s.Cell));
            filter.sharedMesh=mesh;
            ink=new Material(Resources.Load<Shader>("SurveyPaint"));
            renderer.sharedMaterial=ink;
        }
        public void Opacity(float amount) => ink.SetFloat("_Opacity",amount);
        public void Draw(Inspector p,View mode,int selected)
        {
            for(int i=0;i<p.S.Size;i++)
            {
                Paint kind=p.Class(i,mode);
                bool panel=p.Joint[i]!=0 && enabled[4] && (mode==View.Combined || mode==View.Panels);
                bool pond=p.Pond(i) && enabled[5] && (mode==View.Combined || mode==View.Drainage);
                if(mode==View.Combined) kind=panel?Paint.Joint:pond?Paint.Water:p.RideClass(i);
                Color c=palette[(int)kind],stripe=Color.clear;
                if(panel && pond) stripe=palette[5];
                else if((panel || pond) && mode==View.Combined && p.HasRide[i] && enabled[(int)p.RideClass(i)])
                    stripe=palette[(int)p.RideClass(i)];
                if(kind==Paint.Unknown) c.a=.42f;
                if(p.S.Samples[i]==0 || !enabled[(int)kind] || (defectsOnly && kind==Paint.Smooth)
                    || (p.Valid[i] && (mode==View.Drainage || mode==View.Panels) && !panel && !pond))
                    c=stripe=Color.clear;
                if(mode==View.Ride && p.Valid[i] &&
                   Mathf.Abs(Mathf.Abs(p.S.X(i%p.S.W))-p.O.trackMetres*.5f)<p.S.Cell*.5f && c.a>0)
                    stripe=Color.white;
                if(i==selected && p.S.Samples[i]>0) c=Color.white;
                for(int j=i*4;j<i*4+4;j++)
                {
                    pos[j].y=p.S.Y[i]+.009f;
                    colors[j]=c; bands[j]=stripe;
                }
            }
            mesh.vertices=pos; mesh.colors=colors; mesh.SetUVs(0,bands);
        }
        public void Dispose(){Object.Destroy(mesh);Object.Destroy(ink);}
    }
}
