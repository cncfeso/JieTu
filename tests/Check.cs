using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Threading;
namespace Jietu {
 internal static partial class Check {
    static int fails=0;
    static void Require(bool ok,string message){if(!ok){Console.WriteLine("FAIL "+message);fails++;}}
    [STAThread] public static int Main(string[] argv) {
        Console.OutputEncoding=Encoding.UTF8;
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var sw=Stopwatch.StartNew();
        if(argv.Length>0&&argv[0]=="pairs"){Pairs(argv[1],argv[2]);}
        else if(argv.Length>0&&argv[0]=="analyze"){Analyze(argv[1],argv[2]);}
        else DoMore(argv);
        Console.WriteLine($"Finished in {sw.Elapsed.TotalSeconds:f2}s, failed assertions = {fails}");
        return fails==0?0:1;
    }
    static partial void DoMore(string[] args);
    static void Log(StreamWriter f,string name,Finding t,bool ok,long time){
        var b=t.Candidates.FirstOrDefault();
        f.WriteLine($"{name}\t{t.Decision}\t{t.Plan?.Mode}\t{t.Plan?.Times}\t{t.Plan?.Forward}\t{ok}\t{t.Improvement:f3}\t{t.Spread:f3}\t{t.Original.Value:f3}\t{b?.Value:f3}\t{t.Original.Near:f3}\t{b?.Near:f3}\t{t.Original.Medium:f3}\t{b?.Medium:f3}\t{t.Original.Far:f3}\t{b?.Far:f3}\t{t.Candidates.Skip(1).FirstOrDefault()?.Value:f3}\t{time}\t{t.GridBias:f3}\t{t.Reason}");
    }
    static string title="name\tverdict\tmethod\ttimes\tforward\tcorrect\tgain\tspread\toriginal\tbest\tnear\tnewNear\tmid\tnewMid\tfar\tnewFar\tsecond\tms\tbias\tmessage";
    static void Analyze(string root,string log){
      using(var f=new StreamWriter(log,false,Encoding.UTF8)){
        f.WriteLine(title);
        foreach(var path in Directory.GetFiles(root,"*",SearchOption.AllDirectories).Where(PictureIO.Supported)) {
            try{
                var p=PictureIO.Load(path);var sw=Stopwatch.StartNew();
                var t=new Recognition(p,new Settings(),new WorkControl()).Run();
                Log(f,Path.GetFileName(path),t,t.Decision!=Verdict.Restore,sw.ElapsedMilliseconds);
            }catch(Exception ex){Console.WriteLine(Path.GetFileName(path)+" "+ex.Message);}
        }
      }
    }
    static void Pairs(string list,string log){
      int valid=0,identified=0,total=0,wrong=0,manual=0;
      using(var f=new StreamWriter(log,false,Encoding.UTF8)){
        f.WriteLine(title);
        foreach(var line in File.ReadLines(list)){
            if(String.IsNullOrWhiteSpace(line)||line.StartsWith("#"))continue;
            string[] fields=line.Split('\t');string name=Path.GetFileName(fields[1]);
            Pic expected=PictureIO.Load(fields[0]),input=PictureIO.Load(fields[1]);
            int mode=int.Parse(fields[2]),n=int.Parse(fields[3]);
            var cfg=new Settings{Mode=(Method)mode,Times=Math.Abs(n),Forward=n<0};
            if(mode==1)cfg.Strength=double.Parse(fields[4]);
            if(mode>=2&&mode<=4)cfg.PixelKey=fields[4];
            if(mode==5||mode==6||mode==10)cfg.RowNumber=double.Parse(fields[4]);
            var ctrl=new WorkControl();
            var result=Transform.Apply(input,cfg,ctrl);
            bool ok=true;
            if(mode!=7)for(int i=0;i<result.Data.Length;i++) {
                int index=(i/result.W%expected.H)*expected.W+i%result.W%expected.W;
                if(expected.Data[index]!=result.Data[i]){
                  if(ok&&manual<3)Console.WriteLine($"First mismatch {name} pixel {i} {result.Data[i]:X8} vs. {expected.Data[index]:X8}");
                  ok=false; break;
                }
            }
            if(ok)manual++;
            var opt=cfg.Copy();opt.Mode=Method.Auto;
            var sw=Stopwatch.StartNew();
            Finding finding=new Recognition(input,opt,ctrl).Run();
            var plan=finding.Plan;
            bool matched=plan!=null&&plan.Mode==(Method)mode&&plan.Times==Math.Abs(n)&&plan.Forward==(n<0);
            bool same=finding.Result!=null&&finding.Result.Data.SequenceEqual(result.Data);
            if(finding.Decision==Verdict.Restore){
               if(same)valid++;else wrong++;
            }
            if(matched)identified++;
            total++;
            Log(f,name,finding,matched||same,sw.ElapsedMilliseconds);
        }
      }
      Console.WriteLine($"Total {total} / manual exact {manual} / top match {identified} / auto exact {valid} / incorrect outputs {wrong}");
    }
 }
}

