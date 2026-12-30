// Loads only the final EXE in an isolated directory and invokes its real entry point.
// No private test commands are present in or required by the shipped program.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.Versioning;
[assembly:TargetFramework(".NETFramework,Version=v4.7.2")]
class TestRelease {
   static int failure=0;
   static int expectedSaved=900,expectedSkipped=100;
   static string source,rootDir,capture,volume;
   static FrameworkElement root;
   static Window main;
   static void Capture(string tag) {
       if(capture==null)return;
       Directory.CreateDirectory(capture);
       var frame=new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth*1.5),(int)Math.Ceiling(root.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
       root.UpdateLayout();frame.Render(root);
       var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(frame));
       using(var stream=File.Create(Path.Combine(capture,tag+".png")))enc.Save(stream);
   }
   static T Get<T>(string name)where T:FrameworkElement=>(T)root.FindName(name);
   static void Click(string name) {
      var button=Get<Button>(name);
      if(button==null||!button.IsEnabled||button.Visibility!=Visibility.Visible)throw new Exception("Unavailable command "+name);
      ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
   }
   static async Task Expect(Func<bool> ok,string desc) {
      var watch=Stopwatch.StartNew();
      while(!ok()){
         await Task.Delay(40);if(watch.Elapsed.TotalSeconds>180)throw new Exception("Timeout "+desc);
      }
   }
   static int[] ImageBytes(string path) {
       using(var f=File.OpenRead(path)){
          var frame=BitmapFrame.Create(f,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
          var p=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
          int[] result=new int[p.PixelWidth*p.PixelHeight];p.CopyPixels(result,p.PixelWidth*4,0);return result;
       }
   }
   static async void Run() {
      try{
        main=Application.Current.MainWindow;
        main.WindowStartupLocation=WindowStartupLocation.Manual;main.ShowInTaskbar=false;
        main.ShowActivated=false; main.Left=-11000; main.Top=-3200;
        await Task.Delay(300);
        root=(FrameworkElement)main.Content;
        Console.WriteLine("Window "+main.Title+"  "+main.ActualWidth+"x"+main.ActualHeight);
        var queue=Get<ListBox>("Queue");
        if(volume!=null){
            if(Directory.Exists(volume)&&Directory.EnumerateFileSystemEntries(volume).Any())throw new Exception("Use an empty output folder.");
            int expected=checked(expectedSaved+expectedSkipped);
            await Expect(()=>queue.Items.Count==expected&&Get<Button>("Start").IsEnabled,"expected "+expected+" files");
            main.GetType().GetMethod("SetOutput",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(main,new object[]{volume});
            await Task.Delay(200);
            var clock=Stopwatch.StartNew();int ticks=0;
            double last=0,longest=0;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
            timer.Tick+=(s,e)=>{double now=clock.Elapsed.TotalMilliseconds;longest=Math.Max(longest,now-last);last=now;ticks++;};
            timer.Start();
            Click("Start");
            await Expect(()=>Get<TextBlock>("ProgressNumbers").Text==expected+" / "+expected&&
                          Get<Button>("ShowFolder").Visibility==Visibility.Visible&&Get<Button>("Start").IsEnabled,"batch complete");
            timer.Stop();clock.Stop();
            var stats=Get<TextBlock>("Counts").Text;
            int total=Directory.GetFiles(volume,"*.png",SearchOption.AllDirectories).Length;
            Console.WriteLine($"Finished {total} files in {clock.Elapsed.TotalSeconds:F2}s, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576} MiB, timer ticks {ticks}, longest gap {longest:F0} ms, {stats}");
            if(total!=expectedSaved||!stats.Contains("已还原 "+expectedSaved)||
               (expectedSkipped>0&&!stats.Contains("已跳过 "+expectedSkipped)))throw new Exception("Batch result count changed");
            if(Directory.GetFiles(volume,"*.part",SearchOption.AllDirectories).Length!=0)throw new Exception("Incomplete file");
            Click("Clear");await Expect(()=>queue.Items.Count==0,"clear large queue");
            Click("CloseBtn");return;
        }
        await Expect(()=>queue.Items.Count==7&&Get<Button>("Start").IsEnabled,"input scan");
        Click("Start");
        await Expect(()=>Get<TextBlock>("ProgressNumbers").Text=="7 / 7"&&Get<Button>("ShowFolder").Visibility==Visibility.Visible,"run");
        await Task.Delay(180);
        Console.WriteLine(Get<TextBlock>("Counts").Text);
        var outputs=Directory.GetFiles(Path.Combine(source,"解图结果"),"*.png");
        if(outputs.Length!=6)throw new Exception("Results: "+outputs.Length);
        var original=ImageBytes(Path.Combine(source,"原图.png"));
        foreach(var path in outputs) {
           int[] result=ImageBytes(path);
           if(!result.SequenceEqual(original))throw new Exception("Different pixels "+path);
        }
        Console.WriteLine("6 exact outputs in default destination; 1 plain image skipped.");
        await Expect(()=>Get<Button>("Expand").IsEnabled,"preview loaded");
        Capture("batch");
        Click("ThemeBtn");await Task.Delay(160);Capture("batch-dark");
        Get<RadioButton>("ResultView").IsChecked=true;
        Click("Clear");await Expect(()=>queue.Items.Count==0,"clear");
        Capture("home-dark");Click("ThemeBtn");await Task.Delay(220);Capture("home");
        Click("DemoBtn");await Expect(()=>queue.Items.Count==1,"demo");
        Click("Clear");await Expect(()=>queue.Items.Count==0,"clear demo");
        if(Directory.GetFiles(rootDir).Length!=1)throw new Exception("Unexpected companion files");
        Click("CloseBtn");
      }catch(Exception ex){
          failure=1;Console.WriteLine(ex.ToString());Application.Current.Shutdown(1);
      }
   }
   [STAThread] public static int Main(string[] args){
       string exe=Path.GetFullPath(args[0]);source=Path.GetFullPath(args[1]);rootDir=Path.GetDirectoryName(exe);
       if(args.Length>=3&&args[2]=="--volume"){
           if(args.Length!=4&&args.Length!=6)throw new ArgumentException("EXE inputs --volume outputs [saved skipped]");
           volume=Path.GetFullPath(args[3]);
           if(args.Length==6){
               expectedSaved=int.Parse(args[4]);expectedSkipped=int.Parse(args[5]);
               if(expectedSaved<=0||expectedSkipped<0)throw new ArgumentOutOfRangeException("saved/skipped");
           }
       }
       else if(args.Length>2)capture=Path.GetFullPath(args[2]);
       Directory.SetCurrentDirectory(rootDir);
       var assembly=Assembly.LoadFile(exe);
       Console.WriteLine("Loaded "+Path.GetFileName(exe)+" "+assembly.GetName().Version);
       Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Send,new Action(Run));
       int status=(int)assembly.EntryPoint.Invoke(null,new object[]{new[]{source}});
       Console.WriteLine("Returned from the application's entry point, exit="+status);
       return Math.Max(failure,status);
   }
}
