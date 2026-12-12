using System;
using System.IO;
using System.Net;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class VictoryBinary {
    public bool Usable, Verified, UserTrusted, Darner;
    public string Hash="", Tag="", Error="";
    internal bool CanRun { get { return Usable&&(Verified||UserTrusted); } }
    internal bool UsesDarnerRun {get{return CanRun&&Darner&&DarnerOptions.VerifiedRunVersion(Hash)!="";}}
    internal bool HasDarnerOptions { get { return CanRun&&Darner&&(VictoryUpdater.EqualHash(Hash,DarnerOptions.Hash)||UsesDarnerSettingsV3||UsesDarnerRun); } }
    internal bool UsesDarnerSettingsV3 { get { return CanRun&&Darner&&VictoryUpdater.EqualHash(Hash,DarnerOptions.SettingsV3Hash); } }
    internal bool Matches(VictoryBinary other){
        return other!=null&&Usable&&other.Usable&&Darner==other.Darner&&VictoryUpdater.EqualHash(Hash,other.Hash);
    }
}
sealed class VictoryRelease {
    public string Tag, Url, Page, Hash, Notes, Published;
    public long Size;
    internal bool CanDownload { get { return !String.IsNullOrEmpty(Url); } }
}
static class VictoryUpdater {
    internal const string Repo="https://git.gtahub.st/TrustNo1/Darner";
    internal const string Releases=Repo+"/releases/";
    const string PreviousRepo="https://codefloe.com/TrustNo1/Darner";
    const string CodebergRepo="https://codeberg.org/TrustNo1-Coder/Darner";
    static string SourcePath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"darner-release-source.txt"); } }
    internal static string NormalizeSource(string input){
        Uri uri;
        var match=Regex.Match((input??"").Trim(),@"\Ahttps://(git\.gtahub\.st|codefloe\.com|codeberg\.org|github\.com)/([a-z0-9_][a-z0-9_.-]{0,99})/([a-z0-9_][a-z0-9_.-]{0,99})(?:/releases(?:/latest)?)?/?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!match.Success||!Uri.TryCreate(match.Value,UriKind.Absolute,out uri))throw new InvalidDataException("请输入 GTA HUB、CodeFloe、Codeberg 或 GitHub 的 HTTPS 仓库或发布页地址，例如：\n"+Repo+"/");
        string name=match.Groups[3].Value;
        if(name.EndsWith(".git",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
        string source="https://"+uri.Host+"/"+match.Groups[2].Value+"/"+name;
        return String.Equals(source,Repo,StringComparison.OrdinalIgnoreCase)?Repo:source;
    }
    internal static string ReleasesEndpoint(string source){
        var repository=new Uri(NormalizeSource(source));
        return (repository.Host=="github.com"?"https://api.github.com/repos":repository.GetLeftPart(UriPartial.Authority)+"/api/v1/repos")+repository.AbsolutePath+"/releases";
    }
    internal static string LoadSource(){
        try{if(File.Exists(SourcePath)){
            string source=NormalizeSource(File.ReadAllText(SourcePath));
            if(!String.Equals(source,PreviousRepo,StringComparison.OrdinalIgnoreCase)&&!String.Equals(source,CodebergRepo,StringComparison.OrdinalIgnoreCase))return source;
        }}catch{}
        return Repo;
    }
    internal static void SaveSource(string source){
        source=NormalizeSource(source);
        string path=SourcePath,temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        try{File.WriteAllText(temp,source,Program.UTF8);Install(temp,path);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal const string Asset="darner.exe";
    static string RecordPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"release-verification.txt"); } }
    static string TrustPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"manual-trust.txt"); } }
    static bool IsHash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-fA-F]{64}\z");}
    static bool IsTag(string s){return s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,100}\z");}
    internal static bool EqualHash(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal static string HashFile(string path){
        using(var stream=File.OpenRead(path))return HashStream(stream);
    }
    internal static string HashStream(Stream stream){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    internal static bool IsWin64Exe(string path){
        using(var stream=File.OpenRead(path))return ReadWin64Header(stream,false);
    }
    internal static bool TryReadWin64Identity(string path,bool dll,out long size,out string hash){
        hash="";
        using(var stream=File.OpenRead(path)){
            size=stream.Length;
            if(!ReadWin64Header(stream,dll))return false;
            stream.Position=0;
            hash=HashStream(stream);
            return true;
        }
    }
    static bool ReadWin64Header(Stream stream,bool dll=false){
        using(var reader=new BinaryReader(stream,Program.UTF8,true)){
            if(stream.Length<256||reader.ReadUInt16()!=0x5A4D)return false;
            stream.Position=0x3c;
            int offset=reader.ReadInt32();
            if(offset<64||offset>stream.Length-26)return false;
            stream.Position=offset;
            if(reader.ReadUInt32()!=0x00004550||reader.ReadUInt16()!=0x8664)return false;
            ushort sections=reader.ReadUInt16();
            stream.Position=offset+20;
            ushort optional=reader.ReadUInt16(),flags=reader.ReadUInt16();
            if(sections==0||optional<112||offset+24L+optional+40L*sections>stream.Length||(flags&2)==0||((flags&0x2000)!=0)!=dll)return false;
            return reader.ReadUInt16()==0x20b;
        }
    }
    internal static VictoryBinary Inspect(string path){
        var b=new VictoryBinary{Darner=String.Equals(Path.GetFileName(path),Asset,StringComparison.OrdinalIgnoreCase)};
        try{
            if(!File.Exists(path)){b.Error="未找到 darner.exe 或旧版 victory.exe";return b;}
            using(var stream=File.OpenRead(path)){
                b.Usable=ReadWin64Header(stream);
                stream.Position=0;
                b.Hash=HashStream(stream);
                string runVersion=DarnerOptions.VerifiedRunVersion(b.Hash,stream.Length);
                if(b.Usable&&runVersion!=""){
                    b.Verified=true;b.Darner=true;b.Tag=runVersion;return b;
                }
                if(b.Usable&&stream.Length==DarnerOptions.SettingsV3Size&&EqualHash(b.Hash,DarnerOptions.SettingsV3Hash)){
                    b.Verified=true;b.Darner=true;b.Tag=DarnerOptions.SettingsV3Release;return b;
                }
            }
            if(!b.Usable){b.Error="文件不是有效的 Windows x64 EXE";return b;}
            if(EqualHash(b.Hash,Program.DarnerHash)){b.Verified=true;b.Darner=true;b.Tag=Program.DarnerRelease;return b;}
            if(EqualHash(b.Hash,Program.CurrentDarnerHash)){b.Verified=true;b.Darner=true;b.Tag=Program.CurrentDarnerRelease;return b;}
            if(EqualHash(b.Hash,DarnerOptions.Hash)){b.Verified=true;b.Darner=true;b.Tag=DarnerOptions.Release;return b;}
            if(EqualHash(b.Hash,Program.ExpectedHash)){b.Verified=true;b.Darner=false;b.Tag=Program.Release;return b;}
            try {
                if(File.Exists(RecordPath)){
                    foreach(string line in File.ReadAllLines(RecordPath)){
                        string[] p=line.Split('\t');
                        if(ValidRecord(p)&&EqualHash(b.Hash,p[1])){b.Verified=true;b.Darner=p.Length==3;b.Tag=p[0];return b;}
                    }
                }
                if(File.Exists(TrustPath)){
                    string[] p=File.ReadAllText(TrustPath).Trim().Split('\t');
                    b.UserTrusted=EqualHash(b.Hash,p[0]);
                    if(b.UserTrusted&&p.Length==2)b.Darner=p[1]=="darner";
                }
            }catch{}
        }catch(Exception e){b.Usable=false;b.Error=e.Message;}
        return b;
    }
    static bool ValidRecord(string[] p){return (p.Length==2||p.Length==3&&p[2]=="darner")&&IsTag(p[0])&&IsHash(p[1]);}
    internal static void TrustManual(string hash,bool darner){
        if(!IsHash(hash))throw new InvalidDataException("无效的文件哈希。");
        Directory.CreateDirectory(Path.GetDirectoryName(TrustPath));File.WriteAllText(TrustPath,hash+"\t"+(darner?"darner":"victory"),Program.UTF8);
    }
    internal static void Remember(VictoryRelease r){
        if(!IsTag(r.Tag)||!IsHash(r.Hash))throw new InvalidDataException("无效的发布版本记录。");
        var records=new List<string>();records.Add(r.Tag+"\t"+r.Hash.ToLowerInvariant()+"\tdarner");
        if(File.Exists(RecordPath))foreach(string line in File.ReadAllLines(RecordPath)){
            string[] p=line.Split('\t');if(ValidRecord(p)&&!EqualHash(p[1],r.Hash)&&records.Count<20)records.Add(line);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(RecordPath));
        string temp=RecordPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllLines(temp,records.ToArray(),Program.UTF8);if(File.Exists(RecordPath))File.Replace(temp,RecordPath,null);else File.Move(temp,RecordPath);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    sealed class Client:WebClient {
        readonly bool metadata;
        public Client(bool metadata=false){this.metadata=metadata;Headers[HttpRequestHeader.UserAgent]="VictoryControlCenter/4.1";Encoding=System.Text.Encoding.UTF8;}
        protected override WebRequest GetWebRequest(Uri address){
            var r=base.GetWebRequest(address);r.Timeout=30000;
            var http=r as HttpWebRequest;if(http!=null){http.ReadWriteTimeout=45000;if(metadata)http.AllowAutoRedirect=false;}
            return r;
        }
    }
    static void EnableTls(){ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;}
    static string Value(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";}
    static bool True(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v is bool&&(bool)v;}
    internal static VictoryRelease ParseRelease(string json,string source=Repo){
        var serializer=new JavaScriptSerializer{MaxJsonLength=4*1024*1024};
        return ParseRelease(serializer.DeserializeObject(json) as Dictionary<string,object>,NormalizeSource(source));
    }
    static VictoryRelease ParseRelease(Dictionary<string,object> root,string source){
        if(root==null||True(root,"draft")||True(root,"prerelease"))throw new InvalidDataException("未返回正式发布版本。");
        string tag=Value(root,"tag_name");if(!IsTag(tag))throw new InvalidDataException("无效的发布版本号。");
        object raw;root.TryGetValue("assets",out raw);
        if(raw!=null&&!(raw is object[]))throw new InvalidDataException("发布附件列表格式无效。");
        Dictionary<string,object> asset=null;
        foreach(object item in (raw as object[]??new object[0])){
            var a=item as Dictionary<string,object>;if(a!=null&&Value(a,"name")==Asset){if(asset!=null)throw new InvalidDataException("发布附件存在歧义。");asset=a;}
        }
        string tagPath=Uri.EscapeDataString(tag),url="",apiHash="";
        long size=0;
        if(asset!=null){
            url=Value(asset,"browser_download_url");
            if(!String.Equals(url,source+"/releases/download/"+tagPath+"/"+Asset,StringComparison.Ordinal))throw new InvalidDataException("附件地址不属于所选仓库的发布。");
            if(!Int64.TryParse(Value(asset,"size"),out size)||size<256||size>512L*1024*1024)throw new InvalidDataException("附件大小异常。");
            string digest=Value(asset,"digest");
            if(digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)){apiHash=digest.Substring(7);if(!IsHash(apiHash))throw new InvalidDataException("附件 SHA-256 格式异常。");}
        }
        string body=Value(root,"body"),bodyHash="";
        foreach(Match m in Regex.Matches(body,@"(?im)^[ \t]*(?:`?darner\.exe`?[ \t]*,[ \t]*SHA-256[ \t]*:?|SHA-?256[ \t]+of[ \t]+`?darner\.exe`?[ \t]*:)[ \t]*`?([0-9a-f]{64})\b")){
            string found=m.Groups[1].Value;
            if((bodyHash!=""&&!EqualHash(bodyHash,found))||(apiHash!=""&&!EqualHash(apiHash,found)))throw new InvalidDataException("发布记录中的 SHA-256 不一致。");
            bodyHash=found;
        }
        string hash=IsHash(apiHash)?apiHash:bodyHash;
        if(!IsHash(hash))throw new InvalidDataException("发布未提供可验证 SHA-256，请手动从发布页下载。");
        return new VictoryRelease{Tag=tag,Url=url,Page=source+"/releases/tag/"+tagPath,Hash=hash.ToLowerInvariant(),Size=size,Notes=body,Published=Value(root,"published_at")};
    }
    static string ReadReleases(string source,string suffix){
        EnableTls();using(var c=new Client(true)){c.Headers[HttpRequestHeader.Accept]="application/json";return c.DownloadString(ReleasesEndpoint(source)+suffix);}
    }
    internal static VictoryRelease Latest(string source=Repo){return ParseRelease(ReadReleases(source,"/latest"),source);}
    internal static List<VictoryRelease> ParseHistory(string json,string source=Repo){
        source=NormalizeSource(source);
        var js=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};var rows=js.DeserializeObject(json) as object[];
        if(rows==null)throw new InvalidDataException("发布列表格式无效。");
        var list=new List<VictoryRelease>();
        foreach(object item in rows){
            try{list.Add(ParseRelease(item as Dictionary<string,object>,source));}catch(InvalidDataException){}
        }
        return list;
    }
    internal static List<VictoryRelease> History(string source=Repo){
        source=NormalizeSource(source);
        return ParseHistory(ReadReleases(source,new Uri(source).Host=="github.com"?"?per_page=20":"?limit=20"),source);
    }
    internal static string RollbackPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"state","rollback","victory.exe");}}
    static void InstallWithRollback(string temp,string destination,string backup){
        if(File.Exists(destination)&&IsWin64Exe(destination)){
            Directory.CreateDirectory(Path.GetDirectoryName(backup));File.Replace(temp,destination,backup);
        }else Install(temp,destination);
    }
    internal static void InstallDarner(string stage,string active,string destination,string backup){
        if(RuntimeManager.SamePath(active,destination)){InstallWithRollback(stage,destination,backup);return;}
        // The legacy file remains runnable if interrupted between the rename and replacement.
        File.Move(active,destination);
        try{InstallWithRollback(stage,destination,backup);}
        catch{
            if(File.Exists(stage)&&File.Exists(destination)&&!File.Exists(active))File.Move(destination,active);
            throw;
        }
    }
    internal static void RestorePrevious(string destination,string backup,string expected){
        var b=Inspect(backup);
        if(!b.Usable||!EqualHash(b.Hash,expected))throw new InvalidDataException("回退文件已变化或无法使用。");
        string temp=destination+"."+Guid.NewGuid().ToString("N")+".rollback";
        try{File.Copy(backup,temp);if(!EqualHash(HashFile(temp),expected))throw new InvalidDataException("回退文件校验失败。");InstallWithRollback(temp,destination,backup);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static void DownloadVerified(VictoryRelease r,string temp,Action<long,long> report=null,Func<bool> cancelled=null){
        DownloadVerifiedBinary(r,temp,false,report,cancelled);
    }
    internal static void DownloadVerifiedBinary(VictoryRelease r,string temp,bool dll,Action<long,long> report=null,Func<bool> cancelled=null){
        string kind=dll?"DLL":"EXE";
        if(!r.CanDownload)throw new InvalidDataException("上游未提供 "+kind+" 附件，请查看官方发布页的下载说明。");
        EnableTls();
        using(var c=new Client())using(var input=c.OpenRead(r.Url))using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            byte[] buffer=new byte[65536];long done=0;int count,last=-1;
            while(true){
                if(cancelled!=null&&cancelled())throw new OperationCanceledException("下载已取消。");
                count=input.Read(buffer,0,buffer.Length);if(count==0)break;
                done+=count;if(done>r.Size)throw new InvalidDataException("下载大小超出发布记录。");
                output.Write(buffer,0,count);int percent=(int)(done*100/r.Size);
                if(report!=null&&percent!=last){last=percent;report(done,r.Size);}
            }
        }
        if(cancelled!=null&&cancelled())throw new OperationCanceledException("下载已取消。");
        long size;
        string hash;
        bool valid=TryReadWin64Identity(temp,dll,out size,out hash);
        if(size!=r.Size)throw new InvalidDataException("文件大小不一致，更新已取消。");
        if(!valid)throw new InvalidDataException("下载的文件不是有效的 Windows x64 "+kind+"。");
        if(!EqualHash(hash,r.Hash))throw new InvalidDataException("SHA-256 不一致，更新已取消。");
    }
    internal static void Install(string temp,string destination){
        if(File.Exists(destination))File.Replace(temp,destination,null);
        else File.Move(temp,destination);
    }
    internal static bool TestReleaseParsing(){
        const string old=CodebergRepo;
        if(NormalizeSource("  "+Repo+"/  ")!=Repo||NormalizeSource(Releases)!=Repo||NormalizeSource(old+"/releases/latest")!=old||
           ReleasesEndpoint(Repo)!="https://git.gtahub.st/api/v1/repos/TrustNo1/Darner/releases"||
           ReleasesEndpoint(PreviousRepo)!="https://codefloe.com/api/v1/repos/TrustNo1/Darner/releases"||
           ReleasesEndpoint(old)!="https://codeberg.org/api/v1/repos/TrustNo1-Coder/Darner/releases"||
           ReleasesEndpoint("https://github.com/user/Darner.git")!="https://api.github.com/repos/user/Darner/releases")return false;
        foreach(string invalid in new[]{"https://git.gtahub.st.evil.example/TrustNo1/Darner","http://codefloe.com/TrustNo1/Darner","https://codefloe.com.evil.example/TrustNo1/Darner","https://codefloe.com:443/TrustNo1/Darner","https://user@codefloe.com/TrustNo1/Darner","https://codefloe.com/TrustNo1/%2e%2e","https://codefloe.com/TrustNo1/Darner?x=1"}){
            try{NormalizeSource(invalid);return false;}catch(InvalidDataException){}
        }
        string url=Repo+"/releases/download/v-test/"+Asset;
        string hash=Program.DarnerHash,notes="`darner.exe`, SHA-256 `"+hash+"`";
        var serializer=new JavaScriptSerializer();
        string test=serializer.Serialize(new{tag_name="v-test",draft=false,prerelease=false,body=notes,assets=new[]{new{name=Asset,size=1024,browser_download_url=url}}});
        string updated=serializer.Serialize(new{tag_name="v-test",body="sha256 of darner.exe: "+hash,assets=new[]{new{name=Asset,size=1024,browser_download_url=url}}});
        var updatedRelease=ParseRelease(updated);
        if(!updatedRelease.CanDownload||!EqualHash(updatedRelease.Hash,hash))return false;
        var releases=ParseHistory("[null,42,"+test.Replace("\"draft\":false","\"draft\":true")+","+test+"]");
        if(!ParseRelease(test).CanDownload||releases.Count!=1||!EqualHash(releases[0].Hash,hash))return false;
        string manual=serializer.Serialize(new{tag_name="v-test",draft=false,prerelease=false,body=notes,assets=new object[0]});
        string omitted=serializer.Serialize(new{tag_name="v-test",body=notes});
        var manualReleases=ParseHistory("["+manual+","+omitted+"]");
        if(manualReleases.Count!=2||manualReleases.Exists(r=>r.CanDownload||r.Page!=Repo+"/releases/tag/v-test"||!EqualHash(r.Hash,hash)))return false;
        try{DownloadVerified(manualReleases[0],null);return false;}catch(InvalidDataException){}
        if(ParseRelease(test.Replace(Repo,old),old).Page!=old+"/releases/tag/v-test")return false;
        try{ParseRelease(test,old);return false;}catch(InvalidDataException){}
        string conflicting=serializer.Serialize(new{tag_name="v-test",body=notes,assets=new[]{new{name=Asset,size=1024,browser_download_url=url,digest="sha256:"+Program.ExpectedHash}}});
        foreach(string bad in new[]{conflicting,test.Replace(Repo,"https://example.com/Darner"),test.Replace(hash,""),manual.Replace(hash,""),test.Replace("1024","100"),test.Replace("\"prerelease\":false","\"prerelease\":true")}){
            try{ParseRelease(bad);return false;}catch(InvalidDataException){}
        }
        return true;
    }
    internal static int Test(bool online){
        string root=Path.Combine(Path.GetTempPath(),"victory-launcher-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            string previousState=Program.TestState;
            try{
                Program.TestState=Path.Combine(root,"source-state");
                const string moved="https://github.com/example/Darner";
                if(LoadSource()!=Repo)return 25;
                SaveSource(moved+"/releases/latest");if(LoadSource()!=moved)return 26;
                SaveSource(Repo+"/");if(LoadSource()!=Repo)return 27;
                SaveSource(PreviousRepo+"/releases");if(LoadSource()!=Repo)return 28;
                SaveSource(CodebergRepo+"/releases/latest");if(LoadSource()!=Repo)return 29;
            }finally{Program.TestState=previousState;}
            var original=Inspect(Program.Exe);if(!original.Usable)return 11;
            string copy=Path.Combine(root,"manual.exe");File.Copy(Program.Exe,copy);
            using(var f=File.Open(copy,FileMode.Append))f.WriteByte(0x42);
            var manual=Inspect(copy);if(!manual.Usable||manual.Verified||EqualHash(manual.Hash,original.Hash))return 12;
            string invalid=Path.Combine(root,"invalid.exe");File.WriteAllText(invalid,"not executable");if(Inspect(invalid).Usable)return 13;
            string prior=Path.Combine(root,"state","victory.exe"),stage=Path.Combine(root,"stage.exe");File.Copy(Program.Exe,stage);InstallWithRollback(stage,copy,prior);
            if(!EqualHash(HashFile(prior),manual.Hash)||!EqualHash(HashFile(copy),original.Hash))return 17;
            RestorePrevious(copy,prior,manual.Hash);if(!EqualHash(HashFile(copy),manual.Hash)||!EqualHash(HashFile(prior),original.Hash))return 18;
            string canonical=Path.Combine(root,Asset);
            File.Copy(Program.Exe,stage);
            try{InstallDarner(stage,copy,canonical,Path.Combine(invalid,"rollback.exe"));return 22;}catch(IOException){}
            if(File.Exists(canonical)||!EqualHash(HashFile(copy),manual.Hash)||!EqualHash(HashFile(stage),original.Hash))return 23;
            InstallDarner(stage,copy,canonical,prior);
            if(File.Exists(copy)||!EqualHash(HashFile(canonical),original.Hash)||!EqualHash(HashFile(prior),manual.Hash))return 24;
            if(online){
                var r=Latest(Repo+"/releases/");
                string report=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"update-test-online.txt");
                if(!r.CanDownload){File.WriteAllText(report,r.Tag+"：官方未上传 EXE，已验证版本和 SHA-256，跳过隔离下载。",Program.UTF8);return 0;}
                string temp=Path.Combine(root,"download.tmp");DownloadVerified(r,temp);
                InstallDarner(temp,canonical,canonical,prior);
                if(!EqualHash(HashFile(canonical),r.Hash)||!Inspect(canonical).Usable||!EqualHash(HashFile(prior),original.Hash))return 16;
                File.WriteAllText(report,r.Tag+"：隔离下载、校验及替换通过。",Program.UTF8);
            }
            return 0;
        }finally{try{Directory.Delete(root,true);}catch{}}
    }
}
