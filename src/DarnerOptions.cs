using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

static class DarnerOptions {
    internal const string Release="v2026.12.03.01";
    internal const string Hash="e99924b159925d6c61676a056c018a64cca6b74a3d08da768a59607f31966332";
    internal const string SettingsV3Release="v2026.12.08.01";
    internal const string SettingsV3Hash="8af09ac299e4fe8caacf60412d71be3bdf0c466f5cd5feb7322bdd54771e25c3";
    internal const long SettingsV3Size=31400960;
    internal const string RunRelease="v2026.12.10.05";
    internal const string RunHash="35da4fd34f69c887f06f90761b33bb1f1f202c4b035e585341f2506259beb26e";
    internal const long RunSize=40531968;
    internal const string RunFixedRelease="v2026.12.11.02";
    const string RunFixedHash="a4c412888760d0855c73a72faed0ab6830afd368de0d8b3e838c2e92694b2803";
    const long RunFixedSize=40551424;
    internal static string VerifiedRunVersion(string hash,long? size=null){
        if((size==null||size==RunFixedSize)&&VictoryUpdater.EqualHash(hash,RunFixedHash))return RunFixedRelease;
        if((size==null||size==RunSize)&&VictoryUpdater.EqualHash(hash,RunHash))return RunRelease;
        return "";
    }
    internal const string RunNotice="新版 Darner 使用按游戏保存的 settings.ini 和独立的 cache-next。旧 F1 配置保留，首次可能需要预热着色器。";
    internal const string SettingsVersionKey="DARNER_MENU_SETTINGS_VERSION";
    internal const string SettingsV3Notice="新版 Darner 首次启动会重置部分 F1 画质、显示和引擎设置，旧配置备份为 darner-settings.txt.before-v3。存档保留，着色器缓存需要重新编译。";
    internal static readonly string[] Languages={"zh-CN","en","auto"};
    internal static readonly string[] Sharpeners={"nis","cas"};
    internal static readonly string[] Prompts={"auto","playstation","xbox"};
    static readonly Dictionary<string,string[]> RigRows=new Dictionary<string,string[]>{
        {"DARNER_MENU_PRESET",new[]{"custom","ultra","low","medium","high","veryhigh","max"}},
        {"DARNER_MENU_RT",new[]{"off","software","hardware"}},
        {"DARNER_AMBIENT",new[]{"","0.8"}}, {"DARNER_AMBIENT_SPECULAR",new[]{"","1"}},
        {"DARNER_AMBIENT_AIR",new[]{"","1"}}, {"DARNER_PAINTED_EVERY",new[]{"","4"}},
        {"DARNER_TEXTURE_QUALITY",new[]{"","low","half","medium"}}
    };
    internal static string LanguageArg(string language){return " --language "+language;}
    internal static uint ReadSettingsVersion(string path){
        uint version=0;
        foreach(string line in File.ReadLines(path)){
            int split=line.IndexOf('=');
            uint value;
            if(split>=0&&line.Substring(0,split).Trim()==SettingsVersionKey&&
                UInt32.TryParse(line.Substring(split+1).Trim(),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value))
                version=value;
        }
        return version;
    }
    internal static bool AutoAmd(GraphicsAdapter gpu){
        return gpu!=null&&gpu.Vendor==0x1002&&Regex.IsMatch(gpu.Name??"",@"\b(?:RX[\s()-]+[679][0-9]{3}|80[0-9]{2}S|8[0-9]{2}M)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    internal static bool PcFsr(string frameType,HardwareProfile hw,bool current){
        return frameType=="fsr4"||current&&frameType=="auto"&&hw!=null&&AutoAmd(hw.Gpu);
    }
    internal static string SharpnessText(decimal value){return value.ToString("0.##",CultureInfo.InvariantCulture);}
    internal static bool ValidSharpness(decimal value){return value>=0&&value<=2&&(value<=1?value*20==Decimal.Truncate(value*20):value*10==Decimal.Truncate(value*10));}
    internal static bool ValidRigRows(Dictionary<string,string> rows){
        if(rows==null)return false;
        foreach(var row in rows){string[] valid;if(!RigRows.TryGetValue(row.Key,out valid)||Array.IndexOf(valid,row.Value)<0)return false;}
        return true;
    }
    internal static void AddMenu(LauncherPreferences p,Dictionary<string,string> values){
        foreach(var row in p.DarnerRigRows)values[row.Key]=row.Value;
        values["DARNER_MENU_LANGUAGE"]=p.DarnerLanguage;
        values["DARNER_HDR"]=p.Hdr?"1":"";
        values["DARNER_SHARPENER"]=p.Sharpener=="cas"?"cas":"";
        values["DARNER_SHARPEN"]=SharpnessText(p.Sharpness);
        values["DARNER_PROMPTS"]=p.ControllerPrompts;
        values["DARNER_DS_TRIGGERS"]=p.DualSenseTriggers?"1":"0";
        // An absent saved frame-gen row lets darner play choose FSR on supported AMD cards.
        if(p.FrameType=="auto")values["DARNER_MENU_FG_TYPE"]=null;
    }
    internal static string RuntimeArguments(LauncherPreferences p){
        return LanguageArg(p.DarnerLanguage)+RuntimeSettings(p);
    }
    internal static string RuntimeSettings(LauncherPreferences p){
        return " --set DARNER_SHARPENER="+p.Sharpener+
            " --set DARNER_SHARPEN="+SharpnessText(p.Sharpness)+" --set DARNER_PROMPTS="+p.ControllerPrompts+" --set DARNER_DS_TRIGGERS="+(p.DualSenseTriggers?"1":"0");
    }
    internal static string RunFolder(string cwd,bool cache,string overrideDirectory="",bool requireSettled=false){
        string local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if(String.IsNullOrEmpty(local))local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string home=Path.Combine(local,"darner"),value;
        var folders=Program.ReadSettings(Path.Combine(home,"folders.txt"));
        string externalHome=Environment.GetEnvironmentVariable("DARNER_HOME");
        bool useExternalHome=!String.IsNullOrWhiteSpace(externalHome)&&Environment.GetEnvironmentVariable("DARNER_HOME_PICKED")!="1";
        if(useExternalHome)home=externalHome;
        else if(folders.TryGetValue("DARNER_HOME",out value)&&value!="")home=value;
        if((!cache||requireSettled)&&!useExternalHome&&folders.TryGetValue("MOVE_HOME_FROM",out value)&&value!="")
            throw new InvalidOperationException("Darner 有待迁移的主目录，请通过 Darner 完成迁移后重试。");
        string key=cache?"DARNER_CACHE_DIR":"DARNER_DATA_DIR";
        string path=cache&&overrideDirectory!=""?overrideDirectory:Environment.GetEnvironmentVariable(key);
        if(overrideDirectory==""&&Environment.GetEnvironmentVariable(key+"_PICKED")=="1")path="";
        if(String.IsNullOrWhiteSpace(path)){
            string picked="";
            if(cache)folders.TryGetValue(key,out picked);
            if(requireSettled&&cache&&(!useExternalHome||!String.IsNullOrEmpty(picked))&&folders.TryGetValue("MOVE_CACHE_FROM",out value)&&value!=""&&
                Directory.Exists(Path.IsPathRooted(value)?value:Path.Combine(cwd,value)))
                throw new InvalidOperationException("Darner 有待迁移的缓存目录，请完成迁移后再清理缓存。");
            path=String.IsNullOrEmpty(picked)?Path.Combine(home,cache?"cache-next":"data"):picked;
        }
        return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(cwd,path));
    }
    internal static bool RunOnlyFps(string fps){return fps=="40"||fps=="144"||fps=="240";}
    internal static bool RunSharpness(decimal value){return value<=1&&value*10==Decimal.Truncate(value*10);}
    internal static string RunSkippedSettings(LauncherPreferences p){
        var skipped=new List<string>();
        if(!RunSharpness(p.Sharpness))skipped.Add("该锐化强度");
        if(p.FrameCount>0&&(p.FrameType=="native"||p.Dlss=="off"&&p.FrameType!="fsr4"))
            skipped.Add("插帧（需开启超分）");
        if(p.FrameCount>2&&(p.FrameType=="fsr"||p.FrameType=="fsr4"))skipped.Add("FSR 插帧超过 2X 的部分");
        string value;
        if(p.DarnerRigRows.TryGetValue("DARNER_PAINTED_EVERY",out value)&&value!="")skipped.Add("重绘纹理");
        return String.Join("、",skipped.ToArray());
    }
    internal static void ConfigureRun(ProcessStartInfo start,LauncherPreferences p,HardwareProfile hardware){
        p.Validate();
        var env=start.EnvironmentVariables;
        bool fsr=PcFsr(p.FrameType,hardware,true);
        string upscaler=p.FrameType=="native"?"off":fsr?"fsr":p.Dlss=="off"?"off":"dlss";
        bool fsrFrames=fsr||p.FrameType=="fsr";
        int frames=upscaler=="off"?0:fsrFrames?Math.Min(2,p.FrameCount):p.FrameCount;
        bool seriesS=p.ConsoleMode=="series-s";
        string output=seriesS?(upscaler=="off"?"1080":p.SeriesSOutput):p.Resolution;
        env["DARNER_RESOLUTION"]=output=="1080"?"1920x1080":output=="4k"?"3840x2160":"2560x1440";
        env["DARNER_FRAME_RATE"]=p.Fps=="1000"?"unlimited":p.Fps;
        env["DARNER_UPSCALER"]=upscaler;
        if(upscaler!="off")env["DARNER_UPSCALER_SCALE"]=fsr?"quality":p.Dlss=="dlaa"?"native":p.Dlss=="ultraperformance"?"ultra performance":p.Dlss;
        if(!seriesS&&upscaler=="off"&&output=="1080to1440")env["DARNER_RENDER_1080P"]="1";
        env["DARNER_FRAME_GENERATION"]=frames==0?"off":frames.ToString(CultureInfo.InvariantCulture)+"x";
        if(frames!=0)env["DARNER_FRAME_GENERATOR"]=fsrFrames?"fsr":"dlss";
        if(p.Preload)env["DARNER_PRELOAD"]="1";
        env["DARNER_CONTROLS"]=p.MouseKeyboard?"mnk":"pad";
        env["DARNER_LANGUAGE"]=p.DarnerLanguage;
        env["DARNER_HDR"]=p.Hdr?"1":"0";
        env["DARNER_SHARPENER"]=p.Sharpener;
        if(RunSharpness(p.Sharpness))env["DARNER_SHARPENING"]=p.Sharpness==0?"off":SharpnessText(p.Sharpness);
        env["DARNER_PROMPTS"]=p.ControllerPrompts;
        env["DARNER_DS_TRIGGERS"]=p.DualSenseTriggers?"1":"0";
        foreach(var row in p.DarnerRigRows)
            if(row.Key!="DARNER_MENU_PRESET"&&row.Key!="DARNER_PAINTED_EVERY"&&row.Value!="")env[row.Key]=row.Value;
    }
    internal static bool Test(){
        string fixture=Path.GetTempFileName();
        try{
            File.WriteAllText(fixture,"DARNER_MENU_SETTINGS_VERSION = 2\nDARNER_MENU_SETTINGS_VERSION=3\nDARNER_MENU_SETTINGS_VERSION=invalid\n");
            if(ReadSettingsVersion(fixture)!=3)return false;
        }finally{File.Delete(fixture);}
        var amd=new HardwareProfile{Gpu=new GraphicsAdapter{Name="AMD Radeon(TM) 880M Graphics",Vendor=0x1002}};
        var p=amd.Recommend();
        p.Hdr=true;p.Sharpener="cas";p.Sharpness=1.5m;p.ControllerPrompts="playstation";p.DualSenseTriggers=true;
        var m=p.MenuValues(true,true);
        if(!ValidRigRows(p.DarnerRigRows)||PcFsr(p.FrameType,amd,true)||m["DARNER_MENU_FG_TYPE"]!="auto"||
            m["DARNER_MENU_RT"]!="off"||m["DARNER_TEXTURE_QUALITY"]!="low"||m["DARNER_MENU_LANGUAGE"]!="zh-CN"||m["DARNER_HDR"]!="1"||
            m["DARNER_SHARPEN"]!="1.5"||m["DARNER_SHARPENER"]!="cas"||m["DARNER_PROMPTS"]!="playstation"||m["DARNER_DS_TRIGGERS"]!="1")return false;
        var start=new ProcessStartInfo();
        p.Fps="144";p.ConsoleMode="series-x";p.Resolution="4k";p.FrameType="dlss";p.Dlss="dlaa";p.FrameCount=3;p.Preload=true;
        ConfigureRun(start,p,amd);
        var env=start.EnvironmentVariables;
        if(env["DARNER_FRAME_RATE"]!="144"||env["DARNER_RESOLUTION"]!="3840x2160"||env["DARNER_UPSCALER_SCALE"]!="native"||
            env["DARNER_FRAME_GENERATION"]!="3x"||env["DARNER_PRELOAD"]!="1"||env["DARNER_SHARPENING"]=="1.5")return false;
        p.FrameType="auto";m=p.MenuValues(true,true);
        return m["DARNER_MENU_FG_TYPE"]==null&&!Program.UpdateText("DARNER_MENU_FG_TYPE=dlss\n",m).Contains("DARNER_MENU_FG_TYPE=")&&
            PcFsr(p.FrameType,amd,true)&&!PcFsr(p.FrameType,amd,false)&&!AutoAmd(new GraphicsAdapter{Name="AMD Radeon RX 5700 XT",Vendor=0x1002});
    }
}
