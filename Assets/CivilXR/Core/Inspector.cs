using System;


namespace CivilXR
{
    public enum Paint { Smooth, Vibration, Bump, Discomfort, Joint, Water, Unknown }
    public enum View { Combined, Ride, Panels, Drainage, Profile, Chord }

    [Serializable]
    public sealed class Options
    {
        public float speedMph=25, trackMetres=1.626f, wheelbaseMetres=2.89f;
        public float quarterMass=495, wheelMass=47, spring=33000, damper=3000, tyre=210000;
        public float yellow=.23f, orange=.53f, red=1.1f; // provisional m/s^2
        public float jointMm=8, pondMm=5, chordFeet=10, resolutionMm=0;
        public Options Snapshot() => (Options)MemberwiseClone();
        public void Validate()
        {
            foreach(float value in new[]{speedMph,trackMetres,wheelbaseMetres,quarterMass,wheelMass,spring,damper,tyre,
                yellow,orange,red,jointMm,pondMm,chordFeet,resolutionMm})
                if(float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentException("Non-finite inspection setting.");
            if (!(speedMph>=5 && speedMph<=50 && quarterMass>100 && wheelMass>10 &&
                spring>0 && tyre>0 && damper>0 && yellow>0 && orange>yellow && red>orange &&
                jointMm>0 && pondMm>0 && chordFeet>=3 && chordFeet<=16 && resolutionMm>=0 &&
                trackMetres>0 && wheelbaseMetres>0))
                throw new ArgumentException("Check inspection settings and units.");
        }
    }

    public sealed class Inspector
    {
        public static readonly string[] Hex={"00C853","FFEA00","FF9100","FF1744","AA00FF","2979FF","9E9E9E"};
        public static readonly string[] Labels={"Smooth ride","Minor vibration","Noticeable bump",
            "Significant ride discomfort","Abrupt panel elevation mismatch","Potential water ponding","Insufficient confidence"};
        public readonly Survey S;
        public readonly Options O;
        public readonly float[] Accel, Joint, Depth, Offset, Chord, Cross, Grade;
        public readonly bool[] Valid, HasRide, ObstacleCandidate;
        public float Coverage, MaxDepth, MaxStep, Volume, MaxGap, LeftRms, RightRms, MaxPitch;
        public int WheelSamples;
        readonly float[] work, level, step, spillError;
        readonly int[] heap;
        readonly bool[] visited;
        int heapCount;
        float Error(int i) => Math.Max(S.Error[i],O.resolutionMm*.001f);
        public Inspector(Survey s,Options o)
        {
            S=s; O=o; int n=s.Size;
            Accel=new float[n]; Joint=new float[n]; Depth=new float[n]; Offset=new float[n];
            Chord=new float[n]; Cross=new float[n]; Grade=new float[n]; Valid=new bool[n];
            HasRide=new bool[n]; ObstacleCandidate=new bool[n]; step=new float[n]; work=new float[n]; level=new float[n]; spillError=new float[n];
            heap=new int[n]; visited=new bool[n];
        }
        public void Run()
        {
            O.Validate();
            int w=S.W, n=S.Size, accepted=0;
            MaxDepth=MaxStep=MaxGap=Volume=0;
            for(int i=0;i<n;i++)
            {
                Valid[i]=S.Known[i] && !float.IsNaN(S.Y[i]) && !float.IsInfinity(S.Y[i]) &&
                    S.Error[i]>=0 && !float.IsInfinity(S.Error[i]);
                HasRide[i]=false; ObstacleCandidate[i]=false; Joint[i]=Depth[i]=step[i]=Accel[i]=spillError[i]=0;
                Chord[i]=Offset[i]=Cross[i]=Grade[i]=float.NaN;
            }
            // Reject isolated surfaces and steep edges without bridging missing cells.
            for(int i=0;i<n;i++)
            {
                if (!Valid[i]) continue;
                int x=i%w,z=i/w, friends=0;
                for(int k=-1;k<=1;k++) for(int l=-1;l<=1;l++)
                {
                    if(x+k<0 || x+k>=w || z+l<0 || z+l>=S.H || (k==0&&l==0)) continue;
                    int j=i+k+l*w;
                    if(S.Known[j] && S.Error[j]>=0 && !float.IsInfinity(S.Error[j]) && Math.Abs(S.Y[j]-S.Y[i])<.03f) friends++;
                }
                Valid[i]=friends>=3;
            }
            // Conservative obstacle screen: a tall isolated positive feature may
            // be a tool, foot, curb or severe defect. Never flatten it or call it
            // smooth. Gray until independently identified or rescanned.
            int reach=Math.Max(2,(int)Math.Round(.4/S.Cell));
            for(int i=0;i<n;i++)
            {
                if(!Valid[i] || i%w<reach || i%w+reach>=w || i/w<reach || i/w+reach>=S.H) continue;
                ObstacleCandidate[i]=RaisedAboveOpposite(i,reach,1) && RaisedAboveOpposite(i,reach,w);
            }
            for(int i=0;i<n;i++)
            {
                if(ObstacleCandidate[i]) Valid[i]=false;
                if(Valid[i]) accepted++;
            }
            Coverage=(float)accepted/n;
            Profiles();
            Flood();
            for(int x=0;x<w;x++)
            {
                int z=0;
                while(z<S.H)
                {
                    if(!RideEligible(z*w+x)) {z++;continue;}
                    int start=z;
                    while(z<S.H && RideEligible(z*w+x)) z++;
                    if(z-start>=15) Ride(x+start*w,z-start);
                }
            }
            WheelPaths();
        }

