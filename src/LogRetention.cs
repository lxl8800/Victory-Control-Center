using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class LogRetention {
    internal const int Limit=10;
    static readonly Regex Task=new Regex(@"\Atask-\d{8}-\d{6}-\d{3}-[a-f0-9]{6}\.log\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Telemetry=new Regex(@"\A(?:darner|victory-nvidia)-play-\d{8}-\d{6}-\d+\.log\.vcc-telemetry\.tsv\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static void Prune(string directory,bool telemetry,string current=null){
        try{
            if(!Directory.Exists(directory)||(File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)return;
            var pattern=telemetry?Telemetry:Task;
            var files=Directory.EnumerateFiles(directory,"*",SearchOption.TopDirectoryOnly).Select(p=>new FileInfo(p))
                .Where(f=>pattern.IsMatch(f.Name)&&(f.Attributes&FileAttributes.ReparsePoint)==0)
                .OrderByDescending(f=>String.Equals(f.FullName,current,StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(f=>f.LastWriteTimeUtc).ThenByDescending(f=>f.Name,StringComparer.Ordinal).ToArray();
            foreach(var f in files.Skip(Limit)){
                try{
                    if(String.Equals(f.FullName,current,StringComparison.OrdinalIgnoreCase))continue;
                    using(var check=new FileStream(f.FullName,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
                    f.Delete();
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch{}
    }
    internal static bool Test(){
        string dir=Path.Combine(Path.GetTempPath(),"VCC-retention-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            DateTime now=DateTime.UtcNow;string oldest=null,newest=null;
            for(int i=0;i<11;i++){
                string p=Path.Combine(dir,"task-20261130-080000-"+i.ToString("000")+"-abcdef.log");
                File.WriteAllText(p,"test");File.SetLastWriteTimeUtc(p,now.AddMinutes(i-20));
                if(i==0)oldest=p;if(i==10)newest=p;
                p=Path.Combine(dir,"victory-nvidia-play-20261130-080000-"+(100+i)+".log.vcc-telemetry.tsv");
                File.WriteAllText(p,"test");File.SetLastWriteTimeUtc(p,now.AddMinutes(i-20));
            }
            string foreign=Path.Combine(dir,"victory-nvidia-play-20261130-080000-100.log");File.WriteAllText(foreign,"keep");
            Prune(dir,false,newest);
            if(File.Exists(oldest)||!File.Exists(newest)||Directory.GetFiles(dir,"task-*.log").Length!=10||Directory.GetFiles(dir,"*.tsv").Length!=11||!File.Exists(foreign))return false;
            Prune(dir,true);
            return Directory.GetFiles(dir,"*.tsv").Length==10&&!File.Exists(Path.Combine(dir,"victory-nvidia-play-20261130-080000-100.log.vcc-telemetry.tsv"))&&File.Exists(foreign);
        }finally{Directory.Delete(dir,true);}
    }
}
