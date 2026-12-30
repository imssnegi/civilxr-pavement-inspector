using System;

namespace CivilXR
{
    // An independent precision profiler/total-station adapter. The caller
    // supplies already registered pavement-only observations and independently
    // established conservative measurement + registration error bounds.
    // No implicit datum transform, interpolation, or live Quest injection.
    public sealed class InstrumentGrid
    {
        readonly Survey s;
        readonly float[] lo,hi,unionLo,unionHi;
        readonly bool[] conflicting;
        readonly int minimum;
        public InstrumentGrid(Survey grid,int minimumIndependentObservations=2)
        {
            if(minimumIndependentObservations<2) throw new ArgumentOutOfRangeException(nameof(minimumIndependentObservations));
            s=grid; minimum=minimumIndependentObservations;
            for(int i=0;i<s.Size;i++)
                if(s.Samples[i]!=0 || s.Known[i]) throw new ArgumentException("Use a fresh grid for independent instrument data.");
            lo=new float[s.Size];hi=new float[s.Size];unionLo=new float[s.Size];unionHi=new float[s.Size];
            conflicting=new bool[s.Size];
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        public bool Add(float x,float y,float z,float verticalBound,float horizontalBound)
        {
            if(!Finite(x)||!Finite(y)||!Finite(z)||!Finite(verticalBound)||!Finite(horizontalBound)||
                !(verticalBound>0) || !(horizontalBound>0 && horizontalBound<s.Cell*.5f)) return false;
            if(x< -s.W*s.Cell*.5f || x>=s.W*s.Cell*.5f || z<0 || z>=s.H*s.Cell) return false;
            int col=(int)Math.Floor(x/s.Cell+s.W*.5f),row=(int)Math.Floor(z/s.Cell);
            if(col<0||col>=s.W||row<0||row>=s.H) return false;
            // An observation that may belong to a neighboring cell cannot
            // establish a cell height. The caller should improve registration.
            if(Math.Abs(x-s.X(col))+horizontalBound>=s.Cell*.5f ||
                Math.Abs(z-s.Z(row))+horizontalBound>=s.Cell*.5f) return false;
            int i=s.Index(col,row); float a=y-verticalBound,b=y+verticalBound;
            if(!Finite(a)||!Finite(b)) return false;
            if(s.Samples[i]++==0) {lo[i]=unionLo[i]=a;hi[i]=unionHi[i]=b;}
            else
            {
                lo[i]=Math.Max(lo[i],a);hi[i]=Math.Min(hi[i],b);
                unionLo[i]=Math.Min(unionLo[i],a);unionHi[i]=Math.Max(unionHi[i],b);
                conflicting[i]|=lo[i]>hi[i];
            }
            s.Y[i]=unionLo[i]+(unionHi[i]-unionLo[i])*.5f;
            s.Error[i]=(unionHi[i]-unionLo[i])*.5f;
            s.Known[i]=s.Samples[i]>=minimum && !conflicting[i] && Finite(s.Y[i]) && Finite(s.Error[i]);
            s.Revision[i]++;
            return true;
        }
    }
}
