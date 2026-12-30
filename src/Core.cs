// 解图 | pixels are unassociated sRGB BGRA32 in native byte order.
// See resources/Notices.txt for interoperability references and license terms.
using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Jietu {
 internal enum Method { Auto, Gilbert, Block, RowPixel, PerPixel, PicRow, PicBoth, MixImage, Black, White, RollingRow, TaggedTiles }

 internal sealed class Pic {
    public readonly int W,H;
    public readonly int[] Data;
    public readonly bool IsJpeg;
    public Pic(int w,int h,int[] pixels):this(w,h,pixels,false){}
    public Pic(int w,int h,int[] pixels,bool isJpeg) {
        Guard(w,h);
        if(pixels==null || pixels.Length!=w*h) throw new ArgumentException("图像数据不完整");
        W=w;H=h;Data=pixels;IsJpeg=isJpeg;
    }
    public static void Guard(int w,int h) {
        if(w<1||h<1||w>65535||h>65535||(long)w*h>40000000)
            throw new InvalidDataException("单图上限 4000 万像素，单边不超过 65535 像素");
    }
 }

 internal sealed class Settings {
    public Method Mode = Method.Auto;
    public int Times = 1;
    public int SearchRounds = 20;
    public bool Forward,IncludeChildren=true;
    public string PixelKey = "0.666";
    public double RowNumber = .666, Strength = 1.0;
    public string Folder;
    public static int Parallelism=>Math.Min(8,Math.Max(1,Environment.ProcessorCount/2));
    public int Workers=Parallelism;
    internal string EmbeddedSeed;
    internal int EmbeddedTile;
    public Settings Copy(){return (Settings)MemberwiseClone();}
    public static bool Matte(Method m) { return m==Method.Black||m==Method.White; }
    public static string Label(Method m) {
        switch(m) {
          case Method.Gilbert:return "小番茄 · Gilbert";
          case Method.Block:return "分块 · 32 × 32";
          case Method.RowPixel:return "行像素";
          case Method.PerPixel:return "逐像素";
          case Method.PicRow:return "PicEncrypt 行";
          case Method.PicBoth:return "PicEncrypt 行列";
          case Method.RollingRow:return "PicEncrypt 逐行";
          case Method.MixImage:return "MixImage 分块";
          case Method.TaggedTiles:return "Toolbox 分块";
          case Method.Black:return "幻影坦克 · 黑底";
          case Method.White:return "幻影坦克 · 白底";
          default:return "自动识别";
        }
    }
    public string Description {
        get {
           if (Matte(Mode) || Mode==Method.Auto) return Label(Mode);
           return Label(Mode)+(Forward?" · 反向":"")+(Times>1?" × "+Times:"");
        }
    }
    public void Validate() {
        if(!Enum.IsDefined(typeof(Method),Mode))throw new InvalidDataException("请选择一种处理方式");
        if(Times<1||Times>20||SearchRounds<1||SearchRounds>20) throw new InvalidDataException("次数需在 1 到 20 之间");
        if((Mode==Method.Auto||Mode==Method.Gilbert)&&!(Strength>0&&Strength<=2))throw new InvalidDataException("位移系数应大于 0 且不超过 2");
        if((Mode==Method.Auto||Mode==Method.PicRow||Mode==Method.PicBoth||Mode==Method.RollingRow)&&!(RowNumber>0&&RowNumber<1))throw new InvalidDataException("行列参数应大于 0 且小于 1");
        if(PixelKey==null || PixelKey.Length>256)throw new InvalidDataException("像素密钥最多 256 个字符");
    }
 }
 internal sealed class WorkControl {
     readonly CancellationToken token;
     readonly ManualResetEventSlim pause;
     internal BatchResources Resources {get;private set;}
     public WorkControl(CancellationToken token=default(CancellationToken),ManualResetEventSlim pause=null){this.token=token;this.pause=pause;}
     internal WorkControl ForBatch()=>new WorkControl(token,pause){Resources=new BatchResources()};
     internal int[] Layout(MapKind kind,int w,int h,int count,Func<int[]> create){
        Tick();
        return Resources==null?create():Resources.Get(kind,w,h,count,create);
     }
     public void Tick(){
        token.ThrowIfCancellationRequested();
        if(pause!=null&&!pause.IsSet)pause.Wait(token);
     }
 }

 // Generalized Hilbert curve, based on the Gilbert algorithm by Jakub Červený.
 // Copyright (c) 2018, Jakub Červený, BSD-2-Clause, included in Notices.txt.
 internal sealed class Curve {
    readonly int width;
    public int[] Path;
    int pos;
    readonly WorkControl work;
    public Curve(int w,int h,WorkControl ctrl) {
        width=w;work=ctrl;
        Path=ctrl.Layout(MapKind.Path,w,h,w*h,()=>{
            Path=new int[w*h];
            if(w>=h) Walk(0,0,w,0,0,h);
            else Walk(0,0,0,h,w,0);
            if(pos!=Path.Length)throw new InvalidDataException("图片的遍历长度异常");
            return Path;
        });
    }
    void Walk(int x,int y,int ax,int ay,int bx,int by) {
       int w=Math.Abs(ax+ay),h=Math.Abs(bx+by);
       int dx=Math.Sign(ax),dy=Math.Sign(ay),sx=Math.Sign(bx),sy=Math.Sign(by);
       if(h==1||w==1) {
           int step=h==1?dx+width*dy:sx+width*sy;
           int start=x+width*y;
           if((pos&32767)==0)work.Tick();
           int end=pos+(h==1?w:h);
           for(;pos<end;++pos,start+=step) Path[pos]=start;
           return;
       }
       int a=ax>>1, b=ay>>1, c=bx>>1, d=by>>1;
       if(2*w>3*h) {
           if(((a+b)&1)!=0&&w>2){a+=dx;b+=dy;}
           Walk(x,y,a,b,bx,by);
           Walk(x+a,y+b,ax-a,ay-b,bx,by);
       } else {
           if(((c+d)&1)!=0&&h>2){c+=sx;d+=sy;}
           Walk(x,y,c,d,a,b);
           Walk(x+c,y+d,ax,ay,bx-c,by-d);
           Walk(x+ax-dx+c-sx,y+ay-dy+d-sy,-c,-d,a-ax,b-ay);
       }
    }
    public static int Offset(int count,Settings cfg) {
        long n=(long)Math.Floor((Math.Sqrt(5.0)-1.0)*.5*count*cfg.Strength+.5);
        int shift=(int)(n*cfg.Times%count);
        return cfg.Forward&&shift>0?count-shift:shift;
    }
    public int[] Apply(int[] data,Settings cfg){
        int len=Path.Length, shift=Offset(len,cfg);
        int[] dst=new int[len];
        for(int i=0;i<len;i++) {
           if((i&65535)==0)work.Tick();
           int j=i+shift;
           dst[Path[i]]=data[Path[j>=len?j-len:j]];
        }
        return dst;
    }
 }

 // Adapters for the public PicEncrypt / ObfuscationUtils formats.
 // Parameters always come from the selected preset or the user's entry.
 internal static class Transform {
    static int[] PixelOrder(int length,string parameter,WorkControl ctrl){
        int[] order=new int[length];
        for(int i=0;i<length;i++)order[i]=i;
        using(var hash=MD5.Create()) {
            for(int i=length-1;i>0;i--) {
               if((i&511)==0)ctrl.Tick();
               byte[] d=hash.ComputeHash(Encoding.UTF8.GetBytes(parameter+i.ToString(CultureInfo.InvariantCulture)));
               int target=((d[0]<<20)|(d[1]<<12)|(d[2]<<4)|(d[3]>>4))%(i+1);
               int t=order[target];order[target]=order[i];order[i]=t;
            }
        }
        return order;
    }
    // Image data represents a single declared permutation. No secret discovery.
    public static int[] Invert(int[] p){
        var inv=new int[p.Length];
        for(int i=0;i<inv.Length;i++)inv[p[i]]=i;
        return inv;
    }
    public static int[] OrderForRow(int length,double number) {
        int[] order=new int[length];double[] weights=new double[length];
        BuildOrder(length,ref number,order,weights);
        return order;
    }
    internal static void BuildOrder(int n,ref double state,int[] order,double[] weights) {
        order[0]=0; weights[0]=state;
        for(int i=1;i<n;i++){
            state=3.9999999*state*(1-state);
            order[i]=i; weights[i]=state;
        }
        Array.Sort(weights,order);
    }
    static void Axis(int[] data,int w,int h,bool vert,bool rolling,double number,bool forward,WorkControl ctrl){
        int n=vert?h:w, lines=vert?w:h, step=vert?w:1;
        var values=new double[n];var order=new int[n];var saved=new int[n];
        for(int i=0;i<lines;i++) {
           if((i&7)==0)ctrl.Tick();
           if(i==0||rolling)BuildOrder(n,ref number,order,values);
           int start=vert?i:i*w;
           for(int j=0,k=start;j<n;j++,k+=step)saved[j]=data[k];
           if(forward)for(int j=0,k=start;j<n;j++,k+=step)data[k]=saved[order[j]];
           else for(int j=0;j<n;j++)data[start+step*order[j]]=saved[j];
        }
    }
    static int[] AxisImage(int[] src,int w,int h,Settings cfg,WorkControl ctrl){
        var result=(int[])src.Clone();
        bool both=cfg.Mode==Method.PicBoth;
        if(both&&!cfg.Forward)Axis(result,w,h,true,true,cfg.RowNumber,false,ctrl);
        Axis(result,w,h,false,cfg.Mode!=Method.PicRow,cfg.RowNumber,cfg.Forward,ctrl);
        if(both&&cfg.Forward)Axis(result,w,h,true,true,cfg.RowNumber,true,ctrl);
        return result;
    }
    // A block image includes any repeated edge padding added by the originating app.
    // Never fabricate the pre-padding crop box or resize a possibly damaged input.
    public static void ValidateBlock(int w,int h) {
        if(w%32!=0||h%32!=0)
           throw new InvalidDataException("分块图的宽高应是 32 的倍数。请使用原始尺寸");
    }
    internal sealed class PixelMap {
        public readonly int[] X,Y,InvX,InvY;
        public readonly int W,H,Bw,Bh;
        public readonly Method Kind;
        public PixelMap(int w,int h,Method kind,string key,WorkControl work){
            W=w;H=h;Kind=kind;bool block=kind==Method.Block;
            if(block)ValidateBlock(w,h);
            Bw=block?w/32:1; Bh=block?h/32:1;
            int[] Read(int n)=>work.Layout(MapKind.Pixel,n,0,n,()=>PixelOrder(n,key,work));
            int[] Opposite(int[] table)=>work.Layout(MapKind.ReversedPixel,table.Length,0,table.Length,()=>Invert(table));
            X=Read(block?32:w);
            Y=kind==Method.RowPixel?null:(block||w==h?X:Read(h));
            InvX=Opposite(X);InvY=Y==null?null:(Y==X?InvX:Opposite(Y));
        }
        public int SourceFor(int pos,bool forward) {
            if(Kind!=Method.Block) {
                int row=pos/W,col=pos-row*W;
                int m0,n0;
                if(forward){
                    int j=X[row%W]+col;m0=X[j>=W?j-W:j];
                    if(Y==null)return row*W+m0;
                    j=Y[m0%H]+row;n0=Y[j>=H?j-H:j];
                }else{
                    n0=Y==null?row:InvY[row]-Y[col%H];if(n0<0)n0+=H;
                    m0=InvX[col]-X[n0%W];if(m0<0)m0+=W;
                }
                return n0*W+m0;
            }
            int x=pos%W,y=pos/W, xx=x/Bw,yy=y/Bh,m,n;
            int u=X.Length, v=Y==null?H:Y.Length;
            if(forward) {
                m=X[(X[yy%u]+xx)%u];
                n=Y==null?yy:Y[(Y[m%v]+yy)%v];
            } else {
                n=Y==null?yy:(InvY[yy]+v-Y[xx%v])%v;
                m=(InvX[xx]+u-X[n%u])%u;
            }
            return m*Bw+x%Bw+W*(n*Bh+y%Bh);
        }
        public int[] Apply(int[] src,bool forward,WorkControl work) {
            int[] dest=new int[src.Length];
            if(Kind==Method.Block){
                for(int i=0;i<1024;i++){
                    if((i&31)==0)work.Tick();
                    int start=(i%32)*Bw+(i/32)*Bh*W, read=SourceFor(start,forward);
                    for(int j=0;j<Bh;j++,start+=W,read+=W)Array.Copy(src,read,dest,start,Bw);
                }
            } else {
                for(int j=0;j<H;j++){
                    if((j&31)==0)work.Tick();
                    int i=X[j%W],p=j*W;
                    for(int x=0;x<W;x++,p++){
                        int m=X[i];if(++i==W)i=0;
                        int n=Y==null?j:Y[(Y[m%H]+j)%H];
                        int q=m+n*W;
                        if(forward)dest[p]=src[q];else dest[q]=src[p];
                    }
                }
            }
            return dest;
        }
    }
    // Independent implementation of the public MixImage web layout.
    // The browser format uses full tiles only. Edge strips were dropped at creation.
    internal sealed class MixLayout {
        readonly int width,side,cols,rows;
        readonly int[] layout;
        public bool HasEdges {get;private set;}
        public MixLayout(int w,int h,bool forward) {
            width=w;side=(w+h)/50;
            if(side==0 || (cols=w/side)==0 || (rows=h/side)==0)
                throw new InvalidDataException("图片尺寸不适合 MixImage 网页分块");
            HasEdges=cols*side!=w||rows*side!=h;
            layout=new int[cols*rows];int state=1;
            for(int i=0;i<layout.Length;i++)layout[i]=i;
            for(int k=layout.Length;k>1;--k) {
                state^=state<<13;state^=state>>17;state^=state<<5;
                int s=(int)(Math.Abs((long)state)%k);
                int a=layout[k-1];layout[k-1]=layout[s];layout[s]=a;
            }
            if(forward)layout=Invert(layout);
        }
        public int SourceFor(int pos) {
            int x=pos%width,y=pos/width;
            if(x>=cols*side||y>=rows*side)return -1;
            int rank=layout[(y/side)*cols+x/side];
            return ((rank/cols)*side+y%side)*width+rank%cols*side+x%side;
        }
        public int[] Apply(int[] src,WorkControl work){
            int[] dst=new int[src.Length];
            if(HasEdges&&(src[src.Length-1]>>24)!=0)for(int i=0;i<dst.Length;i++)dst[i]=-1;
            for(int b=0;b<layout.Length;b++){
                if(b%cols==0)work.Tick();
                int from=SourceFor((b/cols)*side*width+(b%cols)*side);
                int start=(b/cols)*side*width+(b%cols)*side;
                for(int y=0;y<side;y++,start+=width,from+=width)
                   for(int x=0;x<side;x++)dst[start+x]=src[from+x]^0x00ffffff;
            }
            return dst;
        }
    }
    public static Pic Apply(Pic picture,Settings opt,WorkControl work,Curve reuse=null) {
       opt.Validate();work.Tick();
       int w=picture.W,h=picture.H;
       var src=picture.Data;
       if(opt.Mode==Method.TaggedTiles)return Toolbox.ReadTiles(picture,opt,work);
       if(opt.Mode==Method.Gilbert) {
           if(reuse==null)reuse=new Curve(w,h,work);
           return new Pic(w,h,reuse.Apply(src,opt));
       }
       if(Settings.Matte(opt.Mode)){
           bool white=opt.Mode==Method.White;int[] dst=new int[src.Length];
           for(int i=0;i<dst.Length;i++){
              if((i&65535)==0)work.Tick();
              int p=src[i],a=(int)((uint)p>>24),v=white?255-a:0;
              int r=(((p>>16)&255)*a+127)/255+v;
              int g=(((p>>8)&255)*a+127)/255+v;
              int b=((p&255)*a+127)/255+v;
              dst[i]=unchecked((int)0xff000000)|(r<<16)|(g<<8)|b;
           }
           return new Pic(w,h,dst);
       }
       PixelMap map=null;MixLayout mix=null;
       if(opt.Mode==Method.Block||opt.Mode==Method.RowPixel||opt.Mode==Method.PerPixel)
          map=new PixelMap(w,h,opt.Mode,opt.PixelKey,work);
       else if(opt.Mode==Method.MixImage)mix=new MixLayout(w,h,opt.Forward);
       for(int i=0;i<opt.Times;i++) {
           work.Tick();
           if(map!=null)src=map.Apply(src,opt.Forward,work);
           else if(mix!=null)src=mix.Apply(src,work);
           else if(opt.Mode==Method.PicBoth||opt.Mode==Method.PicRow||opt.Mode==Method.RollingRow)
               src=AxisImage(src,w,h,opt,work);
           else throw new InvalidOperationException("需先选择还原方式");
       }
       return new Pic(w,h,src);
    }
 }
}
