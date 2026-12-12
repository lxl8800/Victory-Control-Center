using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

sealed class LarpGraphicsOptions {
    internal const string SuperUltrawide="5120x1440";
    internal static readonly string[] Resolutions={"","1280x720","1664x936","1920x1080","2560x1440","3440x1440","3840x2160",SuperUltrawide};
    internal static readonly string[] Upscalers={"","off","dlss","fsr"};
    internal static readonly string[] Scales={"","1","0.77","0.6666666666666666","0.58","0.5","0.3333333333333333"};
    internal static readonly string[] FrameModes={"","off","dlss:2x","fsr:2x","mvfg:2x","mvfg:3x","mvfg:4x"};
    internal static readonly string[] TextureDetails={"","full","1 level down","2 levels down"};
    internal static readonly string[] FrameLimits={"","30","40","60"};
    internal static readonly string[] SharpeningLevels={"","off","0.1","0.2","0.3","0.4","0.5","0.6","0.7","0.8","0.9","1"};
    internal static readonly string[] ExposureLevels={"","-2.0","-1.5","-1.0","-0.75","-0.5","-0.25","0.0","+0.25","+0.5","+0.75","+1.0","+1.5","+2.0"};
    internal static readonly string[] ReflexModes={"","off","on","boost"};

    public string Resolution {get;set;}
    public string Upscaler {get;set;}
    public string Scale {get;set;}
    public string FrameMode {get;set;}
    public string TextureDetail {get;set;}
    public string FrameLimit {get;set;}
    public string Sharpening {get;set;}
    public string Exposure {get;set;}
    public string Reflex {get;set;}

    bool FrameGenerationEnabled{get{return FrameMode!=""&&FrameMode!="off";}}
    internal bool NeedsConfiguredUpscaler{get{return Upscaler==""&&FrameGenerationEnabled;}}
    internal string EffectiveUpscaler(string configuredUpscaler){return Upscaler==""?configuredUpscaler:Upscaler;}

    public LarpGraphicsOptions(){
        Resolution=Upscaler=Scale=FrameMode=TextureDetail=FrameLimit=Sharpening=Exposure=Reflex="";
    }

    internal void Validate(){
        if(Array.IndexOf(Resolutions,Resolution)<0||Array.IndexOf(Upscalers,Upscaler)<0||
            Array.IndexOf(Scales,Scale)<0||Array.IndexOf(FrameModes,FrameMode)<0||
            Array.IndexOf(TextureDetails,TextureDetail)<0||Array.IndexOf(FrameLimits,FrameLimit)<0||
            Array.IndexOf(SharpeningLevels,Sharpening)<0||Array.IndexOf(ExposureLevels,Exposure)<0||Array.IndexOf(ReflexModes,Reflex)<0)
            throw new InvalidDataException("Larp 画质设置超出支持范围。");
    }

    internal string LaunchProblem(string configuredUpscaler,string version){
        if(Resolution==SuperUltrawide&&!LarpLayer.SupportsSuperUltrawide(version))
            return "5120 × 1440 需要 VCC 已适配并校验通过的 Larp Windows NVIDIA 版本（从 v1.1.8 起）。请更换分辨率或更新 Larp。";
        string upscaler=EffectiveUpscaler(configuredUpscaler);
        if(FrameGenerationEnabled&&upscaler!="dlss"&&upscaler!="fsr")
            return "Larp 插帧需要 DLSS 或 FSR 超分，请先选择对应的超分技术。";
        return "";
    }

    internal void Apply(ProcessStartInfo info,string defaultCap,string configuredUpscaler,string version){
        Validate();
        string problem=LaunchProblem(configuredUpscaler,version);
        if(problem!="")throw new InvalidDataException(problem);
        Set(info,"LARP_RESOLUTION",Resolution);
        Set(info,"LARP_UPSCALER",Upscaler);
        if(Upscaler!="off")Set(info,"LARP_UPSCALER_SCALE",Scale);
        Set(info,"LARP_TEXTURE_DETAIL",TextureDetail);
        Set(info,"LARP_FRAME_RATE",FrameLimit==""?defaultCap:FrameLimit);
        Set(info,"LARP_SHARPENING",Sharpening);
        Set(info,"LARP_EXPOSURE",Exposure);
        Set(info,"LARP_REFLEX",Reflex);
        if(FrameMode=="off")Set(info,"LARP_FRAME_GENERATION","off");
        else if(FrameMode!=""){
            var mode=FrameMode.Split(':');
            Set(info,"LARP_FRAME_GENERATOR",mode[0]);
            Set(info,"LARP_FRAME_GENERATION",mode[1]);
        }
    }
    static void Set(ProcessStartInfo info,string name,string value){
        if(value!="")info.EnvironmentVariables[name]=value;
    }
}

