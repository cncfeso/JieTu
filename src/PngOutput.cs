using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace Jietu {
 // Only handles created with CreateNew in this operation are eligible for deletion.
 // Never scan a directory for .part files or touch files left by another process.
 internal static class PngOutput {
    const int FileRenameInfo=3,FileDispositionInfoEx=21;
    const int OnClose=8,Delete=1;
    const int AlreadyExists=183,FileExists=80;

    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle,int infoClass,[In] byte[] data,int bytes);

    static bool DeleteWhenClosed(SafeFileHandle h,bool enable) {
        var info=BitConverter.GetBytes(OnClose|(enable?Delete:0));
        return SetFileInformationByHandle(h,FileDispositionInfoEx,info,info.Length);
    }
    static bool RenameNew(SafeFileHandle h,string destination) {
        // FILE_RENAME_INFO on x64. ReplaceIfExists and RootDirectory stay zero.
        var name=Encoding.Unicode.GetBytes(Path.GetFullPath(destination));
        var data=new byte[24+name.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,data,16,4);
        Buffer.BlockCopy(name,0,data,20,name.Length);
        if(SetFileInformationByHandle(h,FileRenameInfo,data,data.Length))return true;
        int err=Marshal.GetLastWin32Error();
        if(err==AlreadyExists||err==FileExists||File.Exists(destination)||Directory.Exists(destination))return false;
        if(err==206)throw new PathTooLongException();
        if(err==5)throw new UnauthorizedAccessException();
        if(err==1||err==50||err==87||err==120)throw new UnsupportedRename();
        throw new IOException("无法完成保存",new Win32Exception(err));
    }
    sealed class UnsupportedRename:IOException {}
    static string NewPath(string folder)=>Path.Combine(folder,".jietu-"+Guid.NewGuid().ToString("N")+".part");

    static string Publish(string folder,string stem,WorkControl ctl,Func<string,bool> commit) {
        ctl.Tick();
        for(int i=1;i<=20000;i++){
            if((i&63)==0)ctl.Tick();
            string file=Path.Combine(folder,stem+"_已还原"+(i==1?"":" ("+i+")")+".png");
            if(File.Exists(file)||Directory.Exists(file))continue;
            if(commit(file))return file;
        }
        throw new IOException("同名文件过多，请换一个保存目录");
    }

    internal static string Write(Pic image,string folder,string stem,WorkControl ctl) {
        // Keep a single exclusive delete-on-close handle from creation through rename.
        // Cancellation, exceptions or process termination close it without publishing.
        try {
            using(var fs=new FileStream(NewPath(folder),FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.DeleteOnClose)) {
                var h=fs.SafeFileHandle;
                if(DeleteWhenClosed(h,true)){
                    ctl.Tick();
                    PictureIO.Encode(image,fs);
                    fs.Flush();
                    var result=Publish(folder,stem,ctl,file=>RenameNew(h,file));
                    if(!DeleteWhenClosed(h,false))
                        throw new IOException("保存结果时未能提交文件",new Win32Exception(Marshal.GetLastWin32Error()));
                    return result;
                }
            }
        }catch(UnsupportedRename){ /* Some file systems do not support renaming an open file. */ }
        return CompatibleWrite(image,folder,stem,ctl);
    }

    // Compatibility path for older Windows releases and file systems without
    // FileDispositionInfoEx. Normal cancellation/exception paths still clean up.
    internal static string CompatibleWrite(Pic image,string folder,string stem,WorkControl ctl) {
        ctl.Tick();string temp=NewPath(folder);bool own=false;
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536)){
                own=true;PictureIO.Encode(image,fs);fs.Flush();
            }
            return Publish(folder,stem,ctl,file=>{
                try{File.Move(temp,file);own=false;return true;}
                catch(IOException)when(File.Exists(file)||Directory.Exists(file)){return false;}
            });
        }finally{if(own)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
 }
}
