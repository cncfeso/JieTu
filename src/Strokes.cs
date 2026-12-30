using System;
using System.Collections.Generic;
using System.Linq;

namespace Jietu {
 internal sealed partial class Recognition {
    // A nearly uniform background gives random probes too few foreground
    // samples. Follow the visible strokes themselves in the supported layouts.
    int[] Ink(){
        if(len>4000000||len<4096||found.Spread>44)return null;
        int bg=0,balance=0;
        for(int i=0;i<points.Length;i+=Step){
            int a=pic.Data[points[i]];
            if(balance==0)bg=a;
            balance+=Difference(bg,a)<48?1:-1;
        }
        int tile=(w+h)/50;
        bool edge=tile>=2&&tile<=Math.Min(w,h)&&(w%tile!=0||h%tile!=0)&&PossibleWebGrid(tile);
        int insideW=edge?w/tile*tile:w,insideH=edge?h/tile*tile:h;
        bool Outside(int p)=>edge&&(p>=insideH*w||p%w>=insideW);
        int flat=0,contrast=0,solid=0,used=0;
        for(int i=0;i<points.Length;i+=Step){
            if(Outside(points[i]))continue;
            used++;
            int delta=Difference(bg,pic.Data[points[i]]);
            if(delta<=5)solid++;
            if(delta<45)flat++;
            if(delta>contrast)contrast=delta;
        }
        if(used<samples*.79||flat<used*.88||contrast<115)return null;
        // A gently textured photograph can have a low global spread too. Require
        // a genuinely flat background or a clear separation into two tones.
        if(solid<used*.53){
            int left=0,high=0;
            for(int i=0;i<points.Length;i+=Step){
                if(Outside(points[i]))continue;
                int delta=Difference(bg,pic.Data[points[i]]);
                if(delta>contrast*.61)high++;
                else if(delta>contrast*.29)left++;
            }
            if(high<used*.009||left>high*.54)return null;
        }
        int threshold=Math.Max(85,contrast*2/5);
        var dots=new List<int>();
        int limit=Math.Min(18000,len/11);
        for(int i=0;i<len;i++) {
            if((i&65535)==0)ctrl.Tick();
            if(Outside(i)||Difference(bg,pic.Data[i])<threshold)continue;
            if(dots.Count>=limit)return null;
            dots.Add(i);
        }
        return dots.Count>=Math.Max(40,len/1000)?dots.ToArray():null;
    }
    // Include diagonals and short broken lines. A one-pixel outline can
    // remain legible even with a high ratio of edges to filled pixels.
    sealed class StrokeMeasure {
       readonly int w,stride;
       readonly byte[] mask;
       readonly int[] padded;
       public StrokeMeasure(int width,int height,int n){
           w=width;stride=w+4;mask=new byte[stride*(height+4)];padded=new int[n];
       }
       public long Penalty(int[] dots) {
           for(int i=0;i<dots.Length;i++){
               int p=dots[i];
               int q=padded[i]=p+4*(p/w)+2*stride+2;
               mask[q]=1;
           }
           long cost=0;
           foreach(int p in padded) {
               int up=p-stride,dn=p+stride;
               int straight=mask[p-1]+mask[p+1]+mask[up]+mask[dn];
               int all=straight+mask[up-1]+mask[up+1]+mask[dn-1]+mask[dn+1];
               int continuation=mask[p-2]+mask[p+2]+mask[up-stride]+mask[dn+stride]+
                                mask[up-stride-2]+mask[up-stride+2]+mask[dn+stride-2]+mask[dn+stride+2];
               cost+=(4-straight)*3+(8-all)*2+8-continuation+(all==0?32:all==1?16:0);
           }
           foreach(int p in padded)mask[p]=0;
           return cost;
       }
    }
    Finding Strokes(int[] dots){
       var measure=new StrokeMeasure(w,h,dots.Length);
       long original=measure.Penalty(dots);
       var ranked=new List<Tuple<long,Settings>>();
       int[] seq=new int[dots.Length];
       int[] rank=new int[dots.Length];
       var marked=new bool[len];
       foreach(int p in dots)marked[p]=true;
       int k=0;
       for(int i=0;i<len;i++)if(marked[curve.Path[i]])rank[k++]=i;
       int[] row=Transform.OrderForRow(w,options.RowNumber),inv=Transform.Invert(row);
       foreach(Method mode in new[]{Method.Gilbert,Method.Block,Method.RowPixel,Method.PerPixel,Method.PicRow,Method.MixImage,Method.RollingRow,Method.PicBoth}){
          if(mode==Method.Block&&(w%32!=0||h%32!=0||w==32&&h==32))continue;
          int side=(w+h)/50;
          if(mode==Method.MixImage&&(side<1||side>Math.Min(w,h)||!PossibleWebGrid(side)))continue;
          if(mode==Method.RollingRow&&horizontal==null||mode==Method.PicBoth&&vertical==null)continue;
          var pixels=mode==Method.Block?new Transform.PixelMap(w,h,mode,options.PixelKey,ctrl):
                     mode==Method.RowPixel||mode==Method.PerPixel?PixelTable(mode):null;
          for(int d=0;d<2;d++){
              bool forward=d==1;
              var mix=mode==Method.MixImage?new Transform.MixLayout(w,h,!forward):null;
              int[] order=forward?inv:row;
              Array.Copy(dots,seq,dots.Length);
              for(int t=1;t<=options.SearchRounds;t++){
                 ctrl.Tick();
                 var plan=Variant(mode,t,forward);
                 if(mode==Method.Gilbert){
                     int shift=Curve.Offset(len,plan);
                     if(shift==0)continue;
                     for(int i=0;i<seq.Length;i++){
                         int a=rank[i]-shift;seq[i]=curve.Path[a<0?a+len:a];
                     }
                 }else if(pixels!=null){
                     for(int i=0;i<seq.Length;i++)seq[i]=pixels.SourceFor(seq[i],!forward);
                 }else if(mix!=null){
                     for(int i=0;i<seq.Length;i++){int q=mix.SourceFor(seq[i]);if(q>=0)seq[i]=q;}
                 }else if(mode==Method.PicRow){
                     for(int i=0;i<seq.Length;i++){int p=seq[i],x=p%w;seq[i]=p-x+order[x];}
                 }else{
                     int[] v=mode==Method.PicBoth?vertical:null;
                     for(int i=0;i<seq.Length;i++)seq[i]=AxisStep(seq[i],v,!forward);
                 }
                 ranked.Add(Tuple.Create(measure.Penalty(seq),plan));
              }
          }
       }
       var orderByInk=ranked.OrderBy(a=>a.Item1).Take(3).ToArray();
       double ratio=orderByInk[0].Item1/(double)Math.Max(1,original);
       double gap=(orderByInk[1].Item1-orderByInk[0].Item1)/(double)Math.Max(1,original);
       // Scores and improvement must use the same unit for this second pass.
       found.Original=new Choice(null,original,original,original);
       if(ratio>.965){
           found.Candidates=Array.Empty<Choice>();
           return Finish(Verdict.Unchanged,"背景留白较多，未检测到明显断裂的线条");
       }
       found.Candidates=orderByInk.Select(p=>new Choice(p.Item2,p.Item1,p.Item1,p.Item1)).ToArray();
       if(ratio>.86||gap<.055)return Finish(Verdict.Review,"画面线条较少，候选接近，请核对笔画细节");
       var result=Render(orderByInk[0].Item2);
       if(orderByInk[0].Item2.Mode==Method.Gilbert){
           found.GridBias=GridBias(result);
           if(found.GridBias>1.42)return Finish(Verdict.Review,"线条连接仍有不规则断点，请比较预览");
       }
       found.Result=result;
       return Finish(Verdict.Restore,"已复核留白区域和前景线条的连续性");
    }
 }
}
