using System;
using System.IO;
using System.Net;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class VictoryBinary {
    public bool Usable, Verified, UserTrusted;
    public string Hash="", Tag="", Error="";
}
sealed class VictoryRelease {
    public string Tag, Url, Hash, Notes, Published;
    public long Size;
}
static class VictoryUpdater {
    internal const string Repo="https://github.com/trustno1-coder/VIctory-NVIDIA";
    internal const string LatestApi="https://api.github.com/repos/trustno1-coder/VIctory-NVIDIA/releases/latest";
    static string RecordPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"release-verification.txt"); } }
    static string TrustPath { get { return Path.Combine(Path.GetDirectoryName(Program.ShellPath),"manual-trust.txt"); } }
    static bool IsHash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-fA-F]{64}\z");}
    static bool IsTag(string s){return s!=null&&Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,100}\z");}
    internal static bool EqualHash(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal static string HashFile(string path){
        using(var s=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    internal static bool IsWin64Exe(string path){
        using(var fs=File.OpenRead(path))using(var r=new BinaryReader(fs)){
            if(fs.Length<256||r.ReadUInt16()!=0x5A4D)return false;
            fs.Position=0x3c;int offset=r.ReadInt32();
            if(offset<64||offset>fs.Length-26)return false;
            fs.Position=offset;
            if(r.ReadUInt32()!=0x00004550||r.ReadUInt16()!=0x8664)return false;
            ushort sections=r.ReadUInt16();fs.Position=offset+20;ushort optional=r.ReadUInt16(), flags=r.ReadUInt16();
            if(sections==0||optional<112||offset+24L+optional+40L*sections>fs.Length||(flags&2)==0||(flags&0x2000)!=0)return false;
            return r.ReadUInt16()==0x20b;
        }
    }
    internal static VictoryBinary Inspect(string path){
        var b=new VictoryBinary();
        try{
            if(!File.Exists(path)){b.Error="未找到 victory.exe";return b;}
            b.Hash=HashFile(path);
            if(!IsWin64Exe(path)){b.Error="文件不是有效的 Windows x64 EXE";return b;}
            b.Usable=true;
            if(EqualHash(b.Hash,Program.ExpectedHash)){b.Verified=true;b.Tag=Program.Release;return b;}
            try {
                if(File.Exists(RecordPath)){
                    foreach(string line in File.ReadAllLines(RecordPath)){
                        string[] p=line.Split('\t');
                        if(p.Length==2&&IsTag(p[0])&&IsHash(p[1])&&EqualHash(b.Hash,p[1])){b.Verified=true;b.Tag=p[0];return b;}
                    }
                }
                if(File.Exists(TrustPath))b.UserTrusted=EqualHash(b.Hash,File.ReadAllText(TrustPath).Trim());
            }catch{}
        }catch(Exception e){b.Usable=false;b.Error=e.Message;}
        return b;
    }
    internal static void TrustManual(string hash){
        if(!IsHash(hash))throw new InvalidDataException("无效的文件哈希。");
        Directory.CreateDirectory(Path.GetDirectoryName(TrustPath)); File.WriteAllText(TrustPath,hash,Program.UTF8);
    }
    internal static void Remember(VictoryRelease r){
        if(!IsTag(r.Tag)||!IsHash(r.Hash))throw new InvalidDataException("无效的发布版本记录。");
        var records=new List<string>();records.Add(r.Tag+"\t"+r.Hash.ToLowerInvariant());
        if(File.Exists(RecordPath))foreach(string line in File.ReadAllLines(RecordPath)){
            string[] p=line.Split('\t');if(p.Length==2&&IsTag(p[0])&&IsHash(p[1])&&!EqualHash(p[1],r.Hash)&&records.Count<20)records.Add(line);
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
        var root=serializer.DeserializeObject(json) as Dictionary<string,object>;
        if(root==null||True(root,"draft")||True(root,"prerelease"))throw new InvalidDataException("未返回正式发布版本。");
        string tag=Value(root,"tag_name");if(!IsTag(tag))throw new InvalidDataException("无效的发布版本号。");
        object raw; if(!root.TryGetValue("assets",out raw)||!(raw is object[]))throw new InvalidDataException("此发布没有附件。");
        Dictionary<string,object> asset=null;
        foreach(object item in (object[])raw){
            var a=item as Dictionary<string,object>;if(a!=null&&Value(a,"name")=="victory.exe"){if(asset!=null)throw new InvalidDataException("发布附件存在歧义。");asset=a;}
        }
        if(asset==null)throw new InvalidDataException("最新正式版没有 victory.exe 附件。");
        string url=Value(asset,"browser_download_url"), expected=Repo+"/releases/download/"+Uri.EscapeDataString(tag)+"/victory.exe";
        if(!String.Equals(url,expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("附件地址不属于指定的 GitHub 发布。");
        long size;if(!Int64.TryParse(Value(asset,"size"),out size)||size<256||size>512L*1024*1024)throw new InvalidDataException("附件大小异常。");
        string digest=Value(asset,"digest"), apiHash="";
        if(digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)){apiHash=digest.Substring(7);if(!IsHash(apiHash))throw new InvalidDataException("GitHub SHA-256 格式异常。");}
        var m=Regex.Match(Value(root,"body"),@"SHA[- ]?256\s+of\s+victory\.exe\s*:\s*[\x60\s]*([0-9a-fA-F]{64})\b",RegexOptions.IgnoreCase);
        string bodyHash=m.Success?m.Groups[1].Value:"";
        if(IsHash(apiHash)&&IsHash(bodyHash)&&!EqualHash(apiHash,bodyHash))throw new InvalidDataException("GitHub 附件与发布说明的 SHA-256 不一致。");
        string hash=IsHash(apiHash)?apiHash:bodyHash;
        if(!IsHash(hash))throw new InvalidDataException("发布未提供可验证 SHA-256，请手动从发布页下载。");
        return new VictoryRelease{Tag=tag,Url=url,Hash=hash.ToLowerInvariant(),Size=size,Notes=Value(root,"body"),Published=Value(root,"published_at")};
    }
    internal static VictoryRelease Latest(){
        EnableTls();using(var c=new Client()){c.Headers[HttpRequestHeader.Accept]="application/vnd.github+json";return ParseRelease(c.DownloadString(LatestApi));}
    }
    internal static List<VictoryRelease> ParseHistory(string json){
        var js=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};var rows=js.DeserializeObject(json) as object[];
        if(rows==null)throw new InvalidDataException("发布列表格式无效。");
        var list=new List<VictoryRelease>();foreach(object item in rows){try{list.Add(ParseRelease(js.Serialize(item)));}catch(InvalidDataException){}}
        return list;
    }
    internal static List<VictoryRelease> History(){
        EnableTls();using(var c=new Client()){c.Headers[HttpRequestHeader.Accept]="application/vnd.github+json";return ParseHistory(c.DownloadString(LatestApi.Replace("/latest","")+"?per_page=20"));}
    }
    internal static string RollbackPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"state","rollback","victory.exe");}}
    internal static void InstallWithRollback(string temp,string destination,string backup){
        if(File.Exists(destination)&&Inspect(destination).Usable){
            Directory.CreateDirectory(Path.GetDirectoryName(backup));File.Replace(temp,destination,backup);
        }else Install(temp,destination);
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
    internal static int Test(bool online){
        string root=Path.Combine(Path.GetTempPath(),"victory-launcher-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            var original=Inspect(Program.Exe);if(!original.Usable)return 11;
            string copy=Path.Combine(root,"manual.exe");File.Copy(Program.Exe,copy);
            using(var f=File.Open(copy,FileMode.Append))f.WriteByte(0x42);
            var manual=Inspect(copy);if(!manual.Usable||manual.Verified||EqualHash(manual.Hash,original.Hash))return 12;
            string invalid=Path.Combine(root,"invalid.exe");File.WriteAllText(invalid,"not executable");if(Inspect(invalid).Usable)return 13;
            var test=new JavaScriptSerializer().Serialize(new{tag_name="v-test",draft=false,prerelease=false,body="",assets=new[]{new{name="victory.exe",size=1024,digest="sha256:"+Program.ExpectedHash,browser_download_url=Repo+"/releases/download/v-test/victory.exe"}}});
            if(ParseRelease(test).Tag!="v-test"||ParseHistory("["+test+"]").Count!=1)return 14;
            string prior=Path.Combine(root,"state","victory.exe"),stage=Path.Combine(root,"stage.exe");File.Copy(Program.Exe,stage);InstallWithRollback(stage,copy,prior);
            if(!EqualHash(HashFile(prior),manual.Hash)||!EqualHash(HashFile(copy),original.Hash))return 17;
            RestorePrevious(copy,prior,manual.Hash);if(!EqualHash(HashFile(copy),manual.Hash)||!EqualHash(HashFile(prior),original.Hash))return 18;
            try{ParseRelease(test.Replace("https://github.com/","https://example.com/"));return 15;}catch(InvalidDataException){}
            if(online){
                var r=Latest();string temp=Path.Combine(root,"download.tmp");DownloadVerified(r,temp);
                Install(temp,copy);if(!EqualHash(HashFile(copy),r.Hash)||!Inspect(copy).Usable)return 16;
            }
            return 0;
        }finally{try{Directory.Delete(root,true);}catch{}}
    }
}
