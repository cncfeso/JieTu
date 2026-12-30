// Compatibility with AI-Image-Toolbox parameter records (MIT, see Notices.txt).
// Only bounded, typed metadata and the visible image are used. Any original
// attachment is deliberately left untouched. Names and paths in it are ignored.
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
namespace Jietu {
 internal static class Toolbox {
    [DataContract]
    sealed class Wrapper {
       [DataMember(IsRequired=true)] public int Schema {get;set;}
       [DataMember(IsRequired=true)] public long ImageLength {get;set;}
       [DataMember(IsRequired=true)] public long Length {get;set;}
    }
    [DataContract]
    sealed class Recipe {
       [DataMember(IsRequired=true)] public int Version {get;set;}
       [DataMember(IsRequired=true)] public int Width {get;set;}
       [DataMember(IsRequired=true)] public int Height {get;set;}
       [DataMember(IsRequired=true)] public int Algorithm {get;set;}
       [DataMember(IsRequired=true)] public double Strength {get;set;}
       [DataMember] public int Variant {get;set;}
       [DataMember] public int Rounds {get;set;}
       [DataMember] public int Block {get;set;}
       [DataMember] public string Seed {get;set;}
       [DataMember] public bool Green {get;set;}
    }
    static T Tail<T>(BinaryReader reader,long end,string name,int cap,out int bytes) where T:class {
       bytes=0;
       if(end<12||end>reader.BaseStream.Length)return null;
       reader.BaseStream.Position=end-12;
       int count=reader.ReadInt32();
       if(Encoding.ASCII.GetString(reader.ReadBytes(8))!=name)return null;
       if(count<2||count>cap||count>end-12)throw new InvalidDataException("文件参数记录不完整");
       reader.BaseStream.Position=end-12-count;bytes=count+12;
       var data=reader.ReadBytes(count);
       var quotas=new XmlDictionaryReaderQuotas{MaxDepth=5,MaxStringContentLength=4096,MaxBytesPerRead=8192,MaxNameTableCharCount=2048,MaxArrayLength=40};
       using(var json=JsonReaderWriterFactory.CreateJsonReader(data,quotas)){
           var record=new DataContractJsonSerializer(typeof(T)).ReadObject(json) as T;
           if(record==null)throw new InvalidDataException("文件参数为空");
           return record;
       }
    }
    static Recipe Read(string file) {
       using(var s=new BinaryReader(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))){
          long end=s.BaseStream.Length;
          var wrap=Tail<Wrapper>(s,end,"AIPTSCR1",8192,out int length);
          if(wrap!=null) {
              if(wrap.Schema!=1||wrap.ImageLength<12||wrap.ImageLength>end-length||wrap.Length<1||wrap.Length!=end-length-wrap.ImageLength)
                  throw new InvalidDataException("图片附加记录的尺寸不正确");
              end=wrap.ImageLength;
          }
          return Tail<Recipe>(s,end,"AIPTPRM1",4096,out length);
       }
    }
    static Finding Uncertain(string reason)=>new Finding{Decision=Verdict.Review,Reason=reason};
    internal static Finding ReadTagged(string file,Pic image,Settings settings,WorkControl work){
       Recipe p;
       try{p=Read(file);}
       catch(Exception ex)when(ex is InvalidDataException||ex is SerializationException||ex is XmlException||ex is FormatException||ex is OverflowException){
           return Uncertain("图片的参数记录损坏，请核对来源后手动处理");
       }
       if(p==null)return null;
       if(p.Version!=1||(uint)p.Algorithm>3||(uint)p.Variant>1||p.Rounds<1||p.Rounds>20||!(p.Strength>=0&&p.Strength<=2))
          return Uncertain("该版本的图片参数目前不支持");
       if(p.Width!=image.W||p.Height!=image.H)return Uncertain("图片尺寸与原记录不同，请使用没有缩放过的原始文件");
       var c=settings.Copy();c.Forward=false;c.Times=1;
       switch(p.Algorithm) {
          case 0:
             c.Mode=Method.Gilbert;c.Times=p.Rounds;c.Strength=p.Strength;
             if(p.Strength==0||Curve.Offset(image.Data.Length,c)==0)
                 return new Finding{Decision=Verdict.Unchanged,Reason="原始记录没有像素位移"};
             break;
          case 1:c.Mode=p.Variant==0?Method.PicRow:Method.RollingRow;break;
          case 2:c.Mode=Method.PicBoth;break;
          case 3:
             if((p.Block!=8&&p.Block!=16&&p.Block!=32)||p.Seed==null||p.Seed.Length!=32||!System.Linq.Enumerable.All(p.Seed,Uri.IsHexDigit))
                return Uncertain("分块记录不完整，无法自动处理");
             c.Mode=Method.TaggedTiles;c.EmbeddedTile=p.Block;c.EmbeddedSeed=p.Seed;break;
       }
       work.Tick();
       var value=new Recognition(image,c,work).Run();
       if((p.Algorithm==1||p.Algorithm==2)&&value.Improvement<.12) {
          value.Decision=Verdict.Review;
          value.Reason="已读取方式，但画面改善不明显。请确认行列参数";
          value.Result=null;
       }else value.Reason="已按图片自带的参数还原"+(p.Green?"。原有颜色调整可能有损":"");
       return value;
    }

