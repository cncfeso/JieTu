using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.IO;
namespace Jietu {
 internal sealed partial class Shell {
    readonly Stopwatch runClock=new Stopwatch();
    void UpdateSpeed(bool finished=false){
        double seconds=runClock.Elapsed.TotalSeconds;
        if(goal<=0||seconds<=0)return;
        string elapsed=seconds<1?Math.Max(1,runClock.ElapsedMilliseconds)+" 毫秒":
            seconds<60?seconds.ToString("0.##")+" 秒":(int)(seconds/60)+" 分 "+(int)(seconds%60)+" 秒";
        string rate=(processed/seconds).ToString("0.#")+" 张/秒";
        string metric=finished||paused?elapsed:seconds>=.5&&processed>0?rate:"";
        if(Txt("ProgressMetric").Text!=metric)Txt("ProgressMetric").Text=metric;
        Get<StackPanel>("ProgressBox").ToolTip="用时 "+elapsed+(processed>0?"，平均 "+rate+"（含跳过项）":"");
    }
    internal async Task Import(string[] sources) {
        if(IsBusy||sources==null||sources.Length==0)return;
        var existing=Items.Select(i=>i.Source).ToArray();
        var config=ReadOptions();
        importing=new CancellationTokenSource();
        var token=importing.Token;
        goal=0;processed=0;
        SetBusy(true);Txt("ProgressLabel").Text="正在读取文件夹";Txt("ProgressNumbers").Text="";
        Txt("ProgressMetric").Text="";Get<StackPanel>("ProgressBox").ToolTip=null;SetProgress(0);
        try {
            var batch=await Task.Run(()=>Imports.Read(sources,config.IncludeChildren,config.Folder,existing,token));
            token.ThrowIfCancellationRequested();
            if(batch.Items.Count>0) {
                updating=true;
                {
                   Items.AddRange(batch.Items);
                   Combo("StatusFilter").SelectedIndex=0;
                   view.Filter=null;view.Refresh();
                }
                updating=false;
                UpdateAll();
                Queue.SelectedItem=batch.Items[0];Queue.ScrollIntoView(batch.Items[0]);
                Box("SelectedOnly").IsChecked=false;
                progress=0;goal=0;
            }
            if(batch.Duplicates+batch.Errors>0||batch.Items.Count==0){
                var msg=batch.Items.Count>0?$"已添加 {batch.Items.Count} 张":"没有可添加的图片";
                if(batch.Duplicates>0)msg+="，忽略 "+batch.Duplicates+" 个重复文件";
                if(batch.Errors>0)msg+="，"+batch.Errors+" 项无法读取。"+batch.FirstError;
                if(batch.Items.Count==0&&batch.Ignored>0)msg+="。请检查图片格式";
                Msg(msg,4);
            }
        }catch(OperationCanceledException){Msg("已取消导入");}
        catch(Exception ex){Debug.WriteLine(ex);Msg(PictureIO.Problem(ex));}
        finally{
            updating=false;importing.Dispose();importing=null;SetBusy(false);UpdateAll();
            if(closing)_=Dispatcher.BeginInvoke(new Action(Close));
        }
    }
    internal void Demo(){
       if(IsBusy)return;
       var demo=Items.FirstOrDefault(j=>j.IsDemo);
       if(demo==null){demo=new Item(PictureIO.DemoUri);Items.Add(demo);view.Refresh();}
       Radio("AutoMode").IsChecked=true;
       if(options.SearchRounds<2||options.Strength!=1){options.SearchRounds=20;options.Strength=1;ParamLabel();Msg("示例图使用默认位移系数与次数范围");}
       UpdateAll();Queue.SelectedItem=demo;Queue.ScrollIntoView(demo);
    }
    void ClearItems(){
        if(IsBusy)return;
        updating=true;Queue.SelectedItem=null;
        foreach(var item in Items)ForgetItem(item);
        Items.Clear();thumbnailPending.Clear();
        Combo("StatusFilter").SelectedIndex=0;view.Filter=null;view.Refresh();updating=false;
        goal=0;processed=0;lastPath=null;Box("SelectedOnly").IsChecked=false;
        Visible("Toast",false);Selection();UpdateAll();
    }
    void RemoveAction(object sender,RoutedEventArgs e){
        if(e.OriginalSource is Button b&&"Remove".Equals(b.Tag)&&b.DataContext is Item target) {
            if(IsBusy)Msg("请先结束当前任务");else Remove(new[]{target});
            e.Handled=true;
        }
    }
    void Remove(Item[] items) {
        if(IsBusy)return;
        if(items.Length==Items.Count){ClearItems();return;}
        int index=Queue.SelectedIndex;
        updating=true;
        var matches=new HashSet<Item>(items);Items.RemoveAll(matches.Contains);
        foreach(var item in items)ForgetItem(item);
        if(items.Any(i=>i.Output==lastPath))lastPath=Items.LastOrDefault(i=>i.Output!=null)?.Output;
        view.Refresh();
        updating=false;
        if(Queue.SelectedIndex==-1&&Queue.Items.Count>0)Queue.SelectedIndex=Math.Max(0,Math.Min(index,Queue.Items.Count-1));
        if(Queue.Items.Count==0&&Items.Count>0)Combo("StatusFilter").SelectedIndex=0;
        if(Items.Count==0)ClearItems();else{goal=0;Selection();UpdateAll();}
    }
    bool Match(object o) {
        var item=o as Item;if(item==null)return false;
        switch(Combo("StatusFilter").SelectedIndex) {
            case 1:return item.Waiting||item.Status==State.Running;
            case 2:return item.Status==State.Success;
            case 3:return item.Status==State.Review;
            case 4:return item.Status==State.Skipped;
            case 5:return item.Status==State.Failed;
            default:return true;
        }
    }
    void ApplyFilter(){
        var last=Current;
        updating=true;
        view.Filter=Combo("StatusFilter").SelectedIndex==0?null:(Predicate<object>)Match;
        if(last!=null&&view.Contains(last))Queue.SelectedItem=last;else Queue.SelectedIndex=Queue.Items.Count>0?0:-1;
        updating=false;
        if(Current!=null)Queue.ScrollIntoView(Current);
        Visible("NoMatch",Queue.Items.Count==0);
        Selection();UpdateActions();ScheduleThumbs();
    }
    void UpdateCounts(){
        int[] stats=new int[6];stats[0]=Items.Count;
        foreach(var i in Items)stats[i.Waiting||i.Status==State.Running?1:i.Status==State.Success?2:i.Status==State.Review?3:i.Status==State.Skipped?4:5]++;
        var filter=Combo("StatusFilter");
        for(int i=0;i<stats.Length;i++){
           var obj=(ComboBoxItem)filter.Items[i];string label=filters[i]+"   "+stats[i];
           if(!label.Equals(obj.Content))obj.Content=label;
        }
        Txt("Total").Text=Items.Count+" 张";
        var segments=new List<string>();
        for(int k=2;k<stats.Length;k++)if(stats[k]>0)segments.Add(filters[k]+" "+stats[k]);
        if(segments.Count==0)segments.Add(stats[1]+" 张待处理");
        var summary=String.Join("    ",segments);
        Txt("Counts").Text=summary;Txt("Counts").ToolTip=summary;
        Visible("Retry",!IsBusy&&stats[5]>0);
        if(processing!=null){
            Txt("ProgressNumbers").Text=$"{processed} / {goal}";
            SetProgress(processed/(double)Math.Max(1,goal));
        }
    }
    void SetProgress(double fraction) {
        progress=fraction;Get<Border>("ProgressFill").Width=Math.Max(0,Get<Border>("ProgressTrack").ActualWidth*fraction);
    }
    void UpdateAll(){
        bool empty=Items.Count==0;
        Visible("Empty",empty);Visible("Active",!empty);
        Visible("SelectedOnly",!empty);Visible("NoMatch",Queue.Items.Count==0);
        if(!IsBusy){
            Visible("ShowFolder",!empty&&lastPath!=null);
            Visible("ProgressBox",!empty&&goal>0);
        }
        SetOutput(options.Folder);UpdateCounts();UpdateActions();ScheduleThumbs();
    }
    Item[] Targets(){
        if(Only)return Queue.SelectedItems.Cast<Item>().ToArray();
        var waiting=Items.Where(j=>j.Waiting).ToArray();
        if(waiting.Length>0)return waiting;
        var pending=Items.Where(j=>j.Status==State.Review||j.Status==State.Failed).ToArray();
        if(pending.Length>0&&Auto)return pending;
        return Items.ToArray();
    }
    void UpdateActions(){
        if(updating)return;
        Btn("Accept").IsEnabled=!IsBusy&&compare.After!=null;
        Btn("ManualReview").IsEnabled=!IsBusy&&Current!=null;
        if(IsBusy)return;
        var next=Targets();var count=next.Length;
        bool allDone=Items.Count>0&&Items.All(i=>i.Status==State.Success||i.Status==State.Skipped);
        string title="一键解混淆";
        if(count>0) {
            if(Only)title="处理选中项";
            else if(!Auto)title="按指定方式处理";
            else if(allDone)title="重新处理";
            else if(!Items.Any(i=>i.Waiting))title="重试未完成项";
            title+="  ·  "+count+" 张";
        }
        Txt("StartTitle").Text=title;Btn("Start").IsEnabled=count>0;
        Btn("Start").ToolTip=Only?"仅处理队列中选中的图片  (Ctrl+Enter)":(Items.Any(i=>i.Waiting)?"处理所有待处理图片，含被筛选隐藏的项  (Ctrl+Enter)":"再次处理并另存，已有结果会保留  (Ctrl+Enter)");
    }
    void SetBusy(bool value){
        bool run=processing!=null;
        foreach(string name in new[]{"Configuration","ResetSettings","ImportButtons","DemoBtn","MoreFiles","Retry","ManualReview","Accept"})
            Get<FrameworkElement>(name).IsEnabled=!value;
        Visible("Running",value);Visible("Start",!value);
        Btn("PauseBtn").IsEnabled=run;Btn("PauseBtn").Content="暂停";Btn("CancelBtn").IsEnabled=true;
        Visible("ProgressBox",value||goal>0);Visible("ShowFolder",!value&&lastPath!=null);
        if(value){Visible("Toast",false);Visible("Retry",false);}
        else UpdateActions();
    }
    void Start(){
       if(IsBusy)return;
       var jobs=Targets();if(jobs.Length==0)return;
       if(jobs.Any(j=>j.Status==State.Success)&&MessageBox.Show(this,"所选范围中包含已还原的图片。继续会从原图重新处理并另存一份结果。","重新处理",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
       RunSelected(jobs,ReadOptions());
    }
    void RunSelected(Item[] jobs,Settings cfg){
       if(IsBusy||jobs.Length==0)return;
       WorkTask=Run(jobs,cfg);
    }
    internal async Task Run(Item[] jobs,Settings cfg) {
        if(IsBusy||jobs.Length==0)return;
        try{cfg.Validate();}catch(Exception ex){Msg(ex.Message);return;}
        processing=new CancellationTokenSource();gate=new ManualResetEventSlim(true);paused=false;
        var token=processing.Token;
        processed=0;goal=jobs.Length;
        var old=jobs.ToDictionary(j=>j,j=>j.Status);
        int restored=0,skipped=0,review=0,failed=0;
        SetBusy(true);
        Txt("ProgressLabel").Text=cfg.Mode==Method.Auto?"正在识别并还原":"正在还原";UpdateCounts();
        Txt("ProgressMetric").Text="";Get<StackPanel>("ProgressBox").ToolTip=null;
        runClock.Restart();counterTimer.Start();
        try{
            await Batch.Run(jobs,cfg,new WorkControl(token,gate),item=>{
               Dispatcher.Invoke(()=>{
                   item.Begin();refreshQueued=true;
                   if(item==Current){Visible("ReviewLine",false);Txt("SelectedInfo").Text="正在处理…";}
               });
            },(item,outcome)=>{
               Dispatcher.Invoke(()=>{
                  if(outcome.Status==State.Canceled&&(old[item]==State.Success||old[item]==State.Review)){
                     outcome.Status=old[item];outcome.Preserve=true;outcome.Note="已取消再次处理，保留之前的结果";
                  } else {
                    if(outcome.Status!=State.Canceled)processed++;
                    if(outcome.Status==State.Success){lastPath=outcome.Path;restored++;}
                    if(outcome.Status==State.Review)review++;
                    if(outcome.Status==State.Skipped)skipped++;
                    if(outcome.Status==State.Failed)failed++;
                  }
                  item.Assign(outcome);TouchThumb(item);
                  refreshQueued=true;
                  if(Combo("StatusFilter").SelectedIndex>0)filterChanged=true;
                  if(item==Current)Selection();
               });
            });
        }catch(Exception ex){Debug.WriteLine(ex);Msg(PictureIO.Problem(ex));}
        finally{
           bool stopped=processing.IsCancellationRequested;
           runClock.Stop();counterTimer.Stop();refreshQueued=filterChanged=false;
           processing.Dispose();processing=null;gate.Dispose();gate=null;paused=false;
           foreach(var j in jobs.Where(x=>x.Status==State.Running))j.Assign(new Outcome{Status=State.Failed,Note="处理未完成，可重新尝试"});
           if(Combo("StatusFilter").SelectedIndex>0){
             ApplyFilter();
             if(Queue.Items.Count==0)Combo("StatusFilter").SelectedIndex=0;
           }
           SetBusy(false);
           Txt("ProgressLabel").Text=stopped?"处理已停止":failed>0?"处理结束":review>0?"有结果待确认":"处理完成";
           Txt("ProgressNumbers").Text=processed+" / "+goal;
           UpdateSpeed(true);
           SetProgress(processed/(double)Math.Max(1,goal));
           UpdateAll();
           if(Current==null&&Queue.Items.Count>0)Queue.SelectedIndex=0;
           if(!stopped&&restored>0&&Current?.Status!=State.Success&&!Only&&Combo("StatusFilter").SelectedIndex==0){
               Queue.SelectedItem=jobs.First(j=>j.Status==State.Success);Queue.ScrollIntoView(Current);
           }
           if(Only&&jobs.Length>1){Msg("选中项已处理，已另存 "+restored+" 张");}
           if(stopped)Msg("已保存的结果会保留，可继续处理剩余图片");
           if(!stopped&&failed>0)Msg("有 "+failed+" 张失败，可在队列中查看原因或重试",4);
           if(closing)_=Dispatcher.BeginInvoke(new Action(Close));
        }
    }
    void Pause(){
        if(gate==null||processing.IsCancellationRequested)return;
        paused=!paused;
        if(paused){gate.Reset();runClock.Stop();}else{runClock.Start();gate.Set();}
        UpdateSpeed();
        Btn("PauseBtn").Content=paused?"继续":"暂停";Txt("ProgressLabel").Text=paused?"已暂停":"正在处理";
    }
    void Cancel(){
        importing?.Cancel();processing?.Cancel();gate?.Set();
        Btn("CancelBtn").IsEnabled=false;Btn("PauseBtn").IsEnabled=false;
        Txt("ProgressLabel").Text="正在停止…";
    }
    void PrepareManual(){
        var item=Current;if(IsBusy||item==null)return;
        int idx=Math.Max(0,Combo("CandidateBox").SelectedIndex);
        Queue.SelectedItem=null;Queue.SelectedItem=item;
        Radio("ManualMode").IsChecked=true;Box("SelectedOnly").IsChecked=true;
        if(item.Options.Length>0){
            var plan=item.Options[idx].Plan;
            Combo("MethodList").SelectedIndex=Array.IndexOf(manualMethods,plan.Mode);
            Combo("Direction").SelectedIndex=plan.Forward?1:0;Combo("Times").SelectedIndex=plan.Times-1;
        }
        UpdateActions();Get<ScrollViewer>("SetupScroll").ScrollToTop();
    }
    void Adopt(){
        var item=Current;int n=Combo("CandidateBox").SelectedIndex;
        if(IsBusy||item==null||item.Status!=State.Review||n<0||n>=item.Options.Length||compare.After==null)return;
        var cfg=item.Options[n].Plan.Copy();cfg.Folder=options.Folder;RunSelected(new[]{item},cfg);
    }
 }
}

