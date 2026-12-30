using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Reflection;
using System.Linq;

namespace Jietu {
 internal static class Assets {
    internal static Stream Open(string name) {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(name)??throw new FileNotFoundException("缺少内置资源 "+name);
    }
    internal static string Text(string name){using(var s=Open(name))using(var t=new StreamReader(s,Encoding.UTF8))return t.ReadToEnd();}
    internal static BitmapImage Image(string name){
        using(var s=Open(name)) {
            var b=new BitmapImage();b.BeginInit(); b.CacheOption=BitmapCacheOption.OnLoad;
            b.StreamSource=s;b.EndInit();b.Freeze();return b;
        }
    }
 }
 internal static class PictureIO {
    internal const string ResultDir="解图结果";
    internal const string DemoUri="jietu:sample";
    internal static readonly string[] Extensions={".png",".jpg",".jpeg",".jfif",".bmp",".tif",".tiff",".gif",".webp"};
    internal static bool Supported(string path){return Array.Exists(Extensions,e=>String.Equals(e,Path.GetExtension(path),StringComparison.OrdinalIgnoreCase));}
    static int Big(byte[] a,int begin) {return (a[begin]<<24)|(a[begin+1]<<16)|(a[begin+2]<<8)|a[begin+3];}
    static void Inspect(Stream s) {
        if(s.Length>256L*1024*1024) throw new InvalidDataException("单个文件超过 256 MB");
        byte[] header=new byte[32];
        if(s.Read(header,0,header.Length)<20) throw new InvalidDataException("文件不完整或不是图片");
        if(header[0]==137&&header[1]==80&&header[2]==78&&header[3]==71){
            Pic.Guard(Big(header,16),Big(header,20));s.Position=8;
            // Reject animated PNG before choosing a still decoder.
            for(int count=0;count<2048&&s.Position+12<=s.Length;count++) {
                if(s.Read(header,0,8)!=8)break;
                int length=Big(header,0),type=Big(header,4);
                if(type==0x6163544C)throw new InvalidDataException("这是一张 APNG 动图，请先导出单帧");
                if(type==0x49444154)break;
                if(length<0||s.Position+4L+length>s.Length)throw new InvalidDataException("PNG 数据块不完整");
                s.Position+=4L+length;
                if(count==2047)throw new InvalidDataException("PNG 附加数据过多");
            }
        } else if(Big(header,0)==0x52494646 && Big(header,8)==0x57454250) {
            if(Big(header,12)==0x56503858&&(header[20]&2)!=0)throw new InvalidDataException("WebP 动图请先导出单帧");
        } else if(!((header[0]==255&&header[1]==216)||(header[0]==66&&header[1]==77) ||
                 (header[0]==71&&header[1]==73&&header[2]==70)||
                 ((header[0]==73&&header[1]==73)||(header[0]==77&&header[1]==77)))) {
            throw new InvalidDataException("格式无法识别，请使用原始图片文件");
        }
        s.Position=0;
    }
    internal static Pic Decode(Stream s,Action<int> beforePixels=null) {
        Inspect(s);
        // One sequential CopyPixels call owns the result. The decoder can drop
        // its temporary data as it goes instead of retaining a second raster.
        var dec=BitmapDecoder.Create(s,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        if(dec.Frames.Count!=1)throw new InvalidDataException("仅支持单帧图片，动图或多页文件请先拆分");
        BitmapSource frame=dec.Frames[0];
        int w=frame.PixelWidth,h=frame.PixelHeight;
        Pic.Guard(w,h);
        if(frame.Format==PixelFormats.Gray16||frame.Format==PixelFormats.Rgb48||frame.Format==PixelFormats.Rgba64||frame.Format==PixelFormats.Prgba64||
          frame.Format==PixelFormats.Rgba128Float||frame.Format==PixelFormats.Prgba128Float||frame.Format==PixelFormats.Rgb128Float)
            throw new InvalidDataException("暂不转换高位深图像，请提供 8 位通道的副本");
        beforePixels?.Invoke(w*h);
        if(frame.Format!=PixelFormats.Bgra32)frame=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
        int[] p=new int[w*h];frame.CopyPixels(p,w*4,0);
        return new Pic(w,h,p,dec is JpegBitmapDecoder);
    }
    internal static Pic Load(string path,Action<int> beforePixels=null){
        if(path==DemoUri) {
            using(var s=Assets.Open("Landscape.png")) {
                var pic=Decode(s);var cfg=new Settings{Mode=Method.Gilbert,Times=2,Forward=true};
                return Transform.Apply(pic,cfg,new WorkControl());
            }
        }
        using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan)) {
            try{return Decode(s,beforePixels);}
            catch(NotSupportedException)when(String.Equals(Path.GetExtension(path),".webp",StringComparison.OrdinalIgnoreCase)){
                throw new InvalidDataException("系统缺少 WebP 解码器，请改用原尺寸 PNG");
            }
        }
    }
    internal static BitmapSource ToBitmap(Pic pic){
        var b=BitmapSource.Create(pic.W,pic.H,96,96,PixelFormats.Bgra32,null,pic.Data,pic.W*4);
        b.Freeze();return b;
    }
    // The preview is bounded independently of the lossless original/output path.
    internal static BitmapSource Preview(Pic pic,int side){
        if(Math.Max(pic.W,pic.H)<=side)return ToBitmap(pic);
        int w=Math.Max(1,(int)Math.Round((double)pic.W*side/Math.Max(pic.W,pic.H)));
        int h=Math.Max(1,(int)Math.Round((double)pic.H*side/Math.Max(pic.W,pic.H)));
        var pixels=new int[w*h];
        for(int y=0;y<h;y++) {
            int p=(int)((y+.5)*pic.H/h)*pic.W;
            for(int x=0;x<w;x++)pixels[y*w+x]=pic.Data[p+(int)((x+.5)*pic.W/w)];
        }
        return ToBitmap(new Pic(w,h,pixels));
    }
    internal static BitmapSource Thumbnail(string path,int side) {
        if(path==DemoUri)return Preview(Load(path),side);
        using(var s=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            Inspect(s);
            var dec=BitmapDecoder.Create(s,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
            if(dec.Frames.Count!=1)return null;
            var frame=dec.Frames[0];int w=frame.PixelWidth,h=frame.PixelHeight;Pic.Guard(w,h);
            if((long)w*h>12000000)return null;
            double factor=Math.Min(1.0,side/(double)Math.Max(w,h));
            BitmapSource b=frame;
            if(factor<1)b=new TransformedBitmap(frame,new ScaleTransform(factor,factor));
            if(b.Format!=PixelFormats.Bgra32)b=new FormatConvertedBitmap(b,PixelFormats.Bgra32,null,0);
            int[] p=new int[b.PixelWidth*b.PixelHeight];b.CopyPixels(p,b.PixelWidth*4,0);
            return ToBitmap(new Pic(b.PixelWidth,b.PixelHeight,p));
        }
    }
    internal static void Encode(Pic picture,Stream s){
        var e=new PngBitmapEncoder { Interlace=PngInterlaceOption.Off };
        e.Frames.Add(BitmapFrame.Create(ToBitmap(picture)));e.Save(s);
    }
    internal static string Save(Pic image,string source,string relative,string directory,WorkControl ctl) {
        string stem=source==DemoUri?"山湖示例":Path.GetFileNameWithoutExtension(source);
        if(String.IsNullOrWhiteSpace(stem))stem="图片";
        if(stem.Length>185)stem=stem.Substring(0,Char.IsHighSurrogate(stem[184])?184:185);
        string folder;
        if(String.IsNullOrWhiteSpace(directory)){
            folder=Path.Combine(source==DemoUri?Environment.GetFolderPath(Environment.SpecialFolder.MyPictures):Path.GetDirectoryName(source),ResultDir);
        }else {
            if(!String.IsNullOrEmpty(relative)&&(Path.IsPathRooted(relative)||relative.Split('\\','/').Any(p=>p==".."||p==".")))throw new InvalidDataException("输出的相对路径无效");
            folder=Path.Combine(directory,relative??"");
        }
        ctl.Tick();Directory.CreateDirectory(folder);
        return PngOutput.Write(image,folder,stem,ctl);
    }
    internal static string Problem(Exception ex){
        if(ex is InvalidDataException)return ex.Message;
        if(ex is PathTooLongException)return "路径过长，请改用短路径";
        if(ex is DirectoryNotFoundException||ex is FileNotFoundException)return "图片或目录已移动，请重新选择";
        if(ex is UnauthorizedAccessException)return "没有访问权限，请检查原图和保存目录";
        if(ex is OutOfMemoryException)return "可用内存不足，或图片尺寸异常";
        if(ex is NotSupportedException||ex is FileFormatException||ex is COMException||ex is ArgumentException)return "图片损坏或系统不支持此格式";
        if(ex is IOException)return "读写失败，请检查磁盘空间、目录和文件占用";
        return "处理失败，请核对文件与参数";
    }
 }
}