        bool RaisedAboveOpposite(int i,int reach,int stride)
        {
            int a=i-reach*stride,b=i+reach*stride;
            if(!Valid[a] || !Valid[b]) return false;
            float margin=Math.Max(.06f,4*Math.Max(Error(i),Math.Max(Error(a),Error(b))));
            return S.Y[i]-Math.Max(S.Y[a],S.Y[b])>margin &&
                Math.Abs(S.Y[a]-S.Y[b])<.04f;
        }

        // A causal suspension simulation must not propagate untrusted road
        // heights into otherwise "good" downstream cells. Restart the model
        // on the next well-supported run and retain its initial warmup gap.
        bool RideEligible(int i) => Valid[i] && Error(i)<=.002f;

        // Symmetric least squares plane: equal samples on either side of the centre.
        // Missing support means no estimate. Separate chord values use the full span.
        void Profiles()
        {
            int w=S.W;
            int r=Math.Max(2,(int)Math.Round(.5/S.Cell));
            int h=(int)Math.Round(O.chordFeet*.3048/(2*S.Cell));
            for(int i=0;i<S.Size;i++)
            {
                if(!Valid[i]) continue;
                int x=i%w,z=i/w;
                double sx=0,sz=0,xx=0,zz=0,total=0; int count=0;
                for(int a=-r;a<=r;a+=2)
                for(int b=-r;b<=r;b+=2)
                {
                    if(x+a<0 || x+a>=w || z+b<0 || z+b>=S.H) continue;
                    int j=i+a+w*b;
                    if(!Valid[j]) continue;
                    total+=S.Y[j]; count++;
                    if(a>0 && x>=a && Valid[j-2*a])
                    {sx+=a*(S.Y[j]-S.Y[j-2*a]); xx+=2*a*a;}
                    if(b>0 && z>=b && Valid[j-2*w*b])
                    {sz+=b*(S.Y[j]-S.Y[j-2*w*b]); zz+=2*b*b;}
                }
                if(xx>0) Cross[i]=(float)(sx/xx/S.Cell);
                if(zz>0) Grade[i]=(float)(sz/zz/S.Cell);
                if(x>=r && x+r<w && z>=r && z+r<S.H && count==(r+1)*(r+1))
                    Offset[i]=S.Y[i]-(float)(total/count);
                if(x>=h && x+h<w) Gap(i,h,1);
                if(z>=h && z+h<S.H) Gap(i,h,w);
                if(z>=3 && z+2<S.H)
                {
                    bool ok=true; float e=0;
                    for(int k=-3;k<=2;k++) {ok&=Valid[i+k*w]; e=Math.Max(e,Error(i+k*w));}
                    if(!ok) continue;
                    float d=S.Y[i]-S.Y[i-w];
                    float before=(S.Y[i-w]-S.Y[i-3*w])*.5f;
                    float after=(S.Y[i+2*w]-S.Y[i])*.5f;
                    float jump=d-.5f*(before+after);
                    if(Math.Abs(jump)>=Math.Max(O.jointMm*.001f,4*e) &&
                       Math.Abs(before)+Math.Abs(after)<Math.Abs(jump)*.7f) step[i]=jump;
                }
            }
            // A transverse step must be corroborated on neighboring profiles.
            for(int i=1;i<S.Size-1;i++)
            {
                if(i%w==0 || i%w==w-1 || step[i]*step[i-1]<=0 || step[i]*step[i+1]<=0) continue;
                Joint[i]=Joint[i-w]=step[i];
                MaxStep=Math.Max(MaxStep,Math.Abs(step[i]));
            }
        }
        void Gap(int i,int half,int stride)
        {
            for(int j=-half;j<=half;j++) if(!Valid[i+j*stride]) return;
            float gap=S.Y[i]-.5f*(S.Y[i-half*stride]+S.Y[i+half*stride]);
            if(float.IsNaN(Chord[i]) || Math.Abs(gap)>Math.Abs(Chord[i])) Chord[i]=gap;
            MaxGap=Math.Max(MaxGap,Math.Abs(gap));
        }

