using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Jietu {
 internal enum Verdict { Restore, Review, Unchanged }
 internal sealed class Choice {
    public Settings Plan;
    public double Value;
    public double Near;
    public double Medium;
    public double Far;
    public Choice(Settings plan,double near,double mid,double far) {
        Plan=plan;Near=near;Medium=mid;Far=far;Value=near*.5+mid*.3+far*.2;
    }
 }
 internal sealed class Finding {
    public Verdict Decision;
    public string Reason;
    public Choice[] Candidates=Array.Empty<Choice>();
    public Choice Original;
    public double Spread;
    public double GridBias=1;
    public Pic Result;
    public Settings Plan{get{return Candidates.Length==0?null:Candidates[0].Plan;}}
    public double Improvement {get{return Plan==null?0:1-Candidates[0].Value/Math.Max(.0001,Original.Value);}}
 }

 // All measurements use the original pixel grid, including at high resolution.
 // A single declared set of parameters is used per family. No password enumeration.
 internal sealed partial class Recognition {
    readonly Pic pic;
    readonly WorkControl ctrl;
    readonly Settings options;
    readonly int w,h,len,samples;
    readonly int[] points,buf;
    readonly List<Choice> scores=new List<Choice>();
    readonly Dictionary<Choice,double> seams=new Dictionary<Choice,double>();
    Curve curve;
    int[] curveRanks;
    readonly Finding found=new Finding();
    const int Step=7;
    const int Scout=576;
    double maxProbe;
    Transform.PixelMap rowTable,fullTable;
    Transform.PixelMap PixelTable(Method mode){
        if(mode==Method.RowPixel)return rowTable??(rowTable=new Transform.PixelMap(w,h,mode,options.PixelKey,ctrl));
        return fullTable??(fullTable=new Transform.PixelMap(w,h,mode,options.PixelKey,ctrl));
    }
    public Recognition(Pic picture, Settings settings, WorkControl work) {
        pic=picture;w=pic.W;h=pic.H;len=w*h;options=settings.Copy();ctrl=work;
        options.Validate();
        samples=Math.Min(4800,Math.Max(1600,len/12));
        points=new int[Step*samples];buf=new int[Step*samples];
    }
    static int Difference(int x,int y) {
        if(x==y)return 0;
        int a=(int)((uint)x>>24),b=(int)((uint)y>>24);
        if(a==b&&a==255) {
            return Math.Abs((x&255)-(y&255))+Math.Abs(((x>>8)&255)-((y>>8)&255))+Math.Abs(((x>>16)&255)-((y>>16)&255));
        }
        return (Math.Abs((x&255)*a-(y&255)*b)+Math.Abs(((x>>8)&255)*a-((y>>8)&255)*b)+Math.Abs(((x>>16)&255)*a-((y>>16)&255)*b))/255+2*Math.Abs(a-b);
    }
    static int Along(int x,int n,int radius) {
        radius=Math.Min(n/2,radius);
        return x+radius<n?x+radius:x-radius;
    }
    void Sample() {
        var random=new Random(37913);
        int spread=0;
        int dx=Math.Max(8,Math.Min(160,(int)Math.Round(w/29.0))),dy=Math.Max(8,Math.Min(160,(int)Math.Round(h/29.0)));
        for(int i=0;i<samples;i++) {
            int x=random.Next(w),y=random.Next(h),pos=y*w+x,j=i*Step;
            points[j]=pos;
            points[j+1]=y*w+Along(x,w,1);
            points[j+2]=Along(y,h,1)*w+x;
            int mx=3+random.Next(5),my=3+random.Next(5);
            points[j+3]=y*w+Along(x,w,mx);
            points[j+4]=Along(y,h,my)*w+x;
            points[j+5]=y*w+Along(x,w,dx+random.Next(Math.Max(1,dx/2)));
            points[j+6]=Along(y,h,dy+random.Next(Math.Max(1,dy/2)))*w+x;
            spread+=Difference(pic.Data[pos],pic.Data[random.Next(len)]);
        }
        found.Spread=spread/(samples*3.0);
    }
    Choice Calculate(Settings plan,int take=0) {
        int s1=0,s2=0,s3=0;
        int used=take==0?samples:take;
        for(int i=0;i<used*Step;i+=Step) {
            int p=buf[i];
            s1+=Difference(p,buf[i+1])+Difference(p,buf[i+2]);
            s2+=Difference(p,buf[i+3])+Difference(p,buf[i+4]);
            s3+=Difference(p,buf[i+5])+Difference(p,buf[i+6]);
        }
        return new Choice(plan,s1/(used*6.0),s2/(used*6.0),s3/(used*6.0));
    }
    // The inexpensive pass only excludes implausible transformations.
    // Every retained candidate is remeasured on the full probe set.
    bool Plausible() {
        var c=Calculate(null,Scout);
        return c.Value<maxProbe || c.Near<found.Original.Near*.88;
    }
    Choice CheckRaw(int[] data,Settings plan) {
        for(int i=0;i<points.Length;i++)buf[i]=data[points[i]];
        return Calculate(plan);
    }
    Settings Variant(Method mode,int times=1,bool forward=false) {
        var v=options.Copy();v.Mode=mode;v.Times=times;v.Forward=forward;return v;
    }
    void CurveChoices() {
        curve=new Curve(w,h,ctrl);
        int[] path=curve.Path;
        // Only the small vector of sample positions survives indexing.
        var ranks=curveRanks=ctrl.Layout(MapKind.ProbeRanks,w,h,points.Length,()=>GetRanks(path));
        var done=new HashSet<int>{0};
        for(int k=1;k<=options.SearchRounds;k++)for(int dir=0;dir<2;dir++){
           ctrl.Tick();
           var v=Variant(Method.Gilbert,k,dir==1);
           int shift=Curve.Offset(len,v);
           if(!done.Add(shift))continue;
           int first=k<=3?buf.Length:Step*Scout;
           for(int i=0;i<first;i++){
              int p=ranks[i]+shift;
              buf[i]=pic.Data[path[p>=len?p-len:p]];
           }
           if(first!=buf.Length&&!Plausible())continue;
           for(int i=first;i<buf.Length;i++) {
              int p=ranks[i]+shift;
              buf[i]=pic.Data[path[p>=len?p-len:p]];
           }
           scores.Add(Calculate(v));
        }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    int[] GetRanks(int[] path) {
        var ranks=new int[points.Length];
        if(len<=10000000) {
            var inv=new int[len];
            for(int i=0;i<path.Length;i++){if((i&131071)==0)ctrl.Tick();inv[path[i]]=i;}
            for(int j=0;j<points.Length;j++)ranks[j]=inv[points[j]];
        } else {
            // Sparse lookup with one bit per pixel before probing a dictionary.
            int[] mask=new int[(len+31)>>5];
            var index=new Dictionary<int,int>(points.Length);
            foreach(int pos in points)mask[pos>>5]|=1<<(pos&31);
            for(int i=0;i<path.Length;i++){
                if((i&131071)==0)ctrl.Tick();
                int p=path[i];
                if((mask[p>>5]&(1<<(p&31)))!=0)index[p]=i;
            }
            for(int i=0;i<points.Length;i++)ranks[i]=index[points[i]];
        }
        return ranks;
    }
    void PixelChoices(Method mode) {
        var map=PixelTable(mode);
        var pos=new int[points.Length];
        for(int dir=0;dir<2;dir++){
            Array.Copy(points,pos,points.Length);
            for(int t=1;t<=Math.Min(3,options.SearchRounds);t++){
                ctrl.Tick();
                for(int i=0;i<points.Length;i++){
                    int p=map.SourceFor(pos[i],dir==1);
                    pos[i]=p;buf[i]=pic.Data[p];
                }
                var choice=Calculate(Variant(mode,t,dir==1));
                scores.Add(choice);
            }
        }
    }
    // A shuffled grid can be hard to spot on a texture whose average colour
    // is nearly uniform. In that case also measure the actual tile joins.
    double CheckSeams(int sx,int sy,Func<int,int> src) {
        long before=0,after=0,within=0;int count=0;
        for(int axis=0;axis<=1;axis++){
            int step=axis==0?sx:sy, total=axis==0?w:h,other=axis==0?h:w;
            int stride=axis==0?1:w;
            int jump=Math.Max(1,(other*(total/step-1))/4800);
            for(int x=step;x<total/step*step;x+=step) {
                for(int y=x%jump;y<other/ (axis==0?sy:sx)*(axis==0?sy:sx);y+=jump) {
                    int p=axis==0?y*w+x:x*w+y;
                    int l=src(p-stride), r=src(p);
                    if(l<0||r<0)continue;
                    before+=Difference(pic.Data[p-stride],pic.Data[p]);
                    after+=Difference(pic.Data[l],pic.Data[r]);
                    within+=Difference(pic.Data[p],pic.Data[p+stride]);
                    count++;
                }
            }
        }
        if(count<64||before<2L*count||before<within*1.3||after>within*1.6+count*2)return 1;
        return (double)after/before;
    }
    bool ConfirmLocal(Pic output){
        int[] source=pic.Data,result=output.Data;
        long before=0,after=0,dx=0,dy=0;double squares=0;
        int count=Math.Min(28000,(w-1)*(h-1));
        var random=new Random(91201);
        for(int i=0;i<count;i++) {
            int pos=random.Next(h-1)*w+random.Next(w-1);
            int a=source[pos],b=result[pos];
            int x=Difference(a,source[pos+1]),y=Difference(a,source[pos+w]);
            int u=Difference(b,result[pos+1]),v=Difference(b,result[pos+w]);
            before+=x+y;after+=u+v;dx+=x-u;dy+=y-v;
            double delta=x+y-u-v;squares+=delta*delta;
        }
        double sum=before-after;
        return sum>6*Math.Sqrt(squares) && after<.9*before && dx>=-sum*.15 && dy>=-sum*.15;
    }
    // Adjacent pixels in a real picture should not depend systematically
    // on whether the traversal happened to connect them. Compare both
    // classes on the candidate grid, separately by orientation.
    double GridBias(Pic output) {
        long[] cost=new long[4],count=new long[4];
        var path=curve.Path;
        int[] data=output.Data;
        int step=len<360000?1:Math.Max(1,len/250000);
        var rng=new Random(5123);
        for(int a=0;a<len;a+=step){
            if((a&65535)==0)ctrl.Tick();
            int i=step==1?a:Math.Min(len-1,a+rng.Next(step));
            int pos=path[i],previous=i==0?-1:path[i-1],next=i==len-1?-1:path[i+1];
            if(pos%w!=w-1) {
                int which=pos+1==previous||pos+1==next?0:1;
                cost[which]+=Difference(data[pos],data[pos+1]);count[which]++;
            }
            if(pos<len-w){
                int which=pos+w==previous||pos+w==next?2:3;
                cost[which]+=Difference(data[pos],data[pos+w]);count[which]++;
            }
        }
        double inner=0,outer=0;
        for(int i=0;i<4;i+=2){
            if(count[i]<10||count[i+1]<10)continue;
            inner+=cost[i]/(double)count[i];outer+=cost[i+1]/(double)count[i+1];
        }
        double ratio=(outer+.2)/(inner+.2);
        if(ratio>1.4&&w%2==0&&h%2==0) {
            // Pixel art enlarged using exact 2x replication has inherently
            // stronger boundaries on even coordinates, even when correct.
            for(int i=0;i<1200;i++){
                int j=2*(rng.Next(w/2)+w*rng.Next(h/2));
                if(data[j]!=data[j+1]||data[j]!=data[j+w]||data[j]!=data[j+w+1])return ratio;
            }
            return 1;
        }
        return ratio;
    }
    void RowChoices(){
        var order=Transform.OrderForRow(w,options.RowNumber);
        for(int dir=0;dir<2;dir++){
            var route=dir==1?order:Transform.Invert(order);
            var xs=new int[w];for(int i=0;i<w;i++)xs[i]=i;
            for(int t=1;t<=options.SearchRounds;t++){
                ctrl.Tick();
                for(int i=0;i<w;i++)xs[i]=route[xs[i]];
                int first=t<=3?buf.Length:Scout*Step;
                for(int i=0;i<first;i++) {
                   int p=points[i],x=p%w;
                   buf[i]=pic.Data[p-x+xs[x]];
                }
                if(first!=buf.Length&&!Plausible())continue;
                for(int i=first;i<points.Length;i++) {
                   int p=points[i],x=p%w;
                   buf[i]=pic.Data[p-x+xs[x]];
                }
                scores.Add(Calculate(Variant(Method.PicRow,t,dir==1)));
            }
        }
    }
    Finding Finish(Verdict decision,string reason) {
        found.Decision=decision;found.Reason=reason;
        if(decision!=Verdict.Restore)found.Result=null;
        return found;
    }
    public Finding Run() {
        ctrl.Tick();
        Sample();
        var orig=found.Original=CheckRaw(pic.Data,null);
        maxProbe=Calculate(null,Scout).Value*.968;
        if(options.Mode!=Method.Auto) {
            var output=Transform.Apply(pic,options,ctrl);
            found.Candidates=new[]{CheckRaw(output.Data,options)};
            found.Result=output;
            return Finish(Verdict.Restore,"已按指定方式处理");
        }
        if(found.Spread<.05) return Finish(Verdict.Unchanged,"画面接近纯色，没有可识别的混淆特征");
        if(w<12||h<12||len<1024) return Finish(Verdict.Review,"图片太小，建议手动指定方式");
        // Highly disrupted pictures are often pixel permutations. Compare both
        // adapters, both directions and an independent probe before stopping.
        var dots=Ink();
        if(dots!=null) {
            curve=new Curve(w,h,ctrl);
            if(orig.Near>=.61*found.Spread){Axis(false);Axis(true);}
            else if(RowDisorder())Axis(false);
            return Strokes(dots);
        }
        bool pixelsFirst=orig.Near>.67*found.Spread;
        if(pixelsFirst){
            PixelChoices(Method.RowPixel);PixelChoices(Method.PerPixel);
            var quick=scores.OrderBy(c=>c.Value).Take(2).ToArray();
            if(quick[0].Value<orig.Value*.40&&quick[0].Near<orig.Near*.45&&
               quick[1].Value-quick[0].Value>.24*orig.Value){
                var image=Render(quick[0].Plan);
                if(ConfirmLocal(image)){
                    found.Candidates=quick;found.Result=image;
                    return Finish(Verdict.Restore,"像素排列匹配通过独立检查");
                }
            }
        }
        CurveChoices();
        // Clear matches in the most common web format avoid the other adapters.
        var first=scores.Where(c=>c.Plan.Mode==Method.Gilbert).OrderBy(c=>c.Value).Take(2).ToArray();
        if(first.Length==2&&first[0].Value<orig.Value*.68&&first[0].Near<orig.Near*.73&&
            first[0].Value<found.Spread*.48&&first[1].Value-first[0].Value>.18*orig.Value){
            var candidate=Transform.Apply(pic,first[0].Plan,ctrl,curve);
            found.GridBias=GridBias(candidate);
            if(found.GridBias<1.30&&ConfirmLocal(candidate)){
                found.Candidates=first;found.Result=candidate;
                return Finish(Verdict.Restore,"小番茄匹配通过两次画面检查");
            }
        }
        GridChoices();
        if(!pixelsFirst){
            PixelChoices(Method.RowPixel);
            PixelChoices(Method.PerPixel);
        }
        RowChoices();LongRuns();
        AssessAxes();
        ctrl.Tick();
        var sorted=scores.OrderBy(c=>c.Value).ToArray();
        // Sparse imagery can have almost identical global statistics in every layout.
        // Accept an unambiguous, independently measured improvement at tile seams.
        var tiles=seams.Where(x=>x.Value<.60 && (x.Key.Value<orig.Value*.985 ||
             (x.Value<.46&&x.Key.Value<orig.Value*1.02&&x.Key.Near<orig.Near*1.05)))
             .OrderBy(x=>x.Value).ToArray();
        bool joined=tiles.Length>0&&(tiles.Length==1 || tiles[1].Value>tiles[0].Value+.12)
            &&(tiles[0].Key.Value<=sorted[0].Value*1.025||
               (tiles[0].Key.Value<sorted[0].Value*1.20&&tiles[0].Key.Near<orig.Near&&tiles[0].Value<.48));
        if(joined&&tiles[0].Key!=sorted[0]) {
            sorted=new[]{tiles[0].Key}.Concat(sorted.Where(c=>c!=tiles[0].Key)).ToArray();
        }
        var best=sorted[0];
        double gain=1-best.Value/Math.Max(.0001,orig.Value);
        double margin=(sorted[1].Value-best.Value)/Math.Max(.0001,orig.Value);
        found.Candidates=sorted.Take(3).ToArray();
        bool strong=gain>=.26 && margin>=.068 && best.Value<.76*found.Spread &&
                (best.Near<=.93*orig.Near+.18||best.Medium<orig.Medium*.65) &&
                (best.Far<=orig.Far*1.1+.25||best.Near<orig.Near*.52) &&
                (orig.Value-best.Value>=1.05||gain>.5);
        if(!strong&&!joined&&gain>=.08&&margin>=.046&&best.Value<found.Spread*.81&&best.Near<.9*orig.Near&&
            best.Medium<=orig.Medium*1.015&&best.Far<=orig.Far*1.12+.1){
            if(found.Result==null)found.Result=Render(best.Plan);
            strong=ConfirmLocal(found.Result);
        }
        bool uncertainGrid=false;
        if(best.Plan.Mode==Method.Gilbert&&gain>=.055){
            if(found.Result==null)found.Result=Render(best.Plan);
            found.GridBias=GridBias(found.Result);
            uncertainGrid=found.GridBias>(gain>.34?2.1:gain>.18?1.85:1.42);
            if(uncertainGrid)strong=false;
        }
        if(strong||joined) {
            if(found.Result==null)found.Result=Render(best.Plan);
            return Finish(Verdict.Restore,"自动匹配，像素连续性明显改善");
        }
        if(MoreEvidence(best,sorted[1],gain,margin))
            return Finish(Verdict.Restore,"已复核局部接缝和区域色彩连续性");
        if(!uncertainGrid&&RecoverRegions())
            return Finish(Verdict.Restore,"压缩或噪点较多，已通过独立区域检查");
        if(uncertainGrid)return Finish(Verdict.Review,"候选图仍有明显拼接痕迹，请核对参数或原始尺寸");
        if(gain>=.06||tiles.Length>0||(gain>=.03&&margin>.07&&best.Near<orig.Near&&best.Plan.Mode==Method.Gilbert)){
            return Finish(Verdict.Review,margin<.068?"有多个接近的结果，请比较预览":"候选效果不够明确，请比较预览");
        }
        found.Candidates=Array.Empty<Choice>();
        if(orig.Near>found.Spread*.71&&orig.Value>found.Spread*.77)
            return Finish(Verdict.Review,"未匹配到可确认的方式，可能需要原参数或密钥");
        return Finish(Verdict.Unchanged,"未检测到明显的混淆特征");
    }
 }
}

