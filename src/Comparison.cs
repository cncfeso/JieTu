using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;

namespace Jietu {
 internal sealed class ImagePair : FrameworkElement {
    internal BitmapSource Before{get;private set;}
    internal BitmapSource After{get;private set;}
    internal int Mode=1;
    internal double Divider=.42;
    internal bool CanZoom;
    internal double Zoom=1;
    double panX,panY;
    bool drag,move;
    Point prev;
    Rect bounds;
    static DrawingBrush lightCheck,darkCheck;
    static DrawingBrush Checker {
        get {
            var cached=Theme.Dark?darkCheck:lightCheck;
            if(cached!=null)return cached;
            var brush=new DrawingBrush(new GeometryDrawing(Theme.Brush("PreviewLine"),null,Geometry.Parse("M0 0H10V10H0Z M10 10H20V20H10Z"))){
               ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,20,20),
               ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,20,20),TileMode=TileMode.Tile};
            brush.Freeze();
            if(Theme.Dark)darkCheck=brush;else lightCheck=brush;
            return brush;
        }
    }
    public event Action Expanded,ViewChanged;
    static readonly Brush line=Brushes.WhiteSmoke;
    static readonly Brush handle=Solid(249,248,251,250);
    static readonly Brush Ink=Solid(255,13,76,63);
    static readonly Brush Back=Solid(180,18,29,27);
    static Brush Solid(byte a,byte r,byte g,byte b){
        var bsh=new SolidColorBrush(Color.FromArgb(a,r,g,b));bsh.Freeze();return bsh;
    }
    public ImagePair(){
        Focusable=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        System.Windows.Automation.AutomationProperties.SetName(this,"图片对比预览");
        ClipToBounds=true;SnapsToDevicePixels=true;
    }
    public void Put(BitmapSource before,BitmapSource after){
        Before=before;After=after;Zoom=1;panX=panY=0;InvalidateVisual();ViewChanged?.Invoke();
    }
    public void ShowMode(int n){Mode=n;InvalidateVisual();}
    double Fit {
        get {
           var b=Before??After;
           if(b==null||ActualWidth<1||ActualHeight<1)return 1;
           return Math.Min(ActualWidth/b.PixelWidth,ActualHeight/b.PixelHeight);
        }
    }
    double Scale=>PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11??1;
    internal double Fraction=>Zoom*Fit*Scale;
    internal void Reset(){panX=panY=0;Zoom=1;InvalidateVisual();ViewChanged?.Invoke();}
    internal void PixelSize(){panX=panY=0;Zoom=Math.Max(.05,Math.Min(256,1/(Fit*Scale)));InvalidateVisual();ViewChanged?.Invoke();}
    internal void Enlarge(double ratio,Point? focus=null){
        if(Before==null||!CanZoom)return;
        var center=focus??new Point(ActualWidth/2,ActualHeight/2);
        double z=Math.Max(.25,Math.Min(256,Zoom*ratio));
        panX=(panX+ActualWidth/2-center.X)*z/Zoom-ActualWidth/2+center.X;
        panY=(panY+ActualHeight/2-center.Y)*z/Zoom-ActualHeight/2+center.Y;
        Zoom=z;InvalidateVisual();ViewChanged?.Invoke();
    }
    protected override void OnRenderSizeChanged(SizeChangedInfo e){base.OnRenderSizeChanged(e);ViewChanged?.Invoke();}
    double SplitX=>Math.Min(ActualWidth-3,Math.Max(3,Math.Max(bounds.Left,0)+Divider*(Math.Min(ActualWidth,bounds.Right)-Math.Max(0,bounds.Left))));
    bool Comparing=>Mode==1&&After!=null&&Before!=null;
    void Label(DrawingContext c,string s,double x,double y) {
        var ft=new FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,new Typeface(Theme.Chinese,FontStyles.Normal,FontWeights.Medium,FontStretches.Normal),12,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        c.DrawRoundedRectangle(Back,null,new Rect(x,y,ft.Width+16,23),5,5);
        c.DrawText(ft,new Point(x+8,y+.5*(23-ft.Height)));
    }
    protected override void OnRender(DrawingContext dc) {
        base.OnRender(dc);bounds=Rect.Empty;
        double cw=ActualWidth,ch=ActualHeight;
        if(cw<1||ch<1)return;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,cw,ch));
        var source=Before??After;if(source==null)return;
        double w=source.PixelWidth*Fit*Zoom,h=source.PixelHeight*Fit*Zoom;
        double mx=Math.Max(0,(w-cw)*.5),my=Math.Max(0,(h-ch)*.5);
        panX=Math.Max(-mx,Math.Min(mx,panX));panY=Math.Max(-my,Math.Min(my,panY));
        double x=(cw-w)/2+panX,y=(ch-h)/2+panY;
        bounds=new Rect(x,y,w,h);
        dc.DrawRectangle(Checker,null,bounds);
        double l=Math.Max(x,0),r=Math.Min(cw,bounds.Right),t=Math.Max(y,0),b=Math.Min(ch,bounds.Bottom),split=SplitX;
        if(!Comparing||r-l<6){dc.DrawImage(Mode!=0&&After!=null?After:source,bounds);return;}
        dc.PushClip(new RectangleGeometry(new Rect(l,t,Math.Max(0,split-l),b-t)));
        dc.DrawImage(Before,bounds);dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(split,t,Math.Max(0,r-split),b-t)));
        dc.DrawImage(After,bounds);dc.Pop();
        dc.DrawRectangle(line,null,new Rect(split-1,t,2,b-t));
        double cy=(b+t)/2;
        dc.DrawEllipse(Back,null,new Point(split,cy+1),15,15);
        dc.DrawEllipse(handle,null,new Point(split,cy),14,14);
        var pen=new Pen(Ink,1.5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        foreach(int d in new[]{-1,1}){
           dc.DrawLine(pen,new Point(split+d*3.5,cy-3),new Point(split+d*6.5,cy));
           dc.DrawLine(pen,new Point(split+d*6.5,cy),new Point(split+d*3.5,cy+3));
        }
        if(split-l>61 && b-t>70)Label(dc,"原图",l+9,b-32);
        if(r-split>61&&b-t>70)Label(dc,"结果",r-49,b-32);
    }
    void Slide(double x){
        double l=Math.Max(bounds.Left,0),r=Math.Min(ActualWidth,bounds.Right);
        if(r-l>1){Divider=Math.Max(.015,Math.Min(.985,(x-l)/(r-l)));InvalidateVisual();}
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        if(Before==null||bounds.IsEmpty)return;
        Focus();prev=e.GetPosition(this);
        if(e.ClickCount>1){if(CanZoom){if(Math.Abs(Zoom-1)<.01)Enlarge(2,prev);else Reset();}else Expanded?.Invoke();return;}
        drag=Comparing&&(!CanZoom||Zoom<=1||Math.Abs(prev.X-SplitX)<=20);
        move=CanZoom&&!drag;
        if(drag||move){CaptureMouse();e.Handled=true;}
        if(drag)Slide(prev.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        var p=e.GetPosition(this);
        if(drag)Slide(p.X);
        if(move){panX+=p.X-prev.X;panY+=p.Y-prev.Y;InvalidateVisual();}
        prev=p;
        Cursor=Comparing&&!bounds.IsEmpty&&(!CanZoom||Zoom<=1||Math.Abs(p.X-SplitX)<=20)?Cursors.SizeWE:CanZoom?Cursors.Hand:Cursors.Arrow;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        move=drag=false;ReleaseMouseCapture();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){move=drag=false;base.OnLostMouseCapture(e);}
    protected override void OnMouseWheel(MouseWheelEventArgs e){if(CanZoom){Enlarge(e.Delta>0?1.24:1/1.24,e.GetPosition(this));e.Handled=true;}}
    protected override void OnKeyDown(KeyEventArgs e){
        if(Comparing&&(e.Key==Key.Left||e.Key==Key.Right)){Divider=Math.Max(.01,Math.Min(.99,Divider+(e.Key==Key.Left?-.05:.05)));InvalidateVisual();e.Handled=true;}
        if(e.Key==Key.Add||e.Key==Key.OemPlus)Enlarge(1.25);
        if(e.Key==Key.Subtract||e.Key==Key.OemMinus)Enlarge(.8);
    }
 }

 internal sealed class Viewer : Window {
    readonly ImagePair view;
    internal Viewer(Window owner,string title,BitmapSource before,BitmapSource after,int mode){
        Owner=owner;Theme.Setup(this,title+"  ·  解图",1150,820,660,430);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var main=new DockPanel{Margin=new Thickness(14)};
        var row=new Grid{Margin=new Thickness(0,0,0,12)};
        var left=new StackPanel{Orientation=Orientation.Horizontal};
        var right=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        row.Children.Add(left);row.Children.Add(right);DockPanel.SetDock(row,Dock.Top);main.Children.Add(row);
        var percent=Theme.Text("100%","Sub",13);
        percent.Margin=new Thickness(12,0,12,0);percent.MinWidth=46;percent.TextAlignment=TextAlignment.Center;
        view=new ImagePair{CanZoom=true,Mode=mode};view.Put(before,after);view.ViewChanged+=()=>percent.Text=(view.Fraction*100).ToString("0.#")+"%";
        var border=new Border{Background=Theme.Brush("Preview"),BorderBrush=Theme.Brush("Edge"),BorderThickness=new Thickness(1),Child=view};
        string[] labels={"原图","对比","结果"};
        if(after!=null) {
            for(int i=0;i<labels.Length;i++){
                int n=i;var b=new RadioButton{GroupName="LargeViewMode",Style=Theme.Style("SegmentItem"),Content=labels[i],IsChecked=i==mode};
                b.Checked+=(s,e)=>view.ShowMode(n);left.Children.Add(b);
            }
        } else left.Children.Add(Theme.Text("原图","Sub"));
        void Tool(string s,Action fn,string name){
            var b=Theme.Button(s,"Button");b.Margin=new Thickness(4,0,0,0);b.Height=33;b.Padding=new Thickness(11,0,11,0);b.ToolTip=name;
            b.Click+=(o,e)=>fn();right.Children.Add(b);
        }
        Tool("−",()=>view.Enlarge(.8),"缩小");right.Children.Add(percent);Tool("+",()=>view.Enlarge(1.25),"放大");
        Tool("适应窗口",view.Reset,"适应窗口");Tool("100%",view.PixelSize,"以实际像素显示");
        var hint=Theme.Text(after==null?"滚轮缩放    拖动画面平移    Esc 返回":"拖动分隔线对比    滚轮缩放    放大后拖动画面平移    Esc 返回","Muted",12);
        hint.HorizontalAlignment=HorizontalAlignment.Center;hint.Margin=new Thickness(0,12,0,0);
        DockPanel.SetDock(hint,Dock.Bottom);main.Children.Add(hint);main.Children.Add(border);Content=main;
        Loaded+=(s,e)=>view.Focus();
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape||e.Key==Key.Space){Close();e.Handled=true;}};
    }
 }
}
