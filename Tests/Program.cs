using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text;
using CivilXR;

static class Program
{
    static void Check(bool value,string label)
    {
        if(!value) throw new Exception(label);
        Console.WriteLine("PASS  "+label);
    }
    static Survey Flat()
    {
        var s=new Survey(72,120);
        Array.Fill(s.Known,true);
        return s;
    }
    static void Main(string[] args)
    {
        var s=Flat();
        for(int i=0;i<s.Size;i++) s.Y[i]=.025f*s.Z(i/s.W)-.02f*s.X(i%s.W);
        var o=new Options();
        var p=new Inspector(s,o); p.Run();
        int mid=s.Index(36,60);
        Check(p.RideClass(mid)==Paint.Smooth && p.MaxDepth==0 && p.MaxStep==0 && p.MaxGap<.00001f,"Uniform grade and crossfall stay smooth");
        Check(Math.Abs(p.Grade[mid]-.025)<1e-5 && Math.Abs(p.Cross[mid]+.02)<1e-5,"Signed grades");
        Check(Math.Abs(p.Offset[mid])<1e-5 && Math.Abs(p.Chord[mid])<1e-5,"Plane and chord reference");
        s=Flat(); p=new Inspector(s,o);
        for(int z=50;z<70;z++) for(int x=26;x<46;x++) s.Y[s.Index(x,z)]=-.03f;
        p.Run();
        Check(p.Pond(mid) && Math.Abs(p.MaxDepth-.03)<1e-6 && Math.Abs(p.Volume-.03)<1e-5,"30 mm closed bowl holds 30 litres");
        Check(p.Class(s.Index(35,50),View.Combined)==Paint.Joint && p.Pond(s.Index(35,50)),"Joint and ponding can coexist");
        for(int x=0;x<26;x++) s.Y[s.Index(x,60)]=-.03f;
        p.Run(); Check(p.Volume==0,"Open channel drains");
        s.Known[mid]=false; s.Y[mid]=-.2f;
        p.Run(); Check(!p.Pond(mid) && p.Class(mid,View.Combined)==Paint.Unknown,"No color across a data void");
        s=Flat(); var f=new Fusion(s); Array.Fill(s.Known,false);
        for(int frame=0;frame<10;frame++)
        {
            for(int px=0;px<20;px++) f.Add(s.X(36),frame==3?.25f:.01f,s.Z(60),2,.9f);
            f.Commit(0,8);
        }
        Check(!s.Known[mid] && s.Samples[mid]==10 && Math.Abs(s.Y[mid]-.01)<1e-6,"Median rejects transient, zero calibration locks gray and pixels do not count as frames");
        f.Commit(.001f,8);Check(s.Known[mid],"Enabled precision gate");
        Check(!ReferencePatch.Measure(s,mid,out _,out _),"Incomplete reference rejected");
        Array.Fill(s.Samples,10); Array.Fill(s.Y,.022f);
        Check(ReferencePatch.Measure(s,mid,out float bias,out float spread) && Math.Abs(bias-.022)<1e-6 && spread==0,"Flat reference bias");
        for(int k=0;k<s.Size;k+=3) s.Y[k]+=.03f;
        Check(!ReferencePatch.Measure(s,mid,out _,out _),"Rough reference rejected");
        s=Survey.Fixture(); p=new Inspector(s,o); p.Run();
        Check(Math.Abs(p.MaxStep-.024)<.0001,"24 mm transverse step");
        Check(p.MaxDepth>.03 && p.MaxDepth<.05,"Graded swale spill depth");
        Check(p.WheelSamples>150 && p.LeftRms!=p.RightRms,"Both wheel tracks respond");
        var colors=Enumerable.Range(0,s.Size).Select(i=>p.Class(i,View.Combined)).Distinct().ToList();
        Check(colors.Count==7,"All six inspection colors plus gray");
        o.speedMph=5; p.Run(); var low=p.LeftRms;
        o.speedMph=50; p.Run(); Check(Math.Abs(low-p.LeftRms)>.01,"Speed changes ride response");
        o.resolutionMm=10; p.Run();
        Check(p.WheelSamples==0 && p.MaxStep==0,"Coarse resolution suppresses ride and joint decisions");
        o.resolutionMm=0;
        AccuracyChecks();
        var timer=Stopwatch.StartNew();
        for(int j=0;j<12;j++) p.Run();
        Console.WriteLine("Desktop analysis ms/pass: "+timer.Elapsed.TotalMilliseconds/12);
        if(args.Length==1) WritePreview(p,args[0]);
    }

