using System;
using System.Threading.Tasks;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Meta.XR.EnvironmentDepth;
using Btn=OVRInput.RawButton;

namespace CivilXR
{
    public sealed class PavementApp : MonoBehaviour
    {
        [Tooltip("Live accuracy is enabled only by a matching independent calibration profile. See docs/Validation.md.")]
        public Options settings=new Options();
        [Tooltip("Exact validated surface, lighting, and setup identifier. Leave blank for gray-only scans.")]
        public string calibrationConditionsKey="";
        public bool Scanning {get;private set;}
        public bool Precise {get;private set;}
        public int Epoch {get;private set;}
        Survey raw;
        Fusion fusion;
        CalibrationProfile calibration;
        StableOverlay stable;
        Inspector shown,spare;
        Task<Inspector> job;
        int launched;
        bool live,dirty,tracked=true,anchored;
        float due,uiDue,calibrationDue,opacity=.5f;
        string hardwareKey,softwareKey;
        float fieldBias, fieldSpread, validated;
        bool referenceSet;
        int selected=-1,filter;
        string message="";
        View view;
        Camera eye;
        Transform ray;
        TileLayer layer;
        Panel hud;
        QuestDepth depth;
        OVRDisplay display;

        void Start()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            live=true;
#endif
            if(live)
            {
                var rig=FindFirstObjectByType<OVRCameraRig>();
                if(!rig) {Debug.LogError("Generate the Quest scene via CivilXR > Prepare Quest.");enabled=false;return;}
                eye=rig.centerEyeAnchor.GetComponent<Camera>();
                ray=rig.rightControllerAnchor;
                var env=FindFirstObjectByType<EnvironmentDepthManager>();
                depth=gameObject.AddComponent<QuestDepth>();
                depth.Connect(this,env);
                OVRManager.TrackingLost+=Lost; OVRManager.TrackingAcquired+=Acquired;
                display=OVRManager.display;
                if(display!=null) display.RecenteredPose+=Recenter;
                tracked=OVRManager.tracker!=null && OVRManager.tracker.isPositionTracked;
            }
            else
            {
                eye=Camera.main;
                if(!eye) {eye=new GameObject("Preview camera").AddComponent<Camera>(); eye.tag="MainCamera";}
                eye.transform.position=new Vector3(-1.65f,7.8f,5.95f);
                eye.transform.rotation=Quaternion.Euler(90,0,0);
                eye.fieldOfView=78;
                eye.clearFlags=CameraClearFlags.SolidColor;eye.backgroundColor=new Color(.065f,.10f,.14f);
            }
            if(live) LoadCalibration();
            else validated=settings.resolutionMm;
            raw=live?new Survey():Survey.Fixture();
            layer=new TileLayer(transform,raw); layer.Opacity(opacity);
            hud=new Panel(eye,live);
            ResetArea(false);
        }
        void LoadCalibration()
        {
            // The private file is provisioned by an operator after independent
            // field validation. No default profile or automatic unlock.
            validated=0; settings.resolutionMm=0; calibration=null;
            try
            {
                string device=SystemInfo.deviceUniqueIdentifier;
                if(string.IsNullOrWhiteSpace(device) || device=="n/a") return;
                hardwareKey=SystemInfo.deviceModel+"|"+device;
                softwareKey=Application.version+"|"+Application.unityVersion+"|"+SystemInfo.operatingSystem+"|depth-v1";
                // This local request has no accuracy claim. Keep the device key
                // private; never include it in logs or ship a populated profile.
                var template=new CalibrationProfile{schema=CalibrationProfile.CurrentSchema,
                    hardwareKey=hardwareKey,softwareKey=softwareKey,conditionsKey=calibrationConditionsKey};
                File.WriteAllText(Path.Combine(Application.persistentDataPath,"calibration-request.json"),
                    JsonUtility.ToJson(template,true));
                string path=Path.Combine(Application.persistentDataPath,"calibration-profile.json");
                if(!File.Exists(path)) return;
                var profile=JsonUtility.FromJson<CalibrationProfile>(File.ReadAllText(path));
                if(profile!=null && profile.Matches(hardwareKey,softwareKey,calibrationConditionsKey,DateTimeOffset.UtcNow))
                {calibration=profile; validated=profile.verticalBoundMm; settings.resolutionMm=validated;}
                else Debug.LogWarning("Calibration profile absent, expired or does not match this device and setup.");
            }
            catch(Exception e) {Debug.LogWarning("Calibration profile could not be loaded: "+e.GetType().Name);}
        }
        void GraySnapshot()
        {
            stable?.Reset(raw);
            shown=new Inspector(new Survey(),settings.Snapshot());
            raw.CopyTo(shown.S);
            // No Run(): all measurements may remain visible in gray only.
            spare=null; Draw();
        }
        void ResetArea(bool begin)
        {
            Epoch++; selected=-1; Scanning=begin && tracked && live;
            if(live)
            {
                raw=new Survey(); fusion=new Fusion(raw); stable=new StableOverlay(raw.Size);
                LoadCalibration();
                fieldBias=fieldSpread=0; referenceSet=false;
                Vector3 heading=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up);
                if(heading.sqrMagnitude<.02f) heading=Vector3.forward;
                Vector3 floor=eye.transform.position;floor.y=0;
                transform.SetPositionAndRotation(floor-heading.normalized*.4f,Quaternion.LookRotation(heading));
            }
            anchored=begin;
            shown=new Inspector(new Survey(),settings.Snapshot());
            raw.CopyTo(shown.S);
            if(!live) shown.Run();
            spare=null;dirty=false;message=""; Draw();
        }
        public void SensorInterrupted(string reason)
        {
            if(!live || !Scanning) return;
            ResetArea(false); message=reason+". Start a fresh scan.";
        }
        void Lost(){tracked=false;ResetArea(false);message="Tracking lost. Scan cleared.";}
        void Acquired(){tracked=true;}
        void Recenter(){ResetArea(false);message="Origin changed. Start a fresh scan.";}
        void OnApplicationPause(bool pause)
        {
            if(live && layer!=null && pause) Recenter();
        }
        void OnDestroy()
        {
            if(live)
            {
                OVRManager.TrackingLost-=Lost;OVRManager.TrackingAcquired-=Acquired;
                if(display!=null) display.RecenteredPose-=Recenter;
            }
            layer?.Dispose();
        }

        void Reference()
        {
            if(!anchored || !ReferencePatch.Measure(raw,selected,out float bias,out float scatter,calibration))
            {
                Epoch++; referenceSet=false; fieldBias=fieldSpread=0;
                settings.resolutionMm=validated;
                selected=-1; message="Reference rejected; classifications locked to gray.";
                if(anchored) {fusion.Commit(0,Precise?12:6); dirty=true; GraySnapshot();}
                else Draw();
                return;
            }
            Epoch++; fieldBias=bias; fieldSpread=scatter; referenceSet=true;
            settings.resolutionMm=validated>0?Mathf.Max(validated,scatter*1000):0;
            selected=-1;message=$"Reference spread {Inches(scatter)}";
            GraySnapshot(); EndFrame();
        }
        // Coordinates in inspection frame. Reject obstacles by a local floor envelope.
        public bool Observe(float x,float y,float z,float range,float down)
        {
            if(!Scanning) return false;
            if(Mathf.Abs(y)>.12f+.04f*z) return false;
            return fusion.Add(x,y,z,range,down);
        }
        public void EndFrame()
        {
            fusion.Commit(referenceSet && calibration!=null?settings.resolutionMm*.001f:0,Precise?12:6,calibration);
            if(stable!=null && stable.SuppressInvalid(raw)) Draw();
            dirty=true;
        }
        void Draw(){layer.Draw(shown,view,selected,stable);uiDue=0;}
        void Update()
        {
            if(live)
            {
                if(OVRManager.tracker!=null) tracked=OVRManager.tracker.isPositionTracked;
                if(!tracked && anchored) Lost();
                if(Time.unscaledTime>=calibrationDue)
                {
                    calibrationDue=Time.unscaledTime+1;
                    if(calibration!=null && !calibration.Matches(hardwareKey,softwareKey,calibrationConditionsKey,DateTimeOffset.UtcNow))
                    {ResetArea(false);message="Calibration expired or no longer matches. Start a fresh gray-only scan.";}
                }
                Controls();
            }
            else Desktop();

            // Snapshot on the main thread. One worker owns the scratch copy. Never
            // publish an old area after a reset, or write into a displayed survey.
            if(job!=null && job.IsCompleted)
            {
                if(job.IsFaulted) {Debug.LogException(job.Exception); if(live){ResetArea(false);message="Analysis failed. Start a fresh scan.";} else message="Analysis failed";}
                else if(launched==Epoch) {spare=shown;shown=job.Result;stable?.Update(shown);stable?.SuppressInvalid(raw);Draw();}
                job=null;
            }
            if(job==null && dirty && Time.unscaledTime>=due)
            {
                dirty=false; launched=Epoch;
                var p=spare??new Inspector(new Survey(),settings.Snapshot());
                // A speed or span change requires an updated model snapshot.
                if(p.O.speedMph!=settings.speedMph || p.O.chordFeet!=settings.chordFeet ||
                    p.O.resolutionMm!=settings.resolutionMm) p=new Inspector(new Survey(),settings.Snapshot());
                raw.CopyTo(p.S);
                spare=null; job=Task.Run(()=>{p.Run();return p;});
                due=Time.unscaledTime+.33f;
            }
            if(Time.unscaledTime>=uiDue){UpdatePanel();uiDue=Time.unscaledTime+.2f;}
        }

        void Speed(int delta)
        {
            settings.speedMph=Mathf.Clamp(settings.speedMph+delta,5,50);
            if(live){Epoch++;GraySnapshot();}
            dirty=true;
        }
        void Cycle(){view=(View)(((int)view+1)%6);Draw();}
        void Alpha(float d){opacity=Mathf.Clamp01(opacity+d);layer.Opacity(opacity);}
        void Defects(){layer.defectsOnly=!layer.defectsOnly;Draw();}
        void Toggle(){layer.enabled[filter]=!layer.enabled[filter];Draw();}
        void Span()
        {
            float a=settings.chordFeet;
            settings.chordFeet=a<6?6:a<10?10:a<16?16:3;
            if(live){Epoch++;GraySnapshot();}
            dirty=true;
        }
        void Controls()
        {
            if(OVRInput.GetDown(Btn.A) && tracked)
            {
                if(!anchored) ResetArea(true);
                else {Epoch++; Scanning=!Scanning;}
            }
            if(OVRInput.GetDown(Btn.B)) Cycle();
            if(OVRInput.GetDown(Btn.X)) Defects();
            if(OVRInput.GetDown(Btn.Y)) ResetArea(false);
            if(OVRInput.GetDown(Btn.RThumbstickRight)) Speed(5);
            if(OVRInput.GetDown(Btn.RThumbstickLeft)) Speed(-5);
            if(OVRInput.GetDown(Btn.RThumbstickUp)) Alpha(.1f);
            if(OVRInput.GetDown(Btn.RThumbstickDown)) Alpha(-.1f);
            if(OVRInput.GetDown(Btn.LThumbstickRight)) filter=(filter+1)%7;
            if(OVRInput.GetDown(Btn.LThumbstickLeft)) filter=(filter+6)%7;
            if(OVRInput.GetDown(Btn.LThumbstick)) Toggle();
            if(OVRInput.GetDown(Btn.LThumbstickUp)) Span();
            if(OVRInput.GetDown(Btn.LThumbstickDown))
            {
                Precise=!Precise;
                if(anchored) {Epoch++; GraySnapshot(); EndFrame();}
            }
            if(OVRInput.GetDown(Btn.RThumbstick)) hud.Toggle();
            if(OVRInput.GetDown(Btn.LHandTrigger)) Reference();
            if(OVRInput.GetDown(Btn.RIndexTrigger))
            {
                var t=OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch)?ray:eye.transform;
                Pick(new Ray(t.position,t.forward));
            }
            if(OVRInput.GetDown(Btn.LIndexTrigger) && selected>=0)
            {
                fusion.ClearPatch(raw.X(selected%raw.W),raw.Z(selected/raw.W),.4f);
                Epoch++;selected=-1;dirty=true;message="Patch cleared. Resume to rescan."; GraySnapshot();
            }
        }
        void Desktop()
        {
            var k=Keyboard.current;
            if(k!=null)
            {
                if(k.rightArrowKey.wasPressedThisFrame) Speed(5);
                if(k.leftArrowKey.wasPressedThisFrame) Speed(-5);
                if(k.upArrowKey.wasPressedThisFrame) Alpha(.1f);
                if(k.downArrowKey.wasPressedThisFrame) Alpha(-.1f);
                if(k.spaceKey.wasPressedThisFrame) Cycle();
                if(k.dKey.wasPressedThisFrame) Defects();
                if(k.hKey.wasPressedThisFrame) hud.Toggle();
                if(k.cKey.wasPressedThisFrame) Span();
                if(k.tabKey.wasPressedThisFrame) filter=(filter+1)%7;
                if(k.enterKey.wasPressedThisFrame) Toggle();
            }
            var mouse=Mouse.current;
            if(mouse!=null && mouse.leftButton.wasPressedThisFrame)
                Pick(eye.ScreenPointToRay(mouse.position.ReadValue()));
        }
        void Pick(Ray world)
        {
            var p=transform.InverseTransformPoint(world.origin);
            var d=transform.InverseTransformDirection(world.direction);
            selected=-1;
            if(d.y<-.05f)
            {
                float height=0;
                for(int j=0;j<4;j++)
                {
                    Vector3 q=p+d*((height-p.y)/d.y);
                    int x=Mathf.FloorToInt(q.x/raw.Cell+raw.W*.5f),z=Mathf.FloorToInt(q.z/raw.Cell);
                    if(x<0 || x>=raw.W || z<0 || z>=raw.H) {selected=-1;break;}
                    selected=z*raw.W+x;height=shown.S.Y[selected];
                }
            }
            message=selected<0?"Outside inspection area":"";
            Draw();
        }
        static string Percent(float v) => float.IsNaN(v)?"n/a":v.ToString("P1");
        static string Inches(float v) => float.IsNaN(v)?"n/a":(v/.0254f).ToString("0.00")+" in";
        void UpdatePanel()
        {
            string state=!live?"SYNTHETIC":!tracked?"NO TRACKING":!anchored?"A TO START":Scanning?"SCANNING":"FROZEN";
            string gate=live && calibration==null?"NO MATCHED CALIBRATION  /  gray only":
                live && !referenceSet?"REFERENCE NEEDED  /  gray only":"RESEARCH  /  unverified ride model";
            var p=shown; int i=selected;
            string data="";
            if(i>=0 && p.S.Samples[i]>0)
            {
                string height=referenceSet || !live?Inches(p.S.Y[i]-fieldBias):"n/a";
                data=$"Height {height}    n={p.S.Samples[i]}    scatter {Inches(p.S.Error[i])}\n";
                if(p.Valid[i])
                {
                    data+=$"Local offset {Inches(p.Offset[i])}     Chord {Inches(p.Chord[i])}\n"+
                          $"Step {Inches(p.Joint[i])}    Water {Inches(p.Depth[i])}\n"+
                          $"Grade {Percent(p.Grade[i])}   Cross {Percent(p.Cross[i])}    "+
                          (p.HasRide[i]?$"{p.Accel[i]:F2} m/s²":"Ride n/a");
                }
                else data+=p.ObstacleCandidate[i]?"Raised obstruction or defect candidate. Rescan.":"Unclassified. Check calibration and coverage.";
                if(live && stable!=null && stable.IsPending(i) && p.Valid[i]) data+="\nAwaiting fresh, consistent classifications.";
                data+=$"\nRange {p.S.Range[i]:F2} m     Down cosine {p.S.Incidence[i]:F2}";
            }
            else data=message+"\n"+(live?depth.Status:"Click a cell for details");
            string legend="";
            for(int j=0;j<7;j++)
                legend+=$"<color=#{Inspector.Hex[j]}>{(filter==j?"> ":"   ")}{Inspector.Labels[j]}{(layer.enabled[j]?"":"  (off)")}</color>\n";
            string keys=live?"A scan/pause    B view    X defects    Y clear\nRight stick speed/opacity    Trigger inspect":
                "Space view    Arrows speed/opacity    D defects\nTab select    Enter filter    H hide    C span";
            string step=p.MaxStep>0?Inches(p.MaxStep):"n/a";
            string pond=p.Coverage>0?Inches(p.MaxDepth):"n/a";
            string chord=Array.Exists(p.Chord,q=>!float.IsNaN(q)) && p.Coverage>0?Inches(p.MaxGap):"n/a";
            string rms=p.WheelSamples>0?$"{p.LeftRms:F2} / {p.RightRms:F2} m/s²":"n/a";
            hud.Show($"<b>CIVILXR    /    {state}</b>     {view}     {p.O.speedMph} mph\n"+
                $"<color=#8AECE0>{gate}</color>     {(Precise?"Dense":"Normal")}\n"+
                $"Coverage {p.Coverage:P0}    Opacity {opacity:P0}   {(layer.defectsOnly?"Defects only":"All")}\n"+
                $"Peak step {step}     Pond {pond}\n"+
                $"{p.O.chordFeet} ft chord {chord}    L/R {rms}\n"+
                legend+data+"\n<color=#AECDDC>"+keys+"</color>");
        }
    }
}
