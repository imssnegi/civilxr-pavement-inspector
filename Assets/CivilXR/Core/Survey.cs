using System;

namespace CivilXR
{
    // X across the road, Z along it. Heights and distances are metres.
    public sealed class Survey
    {
        public readonly int W, H, Size;
        public readonly float Cell;
        public readonly float[] Y, Error, Range, Incidence;
        public readonly int[] Samples;
        public readonly bool[] Known;
        public int Index(int x, int z) => z * W + x;
        public float X(int x) => (x + .5f - W * .5f) * Cell;
        public float Z(int z) => (z + .5f) * Cell;
        public Survey(int width=72, int length=240, float cell=.05f)
        {
            W=width; H=length; Size=W*H; Cell=cell;
            Y=new float[Size]; Error=new float[Size]; Known=new bool[Size];
            Range=new float[Size]; Incidence=new float[Size]; Samples=new int[Size];
        }

        public void CopyTo(Survey dst)
        {
            Array.Copy(Y,dst.Y,Size); Array.Copy(Error,dst.Error,Size);
            Array.Copy(Samples,dst.Samples,Size); Array.Copy(Known,dst.Known,Size);
            Array.Copy(Range,dst.Range,Size); Array.Copy(Incidence,dst.Incidence,Size);
        }

        // A controlled, fictitious graded surface with a rib, a swale, a step and a void.
        public static Survey Fixture()
        {
            var s=new Survey();
            for (int z=0;z<s.H;z++)
            for (int x=0;x<s.W;x++)
            {
                int i=s.Index(x,z);
                double u=s.X(x), v=s.Z(z);
                double y=.008*v-.006*u;
                y+=.004*Math.Exp(-Math.Pow((v-1.6)/.22,2));
                y+=.016*Math.Exp(-Math.Pow((v-3.35)/.14,2)) * Math.Exp(-Math.Pow((u+.72)/.86,2));
                y+=.035*Math.Exp(-Math.Pow((v-5.2)/.16,2));
                y-=.048*Math.Exp(-Math.Pow((v-7.3)/.54,2)-Math.Pow((u-.72)/.59,2));
                if (v>=9.5) y+=.024;
                s.Y[i]=(float)y;
                s.Known[i]=!(v>10.2 && u< -1.13);
                s.Samples[i]=s.Known[i]?16:0;
                s.Error[i]=.00025f;
            }
            return s;
        }
    }

    // Collapse all observations of a cell to one vote per acquisition. A thread-safe
    // handoff is the responsibility of the sensor adapter. Called on the Unity main thread.
    public sealed class Fusion
    {
        const int History=15;
        readonly Survey s;
        readonly float[] sum,min,max,distance,cosine,ring,sorted=new float[History];
        readonly int[] counts,next;
        public Fusion(Survey surface)
        {
            s=surface; int n=s.Size;
            sum=new float[n]; min=new float[n]; max=new float[n]; distance=new float[n];
            cosine=new float[n]; ring=new float[n*History]; counts=new int[n]; next=new int[n];
        }
        public void Add(float x,float y,float z,float range,float down)
        {
            if (!(range>=.6f && range<=3.1f && down>=.42f && Math.Abs(y)<.55f &&
                  x>=-s.W*s.Cell/2 && x<s.W*s.Cell/2 && z>=0 && z<s.H*s.Cell)) return;
            int col=(int)(x/s.Cell+s.W*.5f), row=(int)(z/s.Cell);
            if (col>=s.W || row>=s.H) return;
            int i=row*s.W+col;
            if (counts[i]++==0) {min[i]=max[i]=y;}
            min[i]=Math.Min(min[i],y); max[i]=Math.Max(max[i],y);
            sum[i]+=y; distance[i]+=range; cosine[i]+=down;
        }
        public void ClearPatch(float x,float z,float radius)
        {
            for(int i=0;i<s.Size;i++)
            {
                float dx=x-s.X(i%s.W),dz=z-s.Z(i/s.W);
                if(dx*dx+dz*dz>radius*radius) continue;
                s.Samples[i]=next[i]=0; s.Known[i]=false;
            }
        }
        public void Commit(float errorFloor,int required)
        {
            for (int i=0;i<s.Size;i++)
            {
                int c=counts[i];
                if (c>0)
                {
                    if (max[i]-min[i]<.04f)
                    {
                        int b=i*History;
                        ring[b+next[i]]=sum[i]/c;
                        next[i]=(next[i]+1)%History;
                        int n=s.Samples[i]=Math.Min(History,s.Samples[i]+1);
                        Array.Copy(ring,b,sorted,0,n);
                        Array.Sort(sorted,0,n);
                        float mid=sorted[n/2];
                        s.Y[i]=mid;
                        // Retain scatter, rather than dividing it by sqrt(n). Depth frames
                        // may be correlated and the inlier count is not independent evidence.
                        for (int k=0;k<n;k++) sorted[k]=Math.Abs(sorted[k]-mid);
                        Array.Sort(sorted,0,n);
                        s.Error[i]=Math.Max(2.97f*sorted[n/2],(max[i]-min[i])*.5f);
                        s.Range[i]=distance[i]/c; s.Incidence[i]=cosine[i]/c;
                    }
                    else s.Samples[i]=0;
                    counts[i]=0; sum[i]=distance[i]=cosine[i]=0;
                }
                s.Known[i]=s.Samples[i]>=required && errorFloor>0 && s.Error[i]<=.012f;
            }
        }
    }
}
