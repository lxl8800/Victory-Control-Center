using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

static class GhstMod {
    internal const string Version="v0.4.6-zh.1";
    const string Releases="https://github.com/Lostwhr/ghst-trainer-ZH/releases";
    internal const string ReleasePage=Releases+"/tag/"+Version;
    internal const string PreviewVersion="v0.5.2-zh.1";
    internal const string PreviewReleasePage="https://github.com/ghstace/ghst-trainer/releases/tag/v0.5.2";
    internal const string PreviewBuild="local-0.5.2-zh.1";
    const long PreviewSize=2197504;
    const string PreviewHash="abc2aa8c86cf7ee534c63609b75765707658401d9584139a10a9da356bde005e";
    internal const string PreviewArchive="ghst-previews.zip";
    const string PreviewArchiveHash="ce68e410a8b0dd1ec17fd403af09cecc1d2fe7f1925936ad24fd1aa7dd999f7b";
    internal const string Dll="ghst-trainer-zh.dll";
    const long Size=1076224;
    const string FirstChineseHash="5af509296a6d36294aa8eb5208faca4c4cf86022a3fb5cbe2b10e2650708a920";
    const string Hash=FirstChineseHash;
    internal const string LocalBuild="local-526ce36";
    const long LocalSize=2075812;
    const string LocalHash="95d86c611c67baf9e941a6a164ce76664df1c04718c42cdf6d29b0c80e8d0943";
    const string VehicleBuild="local-vehicle-zh";
    const long VehicleSize=1706496;
    const string VehicleHash="ba83c237f8652d23ca5644aad41158b2a47cfaf9374d9c75729db7fcbe6764a7";
    internal const string LatestVehicleBuild="local-09ff1ca-vehicle-zh";
    const long LatestVehicleSize=1717248;
    const string LatestVehicleHash="4980cefc00ed90d3fa91ed8ce357a7ac8149297188bce5f38f01fd1f40449d47";
    const long EnglishSize=1058304;
    const string EnglishHash="a3e5181fdd3a20c34181c32f43c0cd5bd26ca3f40afbd2c09911632e19d1efcc";

    internal static string Library(string root){return Path.Combine(root,"mode");}
    internal static string ManualFolder(string root){return Path.Combine(Library(root),"GHST-ZH");}
    internal static string ManualDll(string root){return Path.Combine(ManualFolder(root),Dll);}
    internal static string DownloadPath(string root){return Path.Combine(ManualFolder(root),Version,Dll);}
    internal static string LocalDll(string root){return Path.Combine(ManualFolder(root),LocalBuild,Dll);}
    internal static string VehicleDll(string root){return Path.Combine(ManualFolder(root),VehicleBuild,Dll);}
    internal static string LatestVehicleDll(string root){return Path.Combine(ManualFolder(root),LatestVehicleBuild,Dll);}
    internal static string PreviewDll(string root){return Path.Combine(ManualFolder(root),PreviewBuild,Dll);}
    internal static string CachedDll(string root){
        string preview=PreviewDll(root),manual=ManualDll(root);
        if(Matches(preview,PreviewSize,PreviewHash))return preview;
        if(Matches(manual,PreviewSize,PreviewHash))return manual;
        string latest=LatestVehicleDll(root);
        if(Matches(latest,LatestVehicleSize,LatestVehicleHash))return latest;
        string vehicle=VehicleDll(root);
        if(Matches(vehicle,VehicleSize,VehicleHash))return vehicle;
        if(Matches(manual))return manual;
        string downloaded=DownloadPath(root);
        if(Matches(downloaded,Size,Hash))return downloaded;
        string local=LocalDll(root);
        return Matches(local)?local:"";
    }

    internal static string InstalledDll(string cwd){return Path.Combine(Program.ConfiguredDarnerHome(cwd),"mods",Dll);}
    internal static string LarpInstalledDll(string root){return Path.Combine(root,"mods",Dll);}

