using System;

namespace CivilXR
{
    // Reject repeated sampled raw depth buffers, including recycled textures.
    // Distinct content is not a sensor timestamp or proof of independent error.
    public sealed class DepthFrameGate
    {
        readonly ulong[] recent=new ulong[8];
        int count,next;
        public static ulong Start(int width,int height,int stride)
        {
            ulong hash=14695981039346656037UL;
            hash=Mix(hash,(uint)width);hash=Mix(hash,(uint)height);return Mix(hash,(uint)stride);
        }
        static ulong Mix(ulong hash,uint value) => unchecked((hash^value)*1099511628211UL);
        public static ulong Add(ulong hash,float raw) => Mix(hash,unchecked((uint)BitConverter.SingleToInt32Bits(raw)));
        public bool Accept(ulong fingerprint)
        {
            for(int i=0;i<count;i++) if(recent[i]==fingerprint) return false;
            recent[next]=fingerprint; next=(next+1)%recent.Length;
            count=Math.Min(count+1,recent.Length); return true;
        }
    }
}
