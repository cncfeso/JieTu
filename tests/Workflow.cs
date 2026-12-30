using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;
namespace Jietu {
 internal static partial class Check {
    static partial void ExtraUi(string[] args,Application app) {
        if(args.Length<2||args[0]!="ui"){fails++;Console.WriteLine("ui <output> [input]");return;}
        string root=Path.GetFullPath(args[1]),src=Path.Combine(root,"files");
        string outdir=Path.Combine(root,"results-"+Guid.NewGuid().ToString("N").Substring(0,5));
        Directory.CreateDirectory(src);
        var demo=PictureIO.Load(PictureIO.DemoUri);
        using(var s=Assets.Open("Landscape.png")){
            var clean=PictureIO.Decode(s);
            var pic=Scale(clean,576,416);
            string[] names={"01 远山与帆","02 湖畔日落","03 林间小径","04 山湖倒影","05 水岸","06 翻越山岭"};
            int i=0;
            foreach(var m in new[]{Method.Gilbert,Method.Block,Method.PerPixel,Method.PicRow,Method.RowPixel,Method.PicBoth})
               Write(Transform.Apply(pic,new Settings{Mode=m,Times=i==0?2:1,Forward=true},new WorkControl()),Path.Combine(src,names[i++]+".png"));
            Write(pic,Path.Combine(src,"07 原片.png"));
            Write(Transform.Apply(pic,new Settings{Mode=Method.PerPixel,Forward=true,PixelKey="自定义示例"},new WorkControl()),Path.Combine(src,"08 不同参数.png"));
            File.WriteAllText(Path.Combine(src,"09 文件不完整.png"),"sample");
        }
        var shell=new Shell(null);
        void Click(string id){
            var b=shell.Get<Button>(id);
            Require(b.IsEnabled,"Button enabled "+id);
            if(b.IsEnabled)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,b));
        }
        void Snap(string label,double dpi=1){
            string output=Path.Combine(root,label+".png");SaveRender(shell.Root,output,0,0,dpi);
        }
        void Dialog(Window w,string name) {
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.ShowInTaskbar=false;w.ShowActivated=false;w.Left=-12000;w.Top=-6000;
            w.Show();w.UpdateLayout();SaveRender((FrameworkElement)w.Content,Path.Combine(root,name+".png"));w.Close();
        }
        shell.ShowInTaskbar=false;shell.ShowActivated=false;shell.WindowStartupLocation=WindowStartupLocation.Manual;
        shell.Left=-12000;shell.Top=-6000;
        app.DispatcherUnhandledException+=(s,e)=>{
           Console.WriteLine("Dispatch exception "+e.Exception.Message+" "+e.Exception.StackTrace);e.Handled=true;fails++;app.Shutdown(2);
        };
        shell.Loaded+=async (sender,e)=>{
          try{
            await Task.Delay(160);
            Snap("empty");Click("ThemeBtn");await Task.Delay(80);Snap("empty-night");
            Dialog(new ParametersWindow(shell,new Settings()),"parameters-night");
            Click("ThemeBtn");Click("DemoBtn");
            await shell.PreviewTask;await Task.Delay(100);
            Require(shell.Items.Count==1 && shell.compare.Before!=null,"demo imported");
            shell.SetOutput(outdir);
            Snap("demo-input");Click("Start");await shell.WorkTask;await shell.PreviewTask;await Task.Delay(70);
            Require(shell.Items[0].Status==State.Success&&shell.compare.After!=null,"demo completed");
            Snap("demo-result");
            Dialog(new Viewer(shell,"对比查看",shell.compare.Before,shell.compare.After,1),"large-view");
            Dialog(new HelpWindow(shell),"help");
            Click("Clear");
            var transfer=new DataObject(DataFormats.FileDrop,new[]{src,src});
            var ctor=typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).First(c=>c.GetParameters().Length==5);
            void Drop(RoutedEvent routed) {
                var dr=(DragEventArgs)ctor.Invoke(new object[]{transfer,DragDropKeyStates.None,DragDropEffects.Copy,shell,new Point(200,200)});
                dr.RoutedEvent=routed;shell.RaiseEvent(dr);
            }
            Drop(DragDrop.PreviewDragOverEvent);Require(shell.Get<Border>("DragTarget").Visibility==Visibility.Visible,"drop highlight");
            Drop(DragDrop.PreviewDropEvent);await shell.WorkTask;await shell.PreviewTask;await Task.Delay(150);
            Require(shell.Items.Count==9&&shell.Queue.SelectedItem!=null,"batch imported");
            if(shell.Items.Count!=9) throw new Exception("import failed: "+shell.Get<TextBlock>("ToastText").Text); Snap("batch-input");
            shell.Queue.SelectedItems.Add(shell.Items[1]);var subset=shell.Get<CheckBox>("SelectedOnly");
            subset.IsChecked=true;subset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,subset));
            Require(shell.Get<TextBlock>("StartTitle").Text.Contains("2 张"),"multi select count");
            subset.IsChecked=false;subset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,subset));
            shell.Queue.UnselectAll();shell.Queue.SelectedIndex=0;await shell.PreviewTask;
            Click("Start");Click("PauseBtn");
            await Task.Delay(170);Snap("batch-paused");Click("PauseBtn");
            await shell.WorkTask;await shell.PreviewTask;await Task.Delay(140);
            Console.WriteLine("UI states "+string.Join(" | ",shell.Items.Select(i=>i.Status+":"+i.Detail)));
            Require(shell.Items.Count(i=>i.Status==State.Success)==6,"batch success count");
            Require(shell.Items.Count(i=>i.Status==State.Skipped)==1,"batch unchanged count");
            Require(shell.Items.Count(i=>i.Status==State.Failed)==1,"batch failure count");
            Require(shell.Items.Count(i=>i.Status==State.Review)==1,"batch review count");
            Require(shell.Items.Where(i=>i.Status!=State.Review).All(i=>i.Options.Length==0),"no plan copies on completed rows");
            foreach(var f in shell.Items.Where(i=>i.Status==State.Success))
                Require(PictureIO.Load(f.Output).Data.SequenceEqual(PictureIO.Load(Path.Combine(src,"07 原片.png")).Data),"UI saved "+f.Name);
            shell.Get<Border>("Toast").Visibility=Visibility.Collapsed;
            Snap("batch-result");Snap("batch-result-hd",1.5);
            Click("ThemeBtn");await Task.Delay(120);Snap("batch-night");
            var filter=shell.Get<ComboBox>("StatusFilter");
            filter.SelectedIndex=3;await shell.PreviewTask;
            Require(shell.Queue.Items.Count==1,"review filter");Snap("review");
            if(shell.Queue.Items.Count!=1)throw new Exception("filter failed");Click("ManualReview");await shell.PreviewTask;
            shell.options.PixelKey="自定义示例";shell.Get<ComboBox>("MethodList").SelectedIndex=3;
            shell.Width=908;shell.Height=620;await Task.Delay(120);
            Snap("manual-small");Click("Start");await shell.WorkTask;await shell.PreviewTask;
            Require(shell.Items[7].Status==State.Success,"manual selected retry");
            var manual=PictureIO.Load(shell.Items[7].Output);Require(manual.Data.SequenceEqual(PictureIO.Load(Path.Combine(src,"07 原片.png")).Data),"manual exact");
            var old=shell.Items.ToArray();
            filter.SelectedIndex=0;Click("ThemeBtn");Click("ResetSettings");Click("Clear");
            await Task.Delay(100);Snap("empty-small");
            Require(old.All(i=>i.Thumb==null&&i.Options.Length==0)&&shell.ThumbCount==0,"release removed thumbnails");
            Require(shell.compare.Before==null&&shell.compare.After==null,"release preview");
            await shell.Import(new[]{src});
            Click("Start");Click("PauseBtn");Click("CancelBtn");await shell.WorkTask;
            Require(!shell.IsBusy&&shell.Items.All(i=>i.Status!=State.Running),"GUI cancel pause");
            Click("Clear");
            {
               string examples=Path.Combine(root,"ambiguous");
               var ink=Pattern(12,160,224,185);
               Write(Transform.Apply(ink,new Settings{Mode=Method.PicRow,Times=5,Forward=true},new WorkControl()),
                     Path.Combine(examples,"网格.png"));
               shell.SetOutput(outdir);shell.Width=1140;shell.Height=760;
               await shell.Import(args.Length>=3?new[]{examples,Path.GetFullPath(args[2])}:new[]{examples});await shell.PreviewTask;
               Click("Start"); await shell.WorkTask;await shell.PreviewTask;
               filter.SelectedIndex=3;
               shell.Queue.SelectedItem=shell.Items.FirstOrDefault(j=>j.Status==State.Review&&j.Options.Length>0);
               await shell.PreviewTask;await Task.Delay(120);Snap("review-candidates");
               if(shell.Queue.SelectedItem is Item review&&review.Options.Length>0){
                  var picks=shell.Get<ComboBox>("CandidateBox");
                  Require(picks.Items.Count>=2,"multiple review choices");picks.SelectedIndex=1;await shell.PreviewTask;
                  Require(shell.compare.After!=null,"second candidate loaded");
                  picks.SelectedIndex=0;await shell.PreviewTask;
                  var selected=Transform.Apply(PictureIO.Load(review.Source),review.Options[0].Plan,new WorkControl());
                  Click("Accept");await shell.WorkTask;
                  Require(review.Status==State.Success&&File.Exists(review.Output),"accept review");
                  Require(PictureIO.Load(review.Output).Data.SequenceEqual(selected.Data),"adoption matches preview pixels");
                  Require(selected.Data.SequenceEqual(ink.Data),"grid matches original after selection");
               }else Require(false,"review candidate found");
            }
            var prior=shell.Items.ToArray();Click("Clear");
            Require(prior.All(i=>i.Options.Length==0),"clear candidate data");
            var many=Path.Combine(root,"many");Directory.CreateDirectory(many);
            var first=Path.Combine(many,"000.png");
            Write(new Pic(48,48,Enumerable.Repeat(unchecked((int)0xff45cd81),48*48).ToArray()),first);
            for(int i=1;i<320;i++)File.Copy(first,Path.Combine(many,i.ToString("D3")+".png"));
            await shell.Import(new[]{many});await shell.PreviewTask;
            Click("Start");await shell.WorkTask;await shell.PreviewTask;await Task.Delay(150);
            Require(shell.Items.Count==320&&shell.Items.All(i=>i.Status==State.Skipped),"large queue processed");
            foreach(int index in new[]{168,245,319,0}){
                shell.Queue.SelectedIndex=index;shell.Queue.ScrollIntoView(shell.Items[index]);
                await shell.PreviewTask;await Task.Delay(110);
                Require(shell.Items[index].Thumb!=null,"thumbnail loaded on demand");
                Require(shell.ThumbCount<=Batch.ThumbLimit&&shell.Items.Count(x=>x.Thumb!=null)==shell.ThumbCount,"bounded thumbnail storage");
            }
            var tracked=shell.Items.ToArray();int active=shell.ThumbCount;
            Click("Clear");await Task.Delay(220);
            Require(shell.ThumbCount==0&&tracked.All(i=>i.Thumb==null),"clear releases queued and visible thumbs");
            Console.WriteLine("320 rows, tracked thumbnails before clear "+active+", after clear "+shell.ThumbCount);
          }catch(Exception problem){Console.WriteLine("Window test failed "+problem);fails++;}
          finally{shell.Close();app.Shutdown();}
        };
        app.Run(shell);
    }
 }
}

