using System;

namespace CivilXR
{
    // Use only on a known level, independently checked patch. This is a field
    // repeatability check and height zero, not an absolute accuracy certificate.
    public static class ReferencePatch
    {
        public static bool Measure(Survey s,int center,out float bias,out float spread,CalibrationProfile profile=null)
        {
            bias=spread=0;
            if(center<0 || center>=s.Size) return false;
            int half=(int)Math.Round(.3/s.Cell), x=center%s.W,z=center/s.W;
            int total=(2*half+1)*(2*half+1);
            float[] y=new float[total]; int n=0;
            for(int a=-half;a<=half;a++)
            for(int b=-half;b<=half;b++)
            {
                if(x+a<0 || x+a>=s.W || z+b<0 || z+b>=s.H) continue;
                int k=s.Index(x+a,z+b);
                if(s.Samples[k]>=8 && !float.IsNaN(s.Y[k]) && !float.IsInfinity(s.Y[k]) &&
                    s.Error[k]>=0 && s.Error[k]<=.012f &&
                    (profile==null || profile.Covers(s.RangeMin[k],s.RangeMax[k],s.IncidenceMin[k]))) y[n++]=s.Y[k];
            }
            if(n<total*.8f) return false;
            Array.Sort(y,0,n);
            bias=y[n/2];
            for(int j=0;j<n;j++) y[j]=Math.Abs(y[j]-bias);
            Array.Sort(y,0,n);
            spread=y[(int)Math.Ceiling(.95*n)-1];
            return Math.Abs(bias)<=.1f && spread<=.012f;
        }
    }
}
