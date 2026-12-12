using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

sealed class CacheLocation {
    internal static string OverrideDirectory="";
    internal string Root="", Cwd="", Error="";
    internal bool Known {get{return !String.IsNullOrWhiteSpace(Root);}}
    internal static string WorkingDirectory(string game){
        try{if(!String.IsNullOrWhiteSpace(game)&&Directory.Exists(game))return Path.GetFullPath(game);}catch{}
        return AppDomain.CurrentDomain.BaseDirectory;
    }
    internal static string Parse(string output,string cwd,string key="cache_dir"){
        var m=Regex.Match(output??"",@"(?m)^\s*"+key+@"\s*:\s*([^\r\n]+)");
        if(!m.Success)throw new InvalidDataException("上游未返回 "+key+"。");
        string path=m.Groups[1].Value.Trim();
        if(String.IsNullOrWhiteSpace(path))throw new InvalidDataException(key+" 路径为空。");
        return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(cwd,path));
    }
    internal static string NormalizeOverride(string path){
        if(path=="")return "";
        if(path==null||!Regex.IsMatch(path,@"\A[A-Za-z]:[\\/]")||path.IndexOfAny(new[]{'\0','\r','\n','"'})>=0)
            throw new InvalidDataException("请选择本地磁盘上的完整缓存目录。");
        string full=Path.GetFullPath(path);
        if(RuntimeManager.SamePath(full,Path.GetPathRoot(full)))throw new InvalidDataException("请使用专门的缓存文件夹，不能选择磁盘根目录。");
        return full.TrimEnd('\\','/');
    }
    internal static bool ContainsPath(string root,string path){
        string prefix=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        string target=Path.GetFullPath(path).TrimEnd('\\')+"\\";
        return target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool PathsOverlap(string first,string second){return ContainsPath(first,second)||ContainsPath(second,first);}
    internal static void CheckWritable(string path,string cwd){
        foreach(string protectedPath in new[]{cwd,AppDomain.CurrentDomain.BaseDirectory,Program.Home(true,cwd)})
            if(ContainsPath(path,protectedPath))throw new InvalidDataException("请选择独立的缓存文件夹，不能使用游戏、启动器或 Darner 数据的根目录或其上级目录。");
        if(!Directory.Exists(path))throw new DirectoryNotFoundException("缓存文件夹不存在："+path);
        using(new FileStream(Path.Combine(path,".vcc-"+Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
    }
    internal static CacheLocation Resolve(string cwd,VictoryBinary binary,bool forTask=false,string proposedDirectory=null){
        var location=new CacheLocation{Cwd=cwd};
        if(binary==null||!binary.CanRun){
            location.Error="请先安装或确认可信的兼容层，才能读取实际缓存配置。";return location;
        }
        try{
            string exe=Program.Exe;
            var current=VictoryUpdater.Inspect(exe);
            if(!current.CanRun||!current.Matches(binary))throw new InvalidOperationException("兼容层文件已变化，请刷新。");
            string selected=proposedDirectory??OverrideDirectory;
            if(current.UsesDarnerRun){
                location.Root=DarnerOptions.RunFolder(cwd,true,selected);
                if(PathsOverlap(DarnerOptions.RunFolder(cwd,false),location.Root))
                    throw new InvalidDataException("缓存目录不能和 Darner 的存档目录重叠。");
                return location;
            }
            VictoryCapabilities.RequireCommand(exe,"config");
            var start=VictoryCapabilities.Probe(exe,"config",cwd);
            string probe=VictoryCapabilities.IsolateDarnerHome(start);
            Program.ConfigureLayer(start,current.Darner,selected);
            string stderr;
            string output=VictoryCapabilities.ReadProbe(start,6000,out stderr);
            location.Root=Parse(output,cwd);
            if(RuntimeManager.SamePath(location.Root,Path.Combine(probe,"cache")))
                location.Root=Path.Combine(forTask?Program.Home(true,cwd):Program.DataHome(true,cwd),"cache");
            if(current.Darner&&selected!=""){
                if(!RuntimeManager.SamePath(location.Root,selected))throw new InvalidDataException("当前 Darner 未采用指定的缓存目录。");
                string data=Parse(output,cwd,"data_dir");
                if(RuntimeManager.SamePath(data,Path.Combine(probe,"data")))data=Path.Combine(Program.Home(true,cwd),"data");
                if(PathsOverlap(data,selected))throw new InvalidDataException("缓存目录不能和 Darner 的存档目录重叠。");
            }
        }catch(Exception e){location.Root="";location.Error=e.Message;}
        return location;
    }
    internal static bool TestDarnerProbe(VictoryBinary binary){
        string previous=Environment.GetEnvironmentVariable("DARNER_HOME"),legacy=Environment.GetEnvironmentVariable("VICTORY_HOME"),local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        string cwd=Path.Combine(Path.GetTempPath(),"vcc-probe-test-"+Guid.NewGuid().ToString("N"));
        string oldHome=Path.Combine(cwd,"victory"),newHome=Path.Combine(cwd,"darner");
        string old=Path.Combine(oldHome,"victory-settings.txt"),modern=Path.Combine(newHome,"darner-settings.txt");
        string marker=Path.Combine(oldHome,"cache-fixture");
        string toml=Path.Combine(cwd,"victory.toml");
        Directory.CreateDirectory(oldHome);
        try{
            Environment.SetEnvironmentVariable("DARNER_HOME",null);
            Environment.SetEnvironmentVariable("VICTORY_HOME",null);
            Environment.SetEnvironmentVariable("LOCALAPPDATA",cwd);
            File.WriteAllText(old,"VICTORY_MENU_RES=4k\nVICTORY_MENU_TEXTURE=example\n",Program.UTF8);
            File.WriteAllText(marker,"keep",Program.UTF8);
            var c=VictoryCapabilities.Detect(binary);
            var preview=Resolve(cwd,binary);
            var task=Resolve(cwd,binary,true);
            if(binary.UsesDarnerRun){
                string picked=Path.Combine(cwd,"separate cache"),home=Path.Combine(cwd,"picked home");
                Directory.CreateDirectory(newHome);
                File.WriteAllText(Path.Combine(newHome,"folders.txt"),"DARNER_HOME="+home+"\nDARNER_CACHE_DIR="+picked,Program.UTF8);
                return c.Known&&RuntimeManager.SamePath(preview.Root,Path.Combine(newHome,"cache-next"))&&
                    RuntimeManager.SamePath(task.Root,preview.Root)&&RuntimeManager.SamePath(Resolve(cwd,binary).Root,picked)&&
                    RuntimeManager.SamePath(DarnerOptions.RunFolder(cwd,false),Path.Combine(home,"data"))&&
                    RuntimeManager.SamePath(Resolve(cwd,binary,true,oldHome).Root,oldHome)&&File.Exists(old);
            }
            if(!RuntimeManager.SamePath(preview.Root,Path.Combine(oldHome,"cache"))||
                !RuntimeManager.SamePath(task.Root,Path.Combine(newHome,"cache")))return false;
            File.WriteAllText(toml,"[paths]\ncache_dir = 'test-custom-cache'\n",Program.UTF8);
            var location=Resolve(cwd,binary);
            if(!c.Known||!RuntimeManager.SamePath(location.Root,Path.Combine(cwd,"test-custom-cache"))||Directory.Exists(newHome)||!Program.NeedsDarnerMigration(cwd))return false;
            Program.MigrateDarnerData(Program.Exe,cwd);
            Program.MigrateDarnerData(Program.Exe,cwd);
            return !Program.NeedsDarnerMigration(cwd)&&!Directory.Exists(oldHome)&&
                Program.ReadSettings(modern)["DARNER_MENU_TEXTURE"]=="example"&&
                File.ReadAllText(Path.Combine(newHome,"cache-fixture"))=="keep"&&RuntimeManager.SamePath(Program.DataHome(false,cwd),newHome);
        }finally{
            Environment.SetEnvironmentVariable("DARNER_HOME",previous);
            Environment.SetEnvironmentVariable("VICTORY_HOME",legacy);
            Environment.SetEnvironmentVariable("LOCALAPPDATA",local);
            Directory.Delete(cwd,true);
        }
    }
}
sealed class CacheSize {
    internal long Bytes,Files;
    internal int Skipped;
    internal bool Exists;
    internal static CacheSize Measure(string root){
        var result=new CacheSize();
        try{
            var attributes=File.GetAttributes(root);
            if((attributes&FileAttributes.Directory)==0){result.Skipped++;return result;}
            result.Exists=true;
        }catch(FileNotFoundException){return result;}catch(DirectoryNotFoundException){return result;}catch{result.Skipped++;return result;}
        var pending=new Stack<string>();pending.Push(root);
        while(pending.Count>0){
            string dir=pending.Pop();
            try{
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0){result.Skipped++;continue;}
                foreach(string path in Directory.EnumerateFileSystemEntries(dir)){
                    try{
                        var a=File.GetAttributes(path);
                        if((a&FileAttributes.ReparsePoint)!=0){result.Skipped++;continue;}
                        if((a&FileAttributes.Directory)!=0)pending.Push(path);
                        else{result.Bytes+=new FileInfo(path).Length;result.Files++;}
                    }catch{result.Skipped++;}
                }
            }catch{result.Skipped++;}
        }
        return result;
    }
    internal static string Format(long n){
        if(n>=1073741824L)return (n/1073741824.0).ToString("0.00")+" GiB";
        if(n>=1048576L)return (n/1048576.0).ToString("0.00")+" MiB";
        if(n>=1024)return (n/1024.0).ToString("0.0")+" KiB";
        return n+" B";
    }
    internal string Display{get{return (Skipped>0?"至少 ":"")+Format(Bytes)+" · "+Files.ToString("N0")+" 文件"+(Skipped>0?" · 跳过/不可读 "+Skipped+" 项":!Exists?" · 目录未创建":"");}}
}
sealed class CacheEvent {
    public string Id {get;set;}
    public string Kind {get;set;}
    public string Root {get;set;}
    public string Game {get;set;}
    public string Version {get;set;}
    public string Hash {get;set;}
    public string Started {get;set;}
    public string Finished {get;set;}
    public string State {get;set;}
    public long Shaders {get;set;}
    public long Failed {get;set;}
    public int? ExitCode {get;set;}
}
static class CacheHistory {
    static readonly object Gate=new object();
    internal static string FileName{get{return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"cache-history.json");}}
    static bool Same(string a,string b){
        return !String.IsNullOrWhiteSpace(a)&&!String.IsNullOrWhiteSpace(b)&&String.Equals(a.TrimEnd('\\','/'),b.TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase);
    }
    internal static List<CacheEvent> Read(string path){
        if(!File.Exists(path))return new List<CacheEvent>();
        return new JavaScriptSerializer().Deserialize<List<CacheEvent>>(File.ReadAllText(path))??new List<CacheEvent>();
    }
    internal static void Save(string path,CacheEvent entry){
        lock(Gate){
            var list=Read(path);
            list.RemoveAll(x=>x==null||x.Id==entry.Id);list.Insert(0,entry);
            if(list.Count>40)list.RemoveRange(40,list.Count-40);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temp,new JavaScriptSerializer().Serialize(list),Program.UTF8);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static CacheEvent Begin(string kind,CacheLocation loc,string game,VictoryBinary b){
        return new CacheEvent{Id=Guid.NewGuid().ToString("N"),Kind=kind,Root=loc.Root,Game=game,Version=String.IsNullOrWhiteSpace(b.Tag)?"手动版本（未识别）":b.Tag,Hash=b.Hash,Started=DateTime.UtcNow.ToString("o"),State="未确认完成（运行中或异常退出）",Shaders=-1,Failed=-1};
    }
    internal static void Finish(CacheEvent record,int exit,bool stopped,CompileProgress progress){
        record.Finished=DateTime.UtcNow.ToString("o");record.ExitCode=exit;
        record.State=stopped?"已中断":exit!=0?"命令失败":record.Kind=="clear"?"已清理":progress!=null&&progress.Failures>0?"命令完成 · 有未转换项":"命令完成";
        if(record.Kind=="preload"&&progress!=null){record.Shaders=progress.Shaders;record.Failed=progress.Failures;}
    }
    static string LocalTime(string utc){DateTime dt;return DateTime.TryParse(utc,null,System.Globalization.DateTimeStyles.RoundtripKind,out dt)?dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"):"未知";}
    internal static string Describe(List<CacheEvent> all,CacheLocation loc,string game,VictoryBinary binary){
        if(!loc.Known)return "实际目录未确认，无法匹配历史编译记录。";
        var records=all.Where(x=>x!=null&&Same(x.Root,loc.Root)).ToList();
        var last=records.FirstOrDefault(x=>x.Kind=="preload"&&(String.IsNullOrWhiteSpace(game)||Same(x.Game,game)));
        var clear=records.FirstOrDefault(x=>x.Kind=="clear");
        if(last==null){
            if(clear!=null)return "本目录暂无可匹配的预编译记录。最近清理："+LocalTime(clear.Started)+" · "+clear.State+"。\n旧版本编译的缓存可能存在；不能仅凭文件数量判断是否完整或过期。";
            return "本目录暂无可匹配的预编译记录。旧版启动器、其他工具或游戏内生成的缓存不会被误判为已完成。";
        }
        string result="上次独立预编译："+LocalTime(last.Started)+" · "+last.State+"\n版本："+last.Version;
        if(!String.IsNullOrWhiteSpace(last.Finished))result+=" · 结束："+LocalTime(last.Finished);
        if(last.Shaders>=0)result+="\n上游报告缓存着色器 "+last.Shaders.ToString("N0")+" 个";
        if(last.Failed>=0)result+=" · 未转换 "+last.Failed.ToString("N0")+" 个";
        if(clear!=null&&String.CompareOrdinal(clear.Started,last.Started)>=0)
            return result+"\n此后有清理记录（"+clear.State+"），旧编译记录不能证明当前缓存有效。建议先预编译。";
        if(binary==null||String.IsNullOrWhiteSpace(binary.Hash)||String.IsNullOrWhiteSpace(last.Hash))
            return result+"\n无法比较兼容层指纹，缓存兼容性未确认。";
        if(!VictoryUpdater.EqualHash(last.Hash,binary.Hash))
            return result+"\n兼容层文件已变化：旧缓存可能部分失效。先保留缓存，可再次预编译补齐，不必先清空。";
        return result+"\n兼容层 SHA-256 与上次记录一致。驱动、游戏内容、画质变化仍可能产生新变体；不代表所有缓存均有效。";
    }
    internal static string ShortNotice(VictoryBinary binary,string game){
        try{
            var last=Read(FileName).FirstOrDefault(x=>x!=null&&x.Kind=="preload"&&(String.IsNullOrWhiteSpace(game)||Same(game,x.Game)));
            if(last==null)return "缓存管理 · 无本机预编译记录，更新不会主动清理";
            if(binary==null||String.IsNullOrWhiteSpace(binary.Hash))return "缓存管理 · 兼容层身份未确认";
            if(!VictoryUpdater.EqualHash(last.Hash,binary.Hash))return "缓存提示：兼容层已变化，旧缓存可能需补齐 · 不自动清理";
            return "缓存管理 · 上次记录版本 "+last.Version+"（不代表缓存完整）";
        }catch{return "缓存管理 · 历史记录不可读";}
    }
    internal static bool Test(){
        string temp=Path.Combine(Path.GetTempPath(),"victory-cache-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temp,"shaders","a"));Directory.CreateDirectory(Path.Combine(temp,"pipelines"));
        try{
            File.WriteAllBytes(Path.Combine(temp,"shaders","a","x.bin"),new byte[123]);
            File.WriteAllBytes(Path.Combine(temp,"pipelines","y.bin"),new byte[456]);
            var sh=CacheSize.Measure(Path.Combine(temp,"shaders"));var pi=CacheSize.Measure(Path.Combine(temp,"pipelines"));
            if(sh.Bytes!=123||sh.Files!=1||pi.Bytes!=456||pi.Files!=1||CacheSize.Measure(Path.Combine(temp,"absent")).Exists)return false;
            if(!Same(CacheLocation.Parse("config file : (none)\r\ncache_dir   : "+temp+"\r\ndata_dir    : x\r\n",temp),temp))return false;
            var b=new VictoryBinary{Hash=Program.ExpectedHash,Tag=Program.Release,Usable=true,Verified=true};
            var loc=new CacheLocation{Root=temp,Cwd=temp};string file=Path.Combine(temp,"history.json");
            var rec=Begin("preload",loc,temp,b);Save(file,rec);var progress=new CompileProgress{Shaders=123,Failures=4};Finish(rec,0,false,progress);Save(file,rec);
            var list=Read(file);if(list.Count!=1||list[0].Failed!=4||!Describe(list,loc,temp,b).Contains("一致"))return false;
            var other=new VictoryBinary{Hash=new string('a',64),Tag="v-other"};
            if(!Describe(list,loc,temp,other).Contains("已变化"))return false;
            var clear=Begin("clear",loc,temp,b);clear.Started=DateTime.UtcNow.AddSeconds(1).ToString("o");Finish(clear,0,false,null);Save(file,clear);
            if(!Describe(Read(file),loc,temp,b).Contains("清理记录"))return false;
            return CacheSize.Measure(Path.Combine(temp,"shaders")).Bytes==123;
        }finally{Directory.Delete(temp,true);}
    }
}
sealed class CacheScan {
    internal CacheLocation Location;
    internal CacheSize Shaders,Pipelines;
    internal string History="",Version="",Free="";
    internal static CacheScan Read(string game,VictoryBinary b){
        if(!String.IsNullOrWhiteSpace(game)&&Directory.Exists(game))game=Path.GetFullPath(game);
        var s=new CacheScan{Location=CacheLocation.Resolve(CacheLocation.WorkingDirectory(game),b),Version=b==null?"未知":String.IsNullOrWhiteSpace(b.Tag)?"手动版本 / 未识别":b.Tag};
        if(s.Location.Known){
            s.Shaders=CacheSize.Measure(Path.Combine(s.Location.Root,"shaders"));s.Pipelines=CacheSize.Measure(Path.Combine(s.Location.Root,"pipelines"));
            try{s.Free=CacheSize.Format(new DriveInfo(Path.GetPathRoot(s.Location.Root)).AvailableFreeSpace);}catch{}
        }
        try{s.History=CacheHistory.Describe(CacheHistory.Read(CacheHistory.FileName),s.Location,game,b);}catch(Exception e){s.History="历史记录无法读取："+e.Message;}
        return s;
    }
}
sealed class CacheWindow:Window {
    readonly Window parent;
    readonly Func<string> game;
    readonly Func<VictoryBinary> binary;
    readonly Func<bool> blocked;
    readonly Action clear,preload;
    readonly Action<string> validateLocation,changeLocation;
    readonly TextBlock path,version,shader,pipeline,total,history,notice;
    readonly Button refresh,rootBtn,shaderBtn,pipelineBtn,clearBtn,preBtn,changeBtn,resetBtn,cancelCopyBtn;
    CacheScan scan;
    BackgroundWorker copyWorker;
    bool loading,closed;
    internal bool Copying {get{return copyWorker!=null;}}
    Border Card(StackPanel host){return UiStyle.Card(host,14);}
    Button Btn(string title,Action action){return UiStyle.Button(this,parent,title,action,"缓存管理",33,11,6);}
    void Open(string child){
        if(scan==null||!scan.Location.Known)return;
        string p=String.IsNullOrEmpty(child)?scan.Location.Root:Path.Combine(scan.Location.Root,child);
        if(!Directory.Exists(p)){ModernDialog.Show(this,"目录尚未创建："+p,"缓存管理");return;}
        Process.Start("explorer.exe",Program.Quote(p));
    }
    internal CacheWindow(Window owner,Func<string> getGame,Func<VictoryBinary> getBinary,Func<bool> isBlocked,Action onClear,Action onPreload,Action<string> onValidateLocation,Action<string> onChangeLocation,bool test=false){
        parent=owner;Owner=owner;game=getGame;binary=getBinary;blocked=isBlocked;clear=onClear;preload=onPreload;validateLocation=onValidateLocation;changeLocation=onChangeLocation;
        Title="Victory Control Center · 着色器缓存管理";Icon=owner.Icon;Width=760;Height=Math.Min(775,SystemParameters.WorkArea.Height-20);MinWidth=560;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=UiStyle.Brush("#101216");Foreground=UiStyle.Brush("#ECEEF2");FontFamily=new FontFamily("Microsoft YaHei UI");
        UiStyle.DarkCaption(this);
        var outer=new Border{Background=UiStyle.Brush("#101216")};Content=outer;
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};outer.Child=scroll;
        var body=new StackPanel{Margin=new Thickness(20)};scroll.Content=body;
        var heading=UiStyle.Text("着色器缓存管理",22,"#A8E05F");heading.FontWeight=FontWeights.Bold;body.Children.Add(heading);
        notice=UiStyle.Text("更新兼容层时自动保留缓存；不会自动删除旧文件。",12,"#A0A7B2");notice.Margin=new Thickness(0,6,0,13);body.Children.Add(notice);
        var loc=new StackPanel();Card(body).Child=loc;
        loc.Children.Add(UiStyle.Text("实际缓存目录 · 来自兼容层 config",14,"#ECEEF2"));
        path=UiStyle.Text("等待读取…",12,"#B8C3CE");path.Margin=new Thickness(0,7,0,7);loc.Children.Add(path);
        version=UiStyle.Text("",11,"#A0A7B2");loc.Children.Add(version);
        var open=new WrapPanel{Margin=new Thickness(0,10,0,0)};loc.Children.Add(open);
        refresh=Btn("刷新统计",delegate{Load();});open.Children.Add(refresh);
        changeBtn=Btn("修改缓存位置…",ChooseLocation);open.Children.Add(changeBtn);
        resetBtn=Btn("恢复默认位置",delegate{ChangeLocation("");});open.Children.Add(resetBtn);
        cancelCopyBtn=Btn("取消复制",delegate{if(copyWorker!=null){copyWorker.CancelAsync();notice.Text="正在取消复制…";SetButtons();}});open.Children.Add(cancelCopyBtn);
        rootBtn=Btn("打开缓存目录",delegate{Open("");});open.Children.Add(rootBtn);
        shaderBtn=Btn("着色器目录",delegate{Open("shaders");});open.Children.Add(shaderBtn);
        pipelineBtn=Btn("管线目录",delegate{Open("pipelines");});open.Children.Add(pipelineBtn);
        var sizes=new StackPanel();Card(body).Child=sizes;
        sizes.Children.Add(UiStyle.Text("缓存占用 · 文件逻辑大小（非磁盘分配量）",14,"#ECEEF2"));
        shader=UiStyle.Text("着色器：—",13,"#B8C3CE");shader.Margin=new Thickness(0,8,0,3);sizes.Children.Add(shader);
        pipeline=UiStyle.Text("管线：—",13,"#B8C3CE");sizes.Children.Add(pipeline);
        total=UiStyle.Text("合计：—",15,"#A8E05F");total.Margin=new Thickness(0,8,0,0);sizes.Children.Add(total);
        var record=new StackPanel();Card(body).Child=record;
        record.Children.Add(UiStyle.Text("上次独立预编译与版本检查",14,"#ECEEF2"));
        history=UiStyle.Text("等待读取…",12,"#BCC7D2");history.Margin=new Thickness(0,7,0,0);record.Children.Add(history);
        var rules=new StackPanel();Card(body).Child=rules;
        rules.Children.Add(UiStyle.Text("什么时候需要重编译？",14,"#ECEEF2"));
        var info=UiStyle.Text("• 改分辨率 / DLSS / 插帧：通常保留缓存，可能补充编译。\n• 更新兼容层 / 显卡驱动 / 游戏文件：部分缓存可能失效，建议先复用，再预编译补齐。\n• 空间不足、怀疑缓存损坏时：才考虑手动清理。清理会删除 shaders 与 pipelines 中的全部缓存（含有效项），下次需重建；不清理游戏存档、配置、日志、images 或显卡驱动自身缓存。\n• 目录存在、版本一致或退出码 0，都不能保证所有着色器转换成功。没有可靠依据时不自动识别或删除“过期”文件。",12,"#A0A7B2");info.Margin=new Thickness(0,7,0,0);rules.Children.Add(info);
        var actions=new WrapPanel();body.Children.Add(actions);
        preBtn=Btn("预编译 / 补齐缓存",delegate{if(blocked()){ModernDialog.Show(this,"请先结束当前运行任务。");return;}Close();preload();});actions.Children.Add(preBtn);
        clearBtn=Btn("清理全部着色器缓存…",delegate{if(blocked()){ModernDialog.Show(this,"请先结束当前运行任务。");return;}Close();clear();});actions.Children.Add(clearBtn);
        actions.Children.Add(Btn("关闭",delegate{Close();}));
        Closing+=delegate(object sender,CancelEventArgs e){if(copyWorker!=null)e.Cancel=true;};
        Closed+=delegate{closed=true;};Loaded+=delegate{if(test)Display(CacheScan.Read(game(),binary()),game());else Load();};
        SetButtons();
    }
    void ChooseLocation(){
        if(blocked())throw new InvalidOperationException("请先结束当前运行任务。");
        using(var folder=new Forms.FolderBrowserDialog{Description="选择 Darner 专用的缓存文件夹",ShowNewFolderButton=true}){
            string current=CacheLocation.OverrideDirectory;
            if(!Directory.Exists(current)&&scan!=null)current=scan.Location.Root;
            if(Directory.Exists(current))folder.SelectedPath=current;
            if(folder.ShowDialog()==Forms.DialogResult.OK)ChangeLocation(folder.SelectedPath);
        }
    }
    void ChangeLocation(string directory){
        if(blocked())throw new InvalidOperationException("请先结束当前运行任务。");
        string next=CacheLocation.NormalizeOverride(directory);
        if(String.Equals(next,CacheLocation.OverrideDirectory,StringComparison.OrdinalIgnoreCase))return;
        string old=scan!=null&&scan.Location.Known?scan.Location.Root:"";
        bool hasCache=old!=""&&(scan.Shaders.Files+scan.Pipelines.Files>0||scan.Shaders.Skipped+scan.Pipelines.Skipped>0);
        string detail=next==""?"恢复跟随 Darner 的默认缓存配置？":"将 Darner 缓存位置改为：\n"+next;
        if(next!=""&&hasCache&&!RuntimeManager.SamePath(old,next)){
            bool overlaps=CacheLocation.PathsOverlap(old,next);
            bool hasTargetCache=CacheTransfer.HasTargetCache(next);
            if(!overlaps&&!hasTargetCache){
                string size=CacheSize.Format(scan.Shaders.Bytes+scan.Pipelines.Bytes);
                var choice=ModernDialog.ChooseCacheCopy(this,detail+"\n\n是否复制旧位置的着色器和管线缓存？已统计 "+size+"。原文件会保留。只切换时，空目录需要重新编译。\n\n旧位置：\n"+old);
                if(choice==MessageBoxResult.Yes){BeginCopy(old,next);return;}
                if(choice==MessageBoxResult.No)ApplyLocation(next);
                return;
            }
            detail+=overlaps?"\n\n新旧位置相互包含，只能切换位置。":"\n\n新位置已有着色器或管线目录，只切换位置并保留这些文件。";
        }
        if(next!="")detail+="\n\n新目录如果没有缓存，下次使用时会重新编译。";
        if(ModernDialog.Show(this,detail+"\n现有缓存会留在原目录。","修改缓存位置",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        ApplyLocation(next);
    }
    void ApplyLocation(string directory){changeLocation(directory);Load();}
    void BeginCopy(string source,string target){
        validateLocation(target);
        var actual=CacheLocation.Resolve(CacheLocation.WorkingDirectory(game()),binary());
        if(!actual.Known||!RuntimeManager.SamePath(actual.Root,source))throw new IOException("旧缓存位置已变化，请刷新统计后重试。");
        var worker=new BackgroundWorker{WorkerSupportsCancellation=true,WorkerReportsProgress=true};
        copyWorker=worker;notice.Text="正在复制旧缓存…";SetButtons();
        worker.DoWork+=delegate(object sender,DoWorkEventArgs e){
            try{e.Result=CacheTransfer.Prepare(source,target,delegate{return worker.CancellationPending;},bytes=>worker.ReportProgress(0,bytes));}
            catch(OperationCanceledException){e.Cancel=true;}
        };
        worker.ProgressChanged+=delegate(object sender,ProgressChangedEventArgs e){
            if(copyWorker==worker&&!worker.CancellationPending)notice.Text="正在复制旧缓存 · 已复制 "+CacheSize.Format((long)e.UserState);
        };
        worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
            string result="已取消复制，仍使用旧位置。";
            bool switched=false;
            try{
                if(e.Error!=null)throw e.Error;
                if(!e.Cancelled){
                    using(var copy=(CacheTransfer)e.Result){
                        if(!worker.CancellationPending){copy.Commit(delegate{changeLocation(target);});switched=true;result="已复制 "+CacheSize.Format(copy.Bytes)+" 缓存并切换位置。";}
                    }
                }
            }catch(Exception ex){result=(switched?"已切换位置，但临时目录未清理：":"复制失败，仍使用旧位置：")+ex.Message;}
            finally{copyWorker=null;notice.Text=result;Load();}
        };
        worker.RunWorkerAsync();
    }
    void SetButtons(){
        bool known=scan!=null&&scan.Location.Known;
        bool ready=!loading&&copyWorker==null;
        bool idle=ready&&!blocked();var b=binary();
        changeBtn.IsEnabled=idle&&b!=null&&b.Darner&&b.CanRun;
        resetBtn.IsEnabled=idle&&CacheLocation.OverrideDirectory!="";
        cancelCopyBtn.Visibility=copyWorker!=null?Visibility.Visible:Visibility.Collapsed;
        cancelCopyBtn.IsEnabled=copyWorker!=null&&!copyWorker.CancellationPending;
        refresh.IsEnabled=ready;rootBtn.IsEnabled=known&&ready&&Directory.Exists(scan.Location.Root);
        shaderBtn.IsEnabled=known&&ready&&Directory.Exists(Path.Combine(scan.Location.Root,"shaders"));
        pipelineBtn.IsEnabled=known&&ready&&Directory.Exists(Path.Combine(scan.Location.Root,"pipelines"));
        clearBtn.IsEnabled=known&&idle;preBtn.IsEnabled=idle&&Directory.Exists(game());
    }
    internal void Load(){
        if(loading||copyWorker!=null)return;loading=true;SetButtons();path.Text="正在读取实际路径并统计文件…";
        shader.Text="着色器：统计中";pipeline.Text="管线：统计中";total.Text="合计：统计中";
        string selected=game();var b=binary();
        var w=new BackgroundWorker();
        w.DoWork+=delegate(object sender,DoWorkEventArgs e){e.Result=CacheScan.Read(selected,b);};
        w.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
            loading=false;if(closed)return;
            if(e.Error!=null){scan=null;path.Text="统计失败："+e.Error.Message;shader.Text=pipeline.Text=total.Text="—";history.Text="无法读取";SetButtons();return;}
            Display((CacheScan)e.Result,selected);
        };
        w.RunWorkerAsync();
    }
    void Display(CacheScan value,string selected){
            scan=value;var loc=scan.Location;
            path.Text=loc.Known?loc.Root:"无法确认实际缓存目录："+loc.Error;
            version.Text="当前兼容层："+scan.Version+"\n查询工作目录："+loc.Cwd+(Directory.Exists(selected)?"":"（未选择有效游戏目录，当前仅为启动器目录的配置）");
            var b=binary();
            version.Text+="\n缓存位置设置："+(b==null||!b.Darner?"修改位置需要 Darner":CacheLocation.OverrideDirectory==""?"跟随 Darner 配置":"由 VCC 指定");
            history.Text=scan.History;
            if(loc.Known){shader.Text="着色器  shaders   "+scan.Shaders.Display;pipeline.Text="管线  pipelines   "+scan.Pipelines.Display;
                total.Text="合计 "+(scan.Shaders.Skipped+scan.Pipelines.Skipped>0?"至少 ":"")+CacheSize.Format(scan.Shaders.Bytes+scan.Pipelines.Bytes)+(String.IsNullOrEmpty(scan.Free)?"":"   ·   磁盘可用 "+scan.Free);
            }else{shader.Text="着色器：未确认";pipeline.Text="管线：未确认";total.Text="合计：未确认";}
            SetButtons();
    }
}
