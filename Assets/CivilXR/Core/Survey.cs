using System;

namespace CivilXR
{
    // X across the road, Z along it. Heights and distances are metres.
    public sealed class Survey
    {
        public readonly int W, H, Size;
        public readonly float Cell;
        public readonly float[] Y, Error, Range, Incidence, RangeMin, RangeMax, IncidenceMin;
        public readonly int[] Samples;
        public readonly long[] Revision;
        public readonly bool[] Known;
        public int Index(int x, int z) => z * W + x;
        public float X(int x) => (x + .5f - W * .5f) * Cell;
        public float Z(int z) => (z + .5f) * Cell;
        public Survey(int width=72, int length=240, float cell=.05f)
        {
            if(width<=0 || length<=0 || !(cell>0) || float.IsInfinity(cell)) throw new ArgumentException("Invalid survey grid.");
            W=width; H=length; Size=checked(W*H); Cell=cell;
            Y=new float[Size]; Error=new float[Size]; Known=new bool[Size];
            Range=new float[Size]; Incidence=new float[Size]; Samples=new int[Size];
            RangeMin=new float[Size]; RangeMax=new float[Size]; IncidenceMin=new float[Size]; Revision=new long[Size];
        }

        public void CopyTo(Survey dst)
        {
            if(dst.W!=W || dst.H!=H || dst.Cell!=Cell) throw new ArgumentException("Grid coordinates do not match.");
            Array.Copy(Y,dst.Y,Size); Array.Copy(Error,dst.Error,Size);
            Array.Copy(Samples,dst.Samples,Size); Array.Copy(Known,dst.Known,Size);
            Array.Copy(Range,dst.Range,Size); Array.Copy(Incidence,dst.Incidence,Size);
            Array.Copy(RangeMin,dst.RangeMin,Size); Array.Copy(RangeMax,dst.RangeMax,Size);
            Array.Copy(IncidenceMin,dst.IncidenceMin,Size); Array.Copy(Revision,dst.Revision,Size);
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
        readonly float[] sum,min,max,distance,cosine,near,far,shallow,ring,spanRing,nearRing,farRing,downRing,sorted=new float[History];
        readonly int[] counts,next;
        long revision;
        public Fusion(Survey surface)
        {
            s=surface; int n=s.Size;
            sum=new float[n]; min=new float[n]; max=new float[n]; distance=new float[n];
            cosine=new float[n]; near=new float[n]; far=new float[n]; shallow=new float[n];
            ring=new float[n*History]; spanRing=new float[n*History]; nearRing=new float[n*History];
            farRing=new float[n*History]; downRing=new float[n*History];
            counts=new int[n]; next=new int[n];
        }
        public bool Add(float x,float y,float z,float range,float down)
        {
            if (!(range>=.6f && range<=3.1f && down>=.42f && down<=1.001f && Math.Abs(y)<.55f &&
                  x>=-s.W*s.Cell/2 && x<s.W*s.Cell/2 && z>=0 && z<s.H*s.Cell)) return false;
            int col=(int)(x/s.Cell+s.W*.5f), row=(int)(z/s.Cell);
            if (col>=s.W || row>=s.H) return false;
            int i=row*s.W+col;
            if (counts[i]++==0) {min[i]=max[i]=y; near[i]=far[i]=range; shallow[i]=down;}
            min[i]=Math.Min(min[i],y); max[i]=Math.Max(max[i],y);
            near[i]=Math.Min(near[i],range); far[i]=Math.Max(far[i],range);
            shallow[i]=Math.Min(shallow[i],down);
            sum[i]+=y; distance[i]+=range; cosine[i]+=down;
            return true;
        }
        void ClearPending(int i) {counts[i]=0; sum[i]=distance[i]=cosine[i]=0;}
        void Invalidate(int i)
        {
            // Restart the ring at slot zero. A rejected mixed-return frame must not
            // allow stale pre-rejection heights to influence its first new vote.
            s.Samples[i]=next[i]=0; s.Known[i]=false;
            s.Y[i]=s.Error[i]=s.Range[i]=s.Incidence[i]=0;
            s.RangeMin[i]=s.RangeMax[i]=s.IncidenceMin[i]=0;
            s.Revision[i]=++revision;
            ClearPending(i);
        }
        public void ClearPatch(float x,float z,float radius)
        {
            if(!(radius>=0) || float.IsInfinity(radius)) throw new ArgumentException("Invalid patch radius.");
            for(int i=0;i<s.Size;i++)
            {
                float dx=x-s.X(i%s.W),dz=z-s.Z(i/s.W);
                if(dx*dx+dz*dz>radius*radius) continue;
                Invalidate(i);
            }
        }
        static float Median(float[] values,int n) => n%2==0 ?
            (values[n/2-1]+values[n/2])*.5f : values[n/2];
        public void Commit(float errorFloor,int required,CalibrationProfile profile=null)
        {
            if(required<1 || required>History) throw new ArgumentOutOfRangeException(nameof(required));
            bool calibrated=errorFloor>0 && !float.IsInfinity(errorFloor);
            for (int i=0;i<s.Size;i++)
            {
                int c=counts[i];
                if (c>0)
                {
                    if (max[i]-min[i]<.04f)
                    {
                        int b=i*History, k=b+next[i];
                        ring[k]=sum[i]/c; spanRing[k]=(max[i]-min[i])*.5f;
                        nearRing[k]=near[i]; farRing[k]=far[i]; downRing[k]=shallow[i];
                        next[i]=(next[i]+1)%History;
                        int n=s.Samples[i]=Math.Min(History,s.Samples[i]+1);
                        Array.Copy(ring,b,sorted,0,n); Array.Sort(sorted,0,n);
                        float mid=Median(sorted,n); s.Y[i]=mid;
                        for (int j=0;j<n;j++) sorted[j]=Math.Abs(sorted[j]-mid);
                        Array.Sort(sorted,0,n);
                        // Do not divide by sqrt(n): estimates may be correlated.
                        // Retain the worst intra-frame spread over the full history.
                        float worst=0, rangeMin=float.PositiveInfinity, rangeMax=0, downMin=1.001f;
                        for(int j=0;j<n;j++)
                        {
                            worst=Math.Max(worst,spanRing[b+j]); rangeMin=Math.Min(rangeMin,nearRing[b+j]);
                            rangeMax=Math.Max(rangeMax,farRing[b+j]); downMin=Math.Min(downMin,downRing[b+j]);
                        }
                        s.Error[i]=Math.Max(2.97f*Median(sorted,n),worst);
                        s.Range[i]=distance[i]/c; s.Incidence[i]=cosine[i]/c;
                        s.RangeMin[i]=rangeMin; s.RangeMax[i]=rangeMax; s.IncidenceMin[i]=downMin;
                        s.Revision[i]=++revision;
                        ClearPending(i);
                    }
                    else Invalidate(i);
                }
                s.Known[i]=s.Samples[i]>=required && calibrated && s.Error[i]<=.012f &&
                    (profile==null || profile.Covers(s.RangeMin[i],s.RangeMax[i],s.IncidenceMin[i]));
            }
        }
    }
}
