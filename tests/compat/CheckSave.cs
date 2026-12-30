using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Runtime.Versioning;
[assembly:TargetFramework(".NETFramework,Version=v4.7.2")]
class CheckSave {
    [STAThread] static int Main(string[] args) {
        string path=Path.GetFullPath(args[1]);Directory.CreateDirectory(path);
        if(Directory.GetFiles(path).Length!=0)throw new InvalidOperationException("Use fresh test directory.");
        var app=Assembly.LoadFile(Path.GetFullPath(args[0]));
        var op=app.GetType("Jietu.PictureIO").GetMethod("Save",BindingFlags.Static|BindingFlags.NonPublic);
        using(var cancel=new CancellationTokenSource()) {
            var work=Activator.CreateInstance(app.GetType("Jietu.WorkControl"),new object[]{cancel.Token,null});
            const int n=2048;
            var pixels=new int[n*n];var rng=new Random(1234);
            for(int i=0;i<pixels.Length;i++)pixels[i]=rng.Next()|unchecked((int)0xff000000);
            object image=Activator.CreateInstance(app.GetType("Jietu.Pic"),new object[]{n,n,pixels});
            var mode=args[2];bool caught=false;
            var watch=new Thread(()=>{
                while(!cancel.IsCancellationRequested) {
                   foreach(var name in Directory.EnumerateFiles(path,"*")) {
                      if(!name.EndsWith(".part"))continue;
                      var f=new FileInfo(name);
                      if(!f.Exists||f.Length<131072)continue;
                      Console.WriteLine("Observed in-flight write of "+f.Length+" bytes. Mode = "+mode);
                      caught=true;
                      if(mode=="exit")Environment.Exit(74);
                      if(mode=="cancel")cancel.Cancel();
                      return;
                   }
                   Thread.Sleep(1);
                }
            });
            watch.IsBackground=true;watch.Start();
            try{Console.WriteLine(op.Invoke(null,new object[]{image,"demo.png","",path,work}));}
            catch(TargetInvocationException e){
                if(!(e.InnerException is OperationCanceledException)){Console.WriteLine(e.InnerException);return 3;}
                Console.WriteLine("Cancellation observed.");
            }
            cancel.Cancel();watch.Join();
            Console.WriteLine("remaining: "+Directory.GetFiles(path).Length);
            return (caught&&Directory.GetFiles(path).Length==(mode=="cancel"?0:1))?0:1;
        }
    }
}
