using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Shell;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls.Primitives;
using System.Diagnostics;
using ShapePath=System.Windows.Shapes.Path;

namespace Jietu {
 internal sealed partial class Shell:Window {
    internal readonly Grid Root;
    internal readonly ListBox Queue;
    internal readonly List<Item> Items=new List<Item>();
    readonly ListCollectionView view;
    internal readonly ImagePair compare=new ImagePair();
    readonly string[] filters={"全部","待处理","已还原","待确认","已跳过","失败"};
    readonly Method[] manualMethods={Method.Gilbert,Method.Block,Method.RowPixel,Method.PerPixel,Method.PicRow,Method.PicBoth,Method.RollingRow,Method.MixImage,Method.Black,Method.White};
    readonly DispatcherTimer toastTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3.2)};
    readonly DispatcherTimer counterTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
    readonly HashSet<Item> thumbnailPending=new HashSet<Item>();
    readonly SemaphoreSlim thumbnailLimiter=new SemaphoreSlim(2);
    readonly SemaphoreSlim previewLimiter=new SemaphoreSlim(1);
    CancellationTokenSource importing,processing,previewCancel;
    ManualResetEventSlim gate;
    internal Task WorkTask=Task.CompletedTask, PreviewTask=Task.CompletedTask;
    internal readonly Settings options=new Settings();
    bool quiet,paused,closing,closed,updating,refreshQueued,expanding,filterChanged;
    int processed,goal;
    string lastPath;
    double progress;
    internal bool IsBusy=>importing!=null||processing!=null;
    internal T Get<T>(string name)where T:FrameworkElement=>(T)(Root.FindName(name)??throw new InvalidOperationException("控件缺失 "+name));
    Button Btn(string name)=>Get<Button>(name);
    CheckBox Box(string name)=>Get<CheckBox>(name);
    RadioButton Radio(string name)=>Get<RadioButton>(name);
    TextBlock Txt(string name)=>Get<TextBlock>(name);
    ComboBox Combo(string name)=>Get<ComboBox>(name);
    void Visible(string name,bool yes){Get<FrameworkElement>(name).Visibility=yes?Visibility.Visible:Visibility.Collapsed;}
    void On(string name,Action call){Btn(name).Click+=(s,e)=>call();}
    void Msg(string s,double seconds=3.2) {
        if(closed)return;
        toastTimer.Stop();toastTimer.Interval=TimeSpan.FromSeconds(seconds);Txt("ToastText").Text=s;
        Visible("Toast",true);toastTimer.Start();
    }
    Item Current=>Queue.SelectedItem as Item;
    bool Auto=>Radio("AutoMode").IsChecked==true;
    Method Manual=>manualMethods[Math.Max(0,Combo("MethodList").SelectedIndex)];
    bool Only=>Box("SelectedOnly").IsChecked==true;
    static string OutputHint=>"原图旁的「解图结果」";
    internal Shell(string[] paths) {
        Theme.Setup(this,"解图  ·  批量解混淆",1140,760,908,620);
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=55,ResizeBorderThickness=new Thickness(6),
            CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        Root=(Grid)Theme.Xaml("Shell.xaml");Content=Root;
        Get<Image>("Logo").Source=Assets.Image("Mark.png");
        Get<Border>("AfterCard").Background=new ImageBrush(Assets.Image("Landscape.png")){Stretch=Stretch.UniformToFill};
        var pair=PictureIO.Load(PictureIO.DemoUri);
        Get<Border>("BeforeCard").Background=new ImageBrush(PictureIO.Preview(pair,500)){Stretch=Stretch.UniformToFill};
        Get<ContentControl>("CompareHost").Content=compare;
        Queue=Get<ListBox>("Queue");view=new ListCollectionView(Items);
        Queue.ItemsSource=view;
        Queue.SelectionChanged+=(s,e)=>{if(!updating) {Selection();UpdateActions();}};
        Queue.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler(RemoveAction));
        Queue.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>ScheduleThumbs()));
        Queue.MouseDoubleClick+=(s,e)=>{if(ItemsControl.ContainerFromElement(Queue,e.OriginalSource as DependencyObject) is ListBoxItem &&!IsButton(e.OriginalSource as DependencyObject))OpenViewer();};
        compare.Expanded+=OpenViewer;
        var filter=Combo("StatusFilter");
        foreach(string name in filters)filter.Items.Add(new ComboBoxItem{Content=name});
        filter.SelectedIndex=0;
        filter.SelectionChanged+=(s,e)=>{if(!updating)ApplyFilter();};
        foreach(Method m in manualMethods)Combo("MethodList").Items.Add(Settings.Label(m));
        Combo("MethodList").SelectedIndex=0;
        Combo("Direction").ItemsSource=new[]{"常规还原","反向还原"};
        Combo("Direction").SelectedIndex=0;Combo("Times").ItemsSource=Enumerable.Range(1,20).Select(n=>n+" 次").ToArray();
        Combo("Times").SelectedIndex=0;
        Combo("MethodList").SelectionChanged+=(s,e)=>ModeChanged();
        Radio("AutoMode").Checked+=(s,e)=>ModeChanged();
        Radio("ManualMode").Checked+=(s,e)=>ModeChanged();
        foreach(string id in new[]{"OriginalView","CompareView","ResultView"})Radio(id).Checked+=(s,e)=>AdjustView();
        Combo("CandidateBox").SelectionChanged+=(s,e)=>{if(!quiet)Preview();};
        Box("SelectedOnly").Click+=(s,e)=>UpdateActions();
        On("ChooseImages",ChooseImages);On("MoreImages",ChooseImages);On("ChooseFolder",ChooseFolder);On("MoreFolders",ChooseFolder);
        On("Clear",ClearItems);On("DemoBtn",Demo);On("Start",Start);
        On("Retry",()=>{if(!IsBusy)RunSelected(Items.Where(i=>i.Status==State.Failed).ToArray(),ReadOptions());});
        On("PauseBtn",Pause);On("CancelBtn",Cancel);On("Accept",Adopt);On("ManualReview",PrepareManual);
        On("Expand",OpenViewer);On("Reveal",Reveal);On("ShowFolder",ShowOutput);
        On("ResetSettings",Reset);On("SaveFolder",ChooseOutput);On("Browse",ChooseOutput);On("UseDefault",()=>SetOutput(null));
        On("Parameters",()=>{if(new ParametersWindow(this,options).ShowDialog()==true){ParamLabel();Msg("参数已应用到后续处理");}});
        On("HelpBtn",()=>new HelpWindow(this).ShowDialog());
        On("ThemeBtn",()=>{Theme.Apply(!Theme.Dark);compare.InvalidateVisual();Get<ShapePath>("ThemeIcon").Data=Theme.Geo(Theme.Dark?"Sun":"Moon");});
        On("CloseBtn",Close);On("MinBtn",()=>SystemCommands.MinimizeWindow(this));On("MaxBtn",ToggleMaximize);
        StateChanged+=(s,e)=>UpdateChrome();
        SizeChanged+=(s,e)=>ScaleLayout();
        Get<Border>("ProgressTrack").SizeChanged+=(s,e)=>SetProgress(progress);
        toastTimer.Tick+=(s,e)=>{toastTimer.Stop();Visible("Toast",false);};
        counterTimer.Tick+=(s,e)=>{
            if(processing!=null&&!paused)UpdateSpeed();
            if(!refreshQueued)return;
            refreshQueued=false;UpdateCounts();
            if(filterChanged){ApplyFilter();filterChanged=false;}
        };
        Closing+=HandleClosing;
        Closed+=(s,e)=>{closed=true;toastTimer.Stop();counterTimer.Stop();previewCancel?.Cancel();};
        AllowDrop=true;
        PreviewDragEnter+=Drag;PreviewDragOver+=Drag;
        PreviewDragLeave+=(s,e)=>{var p=e.GetPosition(this);if(p.X<=1||p.Y<=1||p.X>=ActualWidth-1||p.Y>=ActualHeight-1)Visible("DragTarget",false);};
        PreviewDrop+=(s,e)=>{
           Visible("DragTarget",false);
           if(!IsBusy&&e.Data.GetDataPresent(DataFormats.FileDrop)&&e.Data.GetData(DataFormats.FileDrop) is string[] list)
              WorkTask=Import(list);
           e.Handled=true;
        };
        Deactivated+=(s,e)=>Visible("DragTarget",false);
        PreviewKeyDown+=OnKey;
        Loaded+=(s,e)=>{
            ScaleLayout();SetOutput(null);ModeChanged();UpdateAll();
            if(paths!=null&&paths.Length>0)WorkTask=Import(paths);
        };
    }
    static bool IsButton(DependencyObject x){
        while(x!=null){if(x is ButtonBase)return true;if(!(x is Visual))return false;x=VisualTreeHelper.GetParent(x);}
        return false;
    }
    void ToggleMaximize(){if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);}
    void UpdateChrome(){
        bool full=WindowState==WindowState.Maximized;
        Get<ShapePath>("MaxIcon").Data=Theme.Geo(full?"Restore":"Maximize");Btn("MaxBtn").ToolTip=full?"还原窗口":"最大化";
        Root.Margin=full?new Thickness(SystemParameters.WindowResizeBorderThickness.Left+4):new Thickness(0);
    }
    void ScaleLayout() {
        double w=ActualWidth,h=ActualHeight;if(w<10||h<10)return;
        double scale=Math.Min(1,Math.Min((w-Root.Margin.Left*2)/894,(h-Root.Margin.Top*2)/592));
        if(scale<.99)Root.LayoutTransform=new ScaleTransform(scale,scale);else Root.LayoutTransform=System.Windows.Media.Transform.Identity;
        bool compact=h<687;
        Get<Grid>("Workspace").Margin=compact?new Thickness(15,13,15,15):new Thickness(22,20,22,22);
        Get<Viewbox>("EmptyArt").Height=compact?148:183;
        Get<Viewbox>("EmptyArt").Margin=new Thickness(0,0,0,compact?12:18);
    }
    void Drag(object sender,DragEventArgs e){
       bool accept=!IsBusy&&e.Data.GetDataPresent(DataFormats.FileDrop)&&e.AllowedEffects.HasFlag(DragDropEffects.Copy);
       e.Effects=accept?DragDropEffects.Copy:DragDropEffects.None;Visible("DragTarget",accept);e.Handled=true;
    }
    void OnKey(object sender,KeyEventArgs e) {
        if(Key.F1==e.Key){new HelpWindow(this).ShowDialog();e.Handled=true;return;}
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)&&e.Key==Key.O&&!IsBusy){
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))ChooseFolder();else ChooseImages();e.Handled=true;
        }
        if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.Control&&!IsBusy){Start();e.Handled=true;}
        if(e.Key==Key.Delete&&!IsBusy&&Queue.IsKeyboardFocusWithin&&Queue.SelectedItems.Count>0){
            Remove(Queue.SelectedItems.Cast<Item>().ToArray());e.Handled=true;
        }
        if(e.Key==Key.Space&&!IsButton(e.OriginalSource as DependencyObject)&&!(e.OriginalSource is ComboBox)&&Current!=null&&Keyboard.Modifiers==ModifierKeys.None){
            OpenViewer();e.Handled=true;
        }
    }
    void HandleClosing(object sender,CancelEventArgs e){
        if(!IsBusy)return;
        e.Cancel=true;
        if(closing)return;
        if(MessageBox.Show(this,"正在处理图片。要取消未完成的任务并退出吗？\n已保存的文件会保留。","退出解图",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        closing=true;Cancel();
        if(!IsBusy)Dispatcher.BeginInvoke(new Action(Close));
    }
    void ChooseImages(){
        if(IsBusy)return;var list=Choose.Files(this);
        if(list?.Length>0)WorkTask=Import(list);
    }
    void ChooseFolder(){
        if(IsBusy)return;var folder=Choose.Folder(this,"选择要导入的图片文件夹");
        if(!String.IsNullOrEmpty(folder))WorkTask=Import(new[]{folder});
    }
    void ChooseOutput(){
        var dir=Choose.Folder(this,"选择结果保存位置");
        if(!String.IsNullOrEmpty(dir))SetOutput(dir);
    }
    internal void SetOutput(string path){
        options.Folder=path;
        string shortName=path;
        if(path!=null&&path.Length>22){
            string leaf=Path.GetFileName(path.TrimEnd('\\','/'));
            if(leaf.Length>16)leaf="…"+leaf.Substring(leaf.Length-15);
            shortName=Path.GetPathRoot(path)+"…\\"+leaf;
        }
        Txt("FolderName").Text=shortName??OutputHint;Btn("SaveFolder").ToolTip=path??"每张原图所在目录下的“解图结果”文件夹，点击更改";
        if(path==null&&Items.Count==1&&Items[0].IsDemo) {
            Txt("FolderName").Text="系统图片 / 解图结果";Btn("SaveFolder").ToolTip="示例结果保存在系统图片目录下，点击更改";
        }
        Visible("UseDefault",!String.IsNullOrEmpty(path));
    }
    void Reveal(){
        var item=Current;if(item==null)return;
        var path=item.Output??item.Source;
        if(!Choose.Show(path,true))Msg("未找到文件，可能已经移动或删除");
    }
    void ShowOutput(){
        var file=Current?.Output??lastPath;
        if(file==null||!Choose.Show(Path.GetDirectoryName(file),false))Msg("未找到结果文件夹，请检查保存位置");
    }
    void ParamLabel(){
       bool custom=options.Strength!=1||options.PixelKey!="0.666"||options.RowNumber!=.666||options.SearchRounds!=20;
       Txt("ParamTitle").Text=custom?"参数与密钥  ·  自定义":"参数与密钥";
    }
    void Reset(){
        if(IsBusy)return;
        Radio("AutoMode").IsChecked=true;
        Combo("MethodList").SelectedIndex=0;Combo("Direction").SelectedIndex=0;Combo("Times").SelectedIndex=0;
        Box("Recursive").IsChecked=Box("Parallel").IsChecked=true;Box("SelectedOnly").IsChecked=false;
        options.PixelKey="0.666";options.Strength=1;options.RowNumber=.666;options.SearchRounds=20;
        ParamLabel();SetOutput(null);ModeChanged();Msg("已恢复默认设置");
    }
    void ModeChanged(){
       if(quiet)return;
       bool auto=Auto;var m=Manual;
       Visible("ManualFields",!auto);Visible("AutoFields",auto);
       Visible("RoundFields",!Settings.Matte(m));
       Visible("Parameters",auto||(!Settings.Matte(m)&&m!=Method.MixImage));
       Txt("ManualHint").Text=Settings.Matte(m)?"把透明图合成到指定底色。仅适用于含透明通道的图片。":
          m==Method.MixImage?"按 MixImage 分块规则处理，非整块的边缘可能已丢失。":
          m==Method.Block?"宽高需要是 32 的倍数。请核对密钥，手动模式会直接保存。":
          "按指定方式和次数直接保存。请核对原参数与处理方向。";
       UpdateActions();
    }
    Settings ReadOptions(){
       var s=options.Copy();s.Mode=Auto?Method.Auto:Manual;
       s.Forward=!Auto&&!Settings.Matte(Manual)&&Combo("Direction").SelectedIndex==1;
       s.Times=Auto||Settings.Matte(Manual)?1:Math.Max(1,Combo("Times").SelectedIndex+1);
       s.Workers=Box("Parallel").IsChecked==true?Settings.Parallelism:1;
       s.IncludeChildren=Box("Recursive").IsChecked==true;return s;
    }
 }
}

