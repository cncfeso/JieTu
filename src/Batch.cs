using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Globalization;

namespace Jietu {
 internal enum State { Pending, Running, Success, Review, Skipped, Failed, Canceled }
 internal sealed class Item : INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;
    void Updated(string prop){PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(prop));}
    public string Source{get;private set;}
    public string Name{get;private set;}
    public string Explanation{get;private set;}
    public string Relative{get;private set;}
    public string FileSize{get;private set;}
    public string Output{get;private set;}
    public State Status{get;private set;}
    public string StateId=>Status.ToString();
    public Choice[] Options{get;private set;}=Array.Empty<Choice>();
    string matched;
    public int Width{get;private set;}
    public int Height{get;private set;}
    public long Size{get;private set;}
    public DateTime Stamp{get;private set;}
    public bool IsDemo=>Source==PictureIO.DemoUri;
    public string Location=>IsDemo?"内置示例，无需导入文件":Source;
    public string SizeLine=>Width>0?Width+" × "+Height+"    "+FileSize:FileSize;
    public bool Waiting=>Status==State.Pending||Status==State.Canceled;
    public string StatusName{
       get {
         switch(Status){
            case State.Success:return "已还原";
            case State.Review:return "待确认";
            case State.Skipped:return "已跳过";
            case State.Failed:return "失败";
            case State.Canceled:return "已取消";
            case State.Running:return "处理中";
            default:return "待处理";
         }
       }
    }
    public string Detail{
        get {
            if(Status==State.Success)return matched??"已保存";
            if(Status==State.Pending)return FileSize;
            if(Status==State.Running)return "正在分析";
            if(Status==State.Review&&Options.Length>0)return "候选  "+Options[0].Plan.Description;
            if(Status==State.Skipped)return "未发现明显混淆";
            return Explanation;
        }
    }
    BitmapSource thumb;
    public BitmapSource Thumb{get{return thumb;}set{thumb=value;Updated("Thumb");}}
    public Item(string path,string rel="") {
        Source=path;Relative=rel;Name=IsDemo?"山湖示例.png":Path.GetFileName(path);
        Status=State.Pending;FileSize=IsDemo?"内置示例":"";
        if(!IsDemo){
            var f=new FileInfo(path);if(!f.Exists)throw new FileNotFoundException();
            Size=f.Length;Stamp=f.LastWriteTimeUtc;
            FileSize=Size<1024?Size+" B":Size<1048576?(Size/1024.0).ToString("0.#")+" KB":(Size/1048576.0).ToString("0.##")+" MB";
        }
        Explanation="等待开始处理";
    }
    public void CheckFile(){
        if(IsDemo)return;
        var f=new FileInfo(Source);
        if(!f.Exists)throw new FileNotFoundException();
        if(f.Length!=Size||f.LastWriteTimeUtc!=Stamp)throw new InvalidDataException("文件已变化，请移除后重新导入");
    }
    public void Begin(){
        Status=State.Running;Explanation="正在处理";
        Updated("StatusName");Updated("StateId");Updated("Detail");Updated("Explanation");
    }
    public void Assign(Outcome outcome) {
        if(outcome.Preserve) {
            Explanation=outcome.Note;
            Status=outcome.Status;
        } else {
            Explanation=outcome.Note;Output=outcome.Path;Status=outcome.Status;
            // Keep the display label, not a copy of the user's key, on completed rows.
            matched=Status==State.Success?outcome.Options?.FirstOrDefault()?.Plan.Description:null;
            Options=Status==State.Review&&outcome.Options!=null?outcome.Options:Array.Empty<Choice>();
            if(outcome.Thumb!=null)thumb=outcome.Thumb;
            if(outcome.Width>0){Width=outcome.Width;Height=outcome.Height;}
        }
        Updated("");
    }
    public void ReleasePreview() { thumb=null;Options=Array.Empty<Choice>(); }
 }
 internal sealed class Outcome {
    public State Status;
    public string Note,Path;
    public Choice[] Options;
    public BitmapSource Thumb;
    public int Width,Height;
    public bool Preserve=false;
 }
 internal sealed class Imports {
    public List<Item> Items=new List<Item>();
    public int Duplicates,Errors,Ignored;
    public string FirstError;
    public static Imports Read(IEnumerable<string> roots,bool recurse,string output,IEnumerable<string> present,CancellationToken token) {
        var g=new Imports();
        var known=new HashSet<string>(present,StringComparer.OrdinalIgnoreCase);
        var directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string dest=String.IsNullOrEmpty(output)?null:Path.GetFullPath(output).TrimEnd('\\','/');
        void markError(string text){g.Errors++;if(g.FirstError==null)g.FirstError=text;}
        void file(string path,string rel) {
            token.ThrowIfCancellationRequested();
            if(!PictureIO.Supported(path)){g.Ignored++;return;}
            if(!known.Add(path)){g.Duplicates++;return;}
            try{g.Items.Add(new Item(path,rel));}
            catch(Exception ex){markError(PictureIO.Problem(ex));}
        }
        void readTree(string path){
            var todo=new Stack<Tuple<string,string>>();
            todo.Push(Tuple.Create(path,""));
            while(todo.Count>0) {
                token.ThrowIfCancellationRequested();
                var pair=todo.Pop();string dir=pair.Item1,relative=pair.Item2;
                if(!directories.Add(dir))continue;
                try{
                    string[] files=Directory.GetFiles(dir);
                    Array.Sort(files,StringComparer.OrdinalIgnoreCase);
                    foreach(string entry in files)file(entry,relative);
                    if(!recurse)continue;
                    var subs=Directory.GetDirectories(dir);Array.Sort(subs,StringComparer.OrdinalIgnoreCase);
                    for(int i=subs.Length-1;i>=0;i--) {
                        token.ThrowIfCancellationRequested();
                        string full=subs[i],child=Path.GetFileName(full);
                        if(child.Equals(PictureIO.ResultDir,StringComparison.OrdinalIgnoreCase)||
                           string.Equals(full.TrimEnd('\\','/'),dest,StringComparison.OrdinalIgnoreCase))continue;
                        try {
                           if((File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)continue;
                           todo.Push(Tuple.Create(full,Path.Combine(relative,child)));
                        } catch (Exception ex){markError(PictureIO.Problem(ex));}
                    }
                } catch(OperationCanceledException){throw;}
                  catch(Exception ex){markError(PictureIO.Problem(ex));}
            }
        }
        foreach(string input in roots) {
            token.ThrowIfCancellationRequested();
            try {
                string full=Path.GetFullPath(input);
                if(Directory.Exists(full))readTree(full);
                else if(File.Exists(full))file(full,"");
                else markError("找不到输入文件或文件夹");
            }catch(OperationCanceledException){throw;}
             catch(Exception ex){markError(PictureIO.Problem(ex));}
        }
        return g;
    }
 }

 internal static class Batch {
    internal const int ThumbLimit=128;
    static readonly SemaphoreSlim BigImages=new SemaphoreSlim(1,1);
    internal static Outcome Process(Item file,Settings options,WorkControl work,bool keepThumb=true){
        var outcome=new Outcome();
        bool exclusive=false;int weight=0;
        try {
            work.Tick();file.CheckFile();
            // Queue before allocating the full pixel buffer, not after decoding it.
            var input=PictureIO.Load(file.Source,pixels=>{
                if(work.Resources!=null)weight=work.Resources.Acquire(pixels,work);
                else if(pixels>=8000000){
                    while(!BigImages.Wait(85))work.Tick();
                    exclusive=true;
                }
                work.Tick();
            });
            outcome.Width=input.W;outcome.Height=input.H;
            if(keepThumb&&file.Thumb==null)outcome.Thumb=PictureIO.Preview(input,88);
            Finding r=null;
            if(options.Mode==Method.Auto&&!file.IsDemo)r=Toolbox.ReadTagged(file.Source,input,options,work);
            if(r==null)r=new Recognition(input,options,work).Run();
            outcome.Options=r.Candidates;outcome.Note=r.Reason;
            work.Tick();
            if(r.Decision==Verdict.Restore) {
                file.CheckFile();
                outcome.Path=PictureIO.Save(r.Result,file.Source,file.Relative,options.Folder,work);
                outcome.Status=State.Success;
                if(r.Plan.Mode==Method.MixImage&&new Transform.MixLayout(input.W,input.H,r.Plan.Forward).HasEdges)
                    outcome.Note+="。原网页未保留边缘的非整块区域";
                if(r.Plan.Mode==Method.Block)outcome.Note+="。保留原软件补齐的边缘";
            } else outcome.Status=r.Decision==Verdict.Unchanged?State.Skipped:State.Review;
        } catch(OperationCanceledException){outcome.Status=State.Canceled;outcome.Note="已停止，可重新处理";}
          catch(Exception ex){outcome.Status=State.Failed;outcome.Note=PictureIO.Problem(ex);}
        finally{if(exclusive)BigImages.Release();if(weight>0)work.Resources.Release(weight);}
        return outcome;
    }
    internal static async Task Run(Item[] jobs,Settings options,WorkControl ctrl,Action<Item> begin,Action<Item,Outcome> apply) {
        int next=-1;
        ctrl=ctrl.ForBatch();
        options=options.Copy();
        // Limit the number of resident full-size buffers. Never enqueue image data.
        int workers=Math.Max(1,Math.Min(Math.Min(Environment.ProcessorCount,Math.Min(options.Workers,ctrl.Resources.WorkerLimit)),jobs.Length));
        Task[] tasks=new Task[workers];
        for(int i=0;i<workers;i++)tasks[i]=Task.Run(()=>{
            while(true){
                try{ctrl.Tick();}catch(OperationCanceledException){break;}
                int index=Interlocked.Increment(ref next);if(index>=jobs.Length)break;
                var item=jobs[index];
                begin(item);
                Outcome result=Process(item,options,ctrl,index<ThumbLimit);
                apply(item,result);
            }
        });
        try{await Task.WhenAll(tasks).ConfigureAwait(false);}
        finally{ctrl.Resources.Clear();}
    }
 }
}
