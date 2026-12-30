using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
namespace Jietu {
 internal sealed partial class Shell {
    readonly LinkedList<Item> recentThumbs=new LinkedList<Item>();
    readonly Dictionary<Item,LinkedListNode<Item>> thumbNodes=new Dictionary<Item,LinkedListNode<Item>>();
    internal int ThumbCount=>thumbNodes.Count;
    void TouchThumb(Item item){
        if(item?.Thumb==null)return;
        if(thumbNodes.TryGetValue(item,out var old)){
            recentThumbs.Remove(old);recentThumbs.AddLast(old);return;
        }
        thumbNodes.Add(item,recentThumbs.AddLast(item));
        if(thumbNodes.Count<=Batch.ThumbLimit)return;
        var expired=recentThumbs.First.Value;
        recentThumbs.RemoveFirst();thumbNodes.Remove(expired);expired.Thumb=null;
    }
    void ForgetItem(Item item){
        if(thumbNodes.TryGetValue(item,out var node)){
            recentThumbs.Remove(node);thumbNodes.Remove(item);
        }
        thumbnailPending.Remove(item);item.ReleasePreview();
    }
    bool thumbsQueued;
    void ScheduleThumbs(){
        if(thumbsQueued||IsBusy||closed||Items.Count==0)return;
        thumbsQueued=true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
           thumbsQueued=false;
           if(IsBusy||closed||Items.Count==0)return;
           // Only request thumbnails for realized rows. Thousands of files can remain virtual.
           void Walk(DependencyObject o) {
             if(o is ListBoxItem row) {
                var i=row.DataContext as Item;
                if(i?.Thumb!=null)TouchThumb(i);
                else if(i!=null&&!thumbnailPending.Contains(i)&&thumbnailPending.Count<30)RequestThumbnail(i,row);
                return;
             }
             for(int k=0;k<VisualTreeHelper.GetChildrenCount(o);k++)Walk(VisualTreeHelper.GetChild(o,k));
           }
           Walk(Queue);
        }));
    }
    async void RequestThumbnail(Item item,ListBoxItem row) {
        thumbnailPending.Add(item);
        try {
            await thumbnailLimiter.WaitAsync();
            try{
                if(IsBusy||closed||item.Thumb!=null||!thumbnailPending.Contains(item)||!row.IsVisible||row.DataContext!=item)return;
                var small=await Task.Run(()=>PictureIO.Thumbnail(item.Source,90));
                if(item.Thumb==null&&small!=null&&!closed&&thumbnailPending.Contains(item)&&row.DataContext==item){
                    item.Thumb=small;TouchThumb(item);
                }
            }finally{thumbnailLimiter.Release();}
        }catch(Exception){/* Decoding failures are reported by full preview and batch. */}
        finally{thumbnailPending.Remove(item);}
    }
    void Selection(){
        var item=Current;
        quiet=true;
        try {
            var combo=Combo("CandidateBox");int sel=combo.SelectedIndex;
            bool same=ReferenceEquals(combo.Tag,item);
            combo.Items.Clear();combo.Tag=item;
            bool review=item?.Status==State.Review;
            bool pick=review&&item.Options.Length>0;
            if(pick){
              for(int i=0;i<item.Options.Length;i++)combo.Items.Add("候选 "+(i+1)+"   "+item.Options[i].Plan.Description);
              combo.SelectedIndex=same&&sel>=0&&sel<item.Options.Length?sel:0;
            }
            Visible("ReviewLine",review);Visible("Accept",pick);Visible("CandidateBox",pick);
            Visible("Reveal",item!=null&&(!item.IsDemo||item.Output!=null));
            Visible("ViewOptions",false);
            Txt("SelectedName").Text=item?.Name??"未选中图片";
            Txt("SelectedName").ToolTip=item?.Location;
            if(item!=null)SelectionInfo(item);
            else{Txt("SelectedInfo").Text="";Txt("SelectedInfo").ToolTip=null;}
            Btn("ManualReview").IsEnabled=!IsBusy;
        }finally{quiet=false;}
        Preview();
    }
    void SelectionInfo(Item item){
        bool issue=item.Status==State.Failed||item.Status==State.Review||item.Status==State.Canceled;
        string detail=item.Status==State.Success?item.Detail+"    ·    "+item.SizeLine:
               item.Status==State.Skipped?"未发现明显混淆    ·    "+item.SizeLine:
               issue?item.Explanation:item.SizeLine;
        Txt("SelectedInfo").Text=detail;Txt("SelectedInfo").ToolTip=item.Explanation;
        Txt("SelectedInfo").SetResourceReference(TextBlock.ForegroundProperty,
            item.Status==State.Failed?"Error":item.Status==State.Review?"Warning":item.Status==State.Success?"Accent":"Muted");
    }
    void AdjustView() {
        compare.ShowMode(Radio("OriginalView").IsChecked==true?0:Radio("ResultView").IsChecked==true?2:1);
    }
    void Preview(){
        previewCancel?.Cancel();
        PreviewTask=LoadSelection();
    }
    void Note(string message) {
        Txt("PreviewNote").Text=message;Visible("PreviewMessage",!String.IsNullOrEmpty(message));
    }
    class PairResult {
        public BitmapSource Input,Output,Small;
        public int W,H;
    }
    PairResult ReadPreview(Item item,string file,Settings plan,int size,WorkControl control) {
       control.Tick();item.CheckFile();var pic=PictureIO.Load(item.Source);
       control.Tick();
       var main=new PairResult{Input=PictureIO.Preview(pic,size),W=pic.W,H=pic.H};
       if(size<50000)main.Small=PictureIO.Preview(pic,88);
       control.Tick();
       if(file!=null){
           var dst=PictureIO.Load(file);
           if(dst.W!=pic.W||dst.H!=pic.H)throw new InvalidDataException("结果尺寸已变化，无法对比");
           main.Output=PictureIO.Preview(dst,size);
       } else if(plan!=null) {
           main.Output=PictureIO.Preview(Transform.Apply(pic,plan,control),size);
       }
       return main;
    }
    Settings Candidate(Item item){
        int n=Combo("CandidateBox").SelectedIndex;
        return item!=null&&item.Status==State.Review&&n>=0&&n<item.Options.Length?item.Options[n].Plan:null;
    }
    async Task LoadSelection(){
        compare.Put(null,null);Btn("Expand").IsEnabled=false;Btn("Accept").IsEnabled=false;
        var item=Current;
        if(item==null||closed){Note(null);return;}
        var plan=Candidate(item);string output=item.Status==State.Success?item.Output:null;
        var local=new CancellationTokenSource();previewCancel=local;var token=local.Token;
        try {
            Note("正在读取…");
            await Task.Delay(40,token);
            await previewLimiter.WaitAsync(token);
            PairResult pair;
            try{pair=await Task.Run(()=>ReadPreview(item,output,plan,1800,new WorkControl(token)),token);}
            finally{previewLimiter.Release();}
            if(closed||item!=Current||token.IsCancellationRequested)return;
            if(item.Thumb==null&&pair.Small!=null)item.Thumb=pair.Small;
            TouchThumb(item);
            if(item.Status==State.Pending)Txt("SelectedInfo").Text=pair.W+" × "+pair.H+"    "+item.FileSize;
            compare.Put(pair.Input,pair.Output);compare.Divider=.42;
            Visible("ViewOptions",pair.Output!=null);
            if(pair.Output!=null&&Radio("OriginalView").IsChecked==true)Radio("CompareView").IsChecked=true;
            AdjustView();
            Btn("Expand").IsEnabled=true;Btn("Accept").IsEnabled=plan!=null&&pair.Output!=null&&!IsBusy;
            Note(null);
        } catch(OperationCanceledException){}
        catch(Exception ex){
            if(!closed&&item==Current&&!token.IsCancellationRequested)Note(PictureIO.Problem(ex));
        } finally {
            if(previewCancel==local)previewCancel=null;local.Dispose();
        }
    }
    async void OpenViewer(){
        if(expanding||compare.Before==null||Current==null)return;
        expanding=true;
        var item=Current;var opt=Candidate(item);var output=item.Status==State.Success?item.Output:null;
        try{
           var pair=new PairResult{Input=compare.Before,Output=compare.After};
           if(Math.Max(compare.Before.PixelWidth,compare.Before.PixelHeight)>=1800){
               Note("正在加载原始尺寸…");
               pair=await Task.Run(()=>ReadPreview(item,output,opt,65536,new WorkControl()));
           }
           if(!closed&&Current==item){
               Note(null);var dialog=new Viewer(this,item.Name,pair.Input,pair.Output,compare.Mode);dialog.ShowDialog();
           }
        }catch(Exception ex){if(!closed)Note(PictureIO.Problem(ex));}
        finally{expanding=false;}
    }
 }
}