        // Min-priority flood. Every edge or unknown neighbor is an open outlet.
        // No extrapolation across holes, buried drainage structures or scan limits.
        void Flood()
        {
            Array.Clear(visited,0,S.Size); heapCount=0;
            int w=S.W;
            for(int i=0;i<S.Size;i++)
            {
                if(!Valid[i]) continue;
                bool edge=i<w || i>=S.Size-w || i%w==0 || i%w==w-1;
                for(int a=-1;a<=1 && !edge;a++) for(int b=-1;b<=1;b++)
                    if(!Valid[i+a*w+b]) edge=true;
                if(edge) {spillError[i]=Error(i); Push(i,S.Y[i]);}
            }
            while(heapCount>0)
            {
                int i=Pop();
                for(int a=-1;a<=1;a++) for(int b=-1;b<=1;b++)
                {
                    if(i%w+b<0 || i%w+b>=w) continue;
                    int j=i+a*w+b;
                    if(j<0 || j>=S.Size || visited[j] || !Valid[j]) continue;
                    float y=Math.Max(S.Y[j],level[i]);
                    spillError[j]=Math.Max(spillError[i],Error(j));
                    Depth[j]=y-S.Y[j]; MaxDepth=Math.Max(MaxDepth,Depth[j]);
                    Volume+=Depth[j]*S.Cell*S.Cell;
                    Push(j,y);
                }
            }
        }
        void Push(int i,float y)
        {
            visited[i]=true; level[i]=y;
            int k=heapCount++;
            while(k>0 && level[heap[(k-1)/2]]>y) {heap[k]=heap[(k-1)/2]; k=(k-1)/2;}
            heap[k]=i;
        }
        int Pop()
        {
            int first=heap[0], last=heap[--heapCount], k=0;
            while(k*2+1<heapCount)
            {
                int child=k*2+1;
                if(child+1<heapCount && level[heap[child+1]]<level[heap[child]]) child++;
                if(level[heap[child]]>=level[last]) break;
                heap[k]=heap[child]; k=child;
            }
            heap[k]=last; return first;
        }