static class LarpLayer {
    internal const string Release="v1.2.3";
    internal const string Stable131Release="v1.3.1";
    internal const string Rc4Release="v1.3.1-rc.4";
    internal const string ShaderRefreshRelease="v1.3.1-rc.3";
    internal const string ScopedCacheStableRelease="v1.3.0";
    internal const string ScopedCacheRelease="v1.3.0-rc.1";
    internal const string PriorCandidateRelease="v1.2.6-rc.1";
    internal const string ScopedCacheNotice="从 1.2.x 升级需要重新翻译着色器并重编部分管线，玩家反馈约 10–30 分钟。保留 cache，仍有效的管线会复用。从 1.3.0-rc.1 升级可直接沿用缓存。";
    internal const string ShadowFixRelease="v1.2.2";
    internal const string UltrawideRelease="v1.1.8";
    internal const string PreviousRelease="v1.1.6";
    internal const string Releases="https://github.com/larpcity/larp/releases";
    internal const string ManualNotice="SHA-256 与 VCC 支持的官方版本不匹配。";
    const string NvidiaHash="7f8b3a5d0e84d1d990cdd184ba95ffa207a73ffe53c0cfc7f81663567c301607";
    const long NvidiaSize=17439232;
    const string Stable131Hash="8e0461e4868939d031b71e47aa9490d1a5b1c22535f41941280db9664ea2da96";
    const long Stable131Size=18823680;
    const string Rc4Hash="a8adbce46244e714f715e2bed0d6b56a47f12ab8dc01ac31a0ab1e869ea79782";
    const long Rc4Size=18814464;
    const string ShaderRefreshHash="cb992ae9a72b8b2f34d681796bf3fdd59bf88f9ea70cad04a57653709dac1081";
    const long ShaderRefreshSize=18395136;
    const string ScopedCacheStableHash="486050ec3b81a4688138f298db549116249ffe67e558eeb55b51638903c4115c";
    const long ScopedCacheStableSize=17990144;
    const string ScopedCacheHash="b9477016955d8211be0d456ec5c6e3a250a25811f20d5cd9dcd62f729584938f";
    const long ScopedCacheSize=17928704;
    const string PriorCandidateHash="62d78fe11dd3ae0d8da685df95b7f5a0fdc28ba5f061db7185bb47f948fa77ac";
    const long PriorCandidateSize=17886208;
    const string ShadowFixNvidiaHash="992b746e02ed29ac90e1a77a85eea6949b4ff198c163a694ed7e329a00ac6278";
    const string UltrawideNvidiaHash="ab25a9757fc4477a574c9b1d29a83066d6d51cc885a3d79d8de054e2ea41ea40";
    const long UltrawideNvidiaSize=16324096;
    const string PreviousNvidiaHash="ac64bea2f372cd341448e34cf246c9b3773b736fe71b84edc25bdbb9a5673d12";
    const long PreviousNvidiaSize=16175616;
    internal static string Root {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Larp");}}
    internal static string Executable {get{return Path.Combine(Root,"bin","larp.exe");}}
    internal static string Cache {get{return Path.Combine(Root,"cache");}}
    internal static string Data {get{return Path.Combine(Root,"data");}}
    internal static string Logs {get{return Path.Combine(Root,"logs");}}

    static bool HasDlssModels(string path){
        return File.Exists(Path.Combine(path,"nvngx_dlss.dll"))&&File.Exists(Path.Combine(path,"nvngx_dlssg.dll"));
    }
    internal static string DlssDirectory(string root){
        string shared=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(root)),"nvidia-sdk","Streamline","bin","x64");
        return HasDlssModels(shared)?shared:Path.Combine(root,"bin","dlss");
    }

    internal static bool IsCandidate(string version){return version==Rc4Release||version==ShaderRefreshRelease||version==ScopedCacheRelease||version==PriorCandidateRelease;}
    internal static string CacheNotice(string version){
        if(version==Stable131Release)return "从 v1.3.1-rc.4 升级可沿用着色器及管线缓存。从 v1.3.0 或更早版本升级，首次启动会重新翻译全部着色器并构建管线。请保留原缓存目录。";
        if(version==Rc4Release)return "从 v1.3.1-rc.3 升级，首次启动会重新翻译约 458 项着色器及对应管线。从 v1.3.0 或更早版本升级会重新翻译全部着色器。保留原缓存目录。";
        if(version==ShaderRefreshRelease)return "从 v1.3.0 或更早版本升级，首次启动会重新翻译着色器并重编约 711 项管线。保留原缓存目录。";
        return version==ScopedCacheStableRelease||version==ScopedCacheRelease?ScopedCacheNotice:"";
    }
    internal static bool SupportsSuperUltrawide(string version){return version==UltrawideRelease||version==ShadowFixRelease||version==Release||
        version==ScopedCacheStableRelease||version==Stable131Release||IsCandidate(version);}

    static string VerifiedVersion(long size,string hash){
        if(size==Stable131Size&&VictoryUpdater.EqualHash(hash,Stable131Hash))return Stable131Release;
        if(size==Rc4Size&&VictoryUpdater.EqualHash(hash,Rc4Hash))return Rc4Release;
        if(size==ShaderRefreshSize&&VictoryUpdater.EqualHash(hash,ShaderRefreshHash))return ShaderRefreshRelease;
        if(size==ScopedCacheStableSize&&VictoryUpdater.EqualHash(hash,ScopedCacheStableHash))return ScopedCacheStableRelease;
        if(size==ScopedCacheSize&&VictoryUpdater.EqualHash(hash,ScopedCacheHash))return ScopedCacheRelease;
        if(size==PriorCandidateSize&&VictoryUpdater.EqualHash(hash,PriorCandidateHash))return PriorCandidateRelease;
        if(size==NvidiaSize&&VictoryUpdater.EqualHash(hash,NvidiaHash))return Release;
        // Upstream publishes the v1.2.2 EXE digest and the ZIP lengths.
        if(VictoryUpdater.EqualHash(hash,ShadowFixNvidiaHash))return ShadowFixRelease;
        if(size==UltrawideNvidiaSize&&VictoryUpdater.EqualHash(hash,UltrawideNvidiaHash))return UltrawideRelease;
        if(size==PreviousNvidiaSize&&VictoryUpdater.EqualHash(hash,PreviousNvidiaHash))return PreviousRelease;
        return "";
    }

    internal static string Inspect(out string version,out string hash){return Inspect(Root,out version,out hash);}
    static string Inspect(string root,out string version,out string hash){
        version=hash="";
        string bin=Path.Combine(root,"bin"),exe=Path.Combine(bin,"larp.exe");
        if(!File.Exists(exe))return "请将 Larp Windows NVIDIA 完整包解压到 VCC 同目录的 Larp 文件夹，确保存在 Larp\\bin\\larp.exe。";
        try{
            long size;
            string actualHash;
            if(!VictoryUpdater.TryReadWin64Identity(exe,false,out size,out actualHash))return "Larp 文件不是有效的 Windows x64 EXE。";
            foreach(string folder in new[]{"D3D12","shader-replace","fsr"})
                if(!Directory.Exists(Path.Combine(bin,folder)))return "Larp 安装不完整，缺少 Larp\\bin\\"+folder+"。";
            if(!Directory.Exists(DlssDirectory(root)))
                return "缺少 Larp 的 DLSS 目录。请准备 Larp\\bin\\dlss 或带有超分和插帧模型的 nvidia-sdk。";
            hash=actualHash;
            version=VerifiedVersion(size,hash);
            return "";
        }catch(Exception e){return "无法验证 Larp："+e.Message;}
    }

    internal static string ConfirmLaunchIdentity(string expectedHash){
        return ConfirmLaunchIdentity(Root,expectedHash);
    }
    static string ConfirmLaunchIdentity(string root,string expectedHash){
        string version,hash;
        string problem=Inspect(root,out version,out hash);
        if(problem!="")throw new InvalidOperationException(problem);
        if(!VictoryUpdater.EqualHash(expectedHash,hash))
            throw new InvalidOperationException("Larp 文件已变化，请重新启动或确认手动版本。");
        return version;
    }

    internal static bool ValidConsole(string console){return console=="series-s"||console=="series-x";}
    internal static uint TitleId(string gameDirectory){
        uint titleId=0;
        if(!String.IsNullOrWhiteSpace(gameDirectory)){
            string manifest=Path.Combine(gameDirectory,"MicrosoftGame.config");
            if(File.Exists(manifest)){
                var xml=new XmlDocument{XmlResolver=null};
                var options=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null};
                using(var reader=XmlReader.Create(manifest,options))xml.Load(reader);
                var node=xml.SelectSingleNode("/Game/TitleId");
                if(node!=null)UInt32.TryParse(node.InnerText.Trim(),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out titleId);
            }
        }
        return titleId;
    }
    internal static Dictionary<string,string> ReadPictureSettings(string gameDirectory,string root){
        string settings=Path.Combine(root,"data",TitleId(gameDirectory).ToString("X8",CultureInfo.InvariantCulture),"settings.ini");
        var values=new Dictionary<string,string>(StringComparer.Ordinal);
        if(File.Exists(settings))foreach(string line in File.ReadLines(settings)){
            var entry=IniEntry(IniText(line));
            if(entry.Key!=""&&entry.Value!="")values[entry.Key]=entry.Value;
        }
        return values;
    }

    internal static string FrameRateFromOptions(string root){
        return ReadOptions(Path.Combine(root,"options.ini")).Key;
    }

    static readonly string[] ScaleNames={"native","ultra quality","quality","balanced","performance","ultra performance"};
    internal static LarpGraphicsOptions ResolvePictureSettings(string gameDirectory,string root,string console,string defaultUpscaler){
        var settings=ReadPictureSettings(gameDirectory,root);
        int scale=Array.IndexOf(ScaleNames,PictureValue(settings,"upscaler_mode","performance"));
        string frame=PictureValue(settings,"frame_generation","off");
        return new LarpGraphicsOptions{
            Resolution=PictureValue(settings,"resolution",console=="series-x"?"3840x2160":"1920x1080"),
            Upscaler=PictureValue(settings,"upscaler",defaultUpscaler),
            Scale=LarpGraphicsOptions.Scales[scale+1],
            FrameMode=frame=="off"?frame:PictureValue(settings,"frame_generator",defaultUpscaler)+":"+frame,
            TextureDetail=PictureValue(settings,"texture_detail","full"),
            Sharpening=PictureValue(settings,"upscaler_sharpening","off"),
            Exposure=PictureValue(settings,"exposure","0.0"),
            Reflex=PictureValue(settings,"reflex","on")
        };
    }

    internal static string RayTracingStatus(string logDirectory){
        const string unknown="硬件支持时开启";
        try{
            if(!Directory.Exists(logDirectory))return unknown;
            foreach(var log in new DirectoryInfo(logDirectory).EnumerateFiles("task-*.log").OrderByDescending(f=>f.LastWriteTimeUtc)){
                using(var stream=new FileStream(log.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(stream)){
                    reader.ReadLine();
                    string command=reader.ReadLine();
                    if(command==null||!command.StartsWith(Executable+" run ",StringComparison.OrdinalIgnoreCase))continue;
                    for(string line=reader.ReadLine();line!=null;line=reader.ReadLine()){
                        if(line.Contains("host ray tracing: on,"))return "开启（最近一次运行）";
                        if(line.Contains("host ray tracing: off,"))return "关闭（最近一次运行）";
                    }
                    return unknown;
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return unknown;
    }

    static string IniText(string line){return line.Split(';','#')[0].Trim();}
    static KeyValuePair<string,string> IniEntry(string text){
        int split=text.IndexOf('=');
        return split<=0?new KeyValuePair<string,string>("",""):
            new KeyValuePair<string,string>(text.Substring(0,split).Trim(),text.Substring(split+1).Trim());
    }
    static string Arguments(string gameFile,string console,string budget){
        if(!ValidConsole(console))throw new InvalidDataException("不支持的 Larp 主机模式。");
        return "run "+Program.Quote(gameFile)+" --execute --console "+console+
            (budget=="default"?"":" --stream-budget "+budget)+" -- -skipToIIS";
    }
    static void Configure(ProcessStartInfo info,string root){
        var inherited=new List<string>();
        foreach(string key in info.EnvironmentVariables.Keys)
            if(key.StartsWith("LARP_",StringComparison.OrdinalIgnoreCase))inherited.Add(key);
        foreach(string key in inherited)info.EnvironmentVariables.Remove(key);
        info.EnvironmentVariables["LARP_CACHE_DIR"]=Path.Combine(root,"cache");
        info.EnvironmentVariables["LARP_DATA_DIR"]=Path.Combine(root,"data");
        info.EnvironmentVariables["LARP_DLSS_PATH"]=DlssDirectory(root);
        info.EnvironmentVariables["LARP_FSR_PATH"]=Path.Combine(root,"bin","fsr");
    }
    static KeyValuePair<string,string> ReadOptions(string file){
        string cap="60",budget="default";
        if(File.Exists(file))foreach(string line in File.ReadLines(file)){
            string text=IniText(line);
            if(text=="")continue;
            var entry=IniEntry(text);
            if(entry.Key=="")throw new InvalidDataException("Larp options.ini 有无效设置："+text);
            string key=entry.Key.ToLowerInvariant(),choice=entry.Value.ToLowerInvariant();
            switch(key){
                case "frame_rate":cap=choice;break;
                case "stream_budget":budget=choice;break;
                default:throw new InvalidDataException("暂未支持 Larp options.ini 中的 "+key+"。");
            }
        }
        if(cap==""||Array.IndexOf(LarpGraphicsOptions.FrameLimits,cap)<0)
            throw new InvalidDataException("Larp 帧率上限必须为 30、40 或 60。");
        if(budget!="default"&&!System.Text.RegularExpressions.Regex.IsMatch(budget,@"\A[1-9][0-9]{0,6}\z"))
            throw new InvalidDataException("Larp 纹理流送预算必须是 default 或正整数 MB。");
        return new KeyValuePair<string,string>(cap,budget);
    }
    internal static ProcessStartInfo StartInfo(string gameFile,string console,string root,LarpGraphicsOptions graphics,string version){
        var options=ReadOptions(Path.Combine(root,"options.ini"));
        var info=VictoryCapabilities.Probe(Path.Combine(root,"bin","larp.exe"),Arguments(gameFile,console,options.Value),root);
        Configure(info,root);
        string configuredUpscaler="dlss";
        if(graphics.NeedsConfiguredUpscaler){
            var settings=ReadPictureSettings(Path.GetDirectoryName(gameFile),root);
            configuredUpscaler=PictureValue(settings,"upscaler","dlss");
        }
        graphics.Apply(info,options.Key,configuredUpscaler,version);
        return info;
    }

    static string PictureValue(Dictionary<string,string> settings,string key,string fallback){
        string value;
        return settings.TryGetValue(key,out value)&&value!="default"?value.ToLowerInvariant():fallback;
    }
    internal static bool Test(){
        string testRoot=Path.Combine(Path.GetTempPath(),"VCC-Larp-"+Guid.NewGuid().ToString("N"));
        string temp=Path.Combine(testRoot,"Larp");
        Directory.CreateDirectory(temp);
        try{
            string game=Path.Combine(temp,"Game Folder",Program.GameName);
            Directory.CreateDirectory(Path.GetDirectoryName(game));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(game),"MicrosoftGame.config"),"<Game><TitleId>7952987a</TitleId></Game>");
            string titleData=Path.Combine(temp,"data","7952987A");
            Directory.CreateDirectory(titleData);
            File.WriteAllText(Path.Combine(titleData,"settings.ini"),"[picture]\nupscaler_mode = performance\nupscaler_mode = quality # comment\ntexture_detail = 1 level down\nupscaler_sharpening = 0.3\nexposure = +0.75\nreflex = off");
            var picture=ReadPictureSettings(Path.GetDirectoryName(game),temp);
            if(picture["upscaler_mode"]!="quality"||picture["texture_detail"]!="1 level down")return false;
            var resolved=ResolvePictureSettings(Path.GetDirectoryName(game),temp,"series-s","dlss");
            if(resolved.Resolution!="1920x1080"||resolved.Upscaler!="dlss"||resolved.Scale!="0.6666666666666666"||
                resolved.FrameMode!="off"||resolved.TextureDetail!="1 level down"||resolved.Sharpening!="0.3"||
                resolved.Exposure!="+0.75"||resolved.Reflex!="off")return false;
            if(VerifiedVersion(Stable131Size,Stable131Hash)!=Stable131Release||
                VerifiedVersion(Stable131Size-1,Stable131Hash)!=""||VerifiedVersion(Stable131Size,Rc4Hash)!=""||
                IsCandidate(Stable131Release)||!SupportsSuperUltrawide(Stable131Release))return false;
            if(VerifiedVersion(Rc4Size,Rc4Hash)!=Rc4Release||VerifiedVersion(Rc4Size-1,Rc4Hash)!=""||
                VerifiedVersion(Rc4Size,ShaderRefreshHash)!=""||!IsCandidate(Rc4Release)||
                !SupportsSuperUltrawide(Rc4Release)||!CacheNotice(Rc4Release).Contains("458"))return false;
            if(VerifiedVersion(ShaderRefreshSize,ShaderRefreshHash)!=ShaderRefreshRelease||
                VerifiedVersion(ShaderRefreshSize-1,ShaderRefreshHash)!=""||VerifiedVersion(ShaderRefreshSize,ScopedCacheStableHash)!=""||
                !IsCandidate(ShaderRefreshRelease)||!SupportsSuperUltrawide(ShaderRefreshRelease)||
                !CacheNotice(ShaderRefreshRelease).Contains("711"))return false;
            if(VerifiedVersion(ScopedCacheStableSize,ScopedCacheStableHash)!=ScopedCacheStableRelease||
                VerifiedVersion(ScopedCacheStableSize-1,ScopedCacheStableHash)!=""||IsCandidate(ScopedCacheStableRelease)||
                VerifiedVersion(ScopedCacheSize,ScopedCacheHash)!=ScopedCacheRelease||
                VerifiedVersion(PriorCandidateSize,PriorCandidateHash)!=PriorCandidateRelease||
                VerifiedVersion(ScopedCacheSize-1,ScopedCacheHash)!=""||VerifiedVersion(ScopedCacheSize,NvidiaHash)!=""||
                VerifiedVersion(NvidiaSize,NvidiaHash)!=Release||VerifiedVersion(NvidiaSize-1,NvidiaHash)!=""||
                VerifiedVersion(UltrawideNvidiaSize,ShadowFixNvidiaHash)!=ShadowFixRelease||
                VerifiedVersion(UltrawideNvidiaSize,UltrawideNvidiaHash)!=UltrawideRelease||
                VerifiedVersion(PreviousNvidiaSize,PreviousNvidiaHash)!=PreviousRelease||
                VerifiedVersion(UltrawideNvidiaSize,PreviousNvidiaHash)!=""||
                VerifiedVersion(UltrawideNvidiaSize-1,UltrawideNvidiaHash)!="")return false;
            if(!SupportsSuperUltrawide(Release)||!SupportsSuperUltrawide(ShadowFixRelease)||!SupportsSuperUltrawide(UltrawideRelease)||
                SupportsSuperUltrawide(PreviousRelease)||SupportsSuperUltrawide(""))return false;
            File.WriteAllText(Path.Combine(temp,"options.ini"),"; comment\nframe_rate = 40\nstream_budget = 2500 # MB");
            if(FrameRateFromOptions(temp)!="40")return false;
            var defaults=new LarpGraphicsOptions();
            var start=StartInfo(game,"series-s",temp,defaults,PreviousRelease);
            string bundledDlss=Path.Combine(temp,"bin","dlss");
            string detected,hash;
            if(start.Arguments!="run "+Program.Quote(game)+" --execute --console series-s --stream-budget 2500 -- -skipToIIS"||
                start.WorkingDirectory!=temp||start.EnvironmentVariables["LARP_DATA_DIR"]!=Path.Combine(temp,"data")||
                start.EnvironmentVariables["LARP_CACHE_DIR"]!=Path.Combine(temp,"cache")||
                start.EnvironmentVariables["LARP_DLSS_PATH"]!=bundledDlss||
                start.EnvironmentVariables["LARP_FRAME_RATE"]!="40"||start.EnvironmentVariables.ContainsKey("LARP_RESOLUTION")||
                start.EnvironmentVariables.ContainsKey("LARP_SHARPENING")||start.EnvironmentVariables.ContainsKey("LARP_EXPOSURE")||
                start.EnvironmentVariables.ContainsKey("LARP_REFLEX")||Inspect(temp,out detected,out hash)==""||detected!=""||hash!="")return false;
            string bin=Path.Combine(temp,"bin"),exe=Path.Combine(bin,"larp.exe");
            foreach(string folder in new[]{"D3D12","shader-replace","fsr","dlss"})Directory.CreateDirectory(Path.Combine(bin,folder));
            File.WriteAllText(exe,"not an EXE");
            if(!Inspect(temp,out detected,out hash).Contains("Windows x64")||hash!="")return false;
            File.Copy(typeof(Program).Assembly.Location,exe,true);
            if(Inspect(temp,out detected,out hash)!=""||detected!=""||hash!=VictoryUpdater.HashFile(exe))return false;
            try{ConfirmLaunchIdentity(temp,"");return false;}catch(InvalidOperationException){}
            if(ConfirmLaunchIdentity(temp,hash)!="")return false;
            using(var changed=File.Open(exe,FileMode.Append))changed.WriteByte(42);
            try{ConfirmLaunchIdentity(temp,hash);return false;}catch(InvalidOperationException){}
            string sharedDlss=Path.Combine(testRoot,"nvidia-sdk","Streamline","bin","x64");
            Directory.CreateDirectory(sharedDlss);
            File.WriteAllText(Path.Combine(sharedDlss,"nvngx_dlss.dll"),"SR fixture");
            if(DlssDirectory(temp)!=bundledDlss)return false;
            File.WriteAllText(Path.Combine(sharedDlss,"nvngx_dlssg.dll"),"FG fixture");
            var graphics=new LarpGraphicsOptions{Resolution="2560x1440",Upscaler="dlss",Scale="0.6666666666666666",
                FrameMode="mvfg:3x",TextureDetail="1 level down",FrameLimit="60",Sharpening="0.5",Exposure="+0.25",Reflex="boost"};
            start=StartInfo(game,"series-x",temp,graphics,PreviousRelease);
            if(start.EnvironmentVariables["LARP_DLSS_PATH"]!=sharedDlss||
                start.EnvironmentVariables["LARP_RESOLUTION"]!="2560x1440"||start.EnvironmentVariables["LARP_UPSCALER"]!="dlss"||
                start.EnvironmentVariables["LARP_UPSCALER_SCALE"]!="0.6666666666666666"||
                start.EnvironmentVariables["LARP_FRAME_GENERATOR"]!="mvfg"||start.EnvironmentVariables["LARP_FRAME_GENERATION"]!="3x"||
                start.EnvironmentVariables["LARP_TEXTURE_DETAIL"]!="1 level down"||start.EnvironmentVariables["LARP_FRAME_RATE"]!="60"||
                start.EnvironmentVariables["LARP_SHARPENING"]!="0.5"||start.EnvironmentVariables["LARP_EXPOSURE"]!="+0.25"||
                start.EnvironmentVariables["LARP_REFLEX"]!="boost")return false;
            graphics.Resolution=LarpGraphicsOptions.SuperUltrawide;
            if(StartInfo(game,"series-x",temp,graphics,Release).EnvironmentVariables["LARP_RESOLUTION"]!=graphics.Resolution)return false;
            if(StartInfo(game,"series-x",temp,graphics,ScopedCacheRelease).EnvironmentVariables["LARP_RESOLUTION"]!=graphics.Resolution)return false;
            if(StartInfo(game,"series-x",temp,graphics,ScopedCacheStableRelease).EnvironmentVariables["LARP_RESOLUTION"]!=graphics.Resolution)return false;
            if(StartInfo(game,"series-x",temp,graphics,UltrawideRelease).EnvironmentVariables["LARP_RESOLUTION"]!=graphics.Resolution)return false;
            try{StartInfo(game,"series-x",temp,graphics,PreviousRelease);return false;}catch(InvalidDataException){}
            try{StartInfo(game,"series-x",temp,graphics,"");return false;}catch(InvalidDataException){}
            graphics.Resolution="2560x1440";graphics.Exposure="+2.5";
            try{StartInfo(game,"series-x",temp,graphics,Release);return false;}catch(InvalidDataException){}
            graphics.Exposure="+0.25";
            graphics.Scale="";graphics.Upscaler="off";
            try{StartInfo(game,"series-x",temp,graphics,Release);return false;}catch(InvalidDataException){}
            try{StartInfo(game,"series-z",temp,defaults,Release);return false;}catch(InvalidDataException){}
            File.WriteAllText(Path.Combine(temp,"options.ini"),"frame_rate = 120");
            try{StartInfo(game,"series-x",temp,defaults,Release);return false;}catch(InvalidDataException){return true;}
        }finally{Directory.Delete(testRoot,true);}
    }
}
