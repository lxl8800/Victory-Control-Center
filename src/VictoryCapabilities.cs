using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

sealed class VictoryCapabilities {
    internal string Hash="",Error="";
    readonly HashSet<string> commands=new HashSet<string>(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> play=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> preload=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
    string launchCommand="",launchError="";
    internal bool UsesRun{get{return launchCommand=="run";}}
    internal bool Known {get{return Error==""&&commands.Count!=0;}}
    internal bool CanLaunch{get{return Known&&launchError=="";}}
    string preloadError="";
    bool preloadTakesExecutable,preloadTakesDirectory;
    bool mappedRun;
    internal bool Command(string name){return commands.Contains(name);}
    internal bool Flag(string name){return play.ContainsKey(name);}
    internal bool Value(string name,string value){
        HashSet<string> values;return play.TryGetValue(name,out values)&&
            (values.Count==0?(UsesRun||name!="--fps"||!DarnerOptions.RunOnlyFps(value)):values.Contains(value));
    }
    static void Options(string help,Dictionary<string,HashSet<string>> dest){
        var rx=new Regex(@"(?m)^[ \t]+(?:-[A-Za-z],\s*)?(--[a-z][a-z0-9-]*)(?=[ \t\r\n]|$)");
        var matches=rx.Matches(help);
        for(int i=0;i<matches.Count;i++){
            var m=matches[i];int end=i+1<matches.Count?matches[i+1].Index:help.Length;
            var values=new HashSet<string>(StringComparer.Ordinal);
            var v=Regex.Match(help.Substring(m.Index,end-m.Index),@"\[possible values:\s*([^\]]+)\]",RegexOptions.IgnoreCase);
            if(v.Success)foreach(string x in v.Groups[1].Value.Split(','))values.Add(x.Trim());
            dest[m.Groups[1].Value]=values;
        }
    }
    static VictoryCapabilities ReadCommands(string root){
        var c=new VictoryCapabilities();
        int a=root.IndexOf("Commands:",StringComparison.OrdinalIgnoreCase),b=a<0?-1:root.IndexOf("Options:",a,StringComparison.OrdinalIgnoreCase);
        if(a>=0){string text=b>a?root.Substring(a,b-a):root.Substring(a);
            foreach(Match m in Regex.Matches(text,@"(?m)^[ \t]{2,}([a-z][a-z0-9-]*)[ \t]{2,}"))c.commands.Add(m.Groups[1].Value);
        }
        c.launchCommand=c.Command("play")?"play":c.Command("run")?"run":"";
        if(c.commands.Count==0)c.Error="未识别到兼容层帮助中的命令。";
        return c;
    }
    void ReadLaunch(string help){
        Options(help,play);
        if(launchCommand==""||!Regex.IsMatch(help,@"(?im)^\s*Usage:.*\b"+launchCommand+@"\s+.*(?:\[EXE\]|<EXE>)")||
            (UsesRun&&!Flag("--execute")))
            launchError="当前兼容层未声明可启动游戏的 play 或 run 命令格式。";
    }
    void ReadPreload(string help){
        Options(help,preload);
        var usage=Regex.Match(help,@"(?im)^\s*Usage:[^\r\n]*\bpreload\b([^\r\n]*)");
        if(!usage.Success)return;
        string args=usage.Groups[1].Value;
        preloadTakesExecutable=Regex.IsMatch(args,@"[<\[]EXE[>\]]",RegexOptions.IgnoreCase);
        preloadTakesDirectory=Regex.IsMatch(args,@"[<\[]PATHS?[>\]]",RegexOptions.IgnoreCase);
    }
    internal static VictoryCapabilities Parse(string root,string launch,string pre,bool mappedRun=false){
        var c=ReadCommands(root);
        c.mappedRun=mappedRun;
        c.ReadLaunch(launch);
        c.ReadPreload(pre);
        return c;
    }
    internal static string Help(string exe,string args,bool isolate,string cwd=null){
        var start=Probe(exe,args,cwd??Path.GetDirectoryName(exe));
        if(isolate)start.EnvironmentVariables["LOCALAPPDATA"]=IsolateDarnerHome(start);
        start.EnvironmentVariables["DARNER_MENU_LANGUAGE"]="en";
        start.EnvironmentVariables["DARNER_LANGUAGE"]="en";
        string stderr;
        return ReadProbe(start,4000,out stderr)+"\n"+stderr;
    }
    internal static ProcessStartInfo Probe(string exe,string args,string cwd){
        return new ProcessStartInfo(exe,args){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
    }
    internal static string IsolateDarnerHome(ProcessStartInfo start){
        string home=Path.Combine(Path.GetTempPath(),"vcc-layer-probe-"+Guid.NewGuid().ToString("N"));
        start.EnvironmentVariables["DARNER_HOME"]=home;
        return home;
    }
    internal static string ReadProbe(ProcessStartInfo start,int timeout,out string stderr){
        using(var p=new Process{StartInfo=start}){
            var output=new StringBuilder();
            var errors=new StringBuilder();
            p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs x){if(x.Data!=null)output.AppendLine(x.Data);};
            p.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs x){if(x.Data!=null)errors.AppendLine(x.Data);};
            if(!p.Start())throw new InvalidOperationException("无法启动兼容层命令："+start.Arguments);
            p.BeginOutputReadLine();p.BeginErrorReadLine();
            if(!p.WaitForExit(timeout)){try{p.Kill();}catch{}throw new TimeoutException("兼容层查询超时："+start.Arguments);}
            p.WaitForExit();
            stderr=errors.ToString();
            if(p.ExitCode!=0)throw new InvalidDataException("兼容层 "+start.Arguments+" 退出码 "+p.ExitCode+"："+stderr.Trim());
            return output.ToString();
        }
    }
    internal static VictoryCapabilities Detect(VictoryBinary binary){
        var c=new VictoryCapabilities{Hash=binary==null?"":binary.Hash};
        if(binary==null||!binary.CanRun){c.Error="未知或未确认的兼容层不会自动执行。请先确认可信来源。";return c;}
        try{
            string exe=Program.Exe;
            var current=VictoryUpdater.Inspect(exe);
            if(!current.CanRun||!current.Matches(binary))throw new InvalidOperationException("兼容层已变化，请重新检测。");
            c=ReadCommands(Help(exe,"--help",true));
            c.Hash=binary.Hash;c.mappedRun=current.UsesDarnerRun;
            string help="";
            try{
                if(c.launchCommand!="")help=Help(exe,c.UsesRun&&c.Command("help")?"help run":c.launchCommand+" --help",true);
                c.ReadLaunch(help);
                bool darnerHelp=Regex.IsMatch(help,@"(?m)^\s*--set\b[^\r\n]*\bDARNER_[A-Z_]+=");
                bool victoryHelp=Regex.IsMatch(help,@"(?m)^\s*--set\b[^\r\n]*\bVICTORY_[A-Z_]+=");
                if(current.Darner?victoryHelp&&!darnerHelp:darnerHelp&&!victoryHelp)
                    c.launchError="兼容层名称与启动参数的设置名称不一致。";
            }catch(Exception e){c.launchError=e.Message;}
            try{if(c.Command("preload"))c.ReadPreload(Help(exe,"preload --help",true));}
            catch(Exception e){c.preloadError=e.Message;}
        }catch(Exception e){c.Error=e.Message;}
        return c;
    }
    internal string PlayProblem(LauncherPreferences p){
        return CanLaunch?"":Error!=""?Error:launchError!=""?launchError:"无法确认游戏启动命令。";
    }
    internal string SkippedSettings(LauncherPreferences p){
        if(!CanLaunch)return "";
        if(UsesRun){
            var skipped=new List<string>();
            if(!Value("--console",p.ConsoleMode))skipped.Add("主机模式");
            string graphics=mappedRun?DarnerOptions.RunSkippedSettings(p):"VCC 画质、键鼠与启动预热（可在游戏菜单设置）";
            if(graphics!="")skipped.Add(graphics);
            return String.Join("、",skipped.ToArray());
        }
        var missing=new List<string>();
        if(p.ConsoleMode=="series-s"&&!Flag("--series-s"))missing.Add("--series-s");
        foreach(var x in new[]{new[]{"--res",p.Resolution},new[]{"--dlss",p.Dlss},new[]{"--fg-type",GraphicsOptions.DarnerFrameType(p.FrameType)},new[]{"--fps",p.Fps}})
            if(!Value(x[0],x[1]))missing.Add(x[0]+" "+x[1]);
        if(p.FrameCount>0&&!Value("--framegen",p.FrameCount.ToString()))missing.Add("--framegen");
        if(p.Preload&&!Flag("--preload"))missing.Add("--preload");
        if(!Flag("--set"))missing.Add("键鼠开关（--set）");
        return String.Join("、",missing.ToArray());
    }
    internal string GameArguments(string gameFile,LauncherPreferences p,VictoryBinary binary){
        if(!CanLaunch)throw new InvalidOperationException(PlayProblem(p));
        var args=new StringBuilder(launchCommand+" "+Program.Quote(gameFile));
        if(UsesRun){
            args.Append(" --execute");
            if(Value("--console",p.ConsoleMode))args.Append(" --console ").Append(p.ConsoleMode);
            if(mappedRun&&Flag("--lang"))args.Append(" --lang ").Append(p.DarnerLanguage);
            return args.ToString();
        }
        if(p.ConsoleMode=="series-s"&&Flag("--series-s"))args.Append(" --series-s");
        foreach(var pair in new[]{new[]{"--res",p.Resolution},new[]{"--dlss",p.Dlss},new[]{"--fg-type",GraphicsOptions.DarnerFrameType(p.FrameType)},new[]{"--fps",p.Fps}})
            if(Value(pair[0],pair[1]))args.Append(" ").Append(pair[0]).Append(" ").Append(pair[1]);
        if(p.FrameCount>0&&Value("--framegen",p.FrameCount.ToString()))args.Append(" --framegen ").Append(p.FrameCount);
        if(p.FrameCount==0&&Flag("--no-framegen-ready"))args.Append(" --no-framegen-ready");
        if(p.Preload&&Flag("--preload"))args.Append(" --preload");
        if(binary.HasDarnerOptions&&Flag("--language"))args.Append(DarnerOptions.LanguageArg(p.DarnerLanguage));
        if(Flag("--set")){
            args.Append(binary.Darner?" --set DARNER_MNK=":" --set VICTORY_MNK=").Append(p.MouseKeyboard?"1":"0");
            if(binary.Darner)args.Append(" --set DARNER_KEEP_OLD_SHADERS=1");
            if(binary.HasDarnerOptions)args.Append(DarnerOptions.RuntimeSettings(p));
        }
        return args.ToString();
    }
    internal string PreloadArguments(string gameFile,string legacyDirectory,string language){
        string problem=CommandProblem("preload",true);
        if(problem!="")throw new InvalidOperationException(problem);
        var args="preload "+Program.Quote(preloadTakesExecutable?gameFile:legacyDirectory.TrimEnd('\\'))+" --all";
        if(preload.ContainsKey("--lang"))return args+" --lang "+language;
        return preload.ContainsKey("--language")?args+DarnerOptions.LanguageArg(language):args;
    }
    internal static void RequireCommand(string exe,string name){
        var commands=ReadCommands(Help(exe,"--help",true));
        var problem=commands.CommandProblem(name);
        if(problem!="")throw new InvalidOperationException(problem);
    }
    internal string CommandProblem(string cmd,bool all=false){
        if(!Known)return String.IsNullOrEmpty(Error)?"参数能力尚未确认。":Error;
        if(!Command(cmd))return "当前兼容层未声明支持 "+cmd+" 命令。"+(cmd=="preload"?"请直接进入游戏。":"");
        if(cmd=="preload"&&preloadError!="")return preloadError;
        if(all&&!preload.ContainsKey("--all"))return "当前兼容层未声明支持 preload --all。请直接进入游戏。";
        if(all&&preloadTakesExecutable==preloadTakesDirectory)return "未识别当前版本预编译使用的游戏路径格式。请直接进入游戏。";
        return "";
    }
    internal string Summary {get{return Known?"已读取当前 EXE 帮助 · "+commands.Count+" 个命令 / "+play.Count+" 个 "+launchCommand+" 选项":"参数能力未确认 · "+Error;}}
    internal static bool Test(){
        string root="Usage: victory <COMMAND>\nCommands:\n  play    Play\n  preload    Preload\n  config    Config\nOptions:\n  -h, --help  Help\n";
        string ph="Usage: victory play [OPTIONS] [EXE]\nOptions:\n  --series-s   S\n  --res <RES> [possible values: 1440, 4k]\n  --dlss <MODE> [possible values: off, balanced]\n  --fg-type <TYPE> [possible values: auto, dlss]\n  --fps <FPS> FPS\n  --framegen <N> N\n  --set <V> Set\n";
        var c=Parse(root,ph,"Usage: darner preload [OPTIONS] [PATHS]...\n  --all   All\n");var p=new LauncherPreferences();
        if(!c.Known||c.PlayProblem(p)!=""||c.CommandProblem("preload",true)!=""||c.CommandProblem("clear-shaders")==""||
            c.PreloadArguments("sample.exe","here","en")!="preload \"here\" --all")return false;
        p.FrameType="fsr4";p.Preload=true;
        string args=c.GameArguments("sample.exe",p,new VictoryBinary());
        if(!c.SkippedSettings(p).Contains("fsr4")||!c.SkippedSettings(p).Contains("--preload")||
            args.Contains("--fg-type")||args.Contains("--preload"))return false;
        var next=Parse("Commands:\n  run  Run\n  preload  Prepare\nOptions:\n",
            "Usage: darner run [OPTIONS] <EXE>\n  --execute  Execute\n  --console <CONSOLE> [possible values: series-x]\n  --lang <TAG>\n",
            "Usage: darner preload [OPTIONS] [EXE]\n  --all  All\n  --lang <TAG>\n",true);
        if(!next.CanLaunch||!next.UsesRun||next.GameArguments("sample.exe",p,new VictoryBinary())!="run \"sample.exe\" --execute --lang zh-CN"||
            next.PreloadArguments("sample.exe","here","zh-CN")!="preload \"sample.exe\" --all --lang zh-CN")return false;
        var preloadOnly=Parse("Commands:\n  preload  Prepare\nOptions:\n","","Usage: darner preload [OPTIONS] [EXE]\n  --all  All\n");
        return !Parse("","","").Known&&!preloadOnly.CanLaunch&&preloadOnly.CommandProblem("preload",true)==""&&
            preloadOnly.PreloadArguments("sample.exe","here","en")=="preload \"sample.exe\" --all"&&
            Parse(root,ph,"Usage: darner preload [OPTIONS] <UNKNOWN>\n  --all  All\n").CommandProblem("preload",true)!=""&&
            Parse(root,ph,"").CommandProblem("preload",true)!="";
    }
}
sealed class InstanceGuard:IDisposable {
    readonly Mutex mutex;bool owned;
    InstanceGuard(string name){mutex=new Mutex(false,name);try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}}
    internal bool Acquired{get{return owned;}}
    internal static InstanceGuard Enter(){return new InstanceGuard(@"Local\VictoryControlCenter.Runtime.v1");}
    public void Dispose(){if(owned){owned=false;mutex.ReleaseMutex();}mutex.Dispose();}
    internal static bool Test(){
        string name=@"Local\VictoryControlCenter.Test."+Guid.NewGuid().ToString("N");
        using(var first=new InstanceGuard(name)){
            bool denied=false;var t=new Thread(delegate(){using(var other=new InstanceGuard(name))denied=!other.Acquired;});t.Start();t.Join();return first.Acquired&&denied;
        }
    }
}
