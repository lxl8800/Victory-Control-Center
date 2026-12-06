using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

static class DarnerOptions {
    internal const string Release="v2026.12.03.01";
    internal const string Hash="e99924b159925d6c61676a056c018a64cca6b74a3d08da768a59607f31966332";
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
        return LanguageArg(p.DarnerLanguage)+" --set DARNER_SHARPENER="+p.Sharpener+
            " --set DARNER_SHARPEN="+SharpnessText(p.Sharpness)+" --set DARNER_PROMPTS="+p.ControllerPrompts+" --set DARNER_DS_TRIGGERS="+(p.DualSenseTriggers?"1":"0");
    }
    internal static bool Test(){
        var amd=new HardwareProfile{Gpu=new GraphicsAdapter{Name="AMD Radeon(TM) 880M Graphics",Vendor=0x1002}};
        var p=amd.Recommend();
        p.Hdr=true;p.Sharpener="cas";p.Sharpness=1.5m;p.ControllerPrompts="playstation";p.DualSenseTriggers=true;
        var m=p.MenuValues(true,true);
        if(!ValidRigRows(p.DarnerRigRows)||PcFsr(p.FrameType,amd,true)||m["DARNER_MENU_FG_TYPE"]!="auto"||
            m["DARNER_MENU_RT"]!="off"||m["DARNER_TEXTURE_QUALITY"]!="low"||m["DARNER_MENU_LANGUAGE"]!="zh-CN"||m["DARNER_HDR"]!="1"||
            m["DARNER_SHARPEN"]!="1.5"||m["DARNER_SHARPENER"]!="cas"||m["DARNER_PROMPTS"]!="playstation"||m["DARNER_DS_TRIGGERS"]!="1")return false;
        p.FrameType="auto";m=p.MenuValues(true,true);
        return m["DARNER_MENU_FG_TYPE"]==null&&!Program.UpdateText("DARNER_MENU_FG_TYPE=dlss\n",m).Contains("DARNER_MENU_FG_TYPE=")&&
            PcFsr(p.FrameType,amd,true)&&!PcFsr(p.FrameType,amd,false)&&!AutoAmd(new GraphicsAdapter{Name="AMD Radeon RX 5700 XT",Vendor=0x1002});
    }
}
