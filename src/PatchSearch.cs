using System;
using System.Linq;
namespace Jietu {
 internal sealed partial class Recognition {
    // A JPEG may make unrelated individual pixels look alike. When the primary
    // decision is inconclusive, compare small regions on independent coordinates.
    // There is one invocation per image, using only the selected settings.
    const int PatchCount=144;
    int[] PatchPositions() {
        var rng=new Random(82551);
        var offsets=new int[PatchCount*48];
        int k=0;
        void Add(int j){
            for(int y=0;y<4;y++,j+=w)for(int x=0;x<4;x++)offsets[k++]=j+x;
        }
        for(int i=0;i<PatchCount;i++){
            int p=rng.Next(h-7)*w+rng.Next(w-7);
            Add(p);Add(p+((i&1)==0?4:4*w));Add(rng.Next(h-3)*w+rng.Next(w-3));
        }
        return offsets;
    }
    double PatchCost(int[] pos,int[] pix) {
        for(int i=0;i<pos.Length;i++)pix[i]=pic.Data[pos[i]];
        long near=0,apart=0;
        for(int j=0;j<pix.Length;j+=48){
           int c=Mean(pix,j,4);
           near+=Difference(c,Mean(pix,j+16,4));
           apart+=Difference(c,Mean(pix,j+32,4));
        }
        return (near+10.0)/(apart+10.0);
    }
    bool RecoverRegions() {
        if(len<8192||len>2400000||w<32||h<32||found.Original.Near<.32*found.Spread)return false;
        if(!pic.IsJpeg&&found.Original.Near<.72*found.Spread)return false;
        var before=SpatialCheck(pic);
        if(before.Rough<.46)return false;
        int[] original=PatchPositions();
        int[] pos=new int[original.Length],pix=new int[original.Length];
        var row=Transform.OrderForRow(w,options.RowNumber);
        var rowInv=Transform.Invert(row);
        double best=1,second=1;
        Settings winner=null;
        foreach(var mode in new[]{Method.PicRow,Method.RowPixel,Method.PerPixel,Method.RollingRow,Method.PicBoth}){
            bool axis=mode==Method.RollingRow||mode==Method.PicBoth;
            if(axis&&(horizontal==null||mode==Method.PicBoth&&vertical==null))continue;
            var map=axis||mode==Method.PicRow?null:PixelTable(mode);
            var v=mode==Method.PicBoth?vertical:null;
            for(int direction=0;direction<2;direction++){
                bool forward=direction==1;
                int[] route=forward?row:rowInv;
                Array.Copy(original,pos,pos.Length);
                for(int t=1;t<=options.SearchRounds;t++){
                    ctrl.Tick();
                    if(axis)for(int i=0;i<pos.Length;i++)pos[i]=AxisStep(pos[i],v,forward);
                    else if(map!=null)for(int i=0;i<pos.Length;i++)pos[i]=map.SourceFor(pos[i],forward);
                    else for(int i=0;i<pos.Length;i++){
                        int p=pos[i],x=p%w;pos[i]=p-x+route[x];
                    }
                    double value=PatchCost(pos,pix);
                    if(value<best){
                        second=best;best=value;
                        winner=Variant(mode,t,forward);
                    }else if(value<second)second=value;
                }
            }
        }
        if(winner==null||best>.63||best+.085>second||best>.83*before.Rough)return false;
        var result=Render(winner);
        var after=SpatialCheck(result);
        if(after.Rough>.64||after.Rough>.79*before.Rough||after.Spread<.87*before.Spread||
          (after.Local>.91*before.Local&&after.Spread<1.23*before.Spread))return false;
        // Do not replace an already plausible fine-scale solution with a
        // direction that only smoothed a few patches or lost the scene contrast.
        var selected=CheckRaw(result.Data,winner);
        if(selected.Value>found.Spread*1.015||selected.Far>found.Spread*1.13)return false;
        found.Result=result;
        found.Candidates=new[]{selected};
        return true;
    }
 }
}
