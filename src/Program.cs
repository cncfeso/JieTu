using System;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
[assembly:AssemblyTitle("解图")]
[assembly:AssemblyProduct("解图")]
[assembly:AssemblyDescription("本地图片批量解混淆工具")]
[assembly:AssemblyCompany("解图")]
[assembly:AssemblyVersion("1.1.0.0")]
[assembly:AssemblyFileVersion("1.1.0.0")]
[assembly:TargetFramework(".NETFramework,Version=v4.7.2")]
[assembly:ComVisible(false)]

namespace Jietu {
 internal static class Program {
    [STAThread]
    public static int Main(string[] args){
       try {
          var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
          Theme.Init();
          var shell=new Shell(args);
          app.MainWindow=shell;
          app.DispatcherUnhandledException+=(s,e)=>{
              e.Handled=true;
              MessageBox.Show("操作未完成。"+PictureIO.Problem(e.Exception)+"\n"+e.Exception.GetType().Name,
                       "解图",MessageBoxButton.OK,MessageBoxImage.Warning);
          };
          return app.Run(shell);
       } catch(Exception ex){
          MessageBox.Show("程序未能启动。\n"+ex.GetBaseException().Message,"解图",MessageBoxButton.OK,MessageBoxImage.Error);
          return 1;
       }
    }
 }
}