        // Two-degree-of-freedom quarter car. Causal, continuous runs only.
        // Estimate a starting grade so a smooth ramp does not generate an initial bump.
        void Ride(int first,int length)
        {
            int w=S.W;
            double seconds=S.Cell/(O.speedMph*.44704);
            int ticks=(int)Math.Ceiling(seconds/.001);
            double dt=seconds/ticks;
            double road=S.Y[first], body=road,wheel=road;
            double vb=(S.Y[first+w*5]-road)/(5*seconds),vw=vb;
            work[first]=0;
            for(int k=1;k<length;k++)
            {
                int i=first+k*w;
                double target=S.Y[i],acc=0;
                for(int t=1;t<=ticks;t++)
                {
                    double y=road+(target-road)*t/ticks;
                    double f=O.spring*(wheel-body)+O.damper*(vw-vb);
                    double ab=f/O.quarterMass;
                    vb+=ab*dt; vw+=(O.tyre*(y-wheel)-f)/O.wheelMass*dt;
                    wheel+=vw*dt; body+=vb*dt; acc+=ab*ab;
                }
                work[i]=(float)(acc/ticks); road=target;
            }
            for(int k=6;k<length-4;k++)
            {
                int i=first+k*w;
                float rms=0, bound=0;
                for(int j=-4;j<=4;j++) {rms+=work[i+j*w]; bound=Math.Max(bound,Error(i+j*w));}
                Accel[i]=(float)Math.Sqrt(rms/9);
                // No ride classes when height repeatability is too poor. This is a
                // screening gate, not a statistical confidence interval on acceleration.
                HasRide[i]=bound<=.002f;
            }
        }
        void WheelPaths()
        {
            WheelSamples=0; LeftRms=RightRms=MaxPitch=0;
            int l=(int)Math.Floor((S.W-O.trackMetres/S.Cell)*.5), r=S.W-1-l;
            if(l<0) return;
            int lag=(int)Math.Round(O.wheelbaseMetres/S.Cell)*S.W;
            for(int z=0;z<S.H;z++)
            {
                int a=l+S.W*z,b=r+S.W*z;
                if(!HasRide[a] || !HasRide[b]) continue;
                WheelSamples++;
                LeftRms+=Accel[a]*Accel[a]; RightRms+=Accel[b]*Accel[b];
                if(a>=lag && HasRide[a-lag] && HasRide[b-lag])
                    MaxPitch=Math.Max(MaxPitch,Math.Abs((S.Y[a]+S.Y[b]-S.Y[a-lag]-S.Y[b-lag])/(2*O.wheelbaseMetres)));
            }
            if(WheelSamples==0) return;
            LeftRms=(float)Math.Sqrt(LeftRms/WheelSamples);
            RightRms=(float)Math.Sqrt(RightRms/WheelSamples);
        }
        public bool Pond(int i) => Valid[i] && Depth[i]>=Math.Max(O.pondMm*.001f,4*Math.Max(Error(i),spillError[i]));
        public Paint RideClass(int i)
        {
            if(!HasRide[i]) return Paint.Unknown;
            return Accel[i]>=O.red?Paint.Discomfort:Accel[i]>=O.orange?Paint.Bump:
                   Accel[i]>=O.yellow?Paint.Vibration:Paint.Smooth;
        }
        public Paint Class(int i,View view)
        {
            if(!Valid[i]) return Paint.Unknown;
            if(view==View.Profile || view==View.Chord)
            {
                float d=view==View.Profile?Offset[i]:Chord[i];
                if(float.IsNaN(d) || Math.Abs(d)<4*Error(i)) return Paint.Unknown;
            }
            if((view==View.Combined || view==View.Panels) && Joint[i]!=0) return Paint.Joint;
            if((view==View.Combined || view==View.Drainage) && Pond(i)) return Paint.Water;
            // Single-purpose views keep neutral background unpainted (renderer handles it).
            if(view==View.Panels || view==View.Drainage) return Paint.Unknown;
            return RideClass(i);
        }
    }
}
