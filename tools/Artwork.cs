using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;

class Artwork {
   static readonly Random rng=new Random(818);
   static double R()=>rng.NextDouble();
   static Color C(string x)=>ColorTranslator.FromHtml("#"+x);
   static GraphicsPath Round(float x,float y,float w,float h,float r) {
       float d=2*r;
       var p=new GraphicsPath();p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
       p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
   }
   static Bitmap MakeIcon(int n){
       var high=new Bitmap(512,512,PixelFormat.Format32bppArgb);
       using(var g=Graphics.FromImage(high)){
           g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(8,8);
           using(var bg=Round(1,1,62,62,15))using(var b=new LinearGradientBrush(new Point(0,0),new Point(40,64),C("18AE92"),C("007663")))g.FillPath(b,bg);
           using(var b=new SolidBrush(C("FFE4A1")))g.FillEllipse(b,39,12,12,12);
           using(var b=new SolidBrush(C("85EDCE")))g.FillPolygon(b,new[]{new PointF(20,49),new PointF(39,28),new PointF(55,49)});
           using(var b=new SolidBrush(C("FFFFFF"))) {
               var p=new GraphicsPath();p.AddLine(8,49,23,28);p.AddBezier(23,28,25,25,27,25,29,28);p.AddLine(29,28,46,49);p.CloseFigure();g.FillPath(b,p);
           }
           foreach(var v in new[]{new[]{10,16,7},new[]{19,9,6},new[]{12,26,4}})
               using(var p=Round(v[0],v[1],v[2],v[2],1.3f)) using(var b=new SolidBrush(C("BBFBE7")))g.FillPath(b,p);
       }
       var final=new Bitmap(n,n,PixelFormat.Format32bppArgb);
       using(var g=Graphics.FromImage(final)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;g.DrawImage(high,0,0,n,n);}
       high.Dispose();return final;
   }
   static void Icon(){
       var sizes=new[]{16,20,24,32,40,48,64,96,128,256};
       using(var s=File.Create("resources/jietu.ico"))using(var b=new BinaryWriter(s)){
          b.Write((short)0); b.Write((short)1); b.Write((short)sizes.Length);
          int offset=6+16*sizes.Length;var frames=new List<byte[]>();
          foreach(var size in sizes){
             using(var icon=MakeIcon(size))using(var outp=new MemoryStream()){
                icon.Save(outp,ImageFormat.Png);var bytes=outp.ToArray();
                if(size==128)File.WriteAllBytes("resources/Mark.png",bytes);
                b.Write((byte)size);b.Write((byte)size);b.Write((short)0);b.Write((short)1);b.Write((short)32);b.Write(bytes.Length);b.Write(offset);
                frames.Add(bytes);offset+=bytes.Length;
             }
          }
          foreach(var f in frames)b.Write(f);
       }
   }
   const int W=1152,H=832;
   static void Ridge(Graphics g,string top,string bottom,int floor,int amp,params int[] pts) {
       var line=Terrain(amp,pts); var poly=new List<PointF>();
       for(int x=0;x<W;x+=2)poly.Add(new PointF(x,line[x]));
       poly.Add(new PointF(W+4,line[W-1]));poly.Add(new PointF(W+4,floor));poly.Add(new PointF(-2,floor));
       using(var b=new LinearGradientBrush(new Point(0,(int)line.Min()-4),new Point(0,floor+5),C(top),C(bottom)))g.FillPolygon(b,poly.ToArray());
   }
   static float[] Terrain(int amp,int[] key){
       var line=new float[W];
       for(int x=0;x<W;x++){
           double t=(double)(key.Length-1)*x/W;int a=(int)t;line[x]=(float)(key[a]+(key[a+1]-key[a])*(t-a));
       }
       for(int cell=90;cell>0;cell/=2){
          double a=R()-.5,b=R()-.5;
          for(int x=0;x<W;x++){
              if(x%cell==0){a=b;b=R()-.5;}
              line[x]+=(float)((a+(b-a)*(x%cell)/(double)cell)*amp*Math.Pow(cell/90.0,.76));
          }
       }
       return line;
   }
   static void Trees(Graphics g,int count,float start,float end,float y1,float y2,float spread,float size,string hex){
       using(var b=new SolidBrush(C(hex))){
           for(int t=0;t<count;t++){
               float q=(float)R(),x=start+q*(end-start),y=y1+q*(y2-y1)+(float)(spread*(R()-.5));
               float h=(float)(size*(.2+R()*.8)*(1-.62*q));
               g.FillRectangle(b,x-h*.012f,y-h,h*.024f,h);
               for(int k=0;k<7;k++){
                   float u=h*(k+1)/8,w=h*(.047f+.019f*k),yy=y-h+u;
                   g.FillPolygon(b,new[]{new PointF(x,yy-h*.22f),new PointF(x-w,yy+h*.085f),new PointF(x+w,yy+h*.065f)});
               }
           }
       }
   }
   static void ArtworkPng(){
       using(var img=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
          using(var g=Graphics.FromImage(img)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            const int horizon=494;
            using(var sky=new LinearGradientBrush(new Point(0,-1),new Point(0,horizon+1),C("67B3C6"),C("FFF2CB"))){
               sky.InterpolationColors=new ColorBlend{Colors=new[]{C("73BCC8"),C("CAE1D4"),C("FFE4BB"),C("FFC590")},Positions=new[]{0f,.38f,.69f,1f}};
               g.FillRectangle(sky,0,0,W,horizon+1);
            }
            for(int i=0;i<46;i++){
               float x=(float)(R()*W),y=(float)(42+R()*260),a=(float)R()*150+60;
               using(var b=new SolidBrush(Color.FromArgb(48,C("FFF2D6"))))g.FillEllipse(b,x,y,a,(float)(R()*4+1.3));
            }
            using(var sun=new SolidBrush(C("FF9356")))g.FillEllipse(sun,747,106,166,166);
            using(var b=new SolidBrush(Color.FromArgb(145,C("FFF7E2")))) {
                g.FillEllipse(b,843,206,223,8);g.FillEllipse(b,730,232,87,5);
                g.FillEllipse(b,43,119,226,6);g.FillEllipse(b,115,106,176,5);
            }
            Ridge(g,"9FBCB5","EED7AE",horizon,44,324,307,199,248,161,220,263,246,315,296,357,305,261,229,224);
            Ridge(g,"5C9EA5","CADAC2",horizon,32,340,282,333,240,190,259,316,338,383,343,361,306,278,233,143,191);
            Ridge(g,"43838D","9EBDB0",horizon,36,219,267,280,341,336,362,401,415,434,413,390,366,313,333,253);
            Ridge(g,"1D6870","79A49B",horizon,23,268,296,348,365,409,439,459,475,483,448,449,421,384,372,314);
            Ridge(g,"115960","4F8B83",horizon,12,332,362,393,431,446,472,489,493,493,493,483,463,423,401,371);
            Trees(g,220,0,445,449,496,11,59,"2D746F");
            Trees(g,260,W,740,432,495,17,66,"236968");
            using(var water=new LinearGradientBrush(new Point(0,horizon-1),new Point(0,H+1),C("F3DCB0"),C("1A8486"))){
                water.InterpolationColors=new ColorBlend{Colors=new[]{C("FFE7BB"),C("91C8B8"),C("469F9E"),C("19767A")},Positions=new[]{0f,.22f,.54f,1f}};
                g.FillRectangle(water,0,horizon,W,H-horizon);
            }
            for(int i=0;i<2100;i++){
                float y=(float)R()*(H-horizon),x=(float)R()*W;
                bool shine=Math.Abs(x-805)<R()*(58+y*.41);
                Color color=shine?C("FFF1B5"):(R()<.5?C("DAEBCA"):C("1A7176"));
                using(var b=new SolidBrush(Color.FromArgb((int)(R()*(shine?160:40))+15,color)))
                g.FillRectangle(b,x,horizon+y,(float)(3+R()*(48+y*.05)),(float)(.6+R()*(shine?3.4:1.1)));
            }
            using(var b=new SolidBrush(C("123D43"))) {
                g.FillPolygon(b,new[]{new Point(625,649),new Point(764,642),new Point(731,667),new Point(647,665)});
                g.FillRectangle(b,702,486,4,164);
            }
            using(var b=new SolidBrush(C("FA6340")))g.FillPolygon(b,new[]{new Point(696,492),new Point(696,636),new Point(631,639)});
            using(var b=new SolidBrush(C("FFF0C9")))g.FillPolygon(b,new[]{new Point(712,528),new Point(761,632),new Point(712,634)});
            using(var b=new SolidBrush(C("DD5438")))g.FillPolygon(b,new[]{new Point(702,488),new Point(664,495),new Point(702,503)});
            for(int j=0;j<40;j++)using(var b=new SolidBrush(Color.FromArgb(112,j<7?C("0F4D50"):C("FF8551"))))g.FillRectangle(b,640+j+(float)R()*48,668+2*j,51-j,1.5f);
            using(var b=new SolidBrush(C("144851"))){
                g.FillPolygon(b,new[]{new Point(0,474),new Point(198,493),new Point(351,516),new Point(0,524)});
                g.FillPolygon(b,new[]{new Point(W,455),new Point(858,524),new Point(968,536),new Point(W,537)});
            }
            Trees(g,300,0,323,513,519,8,138,"144851");
            Trees(g,283,W,889,524,531,8,144,"144851");
            using(var b=new SolidBrush(C("0D3E45")))g.FillPolygon(b,new[]{new Point(0,614),new Point(227,717),new Point(444,771),new Point(542,832),new Point(0,832)});
            Trees(g,186,0,479,681,824,48,236,"0D3E45");
            Trees(g,134,0,359,755,841,34,231,"092F37");
            Trees(g,230,W,912,794,860,63,214,"103F42");
            Trees(g,94,W,978,862,867,47,195,"0B3237");
            using(var pen=new Pen(C("154754"),4.5f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
              foreach(int[] t in new[]{new[]{504,104,18},new[]{556,132,13},new[]{590,94,12},new[]{630,110,8}}) {
                int x=t[0],y=t[1],r=t[2];
                g.DrawBezier(pen,x-r,y-r*.32f,x-r*.5f,y-r*.41f,x-r*.25f,y-r*.18f,x,y+r*.22f);
                g.DrawBezier(pen,x,y+r*.22f,x+r*.22f,y-r*.2f,x+r*.5f,y-r*.48f,x+r,y-r*.55f);
              }
            }
          }
          var data=img.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
          var bytes=new byte[W*H*4];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
          for(int i=0;i<bytes.Length;i+=4) {
            int z=(int)((R()+R()-1)*8);
            for(int j=0;j<3;j++)bytes[i+j]=(byte)Math.Max(0,Math.Min(255,bytes[i+j]+z));
          }
          Marshal.Copy(bytes,0,data.Scan0,bytes.Length);img.UnlockBits(data);
          img.Save("resources/Landscape.png",ImageFormat.Png);
       }
   }
   public static void Main(){Icon();ArtworkPng();}
}
