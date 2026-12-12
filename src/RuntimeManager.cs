using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

sealed class RuntimeProcess {
    internal int Id;
    internal long Started;
    internal string Name="",Path="",Command="",Kind="";
    internal int Parent;
    public override string ToString(){return Kind+"  ·  PID "+Id+"  ·  "+Name;}
    internal static List<RuntimeProcess> Snapshot(bool details){
        var list=new List<RuntimeProcess>();
        foreach(string name in new[]{"darner","victory","larp","game_scarlett_master"}){
            foreach(var p in Process.GetProcessesByName(name)){
                using(p){
                    try{
                        if(p.HasExited)continue;
                        var x=new RuntimeProcess{Id=p.Id,Name=p.ProcessName+".exe",Kind=name=="game_scarlett_master"?"游戏进程":"兼容层任务（类型未知）"};
                        try{x.Started=p.StartTime.ToUniversalTime().Ticks;}catch{}
                        try{x.Path=p.MainModule.FileName;}catch{}
                        list.Add(x);
                    }catch{}
                }
            }
        }
        if(details&&list.Count>0){
            try{
                using(var query=new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='darner.exe' OR Name='victory.exe' OR Name='larp.exe' OR Name='game_scarlett_master.exe'"))
                using(var rows=query.Get()){
                    foreach(ManagementObject row in rows)using(row){
                        var x=list.Find(y=>y.Id==Convert.ToInt32(row["ProcessId"]));if(x==null)continue;
                        x.Parent=Convert.ToInt32(row["ParentProcessId"]);x.Command=Convert.ToString(row["CommandLine"]);
                        if(!String.IsNullOrEmpty(Convert.ToString(row["ExecutablePath"])))x.Path=Convert.ToString(row["ExecutablePath"]);
                        var m=Regex.Match(x.Command,@"^(?:""[^""]+""|.*?\.exe)\s+([^\s]+)",RegexOptions.IgnoreCase);
                        if(m.Success){switch(m.Groups[1].Value.ToLowerInvariant()){
                             case "run":case "play":x.Kind="游戏 / 启动任务";break;
                            case "preload":case "shaders":case "warm":case "translate":x.Kind="着色器预编译";break;
                            case "clear-shaders":x.Kind="清理着色器";break;
                            case "get-dlss":case "get-fsr":case "get-d3d12":x.Kind="下载图形组件";break;
                        }}
                    }
                }
            }catch{}
        }
        return list;
    }
    internal static bool Any(){return Snapshot(false).Count>0;}
    internal bool StillSame(){
        if(Started==0)return false;
        try{using(var p=Process.GetProcessById(Id)){return !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==Started&&String.Equals(p.ProcessName+".exe",Name,StringComparison.OrdinalIgnoreCase);}}catch{return false;}
    }
    internal void StopTree(){
        if(!StillSame())throw new InvalidOperationException("进程已退出或身份发生变化，未结束任何任务。");
        using(var p=Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"taskkill.exe"),"/PID "+Id+" /T /F"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true})){
            string output=p.StandardOutput.ReadToEnd(),error=p.StandardError.ReadToEnd();
            if(!p.WaitForExit(10000))throw new TimeoutException("结束任务超时。");
            if(p.ExitCode!=0&&StillSame())throw new InvalidOperationException(output+"\n"+error);
        }
    }
}
sealed class CompileProgress {
    internal string Stage="正在准备 / 扫描游戏文件";
    internal string Detail="等待上游返回实际编译数据";
    internal long Done=-1,Total=-1,Shaders=-1,Failures=-1;
    static long Number(string s){long n;return Int64.TryParse(s.Replace(",",""),out n)?n:-1;}
    internal void Accept(string line){
        if(String.IsNullOrEmpty(line))return;
        var m=Regex.Match(line,@"([\d,]+) shaders in the cache,\s*file\s+([\d,]+)\s+of\s+([\d,]+)",RegexOptions.IgnoreCase);
        if(m.Success){Stage="第一阶段 · 转换着色器";Shaders=Number(m.Groups[1].Value);Done=Number(m.Groups[2].Value);Total=Number(m.Groups[3].Value);Detail="缓存着色器 "+Shaders.ToString("N0")+" 个 · 已处理文件 "+Done.ToString("N0")+" / "+Total.ToString("N0");return;}
        m=Regex.Match(line,@"([\d,]+) shaders in the cache,\s*([\d,]+) do not translate",RegexOptions.IgnoreCase);
        if(m.Success){Shaders=Number(m.Groups[1].Value);Failures=Number(m.Groups[2].Value);Done=Total=-1;Detail="缓存着色器 "+Shaders.ToString("N0")+" 个 · 未转换 "+Failures.ToString("N0")+" 个";return;}
        if(line.IndexOf("Pipeline warm-up:",StringComparison.OrdinalIgnoreCase)>=0){Stage="第二阶段 · 预热已知管线";Done=Total=-1;Detail="正在准备管线预热";return;}
        if(line.IndexOf("into the pipeline library:",StringComparison.OrdinalIgnoreCase)>=0||line.IndexOf("host pipeline library:",StringComparison.OrdinalIgnoreCase)>=0){
            Stage="第三阶段 · 构建管线库";Done=Total=-1;Detail="正在构建管线库";return;
        }
        m=Regex.Match(line,@"^\s*([\d,]+) of ([\d,]+)( in the library)?\s*,",RegexOptions.IgnoreCase);
        if(m.Success){Stage=m.Groups[3].Success?"第三阶段 · 构建管线库":"第二阶段 · 预热已知管线";Done=Number(m.Groups[1].Value);Total=Number(m.Groups[2].Value);Detail="已处理管线 "+Done.ToString("N0")+" / "+Total.ToString("N0");return;}
        m=Regex.Match(line,@"warm-up\s+([\d,]+) shaders so far",RegexOptions.IgnoreCase);
        if(m.Success){Detail="已处理 "+Number(m.Groups[1].Value).ToString("N0")+" 个着色器";Done=Total=-1;}
    }
    internal CompileProgress Copy(){return (CompileProgress)MemberwiseClone();}
    internal bool HasTotal{get{return Total>0&&Done>=0&&Done<=Total;}}
    internal static bool Test(){
        var p=new CompileProgress();if(p.HasTotal)return false;
        p.Accept("13000 shaders in the cache, file 20 of 100 (20 %, 15 % of bytes), 40 s");
        if(p.Shaders!=13000||p.Done!=20||p.Total!=100||!p.HasTotal)return false;
        p.Accept("13100 shaders in the cache, 3 do not translate, 60 s");if(p.Failures!=3||p.HasTotal)return false;
        p.Accept("Pipeline warm-up: every known pipeline (--all)");if(p.HasTotal)return false;
        p.Accept("500 of 2000, 4 s");if(p.Done!=500||p.Total!=2000||!p.HasTotal)return false;
        p.Accept("into the pipeline library: 1000 pipelines (loading and slow ones), 8 threads");if(p.HasTotal)return false;
        p.Accept("100 of 1000 in the library, 5 s");return p.HasTotal&&p.Done==100&&p.Total==1000&&p.Stage.StartsWith("第三");
    }
}
sealed class RuntimeManager {
    readonly Window owner;
    readonly Func<bool> isUpdating;
    readonly Func<bool> usesDarner;
    readonly Func<string> workingDirectory;
    readonly Action changed;
    readonly object logLock=new object();
    readonly DispatcherTimer timer;
    readonly bool testMode;
    List<RuntimeProcess> processes=new List<RuntimeProcess>();
    string processKey="",lastLog="",kind="",lastResult="";
    volatile bool active=false;
    bool stopping=false,stopRequested=false,captured=false;
    Process owned;
    DateTime started;
    int ownedId;
    StreamWriter writer;
    CompileProgress progress=new CompileProgress();
    TaskWindow view;
    Action autoLaunch;
    Action<int,bool,CompileProgress> completed;
    internal RuntimeManager(Window w,Func<bool> updating,Func<bool> darner,Func<string> cwd,Action onChanged,bool test){
        owner=w;isUpdating=updating;usesDarner=darner;workingDirectory=cwd;changed=onChanged;testMode=test;
        timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1000)};
        timer.Tick+=delegate{Refresh();};RefreshProcesses();
        if(!test)timer.Start();
    }
    internal bool OwnActive{get{return active;}}
    internal bool IsBusy{get{return active||stopping||processes.Count>0;}}
    internal bool IsUpdating{get{return isUpdating();}}
    internal string Summary{
        get{
            if(IsUpdating)return "● 正在更新兼容层";
            if(stopping)return "● 正在结束所选任务";
            if(active)return "● "+kind+" · PID "+ownedId;
            if(processes.Count>0)return "● "+processes[0].Kind+" · PID "+processes[0].Id+(processes.Count>1?" +"+(processes.Count-1):"");
            return String.IsNullOrEmpty(lastResult)?"● 空闲 · 未检测到运行任务":"● "+lastResult;
        }
    }
    internal static string LogDirectory{get{return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"logs");}}
    internal string GameLogs{get{return Path.Combine(Program.DataHome(usesDarner(),workingDirectory()),"logs");}}
    internal IEnumerable<string> GameLogFolders(){
        string cwd=workingDirectory();
        var homes=new[]{Program.DataHome(usesDarner(),cwd),Program.Home(false,cwd),Program.Home(true,cwd)};
        foreach(string home in homes.Distinct(StringComparer.OrdinalIgnoreCase))yield return Path.Combine(home,"logs");
    }
    internal static string[] PlayLogs(string directory,string pid="*"){
        if(!Directory.Exists(directory))return new string[0];
        return new[]{"darner-play-","victory-nvidia-play-"}
            .SelectMany(prefix=>Directory.EnumerateFiles(directory,prefix+"*-"+pid+".log")).ToArray();
    }
    internal string CurrentLog{
        get{
            if(active&&!captured&&ownedId>0){string p=FindGameLog(ownedId);if(p!=null&&File.GetLastWriteTimeUtc(p)>=started.ToUniversalTime().AddSeconds(-2))return p;}
            if(!active&&processes.Count>0){foreach(var p in processes){string f=FindGameLog(p.Id);if(f!=null)return f;}}
            if(!active&&!captured&&ownedId>0){string p=FindGameLog(ownedId);if(p!=null)return p;}
            if(!String.IsNullOrEmpty(lastLog))return lastLog;
            try{return Directory.Exists(LogDirectory)?Directory.GetFiles(LogDirectory,"task-*.log").OrderByDescending(p=>File.GetLastWriteTimeUtc(p)).FirstOrDefault()??"":"";}catch{return "";}
        }
    }
    string FindGameLog(int pid){
        try{
            return GameLogFolders().SelectMany(d=>PlayLogs(d,pid.ToString())).OrderByDescending(p=>File.GetLastWriteTimeUtc(p)).FirstOrDefault();
        }catch{return null;}
    }
    internal static string ReadTail(string path){
        if(String.IsNullOrEmpty(path)||!File.Exists(path))return "";
        try{
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long length=f.Length;int count=(int)Math.Min(65536L,length);f.Position=length-count;
                byte[] b=new byte[count];int n=0,k;while(n<count&&(k=f.Read(b,n,count-n))>0)n+=k;
                return (length>count?"[仅显示日志末尾 64 KB，完整日志见文件]\n":"")+Encoding.UTF8.GetString(b,0,n);
            }
        }catch{return "日志暂不可读。";}
    }
    internal List<RuntimeProcess> Processes{get{return new List<RuntimeProcess>(processes);}}
    internal CompileProgress Progress{get{lock(logLock)return progress.Copy();}}
    internal bool Compiling{get{return active&&kind=="全量预编译着色器";}}
    internal bool HasCaptured{get{return captured;}}
    internal bool GameConsole{get{return kind=="游戏 / 启动任务"&&captured;}}
    internal bool CanInput{get{return active&&GameConsole&&owned!=null;}}
    internal void SendInput(string text){if(!CanInput)throw new InvalidOperationException("没有正在运行的游戏控制台。");owned.StandardInput.WriteLine(text??"");owned.StandardInput.Flush();}
    void PumpConsole(StreamReader input){try{char[] buffer=new char[1024];int n;while((n=input.Read(buffer,0,buffer.Length))>0){lock(logLock){if(writer!=null){writer.Write(buffer,0,n);writer.Flush();}}}}catch{}}
    internal bool HasCompilation{get{return kind=="全量预编译着色器";}}
    internal bool Stopping{get{return stopping;}}
    internal bool WasSuccessful{get{return !active&&exitCode==0&&!stopRequested;}}
    int exitCode=-1;
    internal string Result{get{return lastResult;}}
    internal TimeSpan Elapsed{get{return started==DateTime.MinValue?TimeSpan.Zero:(active?DateTime.Now:ended)-started;}}
    DateTime ended;
    internal void RefreshProcesses(){
        if(testMode)return;
        var now=RuntimeProcess.Snapshot(false);
        string key=String.Join(",",now.Select(x=>x.Id+":"+x.Started).OrderBy(x=>x).ToArray());
        if(key!=processKey){
            processKey=key;processes=now.Count==0?now:RuntimeProcess.Snapshot(true);
        }
    }
    internal void Refresh(){RefreshProcesses();changed();if(view!=null&&view.IsVisible)view.Refresh();}
    internal void Show(){if(view==null){view=new TaskWindow(owner,this);view.Closed+=delegate{view=null;};}if(!view.IsVisible)view.Show();view.WindowState=WindowState.Normal;view.Activate();view.Refresh();}
    internal void OpenLogs(bool game){string path=game?GameLogs:LogDirectory;Directory.CreateDirectory(path);Process.Start("explorer.exe",Program.Quote(path));}
    internal void OpenLogFile(){string p=CurrentLog;if(!String.IsNullOrEmpty(p)&&File.Exists(p))Process.Start("notepad.exe",Program.Quote(p));}
    internal void StopTimer(){timer.Stop();}
    internal void Start(VictoryBinary expected,string task,string args,string cwd,bool redirect,Action launchWhenDone,Action<int,bool,CompileProgress> onCompleted=null,LauncherPreferences runSettings=null,HardwareProfile hardware=null){
        string executable=Program.Exe;
        var current=VictoryUpdater.Inspect(executable);
        if(!current.CanRun||!current.Matches(expected))
            throw new InvalidOperationException("兼容层文件已变化，请重新检测。");
        if(current.Darner&&CacheLocation.OverrideDirectory!=""){
            if(!Directory.Exists(CacheLocation.OverrideDirectory))throw new DirectoryNotFoundException("指定的缓存目录不可用，请在缓存管理中修改或恢复默认位置。");
            var cache=CacheLocation.Resolve(cwd,current,true);
            if(!cache.Known)throw new InvalidOperationException("无法确认指定的缓存目录："+cache.Error);
        }
        ProcessStartInfo start=null;
        if(current.UsesDarnerRun){
            start=VictoryCapabilities.Probe(executable,args,cwd);
            Program.ConfigureLayer(start,true);
            if(CacheLocation.OverrideDirectory!="")start.EnvironmentVariables.Remove("DARNER_CACHE_DIR_PICKED");
            if(runSettings!=null)DarnerOptions.ConfigureRun(start,runSettings,hardware);
        }
        bool gameConsole=redirect&&(args.StartsWith("play ",StringComparison.Ordinal)||args.StartsWith("run ",StringComparison.Ordinal));
        StartCore(executable,task,args,cwd,redirect,gameConsole,launchWhenDone,onCompleted,current.Darner,start);
    }
    internal void StartLarp(string gameFile,string console,LarpGraphicsOptions graphics,string expectedHash){
        string version=LarpLayer.ConfirmLaunchIdentity(expectedHash);
        var start=LarpLayer.StartInfo(gameFile,console,LarpLayer.Root,graphics,version);
        StartCore(start.FileName,"Larp · 游戏 / 启动任务",start.Arguments,start.WorkingDirectory,true,false,null,null,false,start);
    }
