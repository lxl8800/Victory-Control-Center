using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class SharedSaves {
    static readonly string[] Names={"saves","storage"};

    internal static string Prepare(string gameFile,Func<bool> running){
        if(running())throw new InvalidOperationException("请先退出正在运行的游戏。");
        string darner=Program.Exe;
        var binary=VictoryUpdater.Inspect(darner);
        if(!binary.Verified||!binary.Darner)return "";
        string cwd=Path.GetDirectoryName(Path.GetFullPath(gameFile));
        uint title=LarpLayer.TitleId(cwd);
        if(title==0)throw new InvalidDataException("MicrosoftGame.config 未提供有效 TitleId，无法确认要共享的存档。");
        string id=title.ToString("X8",CultureInfo.InvariantCulture);
        string source=Path.Combine(DarnerData(darner,cwd,id),id);
        string local=Path.Combine(LarpLayer.Data,id);
        if(running())throw new InvalidOperationException("检测到游戏已启动，请退出后重新切换。");
        Connect(local,source);
        return source;
    }

    static string DarnerData(string exe,string cwd,string id){
        string realHome=Program.Home(true,cwd);
        string local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if(String.IsNullOrWhiteSpace(local))local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string picks=Path.Combine(local,"darner","folders.txt");
        if(String.IsNullOrEmpty(Program.LayerVariable(true,"HOME"))&&File.Exists(picks)){
            var settings=Program.ReadSettings(picks);
            string moving,picked;
            if(settings.TryGetValue("MOVE_HOME_FROM",out moving)&&moving!="")
                throw new InvalidOperationException("Darner 仍有待迁移的存档目录，请先完成 Darner 自身的目录迁移。");
            if(settings.TryGetValue("DARNER_HOME",out picked)&&picked!="")
                realHome=Path.GetFullPath(Path.IsPathRooted(picked)?picked:Path.Combine(cwd,picked));
        }
        var start=VictoryCapabilities.Probe(exe,"config",cwd);
        string isolated=VictoryCapabilities.IsolateDarnerHome(start);
        start.EnvironmentVariables["LOCALAPPDATA"]=isolated;
        Program.ConfigureLayer(start,true);
        string stderr;
        string output=VictoryCapabilities.ReadProbe(start,6000,out stderr);
        string path=CacheLocation.Parse(output,cwd,"data_dir");
        if(RuntimeManager.SamePath(path,Path.Combine(isolated,"data"))){
            if(!Directory.Exists(realHome)&&Directory.Exists(Path.Combine(Program.Home(false,cwd),"data",id)))
                throw new InvalidOperationException("检测到旧版 Victory 存档，先通过 Darner 完成迁移，再切换 Larp。");
            return Path.Combine(realHome,"data");
        }
        if(CacheLocation.ContainsPath(isolated,path))throw new IOException("Darner 未返回可共享的存档目录。");
        return path;
    }

    internal static void Connect(string local,string source){
        local=ResolvedLocation(local);
        source=ResolvedLocation(source);
        if(RuntimeManager.SamePath(local,source))return;
        if(CacheLocation.PathsOverlap(local,source))throw new IOException("Larp 和 Darner 的存档目录存在异常的父子关系。");
        var changes=new List<LinkChange>();
        foreach(string name in Names){
            string from=Path.Combine(local,name),to=ResolvedLocation(Path.Combine(source,name));
            if(CacheLocation.PathsOverlap(local,to))
                throw new IOException("Darner 存档目录与 Larp 数据目录重叠："+to);
            if(NeedsLink(from,to))changes.Add(new LinkChange(from,to));
        }
        if(changes.Count==0)return;
        Directory.CreateDirectory(local);
        foreach(var change in changes)Directory.CreateDirectory(change.Target);
        try{
            foreach(var change in changes)change.Install();
        }catch(Exception failure){
            var errors=new List<Exception>{failure};
            for(int i=changes.Count-1;i>=0;i--){
                try{changes[i].Restore();}catch(Exception e){errors.Add(e);}
            }
            if(errors.Count>1)throw new AggregateException("存档链接回退未完成，请核对原存档目录。",errors);
            throw;
        }
        foreach(var change in changes)change.DiscardPlaceholder();
    }

    sealed class LinkChange {
        readonly string path,placeholder;
        internal readonly string Target;
        bool installed,moved;
        internal LinkChange(string path,string target){
            this.path=path;Target=target;
            placeholder=path+".vcc-"+Guid.NewGuid().ToString("N")+"-empty";
        }
        internal void Install(){
            if(!NeedsLink(path,Target))throw new IOException("Larp 存档目录刚刚被修改，请重新切换。");
            if(Directory.Exists(path)){Directory.Move(path,placeholder);moved=true;}
            Junction.Create(path,Target);
            installed=true;
        }
        internal void Restore(){
            if(installed){
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0||
                    !RuntimeManager.SamePath(Junction.FinalPath(path),Target))
                    throw new IOException("存档链接发生变化，保留原目录以便核对："+path);
                Directory.Delete(path);
            }
            if(moved)Directory.Move(placeholder,path);
        }
        internal void DiscardPlaceholder(){
            if(!moved)return;
            try{RemoveEmptyDirectories(placeholder);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    static bool NeedsLink(string from,string to){
        FileAttributes? attributes=Attributes(from);
        if(attributes==null)return true;
        if(Directory.Exists(from)&&RuntimeManager.SamePath(Junction.FinalPath(from),to))return false;
        if((attributes.Value&FileAttributes.Directory)==0||(attributes.Value&FileAttributes.ReparsePoint)!=0||ContainsData(from))
            throw new IOException("Larp 有独立存档或不同的存档链接，VCC 已保留原目录。\n\n"+from);
        return true;
    }
    static bool ContainsData(string directory){
        foreach(string entry in Directory.EnumerateFileSystemEntries(directory)){
            var attributes=File.GetAttributes(entry);
            if((attributes&FileAttributes.Directory)==0||(attributes&FileAttributes.ReparsePoint)!=0||ContainsData(entry))return true;
        }
        return false;
    }
    static void RemoveEmptyDirectories(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("存档目录已经变化。");
        foreach(string directory in Directory.EnumerateDirectories(path))RemoveEmptyDirectories(directory);
        Directory.Delete(path);
    }

    static FileAttributes? Attributes(string path){
        try{return File.GetAttributes(path);}
        catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
    }
    static string ResolvedLocation(string path){
        string full=Path.GetFullPath(path);
        if(Directory.Exists(full))return Junction.FinalPath(full);
        string parent=Path.GetDirectoryName(full);
        if(parent==null||Attributes(full)!=null)throw new IOException("存档路径无法作为目录使用："+full);
        return Path.Combine(ResolvedLocation(parent),Path.GetFileName(full));
    }

    internal static bool Test(){
        string root=Path.Combine(Path.GetTempPath(),"VCC-shared-save-"+Guid.NewGuid().ToString("N"));
        string local=Path.Combine(root,"larp"),source=Path.Combine(root,"darner"),conflict=Path.Combine(root,"other");
        Directory.CreateDirectory(Path.Combine(source,"saves"));
        Directory.CreateDirectory(Path.Combine(conflict,"storage"));
        Directory.CreateDirectory(Path.Combine(local,"storage","empty"));
        File.WriteAllText(Path.Combine(local,"settings.ini"),"graphics");
        File.WriteAllText(Path.Combine(source,"saves","test"),"progress");
        File.WriteAllText(Path.Combine(conflict,"storage","different"),"keep");
        try{
            try{Connect(conflict,source);return false;}catch(IOException){}
            if(Directory.Exists(Path.Combine(conflict,"saves"))||!File.Exists(Path.Combine(conflict,"storage","different")))return false;
            Connect(local,source);
            Connect(local,source);
            File.WriteAllText(Path.Combine(local,"storage","test"),"shared");
            return File.ReadAllText(Path.Combine(local,"saves","test"))=="progress"&&
                File.ReadAllText(Path.Combine(source,"storage","test"))=="shared"&&
                File.ReadAllText(Path.Combine(local,"settings.ini"))=="graphics";
        }finally{
            foreach(string name in Names){
                string path=Path.Combine(local,name);
                var attributes=Attributes(path);
                if(attributes!=null&&(attributes.Value&FileAttributes.ReparsePoint)!=0)Directory.Delete(path);
            }
            Directory.Delete(root,true);
        }
    }

    static class Junction {
        const uint BackupSemantics=0x02000000,OpenReparsePoint=0x00200000;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool CreateDirectory(string name,IntPtr security);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle handle,StringBuilder path,uint size,uint flags);
        [DllImport("kernel32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] data,int size,IntPtr output,int outputSize,out int returned,IntPtr overlapped);

        static SafeFileHandle Open(string path,uint access,uint flags){
            var handle=CreateFile(path,access,7,IntPtr.Zero,3,flags|BackupSemantics,IntPtr.Zero);
            if(!handle.IsInvalid)return handle;
            var error=new Win32Exception(Marshal.GetLastWin32Error());
            handle.Dispose();
            throw new IOException("无法访问存档目录："+path,error);
        }
        internal static string FinalPath(string path){
            using(var handle=Open(path,0,0)){
                var buffer=new StringBuilder(32768);
                uint written=GetFinalPathNameByHandle(handle,buffer,(uint)buffer.Capacity,0);
                if(written==0||written>=buffer.Capacity)throw new IOException("无法确认存档路径："+path);
                string resolved=buffer.ToString();
                if(resolved.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))return @"\\"+resolved.Substring(8);
                return resolved.StartsWith(@"\\?\",StringComparison.Ordinal)?resolved.Substring(4):resolved;
            }
        }
        internal static void Create(string path,string target){
            if(!System.Text.RegularExpressions.Regex.IsMatch(target,@"\A[A-Za-z]:\\"))
                throw new IOException("共享存档需要本地磁盘目录："+target);
            byte[] substitute=Encoding.Unicode.GetBytes(@"\??\"+target);
            byte[] print=Encoding.Unicode.GetBytes(target);
            byte[] payload;
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream)){
                writer.Write(0xA0000003u);
                writer.Write((ushort)(12+substitute.Length+print.Length));
                writer.Write((ushort)0);
                writer.Write((ushort)0);
                writer.Write((ushort)substitute.Length);
                writer.Write((ushort)(substitute.Length+2));
                writer.Write((ushort)print.Length);
                writer.Write(substitute);writer.Write((ushort)0);
                writer.Write(print);writer.Write((ushort)0);
                payload=stream.ToArray();
            }
            if(payload.Length>16384)throw new IOException("存档目录路径过长。");
            if(!CreateDirectory(path,IntPtr.Zero))
                throw new IOException("无法预留存档链接路径："+path,new Win32Exception(Marshal.GetLastWin32Error()));
            try{
                using(var handle=Open(path,0x40000000,OpenReparsePoint)){
                    int ignored;
                    if(!DeviceIoControl(handle,0x000900A4,payload,payload.Length,IntPtr.Zero,0,out ignored,IntPtr.Zero))
                        throw new IOException("无法建立存档目录链接："+path,new Win32Exception(Marshal.GetLastWin32Error()));
                }
                if(!RuntimeManager.SamePath(FinalPath(path),target))throw new IOException("存档链接验证失败："+path);
            }catch{
                Directory.Delete(path);
                throw;
            }
        }
    }
}
