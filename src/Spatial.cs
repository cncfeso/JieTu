using System;
namespace Jietu {
 internal sealed partial class Recognition {
    // Measure jumps across non-consecutive segments of the same traversal.
    // A JPEG can correlate successive pixels without improving long-range joins.
    double LongJoin(Pic im) {
       long inner=0,outer=0;int n=0,m=0;
       for(int j=0;j<points.Length;j+=Step)for(int t=1;t<=2;t++){
          int jump=Math.Abs(curveRanks[j+t]-curveRanks[j]);
          if(jump<=1)continue;
          int err=Difference(im.Data[points[j]],im.Data[points[j+t]]);
          if(jump<=19){inner+=err;n++;}
          if(jump>=120){outer+=err;m++;}
       }
       return n<50||m<50?9:(outer/(double)m+1)/(inner/(double)n+1);
    }
    // Compare the mean colours of disjoint local patches. Unlike individual
    // pixel differences these retain information under compression and grain.
    struct Spatial {
       internal double Local,Spread,H,V;
       internal double Rough=>(Local+.02)/(Spread+.02);
    }
    static int Mean(int[] p,int start,int width){
       int r=0,g=0,b=0,a=0;
       for(int y=0;y<4;y++,start+=width)for(int j=0;j<4;j++) {
          int x=p[start+j];
          int q=(int)((uint)x>>24);a+=q;
          r+=((x>>16)&255)*q;g+=((x>>8)&255)*q;b+=(x&255)*q;
       }
       if(a==0)return 0;
       return (((a+8)>>4)<<24)|((r/a)<<16)|((g/a)<<8)|(b/a);
    }
    Spatial SpatialCheck(Pic im) {
       int[] data=im.Data;
       long horiz=0,vert=0,unrelated=0;
       var rng=new Random(97179);
       int n=Math.Min(4096,Math.Max(128,len/16));
       for(int i=0;i<n;i++){
          if((i&1023)==0)ctrl.Tick();
          int p=rng.Next(h-7)*w+rng.Next(w-7);
          int sample=Mean(data,p,w);
          horiz+=Difference(sample,Mean(data,p+4,w));
          vert+=Difference(sample,Mean(data,p+4*w,w));
          unrelated+=Difference(sample,Mean(data,rng.Next(h-3)*w+rng.Next(w-3),w));
       }
       return new Spatial{H=horiz/(3.0*n),V=vert/(3.0*n),Local=(horiz+vert)/(6.0*n),Spread=unrelated/(3.0*n)};
    }
    // A second set of coordinates tests whether the observed reduction in
    // discontinuities persists outside the probes used for ranking.
    bool Cleaner(Pic prior,Pic candidate,bool wide,double minFraction) {
       double energy=0,change=0,dx=0,dy=0,squared=0;
       int count=Math.Min(60000,len/2);
       var random=new Random(wide?173961:13083);
       for(int i=0;i<count;i++){
           if((i&8191)==0)ctrl.Tick();
           int d=wide?random.Next(3,Math.Min(11,Math.Min(w,h)-1)):1;
           int p=random.Next(w-d)+random.Next(h-d)*w;
           int a=prior.Data[p],b=candidate.Data[p];
           int x=Difference(a,prior.Data[p+d]),y=Difference(a,prior.Data[p+d*w]);
           int du=x-Difference(b,candidate.Data[p+d]),dv=y-Difference(b,candidate.Data[p+d*w]);
           double delta=du+dv;
           dx+=du;dy+=dv;energy+=x+y;change+=delta;squared+=delta*delta;
       }
       return change>energy*minFraction&&change>8*Math.Sqrt(squared)&&Math.Min(dx,dy)>-change*.18;
    }
    bool MoreEvidence(Choice best,Choice runner,double gain,double margin) {
       if(len<4096||gain<.022||best.Value>found.Spread*.98)return false;
       bool curveMode=best.Plan.Mode==Method.Gilbert;
       if(curveMode&&!pic.IsJpeg&&(gain<.07||best.Near>found.Original.Near*.96))return false;
       if(curveMode&&pic.IsJpeg&&(margin<.06||gain<.03))return false;
       bool partial=best.Plan.Mode==Method.PicBoth&&runner.Plan.Mode==Method.RollingRow;
       if(margin<.017&&!(partial&&gain>.55&&margin>.006))return false;
       if(!curveMode&&best.Near>found.Original.Near*(pic.IsJpeg&&margin>.12?1.15:1.025))return false;
       if(found.Result==null)found.Result=Render(best.Plan);
       if(curveMode){
          if(found.GridBias==1)found.GridBias=GridBias(found.Result);
          double jump=LongJoin(found.Result);
          if(found.GridBias>(pic.IsJpeg?2.2:1.35)||jump>(pic.IsJpeg?1.65:1.38))return false;
          if(pic.IsJpeg&&jump<1.2&&found.GridBias<1.45&&margin>.07&&
             best.Near<found.Original.Near&&Cleaner(pic,found.Result,true,.035))return true;
       }
       if(!curveMode&&margin>.042&&best.Near<found.Original.Near*.8&&
          best.Near<runner.Near*.87&&gain>.07&&Cleaner(pic,found.Result,false,.17))return true;
       var before=SpatialCheck(pic);var after=SpatialCheck(found.Result);
       if(after.Rough>.66||after.Rough>.82*before.Rough)return false;
       // Require either a reduction in local discontinuities or a pronounced
       // recovery of contrast across the image without amplifying local noise.
       bool improved=after.Local<.9*before.Local&&after.Spread>.89*before.Spread;
       bool recovered=after.Spread>1.25*before.Spread&&after.Local<1.02*before.Local;
       if(!improved&&!recovered)return false;
       if(partial&&margin<.068) {
           if(after.Rough>.4||best.Near>=runner.Near*.97)return false;
           var alternative=Render(runner.Plan);
           var other=SpatialCheck(alternative);
           if(after.Rough>other.Rough*.90&&!Cleaner(alternative,found.Result,false,.035))return false;
       }
       return true;
    }
 }
}
