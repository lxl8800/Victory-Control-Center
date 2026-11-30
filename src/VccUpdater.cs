using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class VccUpdateJob {
    public string OldHash,NewHash,Version;
    public int Parent;
    public long ParentStarted;
}
static class VccUpdater {
    internal const string Asset="GTA6Launcher.exe";
    static string Root{get{return AppDomain.CurrentDomain.BaseDirectory;}}
    static string State(string root){return Path.Combine(root,"state","vcc-update");}
    static string ResultFile(string root){return Path.Combine(State(root),"last-result.txt");}
    internal static string CurrentVersion{get{return Assembly.GetExecutingAssembly().GetName().Version.ToString();}}
    internal static string NormalizeRepo(string input){
        string s=(input??"").Trim().TrimEnd('/');
        if(s.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase))s=s.Substring(19);
        else if(s.StartsWith("git@github.com:",StringComparison.OrdinalIgnoreCase))s=s.Substring(15);
        if(s.EndsWith(".git",StringComparison.OrdinalIgnoreCase))s=s.Substring(0,s.Length-4);
        if(!Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z")||s.EndsWith("/.")||s.EndsWith("/.."))throw new InvalidDataException("请输入你信任的 VCC GitHub 仓库地址（https://github.com/作者/仓库）。");
        if(String.Equals("https://github.com/"+s,VictoryUpdater.Repo,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("这是兼容层的仓库，不是 VCC 自身的仓库。");
        return s;
    }
    internal static string ProjectRepo{get{return NormalizeRepo(VccBuild.Repository);}}
    internal static string ProjectUrl(bool releases){return "https://github.com/"+ProjectRepo+(releases?"/releases":"");}
    internal static string LoadRepo(){
        try{
            string path=Path.Combine(State(Root),"repository.txt");
            if(File.Exists(path))return NormalizeRepo(File.ReadAllText(path));
        }catch{}
        return ProjectRepo;
    }
    internal static void SaveRepo(string repo){
        repo=NormalizeRepo(repo);Directory.CreateDirectory(State(Root));
        string p=Path.Combine(State(Root),"repository.txt"),tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,repo,Program.UTF8);VictoryUpdater.Install(tmp,p);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static string LastResult(){
        try{return File.Exists(ResultFile(Root))?File.ReadAllText(ResultFile(Root)):"";}catch{return "";}
    }
    static string Value(Dictionary<string,object> row,string key){object v;return row.TryGetValue(key,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):"";}
    static bool Hash(string value){return value!=null&&Regex.IsMatch(value,@"\A[a-fA-F0-9]{64}\z");}
    static Version TagVersion(string tag){
        Version v;
        if(tag==null||!Regex.IsMatch(tag,@"\Av?\d+\.\d+\.\d+(?:\.\d+)?\z")||!Version.TryParse(tag.TrimStart('v'),out v))throw new InvalidDataException("VCC 正式发布标签应为 v4.1.8 或 v4.1.8.0 格式。");
        return new Version(v.Major,v.Minor,v.Build,Math.Max(0,v.Revision));
    }
    internal static VictoryRelease Parse(string json,string repo){
        repo=NormalizeRepo(repo);
        var row=new JavaScriptSerializer{MaxJsonLength=4*1024*1024}.DeserializeObject(json) as Dictionary<string,object>;
        if(row==null||Value(row,"draft")=="True"||Value(row,"prerelease")=="True")throw new InvalidDataException("不是正式发布。");
        string tag=Value(row,"tag_name");TagVersion(tag);
        object raw;if(!row.TryGetValue("assets",out raw)||!(raw is object[]))throw new InvalidDataException("发布没有程序附件。");
        Dictionary<string,object> asset=null;
        foreach(object item in (object[])raw){var a=item as Dictionary<string,object>;if(a!=null&&Value(a,"name")==Asset){if(asset!=null)throw new InvalidDataException("程序附件重复。");asset=a;}}
        if(asset==null)throw new InvalidDataException("VCC 发布缺少 "+Asset+" 附件；请从项目 Releases 发布独立 EXE。");
        string expected="https://github.com/"+repo+"/releases/download/"+Uri.EscapeDataString(tag)+"/"+Asset,url=Value(asset,"browser_download_url");
        if(!String.Equals(url,expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("附件地址不属于指定的 VCC 仓库。");
        long size;if(!Int64.TryParse(Value(asset,"size"),out size)||size<16384||size>32*1024*1024)throw new InvalidDataException("程序附件大小异常。");
        string digest=Value(asset,"digest"),hash="";
        if(digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)){hash=digest.Substring(7);if(!Hash(hash))throw new InvalidDataException("GitHub 附件 SHA-256 格式异常。");}
        var m=Regex.Match(Value(row,"body"),@"SHA[- ]?256\s+of\s+GTA6Launcher\.exe\s*:\s*[\x60\s]*([a-fA-F0-9]{64})\b",RegexOptions.IgnoreCase);
        if(m.Success){if(Hash(hash)&&!VictoryUpdater.EqualHash(hash,m.Groups[1].Value))throw new InvalidDataException("发布哈希不一致。");hash=m.Groups[1].Value;}
        if(!Hash(hash))throw new InvalidDataException("发布未提供可验证的 EXE SHA-256，未更新。");
        return new VictoryRelease{Tag=tag,Hash=hash.ToLowerInvariant(),Url=url,Size=size,Notes=Value(row,"body"),Published=Value(row,"published_at")};
    }
    sealed class ReleaseClient:WebClient{
        internal ReleaseClient(){Headers[HttpRequestHeader.UserAgent]="VictoryControlCenter/"+CurrentVersion;Headers[HttpRequestHeader.Accept]="application/vnd.github+json";Encoding=System.Text.Encoding.UTF8;}
        protected override WebRequest GetWebRequest(Uri address){var r=base.GetWebRequest(address);r.Timeout=30000;var http=r as HttpWebRequest;if(http!=null)http.ReadWriteTimeout=30000;return r;}
    }
    internal static VictoryRelease Latest(string repo){
        repo=NormalizeRepo(repo);ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        try{using(var c=new ReleaseClient())return Parse(c.DownloadString("https://api.github.com/repos/"+repo+"/releases/latest"),repo);}
        catch(WebException e){var http=e.Response as HttpWebResponse;if(http!=null&&http.StatusCode==HttpStatusCode.NotFound)throw new InvalidOperationException("未找到可访问的正式发布。仓库可能是私有的、尚未发布或地址有误；可通过“查看项目更新”在浏览器访问。",e);throw;}
    }
    internal static bool Newer(VictoryRelease release){return TagVersion(release.Tag)>new Version(CurrentVersion);}
    static bool Product(string path,Version expected){
        if(!File.Exists(path)||!VictoryUpdater.IsWin64Exe(path))return false;
        var v=FileVersionInfo.GetVersionInfo(path);
        return v.ProductName=="Victory Control Center"&&new Version(v.FileMajorPart,v.FileMinorPart,v.FileBuildPart,v.FilePrivatePart)==expected;
    }
    static bool Ordinary(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
    static void EnsureState(string root){
        string parent=Path.Combine(root,"state");Directory.CreateDirectory(parent);
        if(!Ordinary(parent))throw new IOException("state 目录不能是重解析点。");
        Directory.CreateDirectory(State(root));if(!Ordinary(State(root)))throw new IOException("更新目录不能是重解析点。");
    }
    internal static string Stage(VictoryRelease release,Action<long,long> progress,Func<bool> cancelled){
        if(!Newer(release))throw new InvalidDataException("仅允许更新到更高的正式版本。");
        EnsureState(Root);
        string folder=Path.Combine(State(Root),"job-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        string candidate=Path.Combine(folder,"candidate.exe");
        try{
            VictoryUpdater.DownloadVerified(release,candidate,progress,cancelled);
            if(!Product(candidate,TagVersion(release.Tag)))throw new InvalidDataException("附件不是匹配版本的 VCC 程序。");
            return folder;
        }catch{try{Directory.Delete(folder,true);}catch{}throw;}
    }
    internal static void StartInstaller(string folder,VictoryRelease release){
        string target=Path.Combine(Root,Asset),self=Assembly.GetExecutingAssembly().Location;
        if(!String.Equals(self,target,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("请使用标准程序文件名 "+Asset+" 后再更新。");
        if(RuntimeProcess.Any())throw new InvalidOperationException("检测到游戏或兼容层任务，未开始替换。");
        string candidate=Path.Combine(folder,"candidate.exe"),helper=Path.Combine(folder,"helper.exe");
        if(!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(candidate),release.Hash)||!Product(candidate,TagVersion(release.Tag)))throw new InvalidDataException("下载文件发生变化。");
        var job=new VccUpdateJob{OldHash=VictoryUpdater.HashFile(target),NewHash=release.Hash,Version=TagVersion(release.Tag).ToString()};
        using(var p=Process.GetCurrentProcess()){job.Parent=p.Id;job.ParentStarted=p.StartTime.ToUniversalTime().Ticks;}
        File.Copy(target,helper);File.WriteAllText(Path.Combine(folder,"job.json"),new JavaScriptSerializer().Serialize(job),Program.UTF8);
        using(var p=Process.Start(new ProcessStartInfo(helper,"--apply-vcc-update"){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Root})){if(p==null)throw new IOException("无法启动更新助手。");}
    }
    static void WriteResult(string root,string message){
        try{File.WriteAllText(ResultFile(root),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" · "+message,Program.UTF8);}catch{}
    }
    static void ReplaceChecked(string candidate,string target,string backup,string oldHash,string newHash){
        if(!Ordinary(candidate)||!Ordinary(target)||File.Exists(backup)&&!Ordinary(backup))throw new IOException("更新文件不能是重解析点。");
        if(!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(target),oldHash)||!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(candidate),newHash))throw new InvalidDataException("程序文件哈希已改变，未替换。");
        File.Replace(candidate,target,backup);
    }
    static Process StartApp(string target){return Process.Start(new ProcessStartInfo(target){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)});}
    internal static int Apply(){
        string self=Assembly.GetExecutingAssembly().Location,folder=Path.GetDirectoryName(self),root=null,target=null,backup=null;bool replaced=false,parentGone=false;
        try{
            var jobDir=new DirectoryInfo(folder);
            if(!Regex.IsMatch(jobDir.Name,@"\Ajob-[a-f0-9]{32}\z")||jobDir.Parent.Name!="vcc-update"||jobDir.Parent.Parent.Name!="state"||Path.GetFileName(self)!="helper.exe")throw new InvalidDataException("无效的更新助手位置。");
            root=jobDir.Parent.Parent.Parent.FullName;target=Path.Combine(root,Asset);backup=Path.Combine(State(root),"previous.exe");
            EnsureState(root);if(!Ordinary(folder)||!Ordinary(self))throw new IOException("无效的更新目录。");
            var job=new JavaScriptSerializer().Deserialize<VccUpdateJob>(File.ReadAllText(Path.Combine(folder,"job.json")));
            if(job==null||!Hash(job.OldHash)||!Hash(job.NewHash)||!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(self),job.OldHash)||new Version(job.Version)<=new Version(CurrentVersion))throw new InvalidDataException("更新记录无效。");
            string candidate=Path.Combine(folder,"candidate.exe");
            if(!Product(candidate,new Version(job.Version)))throw new InvalidDataException("新程序版本校验失败。");
            Process parent=null;try{parent=Process.GetProcessById(job.Parent);}catch(ArgumentException){}
            if(parent!=null)using(parent){
                if(!parent.HasExited&&parent.StartTime.ToUniversalTime().Ticks==job.ParentStarted){
                    if(!String.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("更新父进程不匹配。");
                    if(!parent.WaitForExit(20000))throw new TimeoutException("原程序未退出，更新已取消。");
                }
            }
            parentGone=true;
            using(var guard=InstanceGuard.Enter()){
                if(!guard.Acquired||RuntimeProcess.Any())throw new InvalidOperationException("仍有控制中心或游戏任务运行，未替换程序。");
                ReplaceChecked(candidate,target,backup,job.OldHash,job.NewHash);replaced=true;
            }
            WriteResult(root,"已安装 "+job.Version+"，配置与兼容层未替换。");
            using(var p=StartApp(target)){
                if(p==null)throw new IOException("新版未能启动。");
                try{p.WaitForInputIdle(8000);}catch{}
                var watch=Stopwatch.StartNew();
                while(!p.HasExited&&watch.ElapsedMilliseconds<12000){p.Refresh();if(p.MainWindowHandle!=IntPtr.Zero)return 0;System.Threading.Thread.Sleep(200);}
                if(!p.HasExited){WriteResult(root,"新版仍在运行，暂未确认窗口。上一版已保留于 state/vcc-update/previous.exe。");return 0;}
                throw new IOException("新版启动后提前退出。");
            }
        }catch(Exception e){
            if(root!=null){
                string message="更新失败："+e.Message;
                if(replaced){
                    try{
                        using(var guard=InstanceGuard.Enter()){
                            if(!guard.Acquired||RuntimeProcess.Any())throw new IOException("仍有程序或游戏运行，无法自动恢复。");
                            File.Replace(backup,target,null);replaced=false;message+=" 已恢复原版本。";
                        }
                    }catch(Exception rollback){message+=" 自动恢复失败："+rollback.Message+"；请保留上一版备份。";}
                }
                WriteResult(root,message);
                if(parentGone&&!replaced&&File.Exists(target))try{using(var p=StartApp(target)){} }catch{}
            }
            return 1;
        }
    }
    internal static void Cleanup(){
        try{
            if(!Directory.Exists(State(Root))||!Ordinary(State(Root)))return;
            foreach(string dir in Directory.GetDirectories(State(Root),"job-*")){
                if(!Regex.IsMatch(Path.GetFileName(dir),@"\Ajob-[a-f0-9]{32}\z")||!Ordinary(dir)||DateTime.UtcNow-Directory.GetLastWriteTimeUtc(dir)<TimeSpan.FromDays(1))continue;
                foreach(string name in new[]{"candidate.exe","helper.exe","job.json"}){string path=Path.Combine(dir,name);if(File.Exists(path)&&Ordinary(path))try{File.Delete(path);}catch{}}
                if(Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
            }
        }catch{}
    }
    internal static bool Test(){
        string repo="Example/VCC",tag="v99.1.2.0",hash=new string('a',64),url="https://github.com/"+repo+"/releases/download/"+tag+"/"+Asset;
        var js=new JavaScriptSerializer();
        string json=js.Serialize(new{tag_name=tag,draft=false,prerelease=false,assets=new[]{new{name=Asset,size=233472,digest="sha256:"+hash,browser_download_url=url}}});
        if(NormalizeRepo("https://github.com/Example/VCC.git")!=repo||!Newer(Parse(json,repo)))return false;
        foreach(string bad in new[]{json.Replace("https://github.com/","https://example.org/"),json.Replace("sha256:"+hash,""),json.Replace(Asset,"victory.exe"),json.Replace("\"prerelease\":false","\"prerelease\":true")}){try{Parse(bad,repo);return false;}catch(InvalidDataException){}}
        try{NormalizeRepo(VictoryUpdater.Repo);return false;}catch(InvalidDataException){}
        string root=Path.Combine(Path.GetTempPath(),"VCC-self-update-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try{
            EnsureState(root);string target=Path.Combine(root,Asset),candidate=Path.Combine(root,"candidate.exe"),backup=Path.Combine(State(root),"previous.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location,target);File.Copy(target,candidate);using(var f=File.Open(candidate,FileMode.Append))f.WriteByte(42);
            string old=VictoryUpdater.HashFile(target),next=VictoryUpdater.HashFile(candidate);
            var protectedFiles=new[]{"launcher-settings.json","victory.exe","nvidia-sdk/test.dll","fidelityfx/test.dll","cache/test","state/test"};
            foreach(var name in protectedFiles){string p=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,"keep "+name);}
            try{ReplaceChecked(candidate,target,backup,old,new string('b',64));return false;}catch(InvalidDataException){}
            ReplaceChecked(candidate,target,backup,old,next);
            if(!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(target),next)||!VictoryUpdater.EqualHash(VictoryUpdater.HashFile(backup),old))return false;
            foreach(var name in protectedFiles)if(File.ReadAllText(Path.Combine(root,name))!="keep "+name)return false;
            File.Replace(backup,target,null);return VictoryUpdater.EqualHash(VictoryUpdater.HashFile(target),old);
        }finally{try{Directory.Delete(root,true);}catch{}}
    }
}
