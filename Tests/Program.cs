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
        var timer=Stopwatch.StartNew();
        for(int j=0;j<12;j++) p.Run();
        Console.WriteLine("Desktop analysis ms/pass: "+timer.Elapsed.TotalMilliseconds/12);
        if(args.Length==1) WritePreview(p,args[0]);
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
