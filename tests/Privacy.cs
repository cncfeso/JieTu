using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
namespace Jietu {
 internal static partial class Choose {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    private static extern void SHParseDisplayName(string path,IntPtr bind,out IntPtr pidl,uint request,out uint received);
    [DllImport("shell32.dll",PreserveSig=false)]
    private static extern void SHCreateShellItemArrayFromIDLists(uint count,[In]IntPtr[] ids,out SelectedItems items);

    // Configure the real Windows pickers without opening a dialog in the user's session.
    internal static void VerifyPickers(string[] paths){
        foreach(bool folders in new[]{false,true}){
            var dialog=(FileDialog)new OpenShell();
            try{
                Configure(dialog,folders,"测试");
                dialog.GetOptions(out uint flags);
                var required=DontAddToRecent|NoDirectoryChange|MustExist|FileSystem|(folders?PickFolders:MultiSelect|FileMustExist);
                if((flags&required)!=required)throw new Exception("Flags missing "+flags.ToString("X"));
                if(!folders){dialog.GetFileTypeIndex(out var index);if(index!=1)throw new Exception("Image filter missing");}
                Console.WriteLine("Windows "+(folders?"folder":"image")+" flags 0x"+flags.ToString("X"));
            }finally{Marshal.ReleaseComObject(dialog);}
        }
        var ids=new IntPtr[paths.Length];SelectedItems list=null;
        try{
            for(int i=0;i<paths.Length;i++)SHParseDisplayName(Path.GetFullPath(paths[i]),IntPtr.Zero,out ids[i],0,out _);
            SHCreateShellItemArrayFromIDLists((uint)paths.Length,ids,out list);
            if(!ReadPaths(list).SequenceEqual(paths.Select(p=>Path.GetFullPath(p)),StringComparer.OrdinalIgnoreCase))
                throw new Exception("Multiselect paths changed.");
        }finally{
            if(list!=null)Marshal.ReleaseComObject(list);
            foreach(var id in ids)if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);
        }
    }
 }
 internal static partial class Check {
    static void CheckPrivacy(string root){
        Directory.CreateDirectory(root);
        var other=Path.Combine(root,".jietu-"+Guid.NewGuid().ToString("N")+".part");
        File.WriteAllText(other,"Unrelated unfinished work");
        var data=new Pic(48,48,Enumerable.Range(0,48*48).Select(x=>x+unchecked((int)0xFF001100)).ToArray());
        var ctl=new WorkControl();
        Directory.CreateDirectory(Path.Combine(root,"同名 测试_已还原.png"));
        var jobs=Enumerable.Range(0,24).Select(i=>Task.Run(()=>PictureIO.Save(data,"同名 测试.png","",root,ctl))).ToArray();
        Task.WaitAll(jobs);
        var files=jobs.Select(task=>task.Result).ToArray();
        Require(files.Distinct(StringComparer.OrdinalIgnoreCase).Count()==jobs.Length,"concurrent no overwrite");
        var compatible=PngOutput.CompatibleWrite(data,root,"同名 测试",ctl);
        foreach(string path in files.Concat(new[]{compatible})){
            Require(File.Exists(path)&&PictureIO.Load(path).Data.SequenceEqual(data.Data),"saved image intact");
            using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))Require(f.Length>0,"file handle released");
        }
        Require(Directory.GetFiles(root,"*.part").Single()==other&&File.ReadAllText(other)=="Unrelated unfinished work","leave other work untouched");
        File.Delete(other);
        Choose.VerifyPickers(files.Take(3).ToArray());
        Console.WriteLine("Concurrent saves, compatibility save, unlocked files, untouched foreign files and Windows selection flags verified.");
    }
 }
}
