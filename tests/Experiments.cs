using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Linq;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Globalization;
namespace Jietu {
 internal static partial class Check {
    static partial void Gui(string[] args);
    static partial void DoMore(string[] args){
        if(args.Length>0&&args[0]=="corpus")Corpus(args[1],args[2]);
        else if(args.Length>0&&args[0]=="stress")Stress(args[1]);
        else if(args.Length>0&&args[0]=="self")Self(args[1]);
        else if(args.Length>0&&args[0]=="privacy")CheckPrivacy(args[1]);
        else if(args.Length>0&&args[0]=="cases")Cases(args[1],int.Parse(args[2]));
        else if(args.Length>0&&args[0]=="evaluate")Evaluate(args[1],args[2]);
        else if(args.Length>0&&args[0]=="diagnose")Diagnose(args[1],args[2]);
        else if(args.Length>0&&args[0]=="controls")Controls(args[1],args[2],int.Parse(args[3]));
        else if(args.Length>0&&args[0]=="mixed")Mixed(args[1],args.Length>2?args[2]:null);
        else if(args.Length>0&&args[0]=="thousand")Thousand(args[1],args[2],args.Length>3?int.Parse(args[3]):0);
        else if(args.Length>0&&args[0]=="big")LargeCases(args[1]);
        else if(args.Length>0&&args[0]=="formats")Formats(args[1],args[2],args[3]);
        else if(args.Length>0&&args[0]=="probe")Probe(args.Skip(1).ToArray());
        else Gui(args);
    }
    static void Formats(string target,string original,string dest){
        var pic=PictureIO.Load(original);var options=new Settings{Folder=dest};var ctrl=new WorkControl();
        foreach(string f in Directory.GetFiles(target,"*.png")){
            var o=Batch.Process(new Item(f),options,ctrl);
            Console.WriteLine(Path.GetFileName(f)+" "+o.Status+"  "+o.Note);
            if(f.EndsWith("tool-9.png")) {Require(o.Status==State.Review&&o.Path==null,"mismatch rejected");continue;}
            Require(o.Status==State.Success&&File.Exists(o.Path),"saved "+f);
            if(o.Path==null)continue;
            var r=PictureIO.Load(o.Path);int mismatches=0;
            for(int j=0;j<r.H;j++)for(int i=0;i<r.W;i++){
                if(r.Data[j*r.W+i]!=pic.Data[(j%pic.H)*pic.W+i%pic.W])mismatches++;
            }
            Require(mismatches==0,"pixel differences "+f+" "+mismatches);
        }
    }
    public static void Write(Pic p,string path,int jpg=0){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using(var s=File.Create(path)){
            if(jpg==0){PictureIO.Encode(p,s);return;}
            var codec=new JpegBitmapEncoder{QualityLevel=jpg};
            codec.Frames.Add(BitmapFrame.Create(PictureIO.ToBitmap(p)));codec.Save(s);
        }
    }
    public static Pic Scale(Pic p,int w,int h) {
        var pix=new int[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
           pix[x+w*y]=p.Data[(int)((x+.5)*p.W/w)+p.W*(int)((y+.5)*p.H/h)];
        return new Pic(w,h,pix);
    }
    static void Corpus(string list,string dir) {
       Directory.CreateDirectory(dir);
       foreach(var line in File.ReadLines(list)) {
          if(String.IsNullOrWhiteSpace(line))continue;
          string[] a=line.Split('\t');
          if(a[3]!="1")continue;
          string id=Path.GetFileNameWithoutExtension(a[1]);
          var pic=PictureIO.Load(a[1]);
          Write(pic,Path.Combine(dir,"jpeg90",id+".jpg"),90);
          Write(pic,Path.Combine(dir,"jpeg65",id+".jpg"),65);
          if(a[2]=="1"){
             var normal=PictureIO.Load(a[0]);
             Write(Scale(pic,Math.Max(1,pic.W*2/3),Math.Max(1,pic.H*2/3)),Path.Combine(dir,"reduced",id+".png"));
             var mix=Transform.Apply(normal,new Settings{Mode=Method.MixImage,Forward=true},new WorkControl());
             Write(mix,Path.Combine(dir,"mix",id+".png"));
             Write(mix,Path.Combine(dir,"mixjpg",id+".jpg"),86);
             Write(normal,Path.Combine(dir,"normal",id+".jpg"),72);
             foreach(var method in new[]{Method.RowPixel,Method.Block,Method.PicBoth,Method.Gilbert}) {
                if(method==Method.Block&&(normal.W%32!=0||normal.H%32!=0))continue;
                var a1=Transform.Apply(normal,new Settings{Mode=method,Forward=true,PixelKey="测试样本•JieTu",RowNumber=.392,Strength=.517},new WorkControl());
                Write(a1,Path.Combine(dir,"nondefault",method+"-"+id+".png"));
             }
          }
       }
    }
    static void Stress(string dir){
        foreach(string folder in Directory.GetDirectories(dir)){
           string type=Path.GetFileName(folder);var sw=Stopwatch.StartNew();
           int count=0,wrong=0,good=0,review=0,skip=0;
           using(var f=new StreamWriter(Path.Combine(dir,type+".tsv"),false,Encoding.UTF8)){
               f.WriteLine(title);
               foreach(var path in Directory.GetFiles(folder).Where(PictureIO.Supported)){
                  Pic pic=PictureIO.Load(path);string name=Path.GetFileName(path);
                  var options=new Settings();
                  Method mode=Method.Auto;
                  if(type.StartsWith("jpeg"))mode=(Method)int.Parse(Path.GetFileNameWithoutExtension(path).Split('-')[1]);
                  if(type.StartsWith("mix"))mode=Method.MixImage;
                  count++;var s=Stopwatch.StartNew();
                  var verdict=new Recognition(pic,options,new WorkControl()).Run();
                  bool correct=mode==Method.Auto?verdict.Decision!=Verdict.Restore:verdict.Plan!=null&&verdict.Plan.Mode==mode&&verdict.Plan.Times==1&&!verdict.Plan.Forward;
                  if(verdict.Decision==Verdict.Restore) {if(correct)good++;else wrong++;}
                  else if(verdict.Decision==Verdict.Review)review++;else skip++;
                  Log(f,name,verdict,correct,s.ElapsedMilliseconds);
               }
           }
           Console.WriteLine($"{type}: {count} cases in {sw.Elapsed.TotalSeconds:F2}s / auto-correct {good} / wrong auto {wrong} / review {review} / skipped {skip}");
        }
    }
    static void Self(string root) {
        Directory.CreateDirectory(root);
        var ctl=new WorkControl();
        var random=new Random(426);
        var num=0;
        for(int w=1;w<=62;w++)for(int h=1;h<=50;h++) {
            var path=new Curve(w,h,ctl).Path;
            Require(path.Distinct().Count()==w*h&&path.Min()==0&&path.Max()==w*h-1,"curve order");
            num++;
        }
        Console.WriteLine("Checked "+num+" curve sizes.");
        foreach(int w in new[]{32,123,224,320,511})foreach(int h in new[]{32,67,96,213}){
            var raw=Enumerable.Range(0,w*h).Select(x=>random.Next()^(random.Next(2)<<31)).ToArray();
            var canvas=new Pic(w,h,raw);var test=Path.Combine(root,"rgba.png");Write(canvas,test);
            Require(PictureIO.Load(test).Data.SequenceEqual(raw),"ARGB roundtrip");
            foreach(Method m in new[]{Method.Gilbert,Method.RowPixel,Method.PerPixel,Method.PicRow,Method.PicBoth,Method.RollingRow,Method.Block}) {
              if(m==Method.Block&&(w%32!=0||h%32!=0))continue;
              var op=new Settings{Mode=m,Times=2,Forward=true,PixelKey="单次指定 🐳",Strength=1.9,RowNumber=.17};
              var scrambled=Transform.Apply(canvas,op,ctl);op.Forward=false;
              Require(Transform.Apply(scrambled,op,ctl).Data.SequenceEqual(raw),m+" roundtrip "+w+"x"+h);
            }
        }
        var flat=new Pic(64,64,new int[4096]);
        Require(new Recognition(flat,new Settings(),ctl).Run().Decision==Verdict.Unchanged,"flat image");
        var demo=PictureIO.Load(PictureIO.DemoUri);
        var finding=new Recognition(demo,new Settings(),ctl).Run();
        using(var s=Assets.Open("Landscape.png"))
            Require(finding.Result!=null&&PictureIO.Decode(s).Data.SequenceEqual(finding.Result.Data),"demo PNG");
        var inputs=Path.Combine(root,"测试 空格");Directory.CreateDirectory(inputs);
        Write(demo,Path.Combine(inputs,"原件.png"));
        Write(demo,Path.Combine(inputs,"深一层","原件.png"));
        Write(demo,Path.Combine(inputs,PictureIO.ResultDir,"禁止导入.png"));
        File.WriteAllText(Path.Combine(inputs,"损坏.png"),"TEST");
        File.WriteAllText(Path.Combine(inputs,"不是图片.txt"),"TEST");
        Write(flat,Path.Combine(inputs,"纯色.png"));
        var set=Imports.Read(new[]{inputs,inputs,Path.Combine(inputs,"原件.png")},true,null,Array.Empty<string>(),CancellationToken.None);
        Require(set.Items.Count==4&&set.Errors==0&&set.Duplicates==1&&set.Ignored==1,"import");
        var basic=Imports.Read(new[]{inputs},false,null,Array.Empty<string>(),CancellationToken.None);
        Require(basic.Items.Count==3,"non recursive");
        var options=new Settings{Folder=Path.Combine(root,"另存")};
        var jobs=set.Items.ToArray();
        Action run=()=>Batch.Run(jobs,options,ctl,j=>j.Begin(),(j,o)=>j.Assign(o)).Wait();
        run();Require(jobs.Count(j=>j.Status==State.Success)==2&&jobs.Count(j=>j.Status==State.Failed)==1&&jobs.Count(j=>j.Status==State.Skipped)==1,"mixed status");
        var paths=jobs.Where(j=>j.Status==State.Success).Select(j=>j.Output).ToArray();
        Require(paths.All(File.Exists)&&paths.Any(x=>x.Contains("深一层")),"preserve hierarchy");
        run();Require(jobs.Where(j=>j.Status==State.Success).All(j=>!paths.Contains(j.Output)),"repeat never overwrites");
        var cancel=new CancellationTokenSource();var pause=new ManualResetEventSlim(false);
        int started=0;var suspended=Batch.Run(jobs,options,new WorkControl(cancel.Token,pause),j=>Interlocked.Increment(ref started),(j,o)=>j.Assign(o));
        Thread.Sleep(100);
        Require(!suspended.IsCompleted&&started==0,"pause gate");
        cancel.Cancel();Require(suspended.Wait(3000)&&started==0,"cancel while paused");
        var one=jobs.First(j=>j.Status==State.Success);
        var guard=Batch.Process(one,options,new WorkControl(cancel.Token));
        Require(guard.Status==State.Canceled,"cancel processing");
        var touched=Path.Combine(inputs,"原件.png");
        Require(PictureIO.Load(touched).Data.SequenceEqual(demo.Data),"no input edits");
        var changed=new Item(touched);File.SetLastWriteTimeUtc(touched,DateTime.UtcNow.AddMinutes(-1));
        Require(Batch.Process(changed,options,ctl).Status==State.Failed,"modified input guarded");
        Require(!Directory.EnumerateFiles(root,"*.part",SearchOption.AllDirectories).Any(),"no temp leftovers");
        Console.WriteLine("Local image IO, round trips, mixed queue, cancel, duplicates, folders and original safety checked.");
    }
 }
}
