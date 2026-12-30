using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Collections.Generic;
namespace Jietu {
 internal sealed partial class Recognition {
    internal void Report(string tag,Method expected,int n,StreamWriter writer) {
       var r=Run();
       var sorted=scores.OrderBy(c=>c.Value).ToList();
       if(sorted.Count<2)return;
       var best=r.Candidates.FirstOrDefault()??sorted[0];
       var want=sorted.FirstOrDefault(c=>c.Plan.Mode==expected&&c.Plan.Times==Math.Abs(n)&&c.Plan.Forward==(n<0));
       var near=sorted.OrderBy(c=>c.Near).First();
       var both=SpatialCheck(pic);
       foreach(var item in new[]{best,want,near}.Where(c=>c!=null).Distinct()){
           var output=Render(item.Plan);
           var after=SpatialCheck(output);
           double grid=item.Plan.Mode==Method.Gilbert?GridBias(output):1;
           var second=sorted.First(c=>c!=item);
           double gap=(second.Value-item.Value)/r.Original.Value;
           double gain=1-item.Value/r.Original.Value;
           double cl=1-item.Near/r.Original.Near;
           string which=item==want?"right":expected==Method.Auto?"none":"different";
           string flags=(item==best?"B":"")+(near==item?"N":"")+(want==item?"W":"");
           writer.WriteLine($"{tag}\t{r.Decision}\t{expected}\t{n}\t{item.Plan.Mode}\t{which}\t{flags}\t{gain:f4}\t{gap:f4}\t{cl:f4}\t{item.Value/found.Spread:f4}\t{grid:f4}\t{both.Rough:f4}\t{after.Rough:f4}\t{after.Local/both.Local:f4}\t{after.Spread/both.Spread:f4}\t{(seams.TryGetValue(item,out var s)?s:1):f3}\t{after.H:f3}\t{after.V:f3}\t{(curveRanks==null?0:LongJoin(output)):f3}");
       }
    }
 }
 internal static partial class Check {
     static void Diagnose(string dir,string logfile) {
        using(var writer=new StreamWriter(logfile,false,Encoding.UTF8)){
           writer.WriteLine("name\tdecision\ttruth\tn\tmethod\twhich\tflags\tgain\tgap\tclose\tvalue\tbias\tbefore\tafter\tlocal\tcontrast\tseam\th\tv\tjump");
           foreach(var line in File.ReadLines(Path.Combine(dir,"cases.tsv"))){
              var f=line.Split('\t');
              var pic=PictureIO.Load(Path.Combine(dir,f[1]));
              var op=new Recognition(pic,new Settings(),new WorkControl());
              op.Report(f[1],(Method)int.Parse(f[3]),int.Parse(f[4]),writer);
           }
        }
     }
 }
}
