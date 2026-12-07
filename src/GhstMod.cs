using System;
using System.Collections.Generic;
using System.IO;

static class GhstMod {
    internal const string Version="v0.4.6-zh.1";
    const string Releases="https://github.com/Lostwhr/ghst-trainer-ZH/releases";
    internal const string ReleasePage=Releases+"/tag/"+Version;
    internal const string Dll="ghst-trainer-zh.dll";
    const long Size=1076224;
    const string FirstChineseHash="5af509296a6d36294aa8eb5208faca4c4cf86022a3fb5cbe2b10e2650708a920";
    const string Hash=FirstChineseHash;
    const long EnglishSize=1058304;
    const string EnglishHash="a3e5181fdd3a20c34181c32f43c0cd5bd26ca3f40afbd2c09911632e19d1efcc";

    internal static string Library(string root){return Path.Combine(root,"mode");}
    internal static string ManualFolder(string root){return Path.Combine(Library(root),"GHST-ZH");}
    internal static string ManualDll(string root){return Path.Combine(ManualFolder(root),Dll);}
    internal static string DownloadPath(string root){return Path.Combine(ManualFolder(root),Version,Dll);}
    internal static string CachedDll(string root){
        string manual=ManualDll(root);
        if(Matches(manual))return manual;
        string downloaded=DownloadPath(root);
        return Matches(downloaded)?downloaded:"";
    }

    internal static string InstalledDll(string cwd){return Path.Combine(Program.ConfiguredDarnerHome(cwd),"mods",Dll);}

    internal static bool Matches(string path){
        return Matches(path,Size,Hash);
    }
    static bool Matches(string path,long size,string hash){
        if(!File.Exists(path)||new FileInfo(path).Length!=size)return false;
        long actualSize;
        string actualHash;
        return VictoryUpdater.TryReadWin64Identity(path,true,out actualSize,out actualHash)&&
            actualSize==size&&VictoryUpdater.EqualHash(actualHash,hash);
    }

    internal static void Download(string destination,Action<long,long> progress){
        if(Matches(destination))return;
        var release=new VictoryRelease{Tag=Version,Url=Releases+"/download/"+Version+"/"+Dll,Size=Size,Hash=Hash};
        WriteVerified(destination,delegate(string temp){VictoryUpdater.DownloadVerifiedBinary(release,temp,true,progress);});
    }

    internal static string InstalledHash(string destination){
        if(!File.Exists(destination)||(File.GetAttributes(destination)&FileAttributes.ReparsePoint)!=0)return "";
        long size;
        string hash;
        if(!VictoryUpdater.TryReadWin64Identity(destination,true,out size,out hash))return "";
        return IsKnown(destination,hash)?hash:"";
    }

    static bool IsKnown(string destination,string hash){
        if(IsCurrent(hash)||VictoryUpdater.EqualHash(hash,FirstChineseHash))return true;
        string version;
        return Program.ReadSettings(InstallRecord(destination)).TryGetValue(hash.ToLowerInvariant(),out version)&&version!="";
    }

    internal static bool IsCurrent(string hash){return VictoryUpdater.EqualHash(hash,Hash);}
    static string InstallRecord(string destination){return destination+".vcc-versions";}

