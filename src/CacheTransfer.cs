using System;
using System.Collections.Generic;
using System.IO;

sealed class CacheTransfer:IDisposable {
    static readonly string[] Folders={"shaders","pipelines"};
    readonly string destination,stage;
    readonly List<string> copied=new List<string>();
    internal long Bytes {get;private set;}

    CacheTransfer(string target){
        destination=Path.GetFullPath(target);
        stage=Path.Combine(destination,".vcc-cache-copy-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
    }
    internal static bool HasTargetCache(string target){
        foreach(string name in Folders){
            string path=Path.Combine(target,name);
            if(Directory.Exists(path)||File.Exists(path))return true;
        }
        return false;
    }
    static void CheckCancel(Func<bool> cancelled){if(cancelled())throw new OperationCanceledException();}
    static void CheckLocalFolders(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("复制缓存不支持符号链接或目录联接："+dir.FullName);
    }
    internal static CacheTransfer Prepare(string source,string target,Func<bool> cancelled,Action<long> report){
        if(CacheLocation.PathsOverlap(source,target))throw new IOException("新旧缓存目录必须是彼此独立的文件夹。");
        if(!Directory.Exists(source)||!Directory.Exists(target))throw new DirectoryNotFoundException("新旧缓存位置必须是有效目录，请刷新统计后重试。");
        CheckLocalFolders(source);CheckLocalFolders(target);
        if(HasTargetCache(target))throw new IOException("新位置已有着色器或管线目录。请选择另一个目录，或只切换位置。");
        CheckCancel(cancelled);
        var copy=new CacheTransfer(target);
        try{
            var buffer=new byte[1024*1024];
            var clock=System.Diagnostics.Stopwatch.StartNew();
            foreach(string name in Folders){
                string from=Path.Combine(source,name);
                if(!Directory.Exists(from))continue;
                copy.CopyTree(from,Path.Combine(copy.stage,name),buffer,cancelled,delegate(long length){
                    copy.Bytes+=length;
                    if(clock.ElapsedMilliseconds>=300){report(copy.Bytes);clock.Restart();}
                });
                copy.copied.Add(name);
            }
            if(copy.copied.Count==0)throw new IOException("原缓存目录已不存在，请刷新统计后重试。");
            CheckCancel(cancelled);
            return copy;
        }catch{copy.Dispose();throw;}
    }
    void CopyTree(string source,string target,byte[] buffer,Func<bool> cancelled,Action<long> report){
        CheckCancel(cancelled);
        if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)throw new IOException("缓存包含链接，未复制："+source);
        Directory.CreateDirectory(target);
        foreach(string from in Directory.EnumerateFileSystemEntries(source)){
            CheckCancel(cancelled);
            var attributes=File.GetAttributes(from);
            if((attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("缓存包含链接，未复制："+from);
            string to=Path.Combine(target,Path.GetFileName(from));
            if((attributes&FileAttributes.Directory)!=0){CopyTree(from,to,buffer,cancelled,report);continue;}
            using(var input=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var output=new FileStream(to,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                int n;
                while((n=input.Read(buffer,0,buffer.Length))!=0){CheckCancel(cancelled);output.Write(buffer,0,n);report(n);}
            }
            File.SetLastWriteTimeUtc(to,File.GetLastWriteTimeUtc(from));
        }
    }
    internal void Commit(Action saveLocation){
        CheckLocalFolders(destination);
        if(HasTargetCache(destination))throw new IOException("新位置已有缓存，未覆盖任何文件。");
        var installed=new List<string>();
        try{
            foreach(string name in copied){Directory.Move(Path.Combine(stage,name),Path.Combine(destination,name));installed.Add(name);}
            saveLocation();
        }catch{
            foreach(string name in installed)Directory.Move(Path.Combine(destination,name),Path.Combine(stage,name));
            throw;
        }
    }
    public void Dispose(){
        if(!Directory.Exists(stage))return;
        string full=Path.GetFullPath(stage);
        if(!RuntimeManager.SamePath(Path.GetDirectoryName(full),destination)||!Path.GetFileName(full).StartsWith(".vcc-cache-copy-",StringComparison.Ordinal))
            throw new IOException("无法确认临时缓存目录。");
        CheckLocalFolders(full);
        Directory.Delete(full,true);
    }
}
