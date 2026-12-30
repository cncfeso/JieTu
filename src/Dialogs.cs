using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Diagnostics;
using System.Text;
namespace Jietu {
 internal static partial class Choose {
    const uint DontAddToRecent=0x02000000;
    const uint FileSystem=0x40,NoDirectoryChange=8,MustExist=0x800;
    const uint PickFolders=0x20,MultiSelect=0x200,FileMustExist=0x1000;
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct FilterSpec {
        [MarshalAs(UnmanagedType.LPWStr)]public string Display;
        [MarshalAs(UnmanagedType.LPWStr)]public string Pattern;
    }
    [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class OpenShell {}
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ShellItem {
        void BindToHandler();void GetParent();
        void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)]out string value);
    }
    [ComImport,Guid("b63ea76d-1f85-456f-a19c-48159efa858b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SelectedItems {
        void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
        void GetCount(out uint count);void GetItemAt(uint index,out ShellItem item);
    }
    [ComImport,Guid("d57c7288-d4ad-4768-be02-9d969532d960"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface FileDialog {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count,[In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] FilterSpec[] specs);
        void SetFileTypeIndex(uint index);void GetFileTypeIndex(out uint index);void Advise();void Unadvise();
        void SetOptions(uint f);void GetOptions(out uint current);
        void SetDefaultFolder(ShellItem item);void SetFolder(ShellItem item);void GetFolder();void GetCurrentSelection();void SetFileName();void GetFileName();
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string label);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
        void SetFileNameLabel();void GetResult(out ShellItem item);
        void AddPlace();void SetDefaultExtension();void Close();void SetClientGuid();void ClearClientData();void SetFilter();
        void GetResults(out SelectedItems results);void GetSelectedItems(out SelectedItems results);
    }
    static void Configure(FileDialog dialog,bool folders,string title) {
        dialog.GetOptions(out uint options);
        dialog.SetOptions(options|FileSystem|NoDirectoryChange|MustExist|DontAddToRecent|
                          (folders?PickFolders:MultiSelect|FileMustExist));
        dialog.SetTitle(title);
        if(folders){dialog.SetOkButtonLabel("选择文件夹");return;}
        var types=new[]{
            new FilterSpec{Display="静态图片",Pattern=String.Join(";",PictureIO.Extensions.Select(e=>"*"+e))},
            new FilterSpec{Display="所有文件",Pattern="*.*"}
        };
        dialog.SetFileTypes((uint)types.Length,types);
        dialog.SetFileTypeIndex(1);
    }
    static string[] ReadPaths(SelectedItems list){
        list.GetCount(out uint count);var paths=new string[count];
        for(uint i=0;i<count;i++){
            list.GetItemAt(i,out var item);
            try{item.GetDisplayName(0x80058000,out paths[i]);}
            finally{Marshal.ReleaseComObject(item);}
        }
        return paths;
    }
    internal static string Folder(Window host,string title) {
       FileDialog dialog=null;ShellItem item=null;
       try{
           dialog=(FileDialog)new OpenShell();
           Configure(dialog,true,title);
           int result=dialog.Show(new WindowInteropHelper(host).Handle);
           if(result==unchecked((int)0x800704C7))return null;
           Marshal.ThrowExceptionForHR(result);
           dialog.GetResult(out item);item.GetDisplayName(0x80058000,out var path);
           return path;
       } catch (COMException) {
           using(var b=new System.Windows.Forms.FolderBrowserDialog{Description=title,ShowNewFolderButton=true})
              return b.ShowDialog()==System.Windows.Forms.DialogResult.OK?b.SelectedPath:null;
       } finally {
           if(item!=null)Marshal.ReleaseComObject(item);
           if(dialog!=null)Marshal.ReleaseComObject(dialog);
       }
    }
    internal static string[] Files(Window owner) {
        FileDialog dialog=null;SelectedItems list=null;
        try{
            dialog=(FileDialog)new OpenShell();
            Configure(dialog,false,"添加图片");
            int result=dialog.Show(new WindowInteropHelper(owner).Handle);
            if(result==unchecked((int)0x800704C7))return null;
            Marshal.ThrowExceptionForHR(result);
            dialog.GetResults(out list);
            return ReadPaths(list);
        }catch(COMException){
            MessageBox.Show(owner,"无法读取系统文件选择窗口，请将图片拖入队列。","添加图片",MessageBoxButton.OK,MessageBoxImage.Information);
            return null;
        }finally{
            if(list!=null)Marshal.ReleaseComObject(list);
            if(dialog!=null)Marshal.ReleaseComObject(dialog);
        }
    }
    internal static bool Show(string path,bool pick){
        if(String.IsNullOrEmpty(path)||(pick?!File.Exists(path):!Directory.Exists(path)))return false;
        try {
            Process.Start(new ProcessStartInfo{FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                      Arguments=(pick?"/select,":"")+"\""+Path.GetFullPath(path)+"\"",UseShellExecute=false});
            return true;
        }catch{return false;}
    }
 }

 internal class SmallWindow: Window {
    protected DockPanel body;
    protected StackPanel Bottom;
    protected SmallWindow(Window host,string title,double w,double h){
        Owner=host;Theme.Setup(this,title+"  ·  解图",w,h,Math.Min(400,w),Math.Min(h,340));
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"Panel");ShowInTaskbar=false;
        body=new DockPanel{Margin=new Thickness(23,18,23,20)};Content=body;
        Bottom=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,15,0,0)};
        DockPanel.SetDock(Bottom,Dock.Bottom);body.Children.Add(Bottom);
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
    }
    protected Button AddAction(string label,bool primary,Action run) {
        var b=Theme.Button(label,primary?"Primary":"Button");b.Margin=new Thickness(8,0,0,0);b.MinWidth=85;
        b.Click+=(s,e)=>run();b.IsDefault=primary;Bottom.Children.Add(b);return b;
    }
    protected void AddScroll(UIElement element) {
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=element,Padding=new Thickness(0,0,10,0),Margin=new Thickness(0,0,-11,0)};
        body.Children.Add(scroll);
    }
    protected TextBlock Para(StackPanel p,string text,bool heading=false) {
        var b=Theme.Text(text,heading?"Ink":"Sub",heading?14:13,heading);
        b.Margin=heading?new Thickness(0,p.Children.Count==0?0:16,0,5):new Thickness(0,2,0,2);
        b.LineHeight=heading?23:22;p.Children.Add(b);return b;
    }
 }
 internal sealed class ParametersWindow:SmallWindow {
    readonly TextBox strength,rowNumber;
    readonly PasswordBox password;
    readonly ComboBox rounds;
    readonly TextBlock error;
    readonly Settings s;
    public ParametersWindow(Window owner, Settings options):base(owner,"参数与密钥",487,580){
       s=options;
       var p=new StackPanel();
       Para(p,"自动模式按这里填写的参数匹配各类图片。使用不同密钥的图片可分批处理。密钥只保留在当前会话。");
       TextBox Field(string label,string value,int len=48) {
           Para(p,label,true);
           var box=new TextBox{Text=value,MaxLength=len,VerticalContentAlignment=VerticalAlignment.Center};
           p.Children.Add(box);return box;
       }
       strength=Field("小番茄 / Gilbert 位移系数",s.Strength.ToString("R",CultureInfo.InvariantCulture));
       Para(p,"默认 1，允许大于 0 且不超过 2 的数。");
       rowNumber=Field("PicEncrypt 行、行列、逐行参数",s.RowNumber.ToString("R",CultureInfo.InvariantCulture));
       Para(p,"原应用默认 0.666。请填写 0 和 1 之间的小数。");
       Para(p,"分块、行像素、逐像素密钥",true);
       password=new PasswordBox{MaxLength=256,Padding=new Thickness(10,0,10,0),Height=35,
         Background=Theme.Brush("Panel"),Foreground=Theme.Brush("Ink"),CaretBrush=Theme.Brush("Accent"),VerticalContentAlignment=VerticalAlignment.Center,
         BorderBrush=Theme.Brush("SoftBorder"),Password=s.PixelKey};
       p.Children.Add(password);
       Para(p,"原应用默认值为 0.666。若制作时密钥为空，可清空此栏。");
       var a=new Grid{Margin=new Thickness(0,14,0,0)};
       rounds=new ComboBox{Width=108,HorizontalAlignment=HorizontalAlignment.Right};
       for(int i=1;i<=20;i++)rounds.Items.Add(i+" 次");rounds.SelectedIndex=s.SearchRounds-1;
       a.Children.Add(Theme.Text("自动识别的最大次数","Ink",13.5,true));a.Children.Add(rounds);p.Children.Add(a);
       error=Theme.Text("","Error",12.5);error.Margin=new Thickness(0,7,0,0);p.Children.Add(error);
       AddAction("填入默认值",false,()=>{strength.Text="1";rowNumber.Text="0.666";password.Password="0.666";rounds.SelectedIndex=19;error.Text="";});
       AddAction("取消",false,Close); AddAction("应用",true,Accept);
       AddScroll(p);
    }
    void Accept(){
       var next=s.Copy();
       if(!Double.TryParse(strength.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out next.Strength))next.Strength=-1;
       if(!Double.TryParse(rowNumber.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out next.RowNumber))next.RowNumber=-1;
       next.PixelKey=password.Password;next.SearchRounds=rounds.SelectedIndex+1;next.Mode=Method.Auto;
       try{next.Validate();}catch(Exception ex){error.Text=ex.Message;error.BringIntoView();return;}
       s.Strength=next.Strength;s.RowNumber=next.RowNumber;s.PixelKey=next.PixelKey;s.SearchRounds=next.SearchRounds;
       DialogResult=true;
    }
 }
 internal sealed class HelpWindow:SmallWindow {
    internal HelpWindow(Window owner):base(owner,"使用说明",610,690){
       var heading=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};
       heading.Children.Add(new Image{Source=Assets.Image("Mark.png"),Width=38,Height=38});
       var t=Theme.Text("解图","Ink",20,true);t.Margin=new Thickness(12,0,9,0);heading.Children.Add(t);
       heading.Children.Add(Theme.Text("1.1.0    /    Windows x64","Muted",12.5));DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);
       var p=new StackPanel();
       Para(p,"添加图片并开始",true);
       Para(p,"拖入本地文件或文件夹，点击“一键解混淆”。默认递归读取子文件夹，跳过重复路径、目录链接和已有的“解图结果”子目录。点击文件名预览，用 Ctrl 或 Shift 多选。可按状态筛选，筛选只改变显示范围。");
       Para(p,"同时处理的图片数量会按处理器、可用内存和图片尺寸调整。处理时显示平均速度，完成后显示用时。暂停时间不计入，速度包含跳过项。");
       Para(p,"自动识别支持哪些方式？",true);
       Para(p,"支持小番茄 / Gilbert、PicEncrypt 的 32 × 32 分块、行像素、逐像素、行、行列模式，以及逐行变体和 MixImage 分块。按画面特征检查两种方向和最多 20 次同类操作。1600 万像素以上的逐行或行列图，自动模式只检查常规 1 次。");
       Para(p,"若文件保留 AI-Image-Toolbox 的 AIPTPRM1 参数记录，优先读取方式、尺寸及相应参数，支持记录内的分块方案。仅处理可见图片，不提取附件。");
       Para(p,"自动识别会比较色块、线条的连续性和拼接痕迹。每种方式仅使用当前指定的参数，不猜测密钥。复杂纹理、极小图、重压缩、裁剪、缩放或多种方式混用都可能导致误判。请保留收到的原始文件并查看结果。");
       Para(p,"待确认、已跳过和失败",true);
       Para(p,"待确认时可以切换候选、拖动对比分隔线并采用结果。若没有候选，或已知原参数，请点“手动处理”。没有明显改善的图片会跳过，均不会自动写文件。失败项可单独重试。");
       Para(p,"手动指定",true);
       Para(p,"按原软件的方式、次数与参数还原。若原操作为“解混淆”，改用反向。手动模式会按所填设置直接另存，不能保证参数正确。多层处理请按原操作的逆序逐层导入结果。幻影坦克仅支持手动将透明图分别合成到黑底或白底。");
       Para(p,"文件与隐私",true);
       Para(p,"所有计算在这台电脑上完成，无需联网。缩略图只在内存中使用，清空队列会释放预览。密钥仅用于本次运行，程序不写处理历史。系统文件选择窗口已设置为不添加最近文档，资源管理器仍可能自行记录访问或生成缩略图。");
       Para(p,"默认保存在各原图旁的“解图结果”，示例图保存在系统图片目录下。指定统一目录时保留导入的子目录，重名自动编号。结果为 8 位通道 PNG，不复制 EXIF 等元数据。清空队列不会删除图片。");
       Para(p,"保存时会短暂写入 .part 文件，完成后改名，停止或出错时清理。在支持的本机磁盘上，进程中断时系统也会回收未完成的写入。突然断电或使用不兼容的存储设备时仍可能有残留。");
       Para(p,"支持单帧 PNG、JPEG、BMP、TIFF、GIF。WebP 需要系统解码器。上限为单图 4000 万像素、单边 65535、文件 256 MB。分块模式保留来源程序的补边，MixImage 未保留的边缘无法找回。通过 JPEG 丢失的细节无法无损恢复。");
       Para(p,"快捷键",true);
       Para(p,"Ctrl+O 添加图片，Ctrl+Shift+O 选择文件夹，Ctrl+Enter 开始。空格放大，Esc 关闭预览，Delete 从队列移除所选项，F1 查看帮助。");
       AddAction("开源许可",false,()=>new LicenseWindow(this).ShowDialog());AddAction("知道了",true,Close);AddScroll(p);
    }
 }
 internal sealed class LicenseWindow:SmallWindow {
    internal LicenseWindow(Window owner):base(owner,"开源许可",680,630) {
        var text=Theme.Text(Assets.Text("Notices.txt"),"Sub",12.5);text.LineHeight=20;
        AddAction("关闭",true,Close);AddScroll(text);
    }
 }
}
