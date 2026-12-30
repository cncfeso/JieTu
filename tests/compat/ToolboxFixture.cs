using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Text;
using System.Collections.Generic;
namespace QQImageSwitch {
    // Infrastructure stubs for compiling the upstream transform and record writer, not part of the app.
    public class Inspection{public static JavaScriptSerializer Json(){return new JavaScriptSerializer();}}
    public class Obfuscation {
       public class Record{public int Schema;public long ImageLength,Length;}
       public static int[] Curve(int w,int h,CancellationToken t)=>ReferenceCurve.Build(w,h,t);
    }
    class ToolboxFixture {
       static void Main(string[] args){
          Directory.CreateDirectory(args[1]);
          using(var b=new Bitmap(args[0])){
           for(int i=0;i<10;i++){
              var options=new ScrambleOptions{Width=b.Width,Height=b.Height,Algorithm=i<=2?0:i<=4?1:i==5?2:3,Variant=i==4?1:0,
                    Rounds=i==1?13:1,Strength=i==1?1.31:.85,Key="0.666",Seed="c8103af645dbe10900b42adfcb8a57f1",Block=i==6?8:i==7?16:32};
              string f=Path.Combine(args[1],"tool-"+i+".png");
              using(var result=ScrambleParameters.Transform(b,options,false,CancellationToken.None))
              using(var s=new FileStream(f,FileMode.Create,FileAccess.Write)){
                  result.Save(s,ImageFormat.Png);
                  if(i==9)options.Width+=1;
                  ScrambleParameters.Append(s,options);
                  if(i==2) {
                    long len=s.Position;byte[] spare=Encoding.ASCII.GetBytes("test-only");
                    s.Write(spare,0,spare.Length);
                    byte[] record=Encoding.UTF8.GetBytes(Inspection.Json().Serialize(new Obfuscation.Record{Schema=1,ImageLength=len,Length=spare.Length}));
                    s.Write(record,0,record.Length);s.Write(BitConverter.GetBytes(record.Length),0,4);s.Write(Encoding.ASCII.GetBytes("AIPTSCR1"),0,8);
                  }
              }
           }
          }
       }
    }
}
