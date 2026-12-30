using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Threading;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
namespace Jietu {
 internal static partial class Check {
   static partial void ExtraUi(string[] args,Application app);
   static partial void Gui(string[] args) {
      try{
       var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Theme.Init();
       if(args.Length>0&&args[0]=="layout"){
          var root=(Grid)Theme.Xaml("Shell.xaml");
          var w=new Window();Theme.Setup(w,"Test",1140,760,880,630);
          w.Content=root;w.WindowStyle=WindowStyle.None;
          ((Image)root.FindName("Logo")).Source=Assets.Image("Mark.png");
          ((Border)root.FindName("BeforeCard")).Background=new ImageBrush(PictureIO.Preview(PictureIO.Load(PictureIO.DemoUri),400)){Stretch=Stretch.UniformToFill};
          ((Border)root.FindName("AfterCard")).Background=new ImageBrush(Assets.Image("Landscape.png")){Stretch=Stretch.UniformToFill};
          SaveRender(root,args[1],1140,760);
          w.Close();
       }else ExtraUi(args,app);
      }catch(Exception e){
        while(e!=null){Console.WriteLine(e.GetType()+" : "+e.Message+"\n"+e.StackTrace);e=e.InnerException;}
        fails++;
      }
   }
   static void SaveRender(FrameworkElement root,string path,int w=0,int h=0,double scale=1) {
      if(w==0)w=(int)root.ActualWidth;if(h==0)h=(int)root.ActualHeight;
      var size=new Size(w,h);root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
      var target=new RenderTargetBitmap((int)(w*scale),(int)(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
      target.Render(root);
      var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      using(var s=File.Create(path))enc.Save(s);
   }
 }
}
