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
    bool executableArgument;
    internal bool Known {get{return Error==""&&commands.Contains("play");}}
    internal bool Command(string name){return commands.Contains(name);}
    internal bool Flag(string name){return play.ContainsKey(name);}
    internal bool Value(string name,string value){
        HashSet<string> values;return play.TryGetValue(name,out values)&&(values.Count==0||values.Contains(value));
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
    internal static VictoryCapabilities Parse(string root,string ph,string pre){
        var c=new VictoryCapabilities();
        int a=root.IndexOf("Commands:",StringComparison.OrdinalIgnoreCase),b=a<0?-1:root.IndexOf("Options:",a,StringComparison.OrdinalIgnoreCase);
        if(a>=0){string text=b>a?root.Substring(a,b-a):root.Substring(a);
            foreach(Match m in Regex.Matches(text,@"(?m)^[ \t]{2,}([a-z][a-z0-9-]*)[ \t]{2,}"))c.commands.Add(m.Groups[1].Value);
        }
        Options(ph,c.play);Options(pre,c.preload);
        c.executableArgument=Regex.IsMatch(ph,@"(?im)^\s*Usage:.*(?:\[EXE\]|<EXE>)");
        if(!c.commands.Contains("play")||!c.executableArgument||c.play.Count==0)c.Error="无法识别当前 play 命令格式，请检查上游帮助或适配源码。";
        return c;
    }
    internal static string Help(string exe,string args,bool isolate,string cwd=null){
        var start=Probe(exe,args,cwd??Path.GetDirectoryName(exe));
        if(isolate)IsolateDarnerHome(start);
        start.EnvironmentVariables["DARNER_MENU_LANGUAGE"]="en";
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
            string root=Help(exe,"--help",true),ph=Help(exe,"play --help",true),pre="";
            if(Regex.IsMatch(root,@"(?m)^[ \t]{2,}preload[ \t]{2,}"))pre=Help(exe,"preload --help",true);
            c=Parse(root,ph,pre);c.Hash=binary.Hash;
            bool darnerHelp=Regex.IsMatch(ph,@"(?m)^\s*--set\b[^\r\n]*\bDARNER_[A-Z_]+=");
            bool victoryHelp=Regex.IsMatch(ph,@"(?m)^\s*--set\b[^\r\n]*\bVICTORY_[A-Z_]+=");
            if(current.Darner?victoryHelp&&!darnerHelp:darnerHelp&&!victoryHelp)
                c.Error="兼容层名称或发布记录与帮助中的设置名称不一致，请从发布页获取对应版本。";
        }catch(Exception e){c.Error=e.Message;}
        return c;
    }
    internal string PlayProblem(LauncherPreferences p){
        if(!Known)return Error==""?"无法确认 play 命令。":Error;
        var missing=new List<string>();
        if(p.ConsoleMode=="series-s"&&!Flag("--series-s"))missing.Add("--series-s");
        foreach(var x in new[]{new[]{"--res",p.Resolution},new[]{"--dlss",p.Dlss},new[]{"--fg-type",GraphicsOptions.DarnerFrameType(p.FrameType)},new[]{"--fps",p.Fps}})
            if(!Value(x[0],x[1]))missing.Add(x[0]+" "+x[1]);
        if(p.FrameCount>0&&!Flag("--framegen"))missing.Add("--framegen");
        if(p.Preload&&!Flag("--preload"))missing.Add("--preload");
        if(!Flag("--set"))missing.Add("--set");
        return missing.Count==0?"":"当前兼容层未声明支持所选参数："+String.Join("、",missing.ToArray())+"。请调整画质或适配源码；未修改原配置。";
    }
    internal string CommandProblem(string cmd,bool all=false){
        if(!Known)return String.IsNullOrEmpty(Error)?"参数能力尚未确认。":Error;
        if(!Command(cmd))return "当前兼容层未声明支持 "+cmd+" 命令。";
        if(all&&!preload.ContainsKey("--all"))return "当前兼容层未声明支持 preload --all，不能保证全量预编译。";
        return "";
    }
    internal string Summary {get{return Known?"已读取当前 EXE 帮助 · "+commands.Count+" 个命令 / "+play.Count+" 个 play 选项":"参数能力未确认 · "+Error;}}
    internal static bool Test(){
        string root="Usage: victory <COMMAND>\nCommands:\n  play    Play\n  preload    Preload\n  config    Config\nOptions:\n  -h, --help  Help\n";
        string ph="Usage: victory play [OPTIONS] [EXE]\nOptions:\n  --series-s   S\n  --res <RES> [possible values: 1440, 4k]\n  --dlss <MODE> [possible values: off, balanced]\n  --fg-type <TYPE> [possible values: auto, dlss]\n  --fps <FPS> FPS\n  --framegen <N> N\n  --set <V> Set\n";
        var c=Parse(root,ph,"  --all   All\n");var p=new LauncherPreferences();
        if(!c.Known||c.PlayProblem(p)!=""||c.CommandProblem("preload",true)!=""||c.CommandProblem("clear-shaders")=="")return false;
        p.FrameType="fsr4";if(!c.PlayProblem(p).Contains("fsr4"))return false;
        p.FrameType="dlss";p.Preload=true;if(!c.PlayProblem(p).Contains("--preload"))return false;
        return !Parse("","", "").Known&&Parse(root,ph,"").CommandProblem("preload",true)!="";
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
