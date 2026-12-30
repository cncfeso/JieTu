using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
namespace Jietu {
 internal static partial class Check {
    static void Mixed(string root,string large) {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new ArgumentException("Use an empty test folder.");
        root=Path.GetFullPath(root);Directory.CreateDirectory(root);
        foreach(int available in new[]{512,1250,2000,3500,4096,5120,6000}) {
            int expected=available<800?1:available<1600?2:available<3000?4:8;
            var capacity=new BatchResources((ulong)available);
            Require(capacity.WorkerLimit==expected,"low memory worker limits");
            var work=new WorkControl();
            int ticket=capacity.Acquire(24000000,work);
            using(var stopped=new CancellationTokenSource()){
               var waiting=Task.Run(()=>{
                  try{capacity.Acquire(7600000,new WorkControl(stopped.Token));return false;}
                  catch(OperationCanceledException){return true;}
               });
               Thread.Sleep(100);Require(!waiting.IsCompleted,"wait before second large allocation");
               stopped.Cancel();Require(waiting.Wait(2000)&&waiting.Result,"cancellable memory wait");
            }
            capacity.Release(ticket);
            if(available>=4096){
                using(var deadline=new CancellationTokenSource(2000)){
                    var probe=new WorkControl(deadline.Token);
                    int first=capacity.Acquire(available>=5120?12000000:8294400,probe);
                    int second=capacity.Acquire(8294400,probe);
                    capacity.Release(first);capacity.Release(second);
                }
            }
        }
        var settings=new Settings{Workers=8,Folder=Path.Combine(root,"out"),PixelKey="blue",RowNumber=.339};
        var items=new List<Item>();var src=Pattern(0,256,192,159);
        int id=0;
        foreach(bool dir in new[]{false,true})foreach(int reps in new[]{1,4}) {
            foreach(Method kind in new[]{Method.Gilbert,Method.Block,Method.PerPixel,Method.PicRow,Method.RowPixel,Method.PicBoth,Method.MixImage,Method.RollingRow}){
                var plan=settings.Copy();plan.Mode=kind;plan.Times=reps;plan.Forward=dir;
                string name=Path.Combine(root,"files",++id+"_"+kind+".png");
                Write(Transform.Apply(src,plan,new WorkControl()),name);
                items.Add(new Item(name));
            }
        }
        var ctrl=new WorkControl();
        using(var stop=new CancellationTokenSource()){
            int saved=0;
            Batch.Run(items.ToArray(),settings,new WorkControl(stop.Token),i=>i.Begin(),(i,r)=>{
                i.Assign(r);if(r.Status==State.Success&&Interlocked.Increment(ref saved)==3)stop.Cancel();
            }).Wait();
            Require(saved>=3&&saved<items.Count,"part of queue cancelled");
            Require(items.All(i=>i.Status!=State.Running),"worker statuses finalized");
        }
        var rest=items.Where(i=>i.Waiting).ToArray();
        Batch.Run(rest,settings,ctrl,i=>i.Begin(),(i,r)=>i.Assign(r)).Wait();
        foreach(var item in items){
            Require(item.Status==State.Success&&PictureIO.Load(item.Output).Data.SequenceEqual(src.Data),"mixed result "+item.Name);
        }
        Console.WriteLine($"Mixed images {items.Count}, resumed {rest.Length}, matched {items.Count(i=>i.Status==State.Success)}");
        var rounds=new[]{settings.Copy(),settings.Copy()};
        rounds[0].PixelKey="green";rounds[1].PixelKey="orange";
        var tasks=rounds.Select(opt=>Task.Run(()=>{
            opt.Mode=Method.PerPixel;
            var direction=opt.Copy();direction.Forward=true;
            var encoded=Transform.Apply(src,direction,new WorkControl());
            var f=Path.Combine(root,"files",opt.PixelKey+".png");Write(encoded,f);
            var row=new Item(f);
            Batch.Run(new[]{row},opt,ctrl,i=>i.Begin(),(i,o)=>i.Assign(o)).Wait();
            return row.Status==State.Success&&PictureIO.Load(row.Output).Data.SequenceEqual(src.Data);
        })).ToArray();
        Task.WaitAll(tasks);
        Require(tasks.All(t=>t.Result),"same dimensions with two independent settings");
        if(!String.IsNullOrEmpty(large)){
            var big=Directory.GetFiles(large,"*.png").Select(f=>new Item(f)).ToArray();
            Require(big.Length>0,"large inputs found");
            settings=new Settings{Folder=Path.Combine(root,"high-resolution")};
            var all=big.Concat(items.Where(i=>i.Name.Contains("Gilbert"))).ToArray();
            Batch.Run(all,settings,ctrl,i=>i.Begin(),(i,o)=>i.Assign(o)).Wait();
            Pic original;using(var stream=Assets.Open("Landscape.png"))original=PictureIO.Decode(stream);
            foreach(var i in all){
                Require(i.Status==State.Success,"large mix output "+i.Name);
                if(i.Status!=State.Success)continue;
                var expected=i.Width==src.W?src:Scale(original,i.Width,i.Height);
                Require(PictureIO.Load(i.Output).Data.SequenceEqual(expected.Data),"large pixel verification "+i.Name);
            }
            Console.WriteLine("Mixed large and small queue: "+all.Length);
        }
        Require(!Directory.EnumerateFiles(root,"*.part",SearchOption.AllDirectories).Any(),"interrupted batch files fully cleared");
    }
 }
}
