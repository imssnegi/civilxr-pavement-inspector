using System;

namespace CivilXR
{
    // Stabilize *displayed* classifications, not the underlying measurements.
    // A conflicting or unsupported result immediately becomes gray. Require
    // successive fresh per-cell histories before showing a new condition.
    public sealed class StableOverlay
    {
        readonly int[] candidate, accepted, votes;
        readonly long[] lastRevision;
        readonly int required;
        const int JointBit=8, PondBit=16, Pending=-1;
        public StableOverlay(int size,int confirmations=3)
        {
            if(size<=0 || confirmations<2) throw new ArgumentException("Invalid overlay settings.");
            required=confirmations; candidate=new int[size]; accepted=new int[size]; votes=new int[size];
            lastRevision=new long[size]; Reset();
        }
        public void Reset(Survey existing=null)
        {
            if(existing!=null && existing.Size!=accepted.Length) throw new ArgumentException("Grid coordinates do not match.");
            for(int i=0;i<accepted.Length;i++)
            {candidate[i]=accepted[i]=Pending; votes[i]=0; lastRevision[i]=existing==null?-1:existing.Revision[i];}
        }
        public void Update(Inspector p)
        {
            if(p.S.Size!=accepted.Length) throw new ArgumentException("Grid coordinates do not match.");
            for(int i=0;i<accepted.Length;i++)
            {
                long revision=p.S.Revision[i];
                if(!p.Valid[i] || p.S.Samples[i]==0)
                {
                    candidate[i]=accepted[i]=Pending; votes[i]=0; lastRevision[i]=Math.Max(lastRevision[i],revision);
                    continue;
                }
                int value=(int)p.RideClass(i) | (p.Joint[i]!=0?JointBit:0) | (p.Pond(i)?PondBit:0);
                if(value!=candidate[i])
                {
                    // Never hold a false green (or a stale defect) while evidence changes.
                    candidate[i]=value; accepted[i]=Pending; votes[i]=0;
                }
                if(revision>lastRevision[i] && revision>0)
                {votes[i]=Math.Min(required,votes[i]+1); lastRevision[i]=revision;}
                if(votes[i]>=required) accepted[i]=value;
            }
        }
        public bool SuppressInvalid(Survey latest)
        {
            if(latest.Size!=accepted.Length) throw new ArgumentException("Grid coordinates do not match.");
            bool changed=false;
            for(int i=0;i<accepted.Length;i++)
            {
                if(latest.Known[i] && latest.Samples[i]>0) continue;
                changed|=accepted[i]!=Pending;
                candidate[i]=accepted[i]=Pending; votes[i]=0; lastRevision[i]=Math.Max(lastRevision[i],latest.Revision[i]);
            }
            return changed;
        }
        public Paint Ride(int i) => accepted[i]<0?Paint.Unknown:(Paint)(accepted[i]&7);
        public bool Joint(int i) => accepted[i]>=0 && (accepted[i]&JointBit)!=0;
        public bool Pond(int i) => accepted[i]>=0 && (accepted[i]&PondBit)!=0;
        public bool IsPending(int i) => accepted[i]<0;
    }
}
