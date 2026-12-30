using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
namespace Jietu {
 internal static partial class Check {
    static void Probe(string[] names) {
        foreach(var name in names){
            var probe=new Recognition(PictureIO.Load(name),new Settings(),new WorkControl());
            var f=probe.Run();
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var all=(List<Choice>)typeof(Recognition).GetField("scores",flags).GetValue(probe);
            var edges=(Dictionary<Choice,double>)typeof(Recognition).GetField("seams",flags).GetValue(probe);
            Console.WriteLine($"File {name} orig={f.Original.Value} spread={f.Spread}  {f.Decision} {f.Reason}");
            foreach(var c in all.OrderBy(a=>a.Value).Take(4).Concat(edges.OrderBy(e=>e.Value).Select(e=>e.Key).Take(2)).Distinct())
                Console.WriteLine($"{c.Plan.Description} cost={c.Value:f4} near={c.Near:f4} med={c.Medium:f4} far={c.Far:f4} seam={edges.GetValueOr(c)}");
        }
    }
    static string GetValueOr(this Dictionary<Choice,double> dict,Choice c)=>dict.ContainsKey(c)?dict[c].ToString("f4"):"--";
 }
}
