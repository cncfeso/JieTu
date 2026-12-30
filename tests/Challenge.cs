using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;

namespace Jietu {
 internal static partial class Check {
   // Procedural, reproducible fixtures. The case list is shared by all compared builds.
   static int Tone(double f)=>Math.Max(0,Math.Min(255,(int)Math.Round(f)));
   static int Colour(double r,double g,double b,int a=255)=>(a<<24)|(Tone(r)<<16)|(Tone(g)<<8)|Tone(b);
   static Pic Pattern(int style,int w,int h,int seed) {
      var rng=new Random(seed);
      var data=new int[w*h];
      double phase=rng.NextDouble()*6.28;
      for(int y=0;y<h;y++)for(int x=0;x<w;x++){
         double u=x/(double)w,v=y/(double)h;
         double dx=u-.43,dy=v-.56,d=Math.Sqrt(dx*dx+dy*dy);
         double r=Math.Sin(12*u+Math.Cos(v*7+phase)*3+phase),s=Math.Cos(17*v+Math.Sin(u*12)+phase);
         double n=(rng.NextDouble()+rng.NextDouble()+rng.NextDouble()-1.5)*2;
         int z;
         switch(style) {
             case 0: z=Colour(110+60*r,125+50*s,120+70*r*s);break;
             case 1: z=Colour(139+6*r+n*2,137+4*s+n*2,157+7*d+n*2);break;
             case 2: z=Colour(25+165*v+5*n,20+35*r+104*v+5*n,80+135*u+6*n);break;
             case 3: z=(x%58<44&&y%31<18&&x>13&&u<.82&&v<.77)?Colour(27,51,62):Colour(251,250,242);break;
             case 4: z=(Math.Abs(d-.11)<.009||Math.Abs(d-.17)<.002)?Colour(13,70,73):Colour(255,255,255);break;
             case 5: z=d<.23?Colour(116+68*r,96+77*s,88,(int)Math.Min(255,(.23-d)*2500)):0;break;
             case 6: z=Colour(33+186*v+8*r,84+118*v+4*r,130+98*v+4*s);break;
             case 7: z=Colour(33+186*u+8*r,84+118*u+4*r,130+98*u+4*s);break;
             case 8: z=Colour(100+26*r+30*n,110+36*s+30*n,119+28*r+30*n);break;
             case 9: z=(d<.25&&Math.Sin(14*u+phase)>.07)?Colour(25,80,92):Colour(245,170,60);break;
             case 10:z=Colour(12+9*r+n*3,15+7*s+n*3,27+9*r*s+n*3);break;
             case 11:z=Colour(59+30*r+54*n,100+38*s+54*n,101+24*r+54*n);break;
             case 12:z=(x%19<2||y%20<2)?Colour(16,60,80):Colour(243,240,224);break;
             case 13:z=Math.Abs(v-.5-.15*Math.Sin(10*u+phase))<.01?Colour(202,70,35):Colour(245,245,245);break;
             case 14:z=(x/8+y/8)%2==1?Colour(240,240,241):Colour(35,35,37);break;
             case 15:z=Colour(85+110*v+21*n,120+57*Math.Cos(7*u+11*v)+21*n,104+83*r+21*n);break;
             case 16:z=Colour(rng.Next(256),rng.Next(256),rng.Next(256));break;
             case 17:z=(x+y)%3==1?Colour(0,0,0):Colour(255,255,255);break;
             case 18:z=(y%4<2)?Colour(130+100*r,110+43*s,96):Colour(12,25,27);break;
             case 19:z=Colour(180+(int)(x/5)%2*60,192+(int)(y/7)%2*59,210);break;
             case 20:z=Colour(x%3==0?240:20,x%3==1?240:20,x%3==2?240:20);break;
             case 21:z=y==h/2?Colour(50,30,90):Colour(253,252,250);break;
             case 22:z=(u<.25&&v<.35)?Colour(23,20,24,255):0;break;
             default:z=Colour(120+108*Math.Sin((x+y)*.41),105+88*Math.Sin(y*.92),61+40*s);break;
         }
         data[y*w+x]=z;
      }
      return new Pic(w,h,data);
   }
   static void Cases(string folder,int seed) {
      folder=Path.GetFullPath(folder);Directory.CreateDirectory(folder);
      var rnd=new Random(seed);
      var list=new List<string>();
      var modes=new[]{Method.Gilbert,Method.Block,Method.RowPixel,Method.PerPixel,Method.PicRow,Method.PicBoth,Method.MixImage,Method.RollingRow};
      string file(int i,string tag,string suffix=".png")=>Path.Combine(folder,i.ToString("D2")+"_"+tag+suffix);
      void row(string kind,string path,string truth,Method mode=Method.Auto,int n=0){
         list.Add(string.Join("\t",kind,Path.GetFileName(path),Path.GetFileName(truth),(int)mode,n));
      }
      for(int i=0;i<24;i++){
         int w=32*rnd.Next(5,12),h=32*rnd.Next(4,10);
         Pic raw=Pattern(i,w,h,seed+i);
         string truth=file(i,"normal");Write(raw,truth);row("original",truth,truth);
         if(i>=16)continue;
         int q=0;
         foreach(var mode in modes){
            bool inverse=rnd.Next(4)==0;
            int n=new[]{1,1,2,5,10,20}[(q++ +i+seed)%6];
            if((mode==Method.MixImage||mode==Method.Block)&&n==20)n=4;
            var opt=new Settings{Mode=mode,Times=n,Forward=!inverse};
            string tag=((int)mode).ToString("D2")+"_"+(inverse?"R":"F")+n;
            var distorted=Transform.Apply(raw,opt,new WorkControl());
            var png=file(i,tag);
            Write(distorted,png);row("lossless",png,truth,mode,inverse?-n:n);
            if(i!=5){
              string jpg=file(i,tag,".jpg");Write(distorted,jpg,seed%2==0?78:62);
              row("jpeg",jpg,truth,mode,inverse?-n:n);
            }
            if(mode==Method.Gilbert||mode==Method.PicBoth||mode==Method.PerPixel||mode==Method.Block){
                string wrong=file(i,tag+"-other");
                var alt=opt.Copy();alt.Strength=.812;alt.RowNumber=.373;alt.PixelKey="other-setting";
                Write(Transform.Apply(raw,alt,new WorkControl()),wrong);row("other",wrong,truth);
            }
            if(mode==Method.Gilbert||mode==Method.Block||mode==Method.PerPixel){
                string damaged=file(i,tag+"-resized");
                Write(Scale(distorted,w*7/9,h*7/9),damaged);row("scaled",damaged,truth);
            }
         }
      }
      File.WriteAllLines(Path.Combine(folder,"cases.tsv"),list,Encoding.UTF8);
      Console.WriteLine("Generated "+list.Count+" trials using seed "+seed);
   }
   static bool SameArea(Pic original,Pic restored,Method mode) {
       if(restored==null||original.W!=restored.W||original.H!=restored.H)return false;
       int w=original.W,h=original.H;
       if(mode==Method.MixImage){int t=(w+h)/50;w=w/t*t;h=h/t*t;}
       for(int y=0;y<h;y++)for(int x=0;x<w;x++){
           int p=y*original.W+x;if(original.Data[p]!=restored.Data[p])return false;
       }
       return true;
   }
   static void Controls(string folder,string origin,int seed) {
      Directory.CreateDirectory(folder);
      var list=new List<string>();var rng=new Random(seed);
      void add(string kind,int id,Pic raw,int level=0){
         string name=$"{kind}-{id:D3}"+(level==0?".png":".jpg");
         Write(raw,Path.Combine(folder,name),level);
         list.Add(string.Join("\t",kind,name,name,0,0));
      }
      int index=0;
      foreach(var path in Directory.GetFiles(origin,"*.png").OrderBy(p=>p)){
         var raw=PictureIO.Load(path);
         int w=Math.Min(490,raw.W),h=Math.Min(440,raw.H);
         if(w<40||h<40)continue;
         if(w!=raw.W||h!=raw.H)raw=Scale(raw,w,h);
         var ctl=new WorkControl();
         foreach(int sign in new[]{1,-1}){
            int quality=rng.Next(55,95);
            var cfg=new Settings{Mode=Method.Gilbert,Forward=sign>0,Times=rng.Next(1,21)};
            var input=Transform.Apply(raw,cfg,ctl);
            double scale=.55+rng.NextDouble()*.38;
            var smaller=Scale(input,(int)(w*scale),(int)(h*scale));
            add("scaled",index,smaller);add("scaled_jpg",index,smaller,quality);
            var pixels=new int[(w-3)*(h-1)];
            for(int y=0;y<h-1;y++)Array.Copy(input.Data,(y+1)*w+1,pixels,y*(w-3),w-3);
            var cropped=new Pic(w-3,h-1,pixels);
            add("cropped",index,cropped);add("cropped_jpg",index,cropped,quality);
            cfg.Strength=1.273;
            var mismatch=Transform.Apply(raw,cfg,ctl);
            add("other",index,mismatch);add("other_jpg",index,mismatch,quality);
            add("original",index,raw,quality);index++;
         }
      }
      for(int i=0;i<24;i++){
         var raw=Pattern(i,32*rng.Next(4,11),32*rng.Next(4,10),seed+i);
         add("pattern",i,raw);add("pattern_jpg",i,raw,80);
      }
      File.WriteAllLines(Path.Combine(folder,"cases.tsv"),list,Encoding.UTF8);
      Console.WriteLine("Generated "+list.Count+" negative controls.");
   }
   static void Evaluate(string folder,string path) {
      var rows=new List<string>();
      using(var writer=new StreamWriter(path,false,Encoding.UTF8)){
         writer.WriteLine("kind\tfile\texpect\tn\tresult\tbest\ttimes\tgain\tspread\traw\tnear\tmed\tfar\tvalue\tnewNear\tnewMed\tnewFar\tsecond\tbias\tms\tnote");
         foreach(string line in File.ReadLines(Path.Combine(folder,"cases.tsv"))){
            string[] f=line.Split('\t');var p=PictureIO.Load(Path.Combine(folder,f[1]));var method=(Method)int.Parse(f[3]);int n=int.Parse(f[4]);
            var sw=Stopwatch.StartNew();var t=new Recognition(p,new Settings(),new WorkControl()).Run();sw.Stop();
            var a=t.Candidates.FirstOrDefault();
            bool correct=method!=Method.Auto&&a!=null&&a.Plan.Mode==method&&a.Plan.Times==Math.Abs(n)&&a.Plan.Forward==(n<0);
            string status=t.Decision==Verdict.Review?"review":"skip";
            if(t.Decision==Verdict.Restore){
               if(f[0]=="lossless")correct=SameArea(PictureIO.Load(Path.Combine(folder,f[2])),t.Result,method);
               status=correct?"correct":"wrong";
            }
            rows.Add(f[0]+" "+status);
            writer.WriteLine($"{f[0]}\t{f[1]}\t{method}\t{n}\t{status}\t{a?.Plan.Mode}\t{(a?.Plan.Forward==true?-1:1)*a?.Plan.Times}\t{t.Improvement:f4}\t{t.Spread:f4}\t{t.Original.Value:f4}\t{t.Original.Near:f4}\t{t.Original.Medium:f4}\t{t.Original.Far:f4}\t{a?.Value:f4}\t{a?.Near:f4}\t{a?.Medium:f4}\t{a?.Far:f4}\t{t.Candidates.Skip(1).FirstOrDefault()?.Value:f4}\t{t.GridBias:f4}\t{sw.ElapsedMilliseconds}\t{t.Reason}");
         }
      }
      foreach(var group in rows.GroupBy(r=>r).OrderBy(g=>g.Key))Console.WriteLine($"{group.Key} {group.Count()}");
   }
 }
}
