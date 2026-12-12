using System;
using System.IO;
using System.Text;

using System.Diagnostics;

using System.Collections.Generic;
using System.Security.Cryptography;

[assembly: System.Reflection.AssemblyTitle("Victory Control Center")]
[assembly: System.Reflection.AssemblyProduct("Victory Control Center")]
[assembly: System.Reflection.AssemblyVersion(Program.VersionString)]
[assembly: System.Reflection.AssemblyFileVersion(Program.VersionString)]

static class Program {
    internal const string VersionString="4.1.69.0";
    internal const string Release = "v2026.11.29.05";
    internal const string ExpectedHash = "80612b22a3cb76503a361caf241afd54d110c64ffc2a6e0efd9b7edb30415a3f";
    internal const string GameName = "game_scarlett_master.exe";
    internal const string DarnerRelease="v2026.12.01.02";
    internal const string DarnerHash="58f8193edfbf0b34f1bf1fd49dcced1666bba9c7446907de11cfe4311b703c29";
    internal const string CurrentDarnerRelease="v2026.12.02.02";
    internal const string CurrentDarnerHash="8997fdb3da56bde89e185d268859de2f59ba8b1c314ff3dc9c740ed719efa6d1";
    internal static readonly string LegacyExe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"victory.exe");
    internal static readonly string DarnerExe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"darner.exe");
    // A verified legacy build may also occupy the Darner slot after a rollback.
    internal static string Exe { get { return File.Exists(DarnerExe)||!File.Exists(LegacyExe)?DarnerExe:LegacyExe; } }
    internal static string LayerVariable(bool darner,string suffix){
        string value=darner?Environment.GetEnvironmentVariable("DARNER_"+suffix):null;
        return value??Environment.GetEnvironmentVariable("VICTORY_"+suffix);
    }
    internal static string Home(bool darner,string cwd){
        string path=LayerVariable(darner,"HOME");
        if(!String.IsNullOrEmpty(path))return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(cwd,path));
        string local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        return Path.Combine(String.IsNullOrEmpty(local)?Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData):local,darner?"darner":"victory");
    }
    internal static string ConfiguredDarnerHome(string cwd){
        string home=Home(true,cwd);
        if(!String.IsNullOrWhiteSpace(LayerVariable(true,"HOME")))return home;
        var folders=ReadSettings(Path.Combine(home,"folders.txt"));
        string value;
        if(folders.TryGetValue("MOVE_HOME_FROM",out value)&&value!="")
            throw new InvalidOperationException("Darner 仍有待迁移的目录，请先完成 Darner 自身的迁移。");
        return folders.TryGetValue("DARNER_HOME",out value)&&value!=""?
            Path.GetFullPath(Path.IsPathRooted(value)?value:Path.Combine(cwd,value)):home;
    }
    internal static string DataHome(bool darner,string cwd){
        string home=Home(darner,cwd);
        if(!String.IsNullOrEmpty(LayerVariable(darner,"HOME"))||Directory.Exists(home))return home;
        string other=Home(!darner,cwd);
        return Directory.Exists(other)&&(darner||File.Exists(Path.Combine(other,"victory-settings.txt")))?other:home;
    }
    internal static string MenuPath(bool darner,string cwd){
        return Path.Combine(darner?Home(true,cwd):DataHome(false,cwd),darner?"darner-settings.txt":"victory-settings.txt");
    }
    internal static bool NeedsDarnerMigration(string cwd){
        string home=Home(true,cwd),data=DataHome(true,cwd);
        return !String.Equals(home,data,StringComparison.OrdinalIgnoreCase)||
            (!File.Exists(MenuPath(true,cwd))&&File.Exists(Path.Combine(home,"victory-settings.txt")));
    }
    internal static void MigrateDarnerData(string exe,string cwd){
        if(!NeedsDarnerMigration(cwd))return;
        string home=Home(true,cwd),previous=DataHome(true,cwd);
        if(!String.Equals(home,previous,StringComparison.OrdinalIgnoreCase)){
            // Rename the whole directory before invoking Darner so it has no old path to link.
            if((File.GetAttributes(previous)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("旧数据目录是链接，无法自动迁移："+previous);
            Directory.Move(previous,home);
        }
        // Help will not use the implicit home for migration. Scope the conversion to the home moved above.
        var start=VictoryCapabilities.Probe(exe,"--help",cwd);
        start.EnvironmentVariables["DARNER_HOME"]=home;
        string stderr;
        VictoryCapabilities.ReadProbe(start,4000,out stderr);
        if(NeedsDarnerMigration(cwd))throw new IOException("Darner 未能完成旧设置迁移，请检查目录访问权限。");
    }
    internal static void ConfigureLayer(ProcessStartInfo start,bool darner,string cacheDirectory=null){
        if(!darner){
            if(String.IsNullOrEmpty(LayerVariable(false,"HOME")))start.EnvironmentVariables["VICTORY_HOME"]=DataHome(false,start.WorkingDirectory);
            return;
        }
        string cache=cacheDirectory??CacheLocation.OverrideDirectory;
        if(cache!="")start.EnvironmentVariables["DARNER_CACHE_DIR"]=cache;
        if(!String.IsNullOrEmpty(LayerVariable(true,"CONFIG")))return;
        string legacy=Path.Combine(start.WorkingDirectory,"victory.toml");
        if(File.Exists(legacy)&&!File.Exists(Path.Combine(start.WorkingDirectory,"darner.toml")))
            start.EnvironmentVariables["DARNER_CONFIG"]=Path.GetFullPath(legacy);
    }
    internal static string TestState="";
    internal static string ShellPath { get { return Path.Combine(TestState!=""?TestState:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VictoryNvidiaLauncher"),"game-directory.txt"); } }
    internal static readonly UTF8Encoding UTF8 = new UTF8Encoding(false);

    internal static Dictionary<string,string> ReadSettings(string path) {
        var d=new Dictionary<string,string>(StringComparer.Ordinal);
        if(File.Exists(path)) foreach(string line in File.ReadAllLines(path)) {
            int i=line.IndexOf('='); if(i>0) d[line.Substring(0,i).Trim()]=line.Substring(i+1).Trim();
        }
        return d;
    }
    internal static string UpdateText(string old, Dictionary<string,string> changes) {
        var lines=new List<string>(); using(var reader=new StringReader(old)) {
            string line; while((line=reader.ReadLine())!=null) {
                int i=line.IndexOf('='); if(i>0 && changes.ContainsKey(line.Substring(0,i).Trim())) continue;
                lines.Add(line);
            }
        }
        foreach(var p in changes) if(p.Value!=null)lines.Add(p.Key+"="+p.Value);
        return String.Join(Environment.NewLine,lines.ToArray())+Environment.NewLine;
    }
    internal static void WriteSettings(string path, Dictionary<string,string> changes) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string old=File.Exists(path)?File.ReadAllText(path):"";
        string next=UpdateText(old,changes); if(next==old) return;
        string tmp=path+".launcher-"+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,next,UTF8);
        try {
            if(File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    internal static string Quote(string s) { return "\""+s.Replace("\"","\\\"")+"\""; }
    internal static string SizeFor(string dlss) {
        switch(dlss){case "balanced":return "626"; case "performance":return "540"; case "ultraperformance":return "360"; default:return "720";}
    }
    internal static string SeriesSRenderPixels(string dlss) {
        string height=SizeFor(dlss);
        string width=height=="626"?"1113":height=="540"?"960":height=="360"?"640":"1280";
        return width+" × "+height;
    }
    [STAThread] static int Main(string[] args) {
        if(args.Length==1&&args[0]=="--apply-vcc-update")return VccUpdater.Apply();
        if(args.Length>0&&args[0].StartsWith("--",StringComparison.Ordinal)&&args[0].Contains("-test")){
            string state=Environment.GetEnvironmentVariable("VCC_TEST_STATE");
            if(!String.IsNullOrWhiteSpace(state)&&Path.IsPathRooted(state))TestState=state;
        }
        if(args.Length>0 && (args[0]=="--check"||args[0]=="--source-test")) {
            if(args[0]=="--check"&&!VictoryUpdater.Inspect(Exe).Usable) return 2;
            if(!LauncherPreferences.Test()||!DarnerOptions.Test()||!LarpLayer.Test()||!SharedSaves.Test()) return 6;
            if(!CompileProgress.Test()) return 7;
            if(!HardwareProfile.Test()) return 8;
            if(!CacheHistory.Test()) return 9;
            if(!LogDiagnosis.Test()) return 10;
            if(!PerformanceReport.Test()||!LogRetention.Test()||!GraphicsFiles.Test()) return 11;
            if(!VictoryCapabilities.Test()||!InstanceGuard.Test()||!VccUpdater.Test()||!VictoryUpdater.TestReleaseParsing()||!GhstMod.Test())return 19;
            var t=new Dictionary<string,string>{{"VICTORY_MENU_DLSS","balanced"}};
            string s=UpdateText("# keep\nVICTORY_MENU_DLSS=off\nVICTORY_OTHER=1\nVICTORY_MENU_DLSS=quality",t);
            if(!s.Contains("VICTORY_OTHER=1")||!s.Contains("VICTORY_MENU_DLSS=balanced")||s.Contains("VICTORY_MENU_DLSS=off")||s.Contains("VICTORY_MENU_DLSS=quality")||SizeFor("performance")!="540") return 3;
            return 0;
        }

        try {
            if(args.Length>0 && args[0]=="--runtime-test")return RuntimeManager.Test();
            if(args.Length>0 && args[0]=="--release-list-test"){
                var list=VictoryUpdater.History();
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"release-list-test.txt"),"可验证正式发布："+list.Count+"\n"+String.Join("\n",list.ConvertAll(x=>x.Tag+(x.CanDownload?" · 有附件":" · 手动下载")).ToArray()),UTF8);
                return list.Count>0?0:21;
            }
            if(args.Length>0 && args[0]=="--capability-test"){
                var c=VictoryCapabilities.Detect(VictoryUpdater.Inspect(Exe));
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"capability-test.txt"),c.Summary,UTF8);
                return c.Known&&c.PlayProblem(new LauncherPreferences())==""&&c.CommandProblem("preload",true)==""?0:19;
            }
            if(args.Length>0 && args[0]=="--diagnostic-test"){
                var report=EnvironmentReport.Read("",VictoryUpdater.Inspect(Exe),HardwareProfile.Detect());
                var lines=new List<string>();foreach(var item in report.Items)lines.Add(item.Name+" · "+item.Status+"\n"+item.Details);
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"diagnostic-test.txt"),String.Join("\n\n",lines.ToArray()),UTF8);
                return LogDiagnosis.Test()&&CommitInfo.Read().Known&&report.Items.Count>=10?0:10;
            }
            if(args.Length>0 && args[0]=="--cache-test"){
                var binary=VictoryUpdater.Inspect(Exe);
                var scan=CacheScan.Read("",binary);
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"cache-test.txt"),"实际缓存目录："+scan.Location.Root+"\n错误："+scan.Location.Error+"\n"+(scan.Location.Known?scan.Shaders.Display+" / "+scan.Pipelines.Display:"")+"\n"+scan.History,UTF8);
                return scan.Location.Known&&CacheHistory.Test()&&(!binary.Darner||CacheLocation.TestDarnerProbe(binary))?0:9;
            }
            if(args.Length>0 && args[0]=="--hardware-test"){
                var hw=HardwareProfile.Detect();var p=hw.Recommend();
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hardware-test.txt"),hw.Footer+"\n"+hw.Details+"\n"+hw.RecommendationReason()+"\n"+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(p),UTF8);
                return HardwareProfile.Test()?0:8;
            }
            if(args.Length>0 && (args[0]=="--update-test"||args[0]=="--update-test-online"))return VictoryUpdater.Test(args[0]=="--update-test-online");
            bool test=args.Length>0 && args[0]=="--ui-test";
            if(test)return new LauncherWindow(true).Run(true);
            using(var guard=InstanceGuard.Enter()){
                if(!guard.Acquired){ModernDialog.Show("已打开 Victory Control Center，请切换到现有窗口。","多开保护");return 20;}
                return new LauncherWindow(false).Run(false);
            }
        } catch(Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-test.txt"),e.ToString()); if(args.Length==0) ModernDialog.Show(e.Message,"Victory Control Center"); return 5; }
    }
}
