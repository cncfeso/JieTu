using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Reflection;
namespace Jietu {
 internal static class Theme {
    public static bool Dark;
    public static readonly FontFamily Typeface=new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");
    public static readonly FontFamily Chinese=new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    static readonly string[] palette={
        "Canvas F4F6F6 111716","Panel FFFFFF 1B2221","PanelAlt F8FAFA 202927","Raised FFFFFF 25302E","Ink 192825 EDF5F3","Sub 485B57 B8C8C4","Muted 647571 9CAFAB",
        "Edge DDE5E3 35413F","Dash B5CEC7 405F58","Divider E7ECEB 303A39","Accent 06785F 52D8B6","CTA 087D64 168569","AccentHover 066953 119A7B",
        "AccentDown 035442 08664E","OnAccent FFFFFF FFFFFF","Selection E1F4ED 193E33","Highlight F0F8F5 213A34",
        "Hover EEF3F1 2C3936","Pressed E1EAE7 364641","Segment EEF2F1 111918","Track E3E9E6 364744","Dot BCD5CC 36544B",
        "OffBtn E5EDEA 293B35","OffLabel 6B837C 8BA29C","Warning 96590B F2BD73","WarnBg FFF3DB 432F19","Error B53A36 FF968F",
        "ErrBg FFEDEA 472723","Info 365B97 99BDF7","InfoBg EAF2FF 25354A","Preview EFF3F2 121917","PreviewLine DFE7E4 1E2A27",
        "Shadow 162922 000000","SoftBorder CBDBD6 455550","HelpBg F5F8F7 17201E","Scroll B9C7C2 52645F","TagBg E8F6F1 193C33"
    };
    public static void Apply(bool dark) {
        Dark=dark;
        foreach(string p in palette){
            var a=p.Split(' ');
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+a[dark?2:1]));brush.Freeze();
            Application.Current.Resources[a[0]]=brush;
        }
    }
    public static object Xaml(string name) {
        using(var s=Assets.Open(name))return XamlReader.Load(s);
    }
    public static void Init(){
        Apply(false);
        Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)Xaml("Styles.xaml"));
    }
    public static Brush Brush(string name)=>(Brush)Application.Current.FindResource(name);
    public static Style Style(string name)=>(Style)Application.Current.FindResource(name);
    public static Geometry Geo(string name)=>(Geometry)Application.Current.FindResource(name);
    public static void Setup(Window w,string title,double width,double height,double minWidth,double minHeight) {
        w.Title=title;w.FontFamily=Chinese;w.FontSize=14;
        w.SetResourceReference(Control.ForegroundProperty,"Ink");
        w.SetResourceReference(Control.BackgroundProperty,"Canvas");
        w.UseLayoutRounding=true;
        w.SnapsToDevicePixels=true;
        w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        w.Icon=Assets.Image("Mark.png");
        TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
        var work=SystemParameters.WorkArea;
        w.Width=Math.Min(width,Math.Max(480,work.Width-28));
        w.Height=Math.Min(height,Math.Max(400,work.Height-22));
        w.MinWidth=Math.Min(w.Width,minWidth);w.MinHeight=Math.Min(w.Height,minHeight);
    }
    public static System.Windows.Shapes.Path Symbol(string key,int size=17) {
        return new System.Windows.Shapes.Path{Style=Style("Symbol"),Data=Geo(key),Width=size,Height=size};
    }
    public static Button Button(string label,string style,string icon=null) {
        var b=new Button{Style=Style(style)};
        if(icon==null)b.Content=label;
        else{
            var p=new StackPanel{Orientation=Orientation.Horizontal};
            var symbol=Symbol(icon,16);symbol.Margin=new Thickness(0,0,7,0);
            p.Children.Add(symbol);p.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
            b.Content=p;
        }
        return b;
    }
    public static TextBlock Text(string text,string brush="Ink",double size=14,bool bold=false) {
        var b=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
        b.SetResourceReference(TextBlock.ForegroundProperty,brush);
        return b;
    }
 }
}
