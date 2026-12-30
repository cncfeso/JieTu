using System;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;

namespace Jietu {
 internal enum MapKind { Path, ProbeRanks, Pixel, ReversedPixel, Horizontal, Vertical }

 // A batch has one fixed settings snapshot. Only immutable integer layout tables
 // are shared by its workers. Source pixels, filenames, previews and results never
 // go in this map. A new batch starts empty even if all dimensions are identical.
 internal sealed class BatchResources {
    const int MaxEntries=128;
    readonly int maxUnits,pixelBudget;
    internal readonly int WorkerLimit;
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo {
        public uint Size,Load;
        public ulong Physical,Free,Page,PageFree,Address,AddressFree,Extended;
    }
    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryInfo info);
    static ulong AvailableMiB(){
        var info=new MemoryInfo{Size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
        return GlobalMemoryStatusEx(ref info)?info.Free>>20:2048;
    }
    public BatchResources():this(AvailableMiB()){}
    internal BatchResources(ulong availableMiB) {
        WorkerLimit=availableMiB<800?1:availableMiB<1600?2:availableMiB<3000?4:8;
        // Reserve room for decoding, sampling, rendering and PNG encoding before
        // allowing two large files to coexist. Use only a batch-local, bounded
        // layout table even if a long queue contains many different sizes.
        pixelBudget=WorkerLimit<=2?3600000:WorkerLimit<=4?6000000:
            availableMiB<4096?9000000:availableMiB<5120?17000000:21000000;
        maxUnits=(WorkerLimit<=2?8:WorkerLimit<=4?24:availableMiB<4096?48:128)*1024*1024/sizeof(int);
    }
    sealed class Entry {
        public long Id;
        public int Units;
        public Lazy<int[]> Data;
    }
    readonly object layouts=new object(),memory=new object();
    readonly Dictionary<long,LinkedListNode<Entry>> index=new Dictionary<long,LinkedListNode<Entry>>();
    readonly LinkedList<Entry> order=new LinkedList<Entry>();
    int units,inUse;
    public int[] Get(MapKind kind,int w,int h,int count,Func<int[]> create) {
        if(count>maxUnits/2)return create();
        long key=((long)kind<<32)|((long)w<<16)|(uint)h;
        LinkedListNode<Entry> node;
        lock(layouts) {
            if(index.TryGetValue(key,out node)){
                order.Remove(node);order.AddLast(node);
            } else {
                while(units+count>maxUnits||index.Count>=MaxEntries){
                    var first=order.First.Value;order.RemoveFirst();index.Remove(first.Id);units-=first.Units;
                }
                var entry=new Entry{Id=key,Units=count,Data=new Lazy<int[]>(create,LazyThreadSafetyMode.ExecutionAndPublication)};
                node=order.AddLast(entry);index.Add(key,node);units+=count;
            }
        }
        // No global lock during calculations. Concurrent requests for the same
        // completed table reuse its data without serializing unrelated images.
        try{return node.Value.Data.Value;}
        catch{
            lock(layouts){
                if(index.TryGetValue(key,out var current)&&current==node){
                    index.Remove(key);order.Remove(node);units-=count;
                }
            }
            throw;
        }
    }
    public int Acquire(int pixels,WorkControl work){
        int weight=pixels>=pixelBudget*2/3?pixelBudget:Math.Max(128000,pixels);
        while(true){
            work.Tick();
            lock(memory){
                if(weight<=pixelBudget-inUse){inUse+=weight;return weight;}
                Monitor.Wait(memory,80);
            }
        }
    }
    public void Release(int weight){
        lock(memory){inUse-=weight;Monitor.PulseAll(memory);}
    }
    public void Clear(){lock(layouts){order.Clear();index.Clear();units=0;}}
 }
}
