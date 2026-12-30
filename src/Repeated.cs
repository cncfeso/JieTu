using System;
using System.Linq;
namespace Jietu {
 internal sealed partial class Recognition {
    // Evaluate repeated visual permutations on the probes rather than decoding
    // and encoding a full bitmap for each count. No extra parameter values.
    void LongRuns(){
       int limit=options.SearchRounds;
       if(limit<=3)return;
       var baseline=found.Original;
       if(scores.Any(c=>c.Value<baseline.Value*.70&&c.Near<baseline.Near*.75))return;
       if(baseline.Near>found.Spread*.3||RowDisorder()) {
          foreach(Method mode in new[]{Method.RowPixel,Method.PerPixel}) {
             var table=PixelTable(mode);
             foreach(bool dir in new[]{false,true}){
                 int[] seq=new int[Step*Scout];Array.Copy(points,seq,seq.Length);
                 for(int t=1;t<=limit;t++){
                    ctrl.Tick();
                    for(int i=0;i<seq.Length;i++)seq[i]=table.SourceFor(seq[i],dir);
                    if(t>3) {
                       for(int i=0;i<seq.Length;i++)buf[i]=pic.Data[seq[i]];
                       if(!Plausible())continue;
                       for(int i=seq.Length;i<points.Length;i++){
                           int pos=points[i];
                           for(int r=0;r<t;r++)pos=table.SourceFor(pos,dir);
                           buf[i]=pic.Data[pos];
                       }
                       var score=Calculate(Variant(mode,t,dir));scores.Add(score);
                       if(score.Value<baseline.Value*.5)return;
                    }
                 }
             }
          }
       }
    }
    void GridProbes(Method mode,int sx,int sy,int[] grid,bool dir){
       int nx=w/sx,ny=h/sy,count=nx*ny;
       int[] delta=new int[count],order=new int[count],cells=new int[points.Length];
       for(int i=0;i<count;i++)order[i]=i;
       int Cell(int z) {
            int x=z%w/sx,y=z/w/sy;
            return x>=nx||y>=ny?-1:y*nx+x;
       }
       int Route(int z){
            int k=Cell(z);return k<0?-1:z+delta[k];
       }
       for(int i=0;i<points.Length;i++)cells[i]=Cell(points[i]);
       int maximum=options.SearchRounds;
       for(int t=1;t<=maximum;t++){
          ctrl.Tick();
          for(int i=0;i<count;i++){
              int a=order[i]=grid[order[i]];
              delta[i]=(a/nx-i/nx)*sy*w+(a%nx-i%nx)*sx;
          }
          int mask=mode==Method.MixImage&&(t&1)!=0?0x00ffffff:0;
          // The gain of a correct join can be small on fine, uniform textures.
          // Keep the full sample in that band even for later rounds.
          bool texture=found.Original.Near>found.Spread*.32&&found.Original.Near<found.Spread*.72;
          int first=t<=3||texture?buf.Length:Step*Scout;
          for(int i=0;i<first;i++){
              int cell=cells[i];
              buf[i]=cell<0?pic.Data[points[i]]:pic.Data[points[i]+delta[cell]]^mask;
          }
          if(first<buf.Length&&!Plausible())continue;
          for(int i=first;i<buf.Length;i++){
              int cell=cells[i];
              buf[i]=cell<0?pic.Data[points[i]]:pic.Data[points[i]+delta[cell]]^mask;
          }
          var c=Calculate(Variant(mode,t,dir));scores.Add(c);
          if(sx>=2&&sy>=2&&(t<=2||c.Value<found.Original.Value*.99||(texture&&c.Value<found.Original.Value*1.02))){
              double edge=CheckSeams(sx,sy,Route);
              seams[c]=edge;
          }
       }
    }
    // The web canvas is cleared before writing complete tiles. Missing edge
    // strips in this format must be transparent or white, even after JPEG noise.
    bool PossibleWebGrid(int side) {
       int ok=0,n=0;
       void Examine(int c){
          n++;
          if(((uint)c>>24)<32||((c&255)+((c>>8)&255)+((c>>16)&255))>600)ok++;
       }
       if(w%side!=0)for(int y=0;y<h;y+=Math.Max(1,h/384))Examine(pic.Data[(y+1)*w-1]);
       if(h%side!=0)for(int x=0;x<w;x+=Math.Max(1,w/384))Examine(pic.Data[len-w+x]);
       return n==0||ok>=n*.58;
    }
    void GridChoices() {
       if(w%32==0 && h%32==0 && (w!=32||h!=32)){
          var layout=new Transform.PixelMap(32,32,Method.Block,options.PixelKey,ctrl);
          foreach(bool dir in new[]{false,true}){
             var grid=new int[1024];
             for(int i=0;i<grid.Length;i++)grid[i]=layout.SourceFor(i,dir);
             GridProbes(Method.Block,w/32,h/32,grid,dir);
          }
       }
       int tile=(w+h)/50;
       if(tile<1||tile>Math.Min(w,h)||!PossibleWebGrid(tile))return;
       int cols=w/tile,rows=h/tile;
       foreach(bool dir in new[]{false,true}){
          int[] grid=new int[cols*rows];
          var mix=new Transform.MixLayout(w,h,dir);
          for(int i=0;i<grid.Length;i++){
             int x=i%cols,y=i/cols,p=mix.SourceFor(y*tile*w+x*tile);
             grid[i]=(p/w/tile)*cols+(p%w)/tile;
          }
          GridProbes(Method.MixImage,tile,tile,grid,dir);
       }
    }
    // Pack the lookup for both documented directions into two 16-bit halves.
    // Dimensions have already been validated and fit in an unsigned short.
    int[] AxisMap(bool vertical) {
       int n=vertical?h:w,lines=vertical?w:h;
       int[] map=new int[len],order=new int[n];double[] weights=new double[n];
       double state=options.RowNumber;
       for(int line=0;line<lines;line++){
          if((line&7)==0)ctrl.Tick();
          Transform.BuildOrder(n,ref state,order,weights);
          int p=vertical?line:w*line,step=vertical?w:1;
          for(int x=0;x<n;x++){
              int z=order[x];
              map[p+x*step]|=z;
              map[p+z*step]|=x<<16;
          }
       }
       return map;
    }
    int[] horizontal,vertical;
    int[] Axis(bool up) {
       if(up)return vertical??(vertical=ctrl.Layout(MapKind.Vertical,w,h,len,()=>AxisMap(true)));
       return horizontal??(horizontal=ctrl.Layout(MapKind.Horizontal,w,h,len,()=>AxisMap(false)));
    }
    int AxisStep(int p,int[] v,bool forward) {
       if(forward){
           if(v!=null)p=(v[p]&65535)*w+p%w;
           return p-p%w+(horizontal[p]&65535);
       }
       p=p-p%w+(int)((uint)horizontal[p]>>16);
       return v==null?p:(int)((uint)v[p]>>16)*w+p%w;
    }
    Pic Render(Settings cfg) {
       if(cfg.Mode==Method.RowPixel||cfg.Mode==Method.PerPixel){
           int[] data=pic.Data;
           var table=PixelTable(cfg.Mode);
           for(int i=0;i<cfg.Times;i++)data=table.Apply(data,cfg.Forward,ctrl);
           return new Pic(w,h,data);
       }
       if(horizontal==null||cfg.Mode!=Method.RollingRow&&(cfg.Mode!=Method.PicBoth||vertical==null))
           return Transform.Apply(pic,cfg,ctrl,curve);
       int[] target=new int[len],v=cfg.Mode==Method.PicBoth?vertical:null;
       for(int p=0;p<len;p++){
           if((p&16383)==0)ctrl.Tick();
           int a=p;
           for(int n=0;n<cfg.Times;n++)a=AxisStep(a,v,cfg.Forward);
           target[p]=pic.Data[a];
       }
       return new Pic(w,h,target);
    }
    // Row scrambling can be almost invisible in the global score of images
    // with very different row averages. Inspect the two directions separately.
    bool RowDisorder(){
       long close=0,apart=0;
       var random=new Random(433);
       for(int j=0;j<samples*Step;j+=Step){
           int p=points[j],a=pic.Data[p];
           close+=Difference(a,pic.Data[points[j+1]]);
           apart+=Difference(a,pic.Data[p-p%w+random.Next(w)]);
       }
       return close>samples*.75&&close>=apart*.75;
    }
    void AssessAxes(){
        var orig=found.Original;
        bool both=orig.Near>=.61*found.Spread;
        if((!both&&!RowDisorder())||scores.Any(c=>c.Value<.54*orig.Value&&c.Near<.63*orig.Near))return;
        // Avoid two large index maps at resolutions over 16 MP.
        if(len>16000000){
            foreach(Method m in new[]{Method.RollingRow,Method.PicBoth}){
                if(m==Method.PicBoth&&!both)continue;
                var v=Variant(m);
                var output=Transform.Apply(pic,v,ctrl);
                scores.Add(CheckRaw(output.Data,v));
            }
            return;
        }
        Axis(false);
        foreach(Method m in new[]{Method.RollingRow,Method.PicBoth}) {
          if(m==Method.PicBoth&&!both)break;
          int[] v=m==Method.PicBoth?Axis(true):null;
          foreach(bool forward in new[]{false,true}){
             int[] seq=(int[])points.Clone();
             int filled=0;
             for(int t=1;t<=options.SearchRounds;t++){
                ctrl.Tick();
                int limit=Scout*Step;
                for(int i=0;i<limit;i++){
                    int p=seq[i]=AxisStep(seq[i],v,forward);buf[i]=pic.Data[p];
                }
                if(t>2&&!Plausible())continue;
                for(int i=limit;i<seq.Length;i++){
                    int p=seq[i];for(int r=filled;r<t;r++)p=AxisStep(p,v,forward);
                    seq[i]=p;buf[i]=pic.Data[p];
                }
                filled=t;
                var score=Calculate(Variant(m,t,forward));scores.Add(score);
                // A row-only result can be an intermediate stage of the row+column
                // layout. Always try the second family before accepting that result.
                if(score.Value<orig.Value*.42&&score.Near<orig.Near*.5)break;
             }
          }
        }
    }
 }
}
