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
    internal bool Matches(VictoryBinary other){
        return other!=null&&Usable&&other.Usable&&Darner==other.Darner&&VictoryUpdater.EqualHash(Hash,other.Hash);
    }
}
sealed class VictoryRelease {
    public string Tag, Url, Hash, Notes, Published;
    public long Size;
}
static class VictoryUpdater {
    internal const string Repo="https://codeberg.org/TrustNo1-Coder/Darner";
    const string ReleasesApi="https://codeberg.org/api/v1/repos/TrustNo1-Coder/Darner/releases";
    internal const string Asset="darner.exe";
    static string RecordPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"release-verification.txt"); } }
    static string TrustPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"manual-trust.txt"); } }
    static bool IsHash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-fA-F]{64}\z");}
    static bool IsTag(string s){return s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,100}\z");}
    internal static bool EqualHash(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal static string HashFile(string path){
        using(var stream=File.OpenRead(path))return HashStream(stream);
    }
    static string HashStream(Stream stream){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    internal static bool IsWin64Exe(string path){
        using(var stream=File.OpenRead(path))return ReadWin64Header(stream);
    }
    static bool ReadWin64Header(Stream stream){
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
            if(sections==0||optional<112||offset+24L+optional+40L*sections>stream.Length||(flags&2)==0||(flags&0x2000)!=0)return false;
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
            }
            if(!b.Usable){b.Error="文件不是有效的 Windows x64 EXE";return b;}
            if(EqualHash(b.Hash,Program.DarnerHash)){b.Verified=true;b.Darner=true;b.Tag=Program.DarnerRelease;return b;}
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
        public Client(){Headers[HttpRequestHeader.UserAgent]="VictoryControlCenter/4.1";Encoding=System.Text.Encoding.UTF8;}
        protected override WebRequest GetWebRequest(Uri address){
            var r=base.GetWebRequest(address);r.Timeout=30000;
            var http=r as HttpWebRequest;if(http!=null)http.ReadWriteTimeout=45000;
            return r;
        }
    }
    static void EnableTls(){ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;}
    static string Value(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";}
    static bool True(Dictionary<string,object> d,string k){object v;return d.TryGetValue(k,out v)&&v is bool&&(bool)v;}
    internal static VictoryRelease ParseRelease(string json){
        var serializer=new JavaScriptSerializer{MaxJsonLength=4*1024*1024};
        return ParseRelease(serializer.DeserializeObject(json) as Dictionary<string,object>);
    }
    static VictoryRelease ParseRelease(Dictionary<string,object> root){
        if(root==null||True(root,"draft")||True(root,"prerelease"))throw new InvalidDataException("未返回正式发布版本。");
        string tag=Value(root,"tag_name");if(!IsTag(tag))throw new InvalidDataException("无效的发布版本号。");
        object raw; if(!root.TryGetValue("assets",out raw)||!(raw is object[]))throw new InvalidDataException("此发布没有附件。");
        Dictionary<string,object> asset=null;
        foreach(object item in (object[])raw){
            var a=item as Dictionary<string,object>;if(a!=null&&Value(a,"name")==Asset){if(asset!=null)throw new InvalidDataException("发布附件存在歧义。");asset=a;}
        }
        if(asset==null)throw new InvalidDataException("正式版没有 darner.exe 附件。");
        string url=Value(asset,"browser_download_url"), expected=Repo+"/releases/download/"+Uri.EscapeDataString(tag)+"/"+Asset;
        if(!String.Equals(url,expected,StringComparison.Ordinal))throw new InvalidDataException("附件地址不属于指定的 Codeberg 发布。");
        long size;if(!Int64.TryParse(Value(asset,"size"),out size)||size<256||size>512L*1024*1024)throw new InvalidDataException("附件大小异常。");
        string digest=Value(asset,"digest"), apiHash="";
        if(digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)){apiHash=digest.Substring(7);if(!IsHash(apiHash))throw new InvalidDataException("附件 SHA-256 格式异常。");}
        string body=Value(root,"body"),bodyHash="";
        foreach(Match m in Regex.Matches(body,@"(?im)^\s*`?darner\.exe`?\s*,\s*SHA-256\s*:?[ \t]*`?([0-9a-f]{64})\b")){
            string found=m.Groups[1].Value;
            if((bodyHash!=""&&!EqualHash(bodyHash,found))||(apiHash!=""&&!EqualHash(apiHash,found)))throw new InvalidDataException("发布记录中的 SHA-256 不一致。");
            bodyHash=found;
        }
        string hash=IsHash(apiHash)?apiHash:bodyHash;
        if(!IsHash(hash))throw new InvalidDataException("发布未提供可验证 SHA-256，请手动从发布页下载。");
        return new VictoryRelease{Tag=tag,Url=url,Hash=hash.ToLowerInvariant(),Size=size,Notes=body,Published=Value(root,"published_at")};
    }
    internal static VictoryRelease Latest(){
        EnableTls();using(var c=new Client()){c.Headers[HttpRequestHeader.Accept]="application/json";return ParseRelease(c.DownloadString(ReleasesApi+"/latest"));}
    }
    internal static List<VictoryRelease> ParseHistory(string json){
        var js=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};var rows=js.DeserializeObject(json) as object[];
        if(rows==null)throw new InvalidDataException("发布列表格式无效。");
        var list=new List<VictoryRelease>();
        foreach(object item in rows){
            try{list.Add(ParseRelease(item as Dictionary<string,object>));}catch(InvalidDataException){}
        }
        return list;
    }
    internal static List<VictoryRelease> History(){
        EnableTls();using(var c=new Client()){c.Headers[HttpRequestHeader.Accept]="application/json";return ParseHistory(c.DownloadString(ReleasesApi+"?limit=20"));}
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
        if(new FileInfo(temp).Length!=r.Size)throw new InvalidDataException("文件大小不一致，更新已取消。");
        if(!EqualHash(HashFile(temp),r.Hash))throw new InvalidDataException("SHA-256 不一致，更新已取消。");
        if(!IsWin64Exe(temp))throw new InvalidDataException("下载的文件不是有效的 Windows x64 EXE。");
    }
    internal static void Install(string temp,string destination){
        if(File.Exists(destination))File.Replace(temp,destination,null);
        else File.Move(temp,destination);
    }
    internal static bool TestReleaseParsing(){
        string url=Repo+"/releases/download/v-test/"+Asset;
        string hash=Program.DarnerHash,notes="`darner.exe`, SHA-256 `"+hash+"`";
        var serializer=new JavaScriptSerializer();
        string test=serializer.Serialize(new{tag_name="v-test",draft=false,prerelease=false,body=notes,assets=new[]{new{name=Asset,size=1024,browser_download_url=url}}});
        var releases=ParseHistory("[null,42,"+test.Replace("\"draft\":false","\"draft\":true")+","+test+"]");
        if(!EqualHash(ParseRelease(test).Hash,hash)||releases.Count!=1||!EqualHash(releases[0].Hash,hash))return false;
        string conflicting=serializer.Serialize(new{tag_name="v-test",body=notes,assets=new[]{new{name=Asset,size=1024,browser_download_url=url,digest="sha256:"+Program.ExpectedHash}}});
        foreach(string bad in new[]{conflicting,test.Replace("https://codeberg.org/","https://example.com/"),test.Replace(hash,""),test.Replace("1024","100"),test.Replace("\"prerelease\":false","\"prerelease\":true")}){
            try{ParseRelease(bad);return false;}catch(InvalidDataException){}
        }
        return true;
    }
    internal static int Test(bool online){
        string root=Path.Combine(Path.GetTempPath(),"victory-launcher-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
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
                var r=Latest();string temp=Path.Combine(root,"download.tmp");DownloadVerified(r,temp);
                InstallDarner(temp,canonical,canonical,prior);
                if(!EqualHash(HashFile(canonical),r.Hash)||!Inspect(canonical).Usable||!EqualHash(HashFile(prior),original.Hash))return 16;
            }
            return 0;
        }finally{try{Directory.Delete(root,true);}catch{}}
    }
}