    internal static string DarnerLaunchArgument(string dll,out string notice){
        notice="";
        if(!Matches(dll))return "";
        string folder=Path.GetDirectoryName(dll);
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0){
            notice="新版 Darner 不会从链接形式的 mods 目录加载 GHST。";
            return "";
        }
        if(HasOtherDarnerMods(dll)){
            notice="检测到其他 DLL 或 ASI。VCC 暂停自动加载，避免同时运行未校验的模组。";
            return "";
        }
        notice="由 VCC 启动时会自动启用 Darner 的模组加载。";
        return " --set DARNER_MODS=1";
    }

    static bool HasOtherDarnerMods(string dll){
        foreach(string file in Directory.EnumerateFiles(Path.GetDirectoryName(dll))){
            string extension=Path.GetExtension(file);
            if(!String.Equals(file,dll,StringComparison.OrdinalIgnoreCase)&&
                (String.Equals(extension,".dll",StringComparison.OrdinalIgnoreCase)||String.Equals(extension,".asi",StringComparison.OrdinalIgnoreCase))&&
                (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0&&new FileInfo(file).Length>0)return true;
        }
        return false;
    }

    internal static string LarpModConflict(string root,string localAppData){
        string[] folders={
            Path.Combine(root,"mods"),
            Path.Combine(root,"bin","mods"),
            String.IsNullOrEmpty(localAppData)?"":Path.Combine(localAppData,"larp","mods")
        };
        string[] alternateNames={Dll,"ghst-trainer.dll","leonida-trainer.dll","ghst-trainer-zh.asi",
            "ghst-trainer.asi","leonida-trainer.asi"};
        for(int i=0;i<folders.Length;i++){
            if(folders[i]=="")continue;
            for(int j=i==0?3:0;j<alternateNames.Length;j++){
                string file=Path.Combine(folders[i],alternateNames[j]);
                if(File.Exists(file))return "Larp 还会加载此 GHST 文件，请先移出该目录再操作。\n"+file;
            }
        }
        return "";
    }

    static readonly Encoding ConfigEncoding=new UTF8Encoding(false,true);
    static readonly char[] CommentMarkers={'#',';'};
    static string ConfigPath(string dll){return Path.ChangeExtension(dll,".ini");}

    internal static bool MoneyEnabled(string dll){
        string path=ConfigPath(dll);
        bool defaultsOn=Matches(dll,PreviewSize,PreviewHash);
        if(!File.Exists(path))return defaultsOn;
        Match entry;
        int sectionEnd;
        return ReadMoney(ReadConfig(path),out entry,out sectionEnd,defaultsOn);
    }

    static string ReadConfig(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("GHST 配置是链接，请核对配置文件。");
        return ConfigEncoding.GetString(File.ReadAllBytes(path));
    }

    static bool ReadMoney(string text,out Match entry,out int sectionEnd,bool defaultsOn=false){
        entry=null;sectionEnd=-1;
        bool risky=false,enabled=defaultsOn;
        foreach(Match line in Regex.Matches(text,@"[^\r\n]+")){
            string code=line.Value.Split(CommentMarkers,2)[0].Trim();
            if(code.StartsWith("[",StringComparison.Ordinal)&&code.EndsWith("]",StringComparison.Ordinal)){
                risky=String.Equals(code.Substring(1,code.Length-2).Trim(),"risky",StringComparison.OrdinalIgnoreCase);
                if(risky)sectionEnd=line.Index+line.Length;
            }else if(risky){
                int split=code.IndexOf('=');
                if(split<0||!String.Equals(code.Substring(0,split).Trim(),"money",StringComparison.OrdinalIgnoreCase))continue;
                entry=line;
                switch(code.Substring(split+1).Trim().ToLowerInvariant()){
                    case "1":case "true":case "yes":case "on":enabled=true;break;
                    case "0":case "false":case "no":case "off":enabled=false;break;
                }
            }
        }
        return enabled;
    }

    internal static void SetMoneyEnabled(string dll,bool enabled){
        string path=ConfigPath(dll);
        bool exists=File.Exists(path);
        if(!exists&&!enabled&&!Matches(dll,PreviewSize,PreviewHash))return;
        string old=exists?ReadConfig(path):"";
        Match entry;
        int sectionEnd;
        ReadMoney(old,out entry,out sectionEnd);
        string value=enabled?"yes":"no";
        string next;
        if(entry!=null){
            int start=entry.Value.IndexOf('=')+1;
            int comment=entry.Value.IndexOfAny(CommentMarkers,start);
            int end=comment<0?entry.Length:comment;
            while(start<end&&Char.IsWhiteSpace(entry.Value[start]))start++;
            while(end>start&&Char.IsWhiteSpace(entry.Value[end-1]))end--;
            next=old.Remove(entry.Index+start,end-start).Insert(entry.Index+start,value);
        }else{
            string newline=old.Contains("\r\n")?"\r\n":old.Contains("\n")?"\n":Environment.NewLine;
            string setting="money = "+value;
            next=sectionEnd<0?old+(old==""||old.EndsWith("\n",StringComparison.Ordinal)?"":newline)+"[risky]"+newline+setting+newline:
                old.Insert(sectionEnd,newline+setting);
        }
        if(next==old)return;
        string stage=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(stage,next,ConfigEncoding);
            if(exists){
                if(ReadConfig(path)!=old)throw new IOException("GHST 配置刚刚被修改，请刷新后重试。");
                File.Replace(stage,path,null);
            }else File.Move(stage,path);
        }finally{if(File.Exists(stage))File.Delete(stage);}
    }

    internal static bool Matches(string path){
        return TrustedHash(path)!="";
    }
    internal static string TrustedHash(string path){
        if(Matches(path,PreviewSize,PreviewHash))return PreviewHash;
        if(Matches(path,LatestVehicleSize,LatestVehicleHash))return LatestVehicleHash;
        if(Matches(path,Size,Hash))return Hash;
        if(Matches(path,LocalSize,LocalHash))return LocalHash;
        return Matches(path,VehicleSize,VehicleHash)?VehicleHash:"";
    }
    static bool Matches(string path,long size,string hash){
        if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length!=size)return false;
        long actualSize;
        string actualHash;
        return VictoryUpdater.TryReadWin64Identity(path,true,out actualSize,out actualHash)&&
            actualSize==size&&VictoryUpdater.EqualHash(actualHash,hash);
    }

    internal static void Download(string destination,Action<long,long> progress){
        if(Matches(destination,Size,Hash))return;
        var release=new VictoryRelease{Tag=Version,Url=Releases+"/download/"+Version+"/"+Dll,Size=Size,Hash=Hash};
        WriteVerified(destination,Hash,delegate(string temp){VictoryUpdater.DownloadVerifiedBinary(release,temp,true,progress);});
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

    internal static bool IsCurrent(string hash){
        return VictoryUpdater.EqualHash(hash,Hash)||VictoryUpdater.EqualHash(hash,LocalHash)||
            VictoryUpdater.EqualHash(hash,VehicleHash)||VictoryUpdater.EqualHash(hash,LatestVehicleHash)||
            VictoryUpdater.EqualHash(hash,PreviewHash);
    }
    internal static bool HasUpdate(string installed,string source){
        return IsUpgrade(installed,TrustedHash(source));
    }
    static bool IsUpgrade(string installed,string sourceHash){
        if(installed==""||VictoryUpdater.EqualHash(installed,sourceHash)||HasPreviews(installed))return false;
        return HasPreviews(sourceHash)||VictoryUpdater.EqualHash(sourceHash,LatestVehicleHash);
    }
    internal static bool HasPreviews(string hash){return VictoryUpdater.EqualHash(hash,PreviewHash);}
    internal static string VersionLabel(string hash){
        if(HasPreviews(hash))return PreviewVersion;
        if(VictoryUpdater.EqualHash(hash,LatestVehicleHash))return Version+"（载具汉化版 09ff1ca）";
        if(VictoryUpdater.EqualHash(hash,VehicleHash))return Version+"（载具汉化版）";
        return VictoryUpdater.EqualHash(hash,LocalHash)?Version+"（本地构建 526ce36）":Version;
    }
    static string InstallRecord(string destination){return destination+".vcc-versions";}

    internal static void Install(string source,string destination,string expectedEnglish,string expectedInstalled){
        string conflict;
        string english=EnglishReplacement(destination,out conflict);
        if(conflict!="")throw new IOException(conflict);
        if(!String.Equals(english,expectedEnglish,StringComparison.OrdinalIgnoreCase))
            throw new IOException("模组文件已变化，请刷新状态后重试。");
        string sourceHash=TrustedHash(source);
        if(sourceHash=="")throw new InvalidDataException("请先准备可校验的 GHST "+Version+"。");
        string installed=InstalledHash(destination);
        if(!String.Equals(installed,expectedInstalled,StringComparison.OrdinalIgnoreCase))
            throw new IOException("已安装的中文版发生变化，请刷新状态后重试。");
        if(IsCurrent(installed)&&!IsUpgrade(installed,sourceHash))return;
        if(installed==""&&File.Exists(destination))throw new IOException("加载目录已有未经校验的 GHST 中文版。\n"+destination);
        string disabled=DisabledPath(destination);
        bool restore=TrustedHash(disabled)==sourceHash;
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        if(HasPreviews(sourceHash))InstallPreviews(source,destination);
        Program.WriteSettings(InstallRecord(destination),new Dictionary<string,string>{{sourceHash,VersionLabel(sourceHash)}});
        ReplaceEnglish(english,delegate{
            if(installed!="")ReplaceInstalled(source,destination,sourceHash);
            else if(restore)File.Move(disabled,destination);
            else WriteVerified(destination,sourceHash,delegate(string temp){File.Copy(source,temp,false);});
        });
    }

    static void InstallPreviews(string source,string destination){
        string archive=Path.Combine(Path.GetDirectoryName(source),PreviewArchive);
        if(!File.Exists(archive)||(File.GetAttributes(archive)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("请把官方 "+PreviewArchive+" 和 "+Dll+" 放在一起。");
        string mods=Path.GetDirectoryName(destination);
        string previews=Path.Combine(mods,"ghst-previews");
        RequireOrdinaryDirectory(mods);
        RequireOrdinaryDirectory(previews);
        RequireOrdinaryDirectory(Path.Combine(previews,"vehicles"));
        RequireOrdinaryDirectory(Path.Combine(previews,"weapons"));
        string staging=Path.Combine(mods,".ghst-previews-"+Guid.NewGuid().ToString("N"));
        try{
            using(var stream=File.OpenRead(archive)){
                if(stream.Length!=5860312||!VictoryUpdater.EqualHash(VictoryUpdater.HashStream(stream),PreviewArchiveHash))
                    throw new InvalidDataException("GHST 官方预览图文件未通过校验。");
                stream.Position=0;
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
                    zip.ExtractToDirectory(staging);
            }
            string extracted=Path.Combine(staging,"ghst-previews");
            if(!Directory.Exists(previews))Directory.Move(extracted,previews);
            else foreach(string group in new[]{"vehicles","weapons"}){
                string folder=Path.Combine(previews,group);
                Directory.CreateDirectory(folder);
                foreach(string file in Directory.EnumerateFiles(Path.Combine(extracted,group),"*.jpg")){
                    string target=Path.Combine(folder,Path.GetFileName(file));
                    if(!File.Exists(target))File.Move(file,target);
                }
            }
        }finally{if(Directory.Exists(staging))Directory.Delete(staging,true);}
    }

    static void RequireOrdinaryDirectory(string path){
        if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("GHST 预览目录是链接，请核对后重试。\n"+path);
    }

    static void ReplaceInstalled(string source,string destination,string sourceHash){
        string rollback=destination+".rollback";
        if(File.Exists(rollback)&&((File.GetAttributes(rollback)&FileAttributes.ReparsePoint)!=0||
            !IsKnown(destination,VictoryUpdater.HashFile(rollback))))
            throw new IOException("已有来源无法确认的回退文件。\n"+rollback);
        WriteVerified(destination,sourceHash,delegate(string temp){File.Copy(source,temp,false);},rollback);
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

    static void WriteVerified(string destination,string expectedHash,Action<string> stage,string rollback=null){
        if(rollback==null&&File.Exists(destination))throw new IOException("目标已有其他版本的 GHST，请先移走该文件。\n"+destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".download";
        try{
            stage(temp);
            if(TrustedHash(temp)!=expectedHash)throw new InvalidDataException("GHST 文件未通过校验。");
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
            string larp=Path.Combine(root,"launcher","Larp");
            string larpDll=LarpInstalledDll(larp);
            if(larpDll!=Path.Combine(larp,"mods",Dll)||LocalDll(root)!=Path.Combine(root,"mode","GHST-ZH",LocalBuild,Dll)||
                LarpModConflict(larp,root)!="")return false;
            foreach(string alternate in new[]{Path.Combine(larp,"bin","mods",Dll),Path.Combine(root,"larp","mods","ghst-trainer.asi")}){
                Directory.CreateDirectory(Path.GetDirectoryName(alternate));
                File.WriteAllText(alternate,"unmanaged trainer");
                if(!LarpModConflict(larp,root).Contains(alternate))return false;
                File.Delete(alternate);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(larpDll));
            if(!IsCurrent(VehicleHash)||!VersionLabel(VehicleHash).Contains("载具汉化版"))return false;
            if(!IsCurrent(LatestVehicleHash)||!IsUpgrade(VehicleHash,LatestVehicleHash)||
                IsUpgrade(LatestVehicleHash,LatestVehicleHash)||IsUpgrade(VehicleHash,Hash))return false;
            if(!IsCurrent(PreviewHash)||VersionLabel(PreviewHash)!=PreviewVersion||!IsUpgrade(LatestVehicleHash,PreviewHash)||
                IsUpgrade(PreviewHash,LatestVehicleHash)||IsUpgrade(PreviewHash,PreviewHash))return false;
            Match money;
            int sectionEnd;
            if(!ReadMoney("[trainer]\nweapon_pickups=no",out money,out sectionEnd,true)||
                ReadMoney("[risky]\nmoney=no",out money,out sectionEnd,true))return false;
            using(var unverified=File.Create(larpDll))unverified.SetLength(VehicleSize);
            if(Matches(larpDll)||InstalledHash(larpDll)!="")return false;
            File.Delete(larpDll);
            SetMoneyEnabled(larpDll,true);
            if(!MoneyEnabled(larpDll)||MoneyEnabled(installed))return false;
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
            string launchNotice;
            if(DarnerLaunchArgument(destination,out launchNotice)!=""||launchNotice!="")return false;
            string extra=Path.Combine(mods,"extra.ASI");
            File.WriteAllText(extra,"");
            if(HasOtherDarnerMods(destination))return false;
            File.WriteAllText(extra,"other plugin");
            if(!HasOtherDarnerMods(destination))return false;
            File.Delete(extra);
            if(MoneyEnabled(destination))return false;
            SetMoneyEnabled(destination,true);
            string config=ConfigPath(destination);
            if(!MoneyEnabled(destination)||File.ReadAllText(config).IndexOf("[risky]",StringComparison.Ordinal)<0)return false;
            const string originalConfig="[keys]\r\nmenu = f4 ; keep\r\n[RISKY] # keep\r\nmoney = ON\r\n"+
                "Money = 1 # final\r\n[trainer]\r\nmoney = yes\r\n";
            File.WriteAllText(config,originalConfig,ConfigEncoding);
            SetMoneyEnabled(destination,false);
            if(MoneyEnabled(destination)||File.ReadAllText(config)!=originalConfig.Replace("Money = 1 # final","Money = no # final"))return false;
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