    internal static void Install(string source,string destination,string expectedEnglish,string expectedInstalled){
        string conflict;
        string english=EnglishReplacement(destination,out conflict);
        if(conflict!="")throw new IOException(conflict);
        if(!String.Equals(english,expectedEnglish,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Darner 模组文件已变化，请刷新状态后重试。");
        if(!Matches(source))throw new InvalidDataException("请先下载并校验 GHST "+Version+"。");
        string installed=InstalledHash(destination);
        if(!String.Equals(installed,expectedInstalled,StringComparison.OrdinalIgnoreCase))
            throw new IOException("已安装的中文版发生变化，请刷新状态后重试。");
        if(IsCurrent(installed))return;
        if(installed==""&&File.Exists(destination))throw new IOException("Darner 目录已有未经校验的 GHST 中文版。\n"+destination);
        string disabled=DisabledPath(destination);
        bool restore=Matches(disabled);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        Program.WriteSettings(InstallRecord(destination),new Dictionary<string,string>{{Hash,Version}});
        ReplaceEnglish(english,delegate{
            if(installed!="")ReplaceInstalled(source,destination);
            else if(restore)File.Move(disabled,destination);
            else WriteVerified(destination,delegate(string temp){File.Copy(source,temp,false);});
        });
    }

    static void ReplaceInstalled(string source,string destination){
        string rollback=destination+".rollback";
        if(File.Exists(rollback)&&((File.GetAttributes(rollback)&FileAttributes.ReparsePoint)!=0||
            !IsKnown(destination,VictoryUpdater.HashFile(rollback))))
            throw new IOException("已有来源无法确认的回退文件。\n"+rollback);
        WriteVerified(destination,delegate(string temp){File.Copy(source,temp,false);},rollback);
    }

    internal static string EnglishReplacement(string destination,out string problem){
        problem="";
        string directory=Path.GetDirectoryName(destination);
        if(File.Exists(Path.Combine(directory,"leonida-trainer.dll"))){
            problem="检测到 leonida-trainer.dll，请先核对并停用这个旧插件。";
            return "";
        }
        string english=Path.Combine(directory,"ghst-trainer.dll");
        if(!File.Exists(english))return "";
        if((File.GetAttributes(english)&FileAttributes.ReparsePoint)!=0||!Matches(english,EnglishSize,EnglishHash)){
            problem="ghst-trainer.dll 与 VCC 支持替换的英文版不符，请先核对旧插件。";
            return "";
        }
        if(File.Exists(DisabledPath(english))){
            problem="已存在英文版停用备份，请先核对 ghst-trainer.dll.disabled。";
            return "";
        }
        return english;
    }

    static void ReplaceEnglish(string english,Action install){
        if(english==""){install();return;}
        string backup=DisabledPath(english);
        File.Move(english,backup);
        try{install();}
        catch(Exception failure){
            try{File.Move(backup,english);}
            catch(Exception rollback){
                throw new IOException("中文版安装失败，英文版恢复也未完成。备份位置：\n"+backup,
                    new AggregateException(failure,rollback));
            }
            throw;
        }
    }

    static string DisabledPath(string destination){return destination+".disabled";}
    internal static void Uninstall(string destination){
        if(!Matches(destination))throw new InvalidDataException("已安装的 GHST 文件发生变化，请核对后重试。");
        string disabled=DisabledPath(destination);
        if(!File.Exists(disabled)){File.Move(destination,disabled);return;}
        string hash=VictoryUpdater.HashFile(disabled);
        if((File.GetAttributes(disabled)&FileAttributes.ReparsePoint)!=0||!IsKnown(destination,hash))
            throw new IOException("已有来源无法确认的停用备份。\n"+disabled);
        File.Replace(destination,disabled,null);
    }

    static void WriteVerified(string destination,Action<string> stage,string rollback=null){
        if(rollback==null&&File.Exists(destination))throw new IOException("目标已有其他版本的 GHST，请先移走该文件。\n"+destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".download";
        try{
            stage(temp);
            if(!Matches(temp))throw new InvalidDataException("GHST 文件未通过校验。");
            if(rollback==null)File.Move(temp,destination);
            else File.Replace(temp,destination,rollback);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }

    internal static bool Test(){
        string root=Path.Combine(Path.GetTempPath(),"vcc-ghst-test-"+Guid.NewGuid().ToString("N"));
        string library=DownloadPath(root);
        if(library!=Path.Combine(root,"mode","GHST-ZH",Version,Dll)||CachedDll(root)!="")return false;
        string installed=Path.Combine(root,"darner","mods",Dll);
        try{Install(library,installed,"","");return false;}
        catch(InvalidDataException){if(Directory.Exists(root))return false;}

        string local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
        string darnerHome=Environment.GetEnvironmentVariable("DARNER_HOME");
        string victoryHome=Environment.GetEnvironmentVariable("VICTORY_HOME");
        try{
            Environment.SetEnvironmentVariable("LOCALAPPDATA",root);
            Environment.SetEnvironmentVariable("DARNER_HOME",null);
            Environment.SetEnvironmentVariable("VICTORY_HOME",null);
            Directory.CreateDirectory(Path.Combine(root,"darner"));
            string folders=Path.Combine(root,"darner","folders.txt");
            File.WriteAllText(folders,"DARNER_HOME=selected-home");
            if(InstalledDll(root)!=Path.Combine(root,"selected-home","mods",Dll))return false;
            File.WriteAllText(folders,"DARNER_HOME=selected-home\nMOVE_HOME_FROM=old-home");
            try{InstalledDll(root);return false;}catch(InvalidOperationException){}
            Environment.SetEnvironmentVariable("DARNER_HOME","override-home");
            string destination=InstalledDll(root);
            string problem;
            if(destination!=Path.Combine(root,"override-home","mods",Dll)||EnglishReplacement(destination,out problem)!=""||problem!="")return false;
            string mods=Path.GetDirectoryName(destination);
            Directory.CreateDirectory(mods);
            string previous=Path.Combine(mods,"ghst-trainer.dll");
            File.WriteAllText(previous,"existing user file");
            if(EnglishReplacement(destination,out problem)!=""||!problem.Contains("ghst-trainer.dll"))return false;
            try{Install(library,destination,previous,"");return false;}
            catch(IOException e){if(!e.Message.Contains("ghst-trainer.dll")||File.Exists(destination))return false;}
            try{ReplaceEnglish(previous,delegate{throw new InvalidOperationException("fixture");});return false;}
            catch(InvalidOperationException){
                if(!File.Exists(previous)||File.Exists(DisabledPath(previous))||File.ReadAllText(previous)!="existing user file")return false;
            }
            ReplaceEnglish(previous,delegate{File.WriteAllText(destination,"new plugin");});
            return !File.Exists(previous)&&File.ReadAllText(DisabledPath(previous))=="existing user file"&&File.Exists(destination);
        }finally{
            Environment.SetEnvironmentVariable("LOCALAPPDATA",local);
            Environment.SetEnvironmentVariable("DARNER_HOME",darnerHome);
            Environment.SetEnvironmentVariable("VICTORY_HOME",victoryHome);
            Directory.Delete(root,true);
        }
    }
}