#if VCC_PAGE_TESTS
    internal void StartTestConsole(){
        if(!testMode||String.IsNullOrEmpty(Program.TestState))throw new InvalidOperationException("Isolated test state required");
        StartCore(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"游戏 / 启动任务","/d /v:on /c \"<nul set /p =Input? & set /p answer= & echo RECEIVED=!answer! & echo STDERR 1>&2 & exit /b 0\"",Program.TestState,true,true,null,null);
    }
#endif
    void StartCore(string executable,string task,string args,string cwd,bool redirect,bool gameConsole,Action launchWhenDone,Action<int,bool,CompileProgress> onCompleted,bool darner=false,ProcessStartInfo layerStart=null){
        RefreshProcesses();if(IsBusy||IsUpdating)throw new InvalidOperationException("检测到运行中的任务，请先查看任务管理。");
        Directory.CreateDirectory(LogDirectory);
        lastLog=Path.Combine(LogDirectory,"task-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".log");
        kind=task;captured=redirect;started=DateTime.Now;ended=started;stopRequested=false;exitCode=-1;lastResult="";autoLaunch=launchWhenDone;completed=onCompleted;
        lock(logLock){progress=new CompileProgress();writer=new StreamWriter(new FileStream(lastLog,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite),Program.UTF8){AutoFlush=true};}
        LogRetention.Prune(LogDirectory,false,lastLog);
        WriteLine("[启动器] "+task+" · "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+executable+" "+args);
        var info=layerStart??new ProcessStartInfo(executable,args){WorkingDirectory=cwd,UseShellExecute=!redirect,CreateNoWindow=redirect,RedirectStandardOutput=redirect,RedirectStandardError=redirect};
        if(layerStart==null)Program.ConfigureLayer(info,darner);
        if(darner){
            // Darner otherwise removes translator-dependent cache files on play and preload.
            info.EnvironmentVariables["DARNER_KEEP_OLD_SHADERS"]="1";
            info.EnvironmentVariables["DARNER_CLEAR_SHADERS"]="0";
        }
        if(redirect){info.StandardOutputEncoding=Encoding.UTF8;info.StandardErrorEncoding=Encoding.UTF8;info.RedirectStandardInput=gameConsole;}
        Process p=new Process{StartInfo=info};
        if(redirect&&!gameConsole){p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null)WriteLine(e.Data);};p.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null)WriteLine(e.Data);};}
        Thread stdout=null,stderr=null;
        try{
            if(!p.Start())throw new InvalidOperationException("无法启动所选兼容层。");
            owned=p;ownedId=p.Id;active=true;WriteLine("[启动器] PID "+ownedId);
            if(gameConsole){stdout=new Thread(delegate(){PumpConsole(p.StandardOutput);}){IsBackground=true};stderr=new Thread(delegate(){PumpConsole(p.StandardError);}){IsBackground=true};stdout.Start();stderr.Start();if(!testMode)try{PerformanceTelemetry.Start(p.Id,p.StartTime.ToUniversalTime(),Path.Combine(Program.DataHome(darner,cwd),"logs"),LogDirectory);}catch{}}
            else if(redirect){p.BeginOutputReadLine();p.BeginErrorReadLine();}
        }catch{active=false;lock(logLock){if(writer!=null){writer.Dispose();writer=null;}}p.Dispose();throw;}
        if(redirect){if(view!=null)view.ResetAutoStart();Show();}
        Refresh();
        ThreadPool.QueueUserWorkItem(delegate{
            int code=-1;
            try{p.WaitForExit();code=p.ExitCode;if(stdout!=null){if(!stdout.Join(3000))p.StandardOutput.Close();stdout.Join(1000);}if(stderr!=null){if(!stderr.Join(3000))p.StandardError.Close();stderr.Join(1000);}}catch(Exception ex){WriteLine("[启动器] "+ex.Message);}
            WriteLine("[启动器] 进程退出码 "+code+" (0x"+unchecked((uint)code).ToString("X8")+")");
            lock(logLock){if(writer!=null){writer.Dispose();writer=null;}}
            owner.Dispatcher.BeginInvoke(new Action(delegate{Finish(p,code);}));
        });
    }
    void WriteLine(string line){
        lock(logLock){
            try{if(writer!=null)writer.WriteLine(line);}catch{}
            if(kind=="全量预编译着色器")progress.Accept(line);
        }
    }
    void Finish(Process p,int code){
        exitCode=code;ended=DateTime.Now;active=false;owned=null;p.Dispose();
        var snapshot=Progress;
        lastResult=stopRequested?"任务已停止":code==0?(HasCompilation?(snapshot.Failures>0?"编译命令完成 · 有未转换项":"编译命令完成"):"任务已退出 · 退出码 0"):"任务异常退出 · "+code+" (0x"+unchecked((uint)code).ToString("X8")+")";
        bool run=HasCompilation&&WasSuccessful&&snapshot.Failures<=0&&view!=null&&view.AutoStart;
        var action=autoLaunch;autoLaunch=null;
        var callback=completed;completed=null;
        if(callback!=null){try{callback(code,stopRequested,snapshot);}catch(Exception ex){lastResult+=" · 缓存记录写入失败";ModernDialog.Show(owner,ex.Message,"编译记录保存失败",MessageBoxButton.OK,MessageBoxImage.Warning);}}
        Refresh();
        if(code!=0&&!stopRequested&&owner.IsVisible)Show();
        if(run&&action!=null){if(view!=null)view.Hide();action();}
    }
    internal static bool SamePath(string a,string b){
        try{return !String.IsNullOrWhiteSpace(a)&&!String.IsNullOrWhiteSpace(b)&&String.Equals(System.IO.Path.GetFullPath(a),System.IO.Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    internal List<RuntimeProcess> ExitTargets(string gameFile){
        var targets=new List<RuntimeProcess>();
        if(!testMode){
            int session;using(var current=Process.GetCurrentProcess())session=current.SessionId;
            foreach(var t in RuntimeProcess.Snapshot(true)){
                if(!SamePath(t.Path,Program.DarnerExe)&&!SamePath(t.Path,Program.LegacyExe)&&!SamePath(t.Path,LarpLayer.Executable)&&!SamePath(t.Path,gameFile))continue;
                try{using(var p=Process.GetProcessById(t.Id)){if(p.SessionId!=session||p.HasExited)continue;}}
                catch{continue;}
                targets.Add(t);
            }
        }
        if(active&&owned!=null){
            try{
                if(!owned.HasExited&&!targets.Exists(x=>x.Id==owned.Id))
                    targets.Add(new RuntimeProcess{Id=owned.Id,Started=owned.StartTime.ToUniversalTime().Ticks,Name=owned.ProcessName+".exe",Kind=kind,Path=owned.StartInfo.FileName});
            }catch(InvalidOperationException){}
        }
        // Close the game window before terminating the compatibility layer.
        return targets.OrderBy(x=>String.Equals(x.Name,Program.GameName,StringComparison.OrdinalIgnoreCase)?0:1).ToList();
    }
    internal void StopForExit(List<RuntimeProcess> targets,Action<Exception> done){
        if(stopping)throw new InvalidOperationException("已有停止任务正在进行。");
        foreach(var target in targets)if(target.Started==0)throw new InvalidOperationException("无法确认进程身份，未结束任何任务。");
        stopping=true;if(active)stopRequested=true;
        autoLaunch=null;if(view!=null)view.ResetAutoStart();Refresh();
        var worker=new BackgroundWorker();
        worker.DoWork+=delegate{
            foreach(var target in targets){
                if(!target.StillSame())continue;
                try{
                    using(var p=Process.GetProcessById(target.Id)){
                        if(target.StillSame()&&p.CloseMainWindow()&&p.WaitForExit(4000))continue;
                    }
                }catch(InvalidOperationException){}
                if(target.StillSame())target.StopTree();
            }
        };
        worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){stopping=false;Refresh();done(e.Error);};
        worker.RunWorkerAsync();
    }
    internal void Stop(RuntimeProcess target){
        if(stopping||target==null||!target.StillSame())return;
        if(!CanStop(target))throw new InvalidOperationException("该 Larp 进程不在 VCC 管理的目录中，请在其游戏窗口正常退出。");
        if(ModernDialog.Show(owner,"将强制结束以下进程及其子进程，游戏未保存进度可能丢失；编译可能需要重新继续。\n\n"+target+"\n"+target.Path+"\n"+target.Command+"\n\n确认结束？","结束所选任务",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        if(active)stopRequested=true;
        stopping=true;Refresh();
        var worker=new BackgroundWorker();
        worker.DoWork+=delegate{target.StopTree();};
        worker.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){stopping=false;Refresh();if(e.Error!=null)ModernDialog.Show(owner,e.Error.Message,"结束失败",MessageBoxButton.OK,MessageBoxImage.Warning);};
        worker.RunWorkerAsync();
    }
    internal bool CanStop(RuntimeProcess target){
        return !String.Equals(target.Name,"larp.exe",StringComparison.OrdinalIgnoreCase)||SamePath(target.Path,LarpLayer.Executable)||
            (active&&owned!=null&&target.Id==ownedId);
    }
    internal static int Test(){
        if(!CompileProgress.Test())return 31;
        string path=Path.Combine(Path.GetTempPath(),"victory-runtime-test-"+Guid.NewGuid().ToString("N")+".log");
        try{
            using(var w=new StreamWriter(path,false,Program.UTF8))
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c \"echo 100 shaders in the cache, file 1 of 2 && echo diagnostic 1>&2 && exit /b 7\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true})){
                w.Write(p.StandardOutput.ReadToEnd());w.Write(p.StandardError.ReadToEnd());p.WaitForExit();if(p.ExitCode!=7)return 32;
            }
            string data=ReadTail(path);if(!data.Contains("100 shaders")||!data.Contains("diagnostic"))return 33;
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c ping 127.0.0.1 -n 20 > nul"){UseShellExecute=false,CreateNoWindow=true})){
                try{
                    var target=new RuntimeProcess{Id=p.Id,Name=p.ProcessName+".exe",Started=p.StartTime.ToUniversalTime().Ticks};
                    if(!target.StillSame())return 34;
                    target.StopTree();if(!p.WaitForExit(5000))return 35;
                    if(target.StillSame())return 36;
                }finally{if(!p.HasExited)p.Kill();}
            }
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /v:on /c \"<nul set /p =Input? & set /p answer= & echo RECEIVED=!answer! & echo STDERR 1>&2\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true})){
                try{
                    var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
                    p.StandardInput.WriteLine("VCC");p.StandardInput.Flush();p.StandardInput.Close();
                    if(!p.WaitForExit(5000)||!output.Wait(2000)||!errors.Wait(2000))return 37;
                    if(!output.Result.Contains("Input?")||!output.Result.Contains("RECEIVED=VCC")||!errors.Result.Contains("STDERR"))return 38;
                }finally{if(!p.HasExited)p.Kill();}
            }
            return 0;
        }finally{if(File.Exists(path))File.Delete(path);}
    }
}
sealed class TaskWindow:Window {
    readonly RuntimeManager manager;
    readonly TextBlock heading,detail,elapsed,meta,cache;
    readonly ProgressBar progress;
    readonly TextBox log;
    readonly ComboBox targets;
    readonly Button stop,openFile,sendInput;
    readonly TextBox consoleInput;
    readonly DockPanel inputRow;
    readonly CheckBox autoStart;
    string currentList="",lastText="";
    bool selecting;
    internal bool AutoStart{get{return autoStart.IsChecked==true;}}
    internal void ResetAutoStart(){autoStart.IsChecked=false;}
    Button Btn(Window parent,string content,Action action){return UiStyle.Button(this,parent,content,action,"VIctory",34,12,0);}
    internal TaskWindow(Window owner,RuntimeManager r){
        manager=r;Owner=owner;Title="Victory Control Center · 任务与编译进度";Icon=owner.Icon;Width=720;Height=590;MinWidth=540;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=UiStyle.Brush("#101216");Foreground=UiStyle.Brush("#ECEEF2");FontFamily=new FontFamily("Microsoft YaHei UI");
        UiStyle.DarkCaption(this);
        var outer=new Border{Background=UiStyle.Brush("#101216")};Content=outer;
        var root=new Grid{Margin=new Thickness(22)};outer.Child=root;
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var top=new StackPanel{Margin=new Thickness(0,0,0,13)};Grid.SetRow(top,0);root.Children.Add(top);
        heading=UiStyle.Text("任务管理",21,"#A8E05F");heading.FontWeight=FontWeights.Bold;top.Children.Add(heading);
        detail=UiStyle.Text("",14,"#E9ECEF");detail.Margin=new Thickness(0,8,0,7);top.Children.Add(detail);
        progress=new ProgressBar{Height=5,Minimum=0,Maximum=100,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=UiStyle.Brush("#A8E05F")};top.Children.Add(progress);
        elapsed=UiStyle.Text("",12,"#A0A7B2");elapsed.Margin=new Thickness(0,7,0,0);top.Children.Add(elapsed);
        var processBox=new StackPanel{Margin=new Thickness(0,0,0,12)};Grid.SetRow(processBox,1);root.Children.Add(processBox);
        processBox.Children.Add(UiStyle.Text("检测到的进程（选择后可结束）",12,"#A0A7B2"));
        var row=new DockPanel{Margin=new Thickness(0,5,0,0)};processBox.Children.Add(row);
        stop=Btn(owner,"结束所选任务",delegate{manager.Stop(targets.SelectedItem as RuntimeProcess);});DockPanel.SetDock(stop,Dock.Right);row.Children.Add(stop);
        targets=new ComboBox{Height=36,Foreground=UiStyle.Brush("#ECEEF2"),Background=UiStyle.Brush("#20242B"),BorderBrush=UiStyle.Brush("#414955"),Margin=new Thickness(0,0,8,0)};
        var comboStyle=owner.TryFindResource(typeof(ComboBox)) as Style;if(comboStyle!=null)targets.Style=comboStyle;row.Children.Add(targets);
        meta=UiStyle.Text("",11,"#A0A7B2");meta.MaxHeight=51;meta.Margin=new Thickness(0,6,0,0);processBox.Children.Add(meta);
        targets.SelectionChanged+=delegate{if(!selecting)Selection();};
        var logHead=new Grid{Margin=new Thickness(0,0,0,7)};logHead.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});logHead.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Grid.SetRow(logHead,2);root.Children.Add(logHead);
        cache=UiStyle.Text("",11,"#9DABBA");cache.TextAlignment=TextAlignment.Right;cache.Margin=new Thickness(10,0,0,0);Grid.SetColumn(cache,1);logHead.Children.Add(cache);logHead.Children.Add(UiStyle.Text("实时运行日志",13,"#ECEEF2"));
        log=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=UiStyle.Brush("#15181D"),Foreground=UiStyle.Brush("#C6D0DB"),BorderBrush=UiStyle.Brush("#343A44"),FontFamily=new FontFamily("Consolas, Microsoft YaHei UI"),FontSize=12,Padding=new Thickness(10),VerticalContentAlignment=VerticalAlignment.Top};
        Grid.SetRow(log,3);root.Children.Add(log);
        var footer=new StackPanel{Margin=new Thickness(0,12,0,0)};Grid.SetRow(footer,4);root.Children.Add(footer);
        autoStart=new CheckBox{Content="预编译成功后启动游戏（默认关闭）",Foreground=UiStyle.Brush("#D9DEE3"),Margin=new Thickness(0,0,0,10),IsChecked=false};footer.Children.Add(autoStart);
        inputRow=new DockPanel{Margin=new Thickness(0,0,0,9),Visibility=Visibility.Collapsed};footer.Children.Add(inputRow);
        consoleInput=new TextBox{MaxLength=256,MinHeight=32,Background=UiStyle.Brush("#15181D"),Foreground=UiStyle.Brush("#ECEEF2"),BorderBrush=UiStyle.Brush("#414955"),Padding=new Thickness(8,4,8,4),ToolTip="输入上游请求的内容，例如 Y / N；留空发送回车。"};
        Action send=delegate{manager.SendInput(consoleInput.Text);consoleInput.Clear();};
        sendInput=Btn(owner,"发送 / 回车",send);DockPanel.SetDock(sendInput,Dock.Right);inputRow.Children.Add(sendInput);inputRow.Children.Add(consoleInput);
        consoleInput.KeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;try{send();}catch(Exception ex){ModernDialog.Show(this,ex.Message,"控制台输入");}}};
        var actions=new WrapPanel();footer.Children.Add(actions);
        openFile=Btn(owner,"打开完整日志",delegate{manager.OpenLogFile();});actions.Children.Add(openFile);
        actions.Children.Add(Btn(owner,"启动器日志",delegate{manager.OpenLogs(false);}));
        actions.Children.Add(Btn(owner,"游戏日志目录",delegate{manager.OpenLogs(true);}));
        actions.Children.Add(Btn(owner,"最小化",delegate{Hide();}));
        Closing+=delegate(object s,CancelEventArgs e){if(manager.OwnActive){e.Cancel=true;Hide();}};
    }
    void Selection(){var x=targets.SelectedItem as RuntimeProcess;stop.IsEnabled=x!=null&&x.Started!=0&&manager.CanStop(x)&&!manager.Stopping&&!manager.IsUpdating;meta.Text=x==null?"当前没有可结束的进程。":(String.IsNullOrEmpty(x.Path)?"无法读取程序路径":x.Path)+(String.IsNullOrEmpty(x.Command)?"":"\n"+x.Command);}
    internal void Refresh(){
        heading.Text=manager.Summary;var p=manager.Progress;
        if(manager.HasCompilation&&(manager.OwnActive||!manager.IsBusy)){
            detail.Text=manager.OwnActive?p.Stage+" · "+p.Detail:manager.Result+(p.Shaders>=0?" · 缓存着色器 "+p.Shaders.ToString("N0")+" 个":"")+(p.Failures>=0?" · 未转换 "+p.Failures.ToString("N0")+" 个":"");
            progress.Visibility=Visibility.Visible;progress.IsIndeterminate=manager.OwnActive&&!p.HasTotal;
            progress.Value=manager.WasSuccessful?100:p.HasTotal?100.0*p.Done/p.Total:0;
            elapsed.Text="用时 "+manager.Elapsed.ToString(@"hh\:mm\:ss")+(manager.OwnActive&&p.HasTotal?" · 当前阶段 "+progress.Value.ToString("0.0")+"%（非整体进度）":"");
        }else{
            detail.Text=manager.OwnActive?(manager.GameConsole?"游戏控制台已接入 · 关闭此窗口仅隐藏日志。需要输入时可在下方发送。":manager.HasCaptured?"正在执行上游命令，实时日志见下方。":"外部控制台未接管。"):"外部进程可查看 PID 和命令；启动器不能接管此前的控制台。";
            progress.Visibility=Visibility.Collapsed;elapsed.Text="";
        }
        var all=manager.Processes;string key=String.Join(",",all.Select(x=>x.Id+":"+x.Started).ToArray());
        if(key!=currentList){int old=targets.SelectedItem is RuntimeProcess?((RuntimeProcess)targets.SelectedItem).Id:0;selecting=true;targets.ItemsSource=all;targets.SelectedItem=all.Find(x=>x.Id==old)??all.FirstOrDefault(x=>x.Parent==0||!all.Any(y=>y.Id==x.Parent))??all.FirstOrDefault();selecting=false;currentList=key;}
        Selection();
        cache.Text="缓存管理可查看实际目录与占用 · 更新不自动清理";string path=manager.CurrentLog;openFile.IsEnabled=!String.IsNullOrEmpty(path)&&File.Exists(path);
        string data=RuntimeManager.ReadTail(path);if(String.IsNullOrEmpty(data))data="暂无捕获的日志。外部任务请检查原有控制台或游戏日志目录。";
        if(data!=lastText){bool end=log.VerticalOffset>=log.ExtentHeight-log.ViewportHeight-25||String.IsNullOrEmpty(lastText);log.Text=data;if(end)log.ScrollToEnd();lastText=data;}
        autoStart.Visibility=manager.Compiling?Visibility.Visible:Visibility.Collapsed;
        inputRow.Visibility=manager.GameConsole?Visibility.Visible:Visibility.Collapsed;sendInput.IsEnabled=manager.CanInput;consoleInput.IsEnabled=manager.CanInput;
    }
}