    static void AccuracyChecks()
    {
        var independent=new Survey(24,36);
        var instrument=new InstrumentGrid(independent);
        var center=independent.Index(12,18);
        float cx=independent.X(12),cz=independent.Z(18);
        Check(!instrument.Add(cx+.024f,.03f,cz,.001f,.002f) &&
            instrument.Add(cx,.03f,cz,.001f,.002f) && !independent.Known[center],
            "Precision input rejects ambiguous horizontal registration and requires repeated observations");
        instrument.Add(cx,.0305f,cz,.001f,.002f);
        Check(independent.Known[center] && independent.Error[center]>=.001f &&
            Math.Abs(independent.Y[center]-.03025f)<.00001f,
            "Independent instrument preserves a conservative union of measured intervals");
        instrument.Add(cx,.05f,cz,.001f,.002f);
        Check(!independent.Known[center],"Conflicting precision measurements remain unknown rather than averaged into confidence");
        var gate=new DepthFrameGate();
        ulong hashA=DepthFrameGate.Add(DepthFrameGate.Start(320,320,2),.1f);
        ulong hashB=DepthFrameGate.Add(DepthFrameGate.Start(320,320,2),.2f);
        Check(gate.Accept(hashA) && !gate.Accept(hashA) && gate.Accept(hashB) && !gate.Accept(hashA),
            "Repeated or recycled raw depth content does not count as a fresh acquisition");
        var surface=new Survey(24,36);
        var fusion=new Fusion(surface);
        int i=surface.Index(12,18);
        float x=surface.X(12),z=surface.Z(18);
        for(int k=0;k<10;k++){fusion.Add(x,.01f,z,2,.9f);fusion.Commit(.001f,6);}
        fusion.Add(x,.02f,z,2,.9f);fusion.Add(x,.09f,z,2,.9f);fusion.Commit(.001f,6);
        Check(surface.Samples[i]==0 && !surface.Known[i] && surface.Y[i]==0,"Mixed returns invalidate the complete cell history");
        fusion.Add(x,.03f,z,2,.9f);fusion.Commit(.001f,6);
        Check(surface.Samples[i]==1 && Math.Abs(surface.Y[i]-.03)<1e-6 && !surface.Known[i],"First post-rejection vote contains no stale history");
        fusion.Add(x,.04f,z,2,.9f);
        fusion.ClearPatch(x,z,.025f);fusion.Commit(.001f,6);
        Check(surface.Samples[i]==0 && !surface.Known[i],"Rescan clears pending observations as well as history");
        fusion.Add(x,.007f,z,1.8f,.9f);fusion.Add(x,.017f,z,2.2f,.8f);fusion.Commit(.001f,6);
        for(int k=0;k<6;k++){fusion.Add(x,.012f,z,2,.95f);fusion.Commit(.001f,6);}
        Check(surface.Error[i]>=.00499f && surface.RangeMin[i]==1.8f && surface.RangeMax[i]==2.2f &&
              surface.IncidenceMin[i]==.8f,"Retained frame spread and range extrema survive a cleaner latest frame");
        for(int k=0;k<15;k++){fusion.Add(x,.012f,z,2,.95f);fusion.Commit(.001f,6);}
        Check(surface.Error[i]==0 && surface.RangeMin[i]==2 && surface.RangeMax[i]==2,
            "Old spread leaves the bounded history after fresh observations");
        // A sample profile is test-only; it is not evidence for actual hardware.
        var now=new DateTimeOffset(2026,12,30,0,0,0,TimeSpan.Zero);
        var profile=new CalibrationProfile{schema=CalibrationProfile.CurrentSchema,
            hardwareKey="test-device",softwareKey="test-adapter",conditionsKey="test-dry-concrete",
            evidenceId="test-holdout",validUntilUtc=now.AddDays(1).ToString("O"),verticalBoundMm=1,
            minRangeM=1.5f,maxRangeM=2.1f,minDownCosine=.75f,
            independentHoldoutPassed=true,registrationPassed=true,frameFreshnessPassed=true};
        Check(profile.Matches("test-device","test-adapter","test-dry-concrete",now) &&
            !profile.Matches("other-device","test-adapter","test-dry-concrete",now) &&
            !profile.Matches("test-device","test-adapter","wet",now) &&
            !profile.Matches("test-device","test-adapter","test-dry-concrete",now.AddDays(2)),
            "Calibration requires exact hardware, software, conditions and unexpired evidence");
        profile.verticalBoundMm=float.NaN;
        Check(!profile.Matches("test-device","test-adapter","test-dry-concrete",now),"Invalid calibration never unlocks measurements");
        profile.verticalBoundMm=1;
        fusion.Add(x,.012f,z,2.2f,.95f);fusion.Commit(.001f,6,profile);
        Check(!surface.Known[i],"One out-of-envelope observation prevents classification across the retained history");
        fusion.ClearPatch(x,z,.025f);
        for(int k=0;k<6;k++){fusion.Add(x,.012f,z,2,.95f);fusion.Commit(.001f,6,profile);}
        Check(surface.Known[i],"In-envelope fresh samples satisfy the independent bound gate");

        var s=Flat(); Array.Fill(s.Samples,10);
        var p=new Inspector(s,new Options()); p.Run();
        var middle=s.Index(36,60);
        var paint=new StableOverlay(s.Size);
        s.Revision[middle]=1; paint.Update(p); paint.Update(p);paint.Update(p);
        Check(paint.Ride(middle)==Paint.Unknown,"Repeated redraw or analysis cannot manufacture confirmation");
        s.Revision[middle]=2;paint.Update(p);
        s.Revision[middle]=3;paint.Update(p);
        Check(paint.Ride(middle)==Paint.Smooth,"Three fresh consistent evaluations enable stable green");
        p.Accel[middle]=2; s.Revision[middle]=4; paint.Update(p);
        Check(paint.Ride(middle)==Paint.Unknown,"Disagreement clears old green immediately");
        s.Revision[middle]=5;paint.Update(p);
        s.Revision[middle]=6;paint.Update(p);
        Check(paint.Ride(middle)==Paint.Discomfort,"New severity requires fresh corroboration");
        p.Joint[middle]=.02f;p.Depth[middle]=.03f;
        for(int k=7;k<=9;k++){s.Revision[middle]=k;paint.Update(p);}
        Check(paint.Joint(middle) && paint.Pond(middle) && paint.Ride(middle)==Paint.Discomfort,
            "Stable display preserves joint and ponding overlap with ride");
        s.Known[middle]=false;
        Check(paint.SuppressInvalid(s) && paint.Ride(middle)==Paint.Unknown && !paint.Joint(middle) && !paint.Pond(middle),
            "Latest raw invalidation clears colors before an analysis completes");
        // An older completed analysis may arrive after newer raw invalidation.
        s.Known[middle]=true; s.Revision[middle]=8;
        for(int k=0;k<3;k++)paint.Update(p);
        Check(paint.Ride(middle)==Paint.Unknown,"Out-of-order analysis cannot revive stale colors");
        p.Valid[middle]=false;paint.Update(p);
        Check(paint.Ride(middle)==Paint.Unknown && !paint.Joint(middle) && !paint.Pond(middle),
            "Loss of confidence clears every previously displayed condition");

        s=Flat();p=new Inspector(s,new Options());
        s.Y[middle]=.05f;s.Error[middle]=.01f; p.Run();
        Check(!p.HasRide[s.Index(36,63)] && p.HasRide[s.Index(36,69)],
            "Uncertain height breaks the causal ride run and downstream warmup");
        s=Flat();p=new Inspector(s,new Options());
        for(int a=-2;a<=2;a++) for(int b=-2;b<=2;b++)s.Y[s.Index(36+a,60+b)]=.10f;
        p.Run();
        Check(p.ObstacleCandidate[middle] && !p.Valid[middle] && p.Class(middle,View.Combined)==Paint.Unknown,
            "Isolated raised obstruction stays unknown, never flattened or shown green");
        s=Flat();p=new Inspector(s,new Options());
        for(int a=-5;a<=5;a++)for(int b=-5;b<=5;b++)s.Y[s.Index(36+a,60+b)]=-.03f;
        for(int a=29;a<=43;a++) for(int b=53;b<=67;b++)
            if(a==29 || a==43 || b==53 || b==67)s.Error[s.Index(a,b)]=.015f;
        p.Run();
        Check(p.Depth[middle]>.029f && !p.Pond(middle),"Uncertain spill route suppresses blue rather than overclaiming ponding");
    }

    static void WritePreview(Inspector p,string path)
    {
        var rows=new System.Collections.Generic.List<object>();
        var s=p.S;
        foreach(int speed in new[]{5,10,15,20,25,30,35,40,45,50})
        {
            p.O.speedMph=speed; p.Run();
            var data=new StringBuilder();
            for(int i=0;i<s.Size;i++)
                data.Append((char)(65+(int)p.RideClass(i)+(p.Pond(i)?8:0)+(p.Joint[i]!=0?16:0)));
            rows.Add(new{speed,grid=data.ToString(),left=Math.Round(p.LeftRms,2),right=Math.Round(p.RightRms,2)});
        }
        var json=System.Text.Json.JsonSerializer.Serialize(new{rows,width=s.W,height=s.H,hex=Inspector.Hex,labels=Inspector.Labels,
            step=Math.Round(p.MaxStep/.0254,2),pond=Math.Round(p.MaxDepth/.0254,2)});
        var html=File.ReadAllText(path+".in").Replace("/*DATA*/",json);
        File.WriteAllText(path,html);
    }
}
