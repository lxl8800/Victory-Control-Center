using System;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;

static class GraphicsOptions {
    internal static readonly string[] ConsoleModes={"series-x","series-s"};
    internal static readonly string[] Resolutions={"1440","1080to1440","4k"};
    internal static readonly string[] SeriesSOutputs={"1080","1440","4k"};
    internal static readonly string[] DlssModes={"quality","balanced","performance","ultraperformance","dlaa","off"};
    internal static readonly string[] FrameTypes={"auto","dlss","fsr","fsr4","native"};
    internal static string DarnerFrameType(string value){return value=="native"?"auto":value;}
    internal static readonly int[] FrameCounts={0,2,3,4,5,6};
    internal static readonly string[] FrameLimits={"1000","30","40","60","120","144","240"};
    internal static bool SeriesSCanEnlarge(string dlss,string frameType,bool pcFsr){
        return pcFsr||dlss!="off"&&frameType!="fsr4";
    }
    internal static bool UsesFsr(string frameType,bool pcFsr){return pcFsr||frameType=="fsr";}

}

sealed class LauncherPreferences {
    public int SchemaVersion {get;set;}
    public string GameDirectory {get;set;}
    public string CompatibilityLayer {get;set;}
    public string LarpConsoleMode {get;set;}
    public LarpGraphicsOptions LarpGraphics {get;set;}
    public string CacheDirectory {get;set;}
    public string ConsoleMode {get;set;}
    public string Resolution {get;set;}
    public string SeriesSOutput {get;set;}
    public string Dlss {get;set;}
    public string FrameType {get;set;}
    public int FrameCount {get;set;}
    public string Fps {get;set;}
    public bool Preload {get;set;}
    public bool MouseKeyboard {get;set;}
    public bool AutoGraphics {get;set;}
    public string DarnerLanguage {get;set;}
    public bool Hdr {get;set;}
    public string Sharpener {get;set;}
    public decimal Sharpness {get;set;}
    public string ControllerPrompts {get;set;}
    public bool DualSenseTriggers {get;set;}
    public Dictionary<string,string> DarnerRigRows {get;set;}
    public LauncherPreferences(){
        SchemaVersion=1;GameDirectory="";CacheDirectory="";ConsoleMode="series-s";Resolution="1440";SeriesSOutput="1080";Dlss="balanced";FrameType="dlss";FrameCount=2;Fps="1000";
        CompatibilityLayer="darner";LarpConsoleMode="series-s";
        LarpGraphics=new LarpGraphicsOptions();
        DarnerLanguage="zh-CN";Sharpener="nis";ControllerPrompts="auto";
        DarnerRigRows=new Dictionary<string,string>();
    }
    internal static string PathName {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launcher-settings.json");}}
    internal static LauncherPreferences Load(string path){
        if(!File.Exists(path))return null;
        string text=File.ReadAllText(path);var js=new JavaScriptSerializer();
        var fields=js.DeserializeObject(text) as Dictionary<string,object>;
        if(fields==null)throw new InvalidDataException("启动器配置为空或格式错误。");
        object version;
        if(fields.TryGetValue("SchemaVersion",out version)&&!Equals(version,1))
            throw new NotSupportedException("不支持的配置版本："+Convert.ToString(version));
        foreach(string field in new[]{"GameDirectory","ConsoleMode","Resolution","Dlss","FrameType","FrameCount","Fps","Preload","MouseKeyboard"})
            if(!fields.ContainsKey(field))throw new InvalidDataException("缺少配置字段："+field);
        var p=js.Deserialize<LauncherPreferences>(text);p.Validate();return p;
    }
    static string StateFile(string path,string suffix){return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),"state",Path.GetFileName(path)+suffix);}
    internal static string BackupPath(string path){return StateFile(path,".last-good");}
    internal static string InvalidPath(string path){return StateFile(path,".invalid");}
    internal void Validate(){
        if(SchemaVersion!=1)throw new NotSupportedException("不支持的配置版本："+SchemaVersion);
        if((CompatibilityLayer!="darner"&&CompatibilityLayer!="larp")||!LarpLayer.ValidConsole(LarpConsoleMode))
            throw new InvalidDataException("兼容层或 Larp 主机模式无效。");
        if(LarpGraphics==null)throw new InvalidDataException("Larp 画质配置缺失。");
        LarpGraphics.Validate();
        if(GameDirectory==null||GameDirectory.IndexOfAny(new[]{'\0','\r','\n','"'})>=0)throw new InvalidDataException("无效的游戏目录。");
        CacheDirectory=CacheLocation.NormalizeOverride(CacheDirectory);
        if(Array.IndexOf(GraphicsOptions.ConsoleModes,ConsoleMode)<0||Array.IndexOf(GraphicsOptions.Resolutions,Resolution)<0||
            Array.IndexOf(GraphicsOptions.SeriesSOutputs,SeriesSOutput)<0||
            Array.IndexOf(GraphicsOptions.DlssModes,Dlss)<0||Array.IndexOf(GraphicsOptions.FrameTypes,FrameType)<0||
            Array.IndexOf(GraphicsOptions.FrameLimits,Fps)<0||Array.IndexOf(GraphicsOptions.FrameCounts,FrameCount)<0)
            throw new InvalidDataException("画质配置字段超出支持范围。");
        if(Array.IndexOf(DarnerOptions.Languages,DarnerLanguage)<0||Array.IndexOf(DarnerOptions.Sharpeners,Sharpener)<0||
            Array.IndexOf(DarnerOptions.Prompts,ControllerPrompts)<0||!DarnerOptions.ValidSharpness(Sharpness)||!DarnerOptions.ValidRigRows(DarnerRigRows))
            throw new InvalidDataException("Darner 界面、锐化或手柄设置超出支持范围。");
    }
    static void PreserveInvalid(string path){
        string dest=InvalidPath(path);Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.Copy(path,dest,true);
    }
    internal static LauncherPreferences LoadRecover(string path,out string notice){
        notice="";
        try{return Load(path);}catch(NotSupportedException){throw;}catch(Exception e){
            PreserveInvalid(path);
            LauncherPreferences old=null;try{old=Load(BackupPath(path));}catch{}
            notice="原配置无法读取："+e.Message+"\n原文件已保留："+InvalidPath(path)+(old!=null?"\n已加载上一份有效配置。":"\n未找到有效备份，使用本机推荐值。");
            return old;
        }
    }
    internal void Save(string path){
        Validate();
        string data=new JavaScriptSerializer().Serialize(this);
        if(File.Exists(path)&&File.ReadAllText(path)==data)return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,data,Program.UTF8);
            if(File.Exists(path)){
                bool valid=false;try{valid=Load(path)!=null;}catch(NotSupportedException){throw;}catch{}
                string backup=null;
                if(valid){backup=BackupPath(path);Directory.CreateDirectory(Path.GetDirectoryName(backup));}
                else PreserveInvalid(path);
                File.Replace(temp,path,backup);
            }else File.Move(temp,path);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal Dictionary<string,string> MenuValues(bool darner=false,bool newDarner=false,bool pcFsr=false){
        string prefix=darner?"DARNER_":"VICTORY_";
        var values=new Dictionary<string,string>{{prefix+"MENU_CONSOLE",ConsoleMode},{prefix+"MENU_RES",Resolution},{prefix+"MENU_S_RES",Program.SizeFor(Dlss)},{prefix+"MENU_DLSS",Dlss},{prefix+"MENU_FG_TYPE",GraphicsOptions.DarnerFrameType(FrameType)},{prefix+"MENU_FRAMEGEN",FrameCount.ToString()},{prefix+"MENU_FPS",Fps},{prefix+"MNK",MouseKeyboard?"1":"0"}};
        if(darner&&ConsoleMode=="series-s"){
            bool enlarged=GraphicsOptions.SeriesSCanEnlarge(Dlss,FrameType,newDarner&&pcFsr);
            values["DARNER_MENU_S_OUT"]=enlarged&&(SeriesSOutput=="1440"||newDarner&&SeriesSOutput=="4k")?SeriesSOutput:"";
        }
        if(newDarner)DarnerOptions.AddMenu(this,values);
        return values;
    }
    internal string Arguments(string gameFile,bool darner=false,bool newDarner=false){
        return "play "+Program.Quote(gameFile)+(ConsoleMode=="series-s"?" --series-s":"")+" --res "+Resolution+" --dlss "+Dlss+" --fg-type "+GraphicsOptions.DarnerFrameType(FrameType)+" --fps "+Fps+(FrameCount>0?" --framegen "+FrameCount:newDarner?" --no-framegen-ready":"")+(Preload?" --preload":"")+" --set "+(darner?"DARNER_MNK=":"VICTORY_MNK=")+(MouseKeyboard?"1":"0")+
            (darner?" --set DARNER_KEEP_OLD_SHADERS=1":"")+(newDarner?DarnerOptions.RuntimeArguments(this):"");
    }
    internal static bool Test(){
        string root=Path.Combine(Path.GetTempPath(),"victory-preferences-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);string path=Path.Combine(root,"settings.json");
        try{
            var p=new LauncherPreferences{GameDirectory=@"D:\My Game",CacheDirectory=@"D:\Shader Cache",ConsoleMode="series-x",Resolution="4k",SeriesSOutput="1440",Dlss="performance",FrameType="auto",FrameCount=3,Fps="60",Preload=true,MouseKeyboard=true,AutoGraphics=true};
            p.CompatibilityLayer="larp";p.LarpConsoleMode="series-x";p.LarpGraphics.Resolution="2560x1440";
            p.LarpGraphics.Sharpening="0.3";p.LarpGraphics.Exposure="-0.25";p.LarpGraphics.Reflex="boost";
            p.Save(path);var q=Load(path);
            if(q.CompatibilityLayer!="larp"||q.LarpConsoleMode!="series-x"||q.LarpGraphics.Resolution!="2560x1440")return false;
            if(q.LarpGraphics.Sharpening!="0.3"||q.LarpGraphics.Exposure!="-0.25"||q.LarpGraphics.Reflex!="boost")return false;
            if(q.GameDirectory!=p.GameDirectory||q.CacheDirectory!=p.CacheDirectory||q.ConsoleMode!=p.ConsoleMode||q.Resolution!=p.Resolution||q.SeriesSOutput!=p.SeriesSOutput||q.Dlss!=p.Dlss||q.FrameType!=p.FrameType||q.FrameCount!=3||q.Fps!="60"||!q.Preload||!q.MouseKeyboard||!q.AutoGraphics)return false;
            string args=q.Arguments(Path.Combine(q.GameDirectory,Program.GameName));
            if(args!="play \"D:\\My Game\\game_scarlett_master.exe\" --res 4k --dlss performance --fg-type auto --fps 60 --framegen 3 --preload --set VICTORY_MNK=1")return false;
            if(q.MenuValues()["VICTORY_MENU_FRAMEGEN"]!="3")return false;
            if(q.MenuValues(true)["DARNER_MENU_FRAMEGEN"]!="3"||!q.Arguments(@"D:\My Game\game_scarlett_master.exe",true).EndsWith("--set DARNER_MNK=1 --set DARNER_KEEP_OLD_SHADERS=1"))return false;
            q.ConsoleMode="series-s";q.FrameCount=0;q.Preload=false;q.MouseKeyboard=false;q.Save(path);q=Load(path);args=q.Arguments(Path.Combine(q.GameDirectory,Program.GameName));
            if(!(args.Contains(" --series-s")&&!args.Contains(" --framegen")&&!args.Contains(" --preload")&&args.EndsWith("VICTORY_MNK=0")&&q.MenuValues()["VICTORY_MENU_FRAMEGEN"]=="0"))return false;
            if(q.MenuValues(true)["DARNER_MENU_S_OUT"]!="1440"||!q.Arguments("test.exe",true).Contains("--series-s")||q.MenuValues().ContainsKey("VICTORY_MENU_S_OUT"))return false;
            q.Dlss="off";if(q.MenuValues(true)["DARNER_MENU_S_OUT"]!="")return false;
            if(Load(BackupPath(path)).ConsoleMode!="series-x")return false;
            var fields=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));fields.Remove("CacheDirectory");fields.Remove("SeriesSOutput");
            var larpFields=(Dictionary<string,object>)fields["LarpGraphics"];
            larpFields.Remove("Sharpening");larpFields.Remove("Exposure");larpFields.Remove("Reflex");
            File.WriteAllText(path,new JavaScriptSerializer().Serialize(fields),Program.UTF8);
            q=Load(path);
            if(q.LarpGraphics.Resolution!="2560x1440"||q.LarpGraphics.Sharpening!=""||q.LarpGraphics.Exposure!=""||q.LarpGraphics.Reflex!="")return false;
            fields.Remove("CompatibilityLayer");fields.Remove("LarpConsoleMode");fields.Remove("LarpGraphics");
            File.WriteAllText(path,new JavaScriptSerializer().Serialize(fields),Program.UTF8);
            q=Load(path);if(q.CacheDirectory!=""||q.SeriesSOutput!="1080"||q.CompatibilityLayer!="darner"||q.LarpConsoleMode!="series-s"||q.LarpGraphics.Resolution!="")return false;
            q.CacheDirectory="relative-cache";
            try{q.Validate();return false;}catch(InvalidDataException){}
            File.WriteAllText(path,"{bad JSON");string note;var restored=LoadRecover(path,out note);
            if(restored==null||restored.ConsoleMode!="series-x"||File.ReadAllText(InvalidPath(path))!="{bad JSON"||note=="")return false;
            restored.Save(path);if(Load(path).ConsoleMode!="series-x"||Load(BackupPath(path)).ConsoleMode!="series-x")return false;
            const string future="{\"SchemaVersion\":99,\"GamePath\":\"future\",\"Dlss\":{\"mode\":\"auto\"}}";
            File.WriteAllText(path,future);
            try{LoadRecover(path,out note);return false;}catch(NotSupportedException){if(File.ReadAllText(path)!=future||File.ReadAllText(InvalidPath(path))!="{bad JSON")return false;}
            try{restored.Save(path);return false;}catch(NotSupportedException){return File.ReadAllText(path)==future;}
        }finally{Directory.Delete(root,true);}
    }
}
