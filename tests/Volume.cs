using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
namespace Jietu {
 internal static partial class Check {
    static void Thousand(string list,string root,int parallel=0) {
        var data=File.ReadAllLines(list).Select(row=>row.Split('\t')).ToArray();
        var input=Path.GetFullPath(Path.Combine(root,"分组 测试"));
        var output=Path.GetFullPath(Path.Combine(root,"输出-"+Guid.NewGuid().ToString("N").Substring(0,8)));
        var targets=new Dictionary<string,Tuple<string,bool>>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<1000;i++){
           var info=data[i%data.Length];bool plain=i%10==9;
           string from=info[plain?0:1];
           string name=Path.Combine(input,"图集 "+(i/50),"图片 "+(i%50).ToString("D3")+".png");
           Directory.CreateDirectory(Path.GetDirectoryName(name));
           if(!File.Exists(name))File.Copy(from,name,false);
           targets[name]=Tuple.Create(info[0],plain);
        }
        var clock=Stopwatch.StartNew();
        var options=new Settings{Folder=output};
        if(parallel>0)options.Workers=parallel;
        Console.WriteLine("Requested parallelism "+options.Workers);
        var imports=Imports.Read(new[]{input},true,output,Array.Empty<string>(),CancellationToken.None);
        Console.WriteLine("Queue count "+imports.Items.Count+" in "+clock.ElapsedMilliseconds+" ms");
        Require(imports.Items.Count==1000,"1000 files");
        int done=0;
        var jobs=imports.Items.ToArray();
        Batch.Run(jobs,options,new WorkControl(),i=>i.Begin(),(i,o)=>{
          i.Assign(o);if(Interlocked.Increment(ref done)%200==0)
            Console.WriteLine($"{done} files / {clock.Elapsed.TotalSeconds:0.0}s / current working set {Process.GetCurrentProcess().WorkingSet64/1048576} MiB");
        }).Wait();
        double elapsed=clock.Elapsed.TotalSeconds;
        int saved=jobs.Count(i=>i.Status==State.Success);
        int review=jobs.Count(i=>i.Status==State.Review);
        int skipped=jobs.Count(i=>i.Status==State.Skipped);
        int fault=jobs.Count(i=>i.Status==State.Failed);
        Console.WriteLine($"Saved {saved}, review {review}, skipped {skipped}, failed {fault}, runtime {elapsed:f2}s, peak working set {Process.GetCurrentProcess().PeakWorkingSet64/1048576} MiB");
        int exact=0;
        foreach(var task in jobs) {
            var spec=targets[task.Source];
            if(spec.Item2){Require(task.Status!=State.Success,"unexpected output for "+task.Name);continue;}
            if(task.Status!=State.Success)continue;
            var correct=PictureIO.Load(spec.Item1);
            var got=PictureIO.Load(task.Output);bool success=true;
            for(int i=0;i<got.Data.Length;i++)if(got.Data[i]!=correct.Data[(i/got.W%correct.H)*correct.W+i%got.W%correct.W]){success=false;break;}
            Require(success,"incorrect pixels for "+task.Name);
            if(success)exact++;
        }
        Require(!Directory.EnumerateFiles(output,"*.part",SearchOption.AllDirectories).Any(),"no leftovers");
        Require(exact==900&&skipped==100,"all expected outputs");
        Require(jobs.Where(i=>i.Output!=null).Select(i=>i.Output).Distinct().Count()==exact,"distinct output files");
        Console.WriteLine("Decoded outputs matching the reference, pixel for pixel: "+exact);
    }
    static void LargeCases(string root) {
        Directory.CreateDirectory(root);
        var work=new WorkControl();
        Pic original;using(var stream=Assets.Open("Landscape.png"))original=PictureIO.Decode(stream);
        foreach(var size in new[]{new[]{1920,1080},new[]{3840,2160},new[]{2997,4011}}) {
            var pic=Scale(original,size[0],size[1]);
            foreach(Method m in new[]{Method.Gilbert,Method.PerPixel,Method.PicBoth}){
                if(m==Method.PicBoth&&size[0]!=1920)continue;
                if(m==Method.PerPixel&&size[0]==2997)continue;
                int count=m==Method.Gilbert?7:1;
                var source=Transform.Apply(pic,new Settings{Mode=m,Times=count,Forward=true},work);
                var file=Path.Combine(root,pic.W+"x"+pic.H+"_"+m+".png");Write(source,file);
                var watch=Stopwatch.StartNew();
                var result=Batch.Process(new Item(file),new Settings(),work);
                var ms=watch.ElapsedMilliseconds;
                Console.WriteLine($"Full file {pic.W}x{pic.H} {m} {count} rounds: {result.Status}, {ms} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576} MiB");
                Require(result.Status==State.Success&&PictureIO.Load(result.Path).Data.SequenceEqual(pic.Data),m+" large sample");
            }
        }
    }
 }
}