    struct Stream32 {
       uint state;
       public Stream32(string seed){
          state=0;
          for(int n=0;n<4;n++)state^=uint.Parse(seed.Substring(n*8,8),NumberStyles.HexNumber,CultureInfo.InvariantCulture);
          if(state==0)state=0x6d2b79f5;
       }
       public int Pick(int count) {
           var end=(0x100000000UL/(uint)count)*(uint)count;
           do{state^=state<<13;state^=state>>17;state^=state<<5;}while(state>=end);
           return (int)(state%(uint)count);
       }
    }
    sealed class Tiles { public int W,H; public List<int> Starts=new List<int>(); }
    internal static Pic ReadTiles(Pic input,Settings s,WorkControl work){
       int block=s.EmbeddedTile,w=input.W,h=input.H;
       if(s.EmbeddedSeed==null||s.EmbeddedSeed.Length!=32||(block!=8&&block!=16&&block!=32)||s.Forward)
           throw new InvalidDataException("这张图片缺少可用的分块信息");
       var random=new Stream32(s.EmbeddedSeed);
       var groups=new List<Tiles>();
       for(int y=0;y<h;y+=block) {
           work.Tick();
           for(int x=0;x<w;x+=block) {
              int width=Math.Min(block,w-x),height=Math.Min(block,h-y);
              Tiles dst=null;
              foreach(var g in groups)if(g.W==width&&g.H==height){dst=g;break;}
              if(dst==null){dst=new Tiles{W=width,H=height};groups.Add(dst);}
              dst.Starts.Add(x+y*w);
           }
       }
       var output=new int[input.Data.Length];
       foreach(var group in groups) {
          int sw=group.W,sh=group.H,n=group.Starts.Count;
          var order=new List<int>(group.Starts);
          for(int k=n-1;k>0;k--){
             int j=random.Pick(k+1);int temp=order[k];order[k]=order[j];order[j]=temp;
          }
          var path=new Curve(sw,sh,work).Path;
          int size=sw*sh,d=(int)Math.Floor((Math.Sqrt(5)-1)*.5*size+.5)%size;
          for(int k=0;k<n;k++){
             if((k&255)==0)work.Tick();
             int origin=group.Starts[k],offset=order[k];
             int turn=random.Pick(sw==sh?4:2);bool flip=random.Pick(2)!=0;
             if(sw!=sh)turn*=2;
             for(int j=0;j<size;j++) {
                int a=path[j],b=path[(j+d)%size],x=b%sw,y=b/sw;
                if(flip)x=sw-1-x;
                int u=x,v=y;
                if(turn==1){u=sw-1-y;v=x;}
                if(turn==2){u=sw-1-x;v=sh-1-y;}
                if(turn==3){u=y;v=sh-1-x;}
                output[origin+a/sw*w+a%sw]=input.Data[offset+v*w+u];
             }
          }
       }
       return new Pic(w,h,output);
    }
 }
}
