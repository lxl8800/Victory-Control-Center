using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.Text;

sealed class GpuSample {
    internal string Name="";
    internal double? Util,UsedMiB,TotalMiB;
}
static class PerformanceTelemetry {
    static string NvidiaSmi(){
        foreach(var path in new[]{Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvidia-smi.exe")})
            if(File.Exists(path))return path;
        return "";
    }
    static double? Number(string text){
        double v;return Double.TryParse(text.Trim(),NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&!Double.IsNaN(v)&&!Double.IsInfinity(v)&&v>=0?v:(double?)null;
    }
    internal static List<GpuSample> Parse(string text){
        var samples=new List<GpuSample>();
        foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            var p=line.Split(',');int index;
            if(p.Length!=5||!Int32.TryParse(p[0].Trim(),out index)||index<0||String.IsNullOrWhiteSpace(p[1]))continue;
            var a=new GpuSample{Name="GPU "+index+" "+p[1].Trim(),Util=Number(p[2]),UsedMiB=Number(p[3]),TotalMiB=Number(p[4])};
            if(a.Util>100)a.Util=null;
            if(a.TotalMiB<=0)a.TotalMiB=null;
            if(a.UsedMiB.HasValue&&a.TotalMiB.HasValue&&a.UsedMiB>a.TotalMiB)a.UsedMiB=null;
            if(a.Util.HasValue||a.UsedMiB.HasValue)samples.Add(a);
        }
        return samples;
    }
    static List<GpuSample> Query(string exe){
        using(var p=new Process{StartInfo=new ProcessStartInfo(exe,"--query-gpu=index,name,utilization.gpu,memory.used,memory.total --format=csv,noheader,nounits"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}}){
            var sb=new StringBuilder();
            p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null)sb.AppendLine(e.Data);};
            p.ErrorDataReceived+=delegate{};
            if(!p.Start())return new List<GpuSample>();
            p.BeginOutputReadLine();p.BeginErrorReadLine();
            if(!p.WaitForExit(2500)){try{p.Kill();}catch{}return new List<GpuSample>();}
            p.WaitForExit();return p.ExitCode==0?Parse(sb.ToString()):new List<GpuSample>();
        }
    }
    static string Format(double? v){return v.HasValue?v.Value.ToString("0.###",CultureInfo.InvariantCulture):"";}
    static string Line(GpuSample s){return DateTime.UtcNow.ToString("o")+"\t"+s.Name.Replace('\t',' ').Replace('\n',' ').Replace('\r',' ')+"\t"+Format(s.Util)+"\t"+Format(s.UsedMiB)+"\t"+Format(s.TotalMiB);}
    internal static void Start(int pid,DateTime started,string gameLogs,string localLogs){
        try{
            string exe=NvidiaSmi();if(exe=="")return;
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    using(var p=Process.GetProcessById(pid)){
                        if(Math.Abs((p.StartTime.ToUniversalTime()-started).TotalSeconds)>2)return;
                        string path=null;int misses=0;
                        while(!p.HasExited){
                            if(path==null){
                                if(Directory.Exists(gameLogs)){
                                    var found=Directory.EnumerateFiles(gameLogs,"victory-nvidia-play-*-"+pid+".log").Where(f=>File.GetCreationTimeUtc(f)>=started.AddSeconds(-3)).OrderByDescending(f=>File.GetCreationTimeUtc(f)).FirstOrDefault();
                                    if(found!=null){Directory.CreateDirectory(localLogs);path=Path.Combine(localLogs,Path.GetFileName(found)+".vcc-telemetry.tsv");}
                                }
                                if(path==null){if(p.WaitForExit(1000))break;continue;}
                            }
                            var samples=Query(exe);
                            if(samples.Count==0){if(++misses>=3)break;}
                            else{
                                misses=0;bool first=!File.Exists(path);File.AppendAllLines(path,samples.Select(Line),Program.UTF8);if(first)LogRetention.Prune(localLogs,true,path);
                            }
                            if(p.WaitForExit(5000))break;
                        }
                        LogRetention.Prune(localLogs,true,path);
                    }
                }catch{}
            });
        }catch{}
    }
    internal static string Summarize(string log){
        try{
            string path=log+".vcc-telemetry.tsv";
            if(!File.Exists(path))path=System.IO.Path.Combine(RuntimeManager.LogDirectory,System.IO.Path.GetFileName(log)+".vcc-telemetry.tsv");
            if(!File.Exists(path))return "GPU 使用率 / 全卡显存：未记录（NVIDIA 采样仅在 VCC 启动游戏且 nvidia-smi 可用时进行）。";
            return SummarizeLines(File.ReadLines(path));
        }catch{return "GPU 采样文件无法读取。";}
    }
    internal static string SummarizeLines(IEnumerable<string> lines){
        var groups=new Dictionary<string,List<GpuSample>>(StringComparer.Ordinal);
        foreach(string line in lines){
            string[] p=line.Split('\t');DateTimeOffset t;
            if(p.Length!=5||!DateTimeOffset.TryParse(p[0],CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out t)||String.IsNullOrWhiteSpace(p[1]))continue;
            var sample=new GpuSample{Name=p[1],Util=Number(p[2]),UsedMiB=Number(p[3]),TotalMiB=Number(p[4])};
            if(sample.Util>100)sample.Util=null;
            if(sample.TotalMiB<=0)sample.TotalMiB=null;
            if(sample.UsedMiB.HasValue&&sample.TotalMiB.HasValue&&sample.UsedMiB>sample.TotalMiB)sample.UsedMiB=null;
            if(!sample.Util.HasValue&&!sample.UsedMiB.HasValue)continue;
            List<GpuSample> list;if(!groups.TryGetValue(sample.Name,out list)){list=new List<GpuSample>();groups.Add(sample.Name,list);}list.Add(sample);
        }
        if(groups.Count==0)return "GPU 采样文件无有效数据。";
        var output=new List<string>{"NVIDIA 全卡采样（含其他程序，约每 5 秒；峰值为采样峰值）"};
        foreach(var group in groups){
            var u=group.Value.Where(x=>x.Util.HasValue).Select(x=>x.Util.Value).ToArray();
            var m=group.Value.Where(x=>x.UsedMiB.HasValue).OrderByDescending(x=>x.UsedMiB.Value).FirstOrDefault();
            output.Add(group.Key+" · "+group.Value.Count+" 条\nGPU 使用率："+(u.Length==0?"未记录":"平均 "+u.Average().ToString("0.0")+"% / 峰值 "+u.Max().ToString("0.0")+"%")+"；全卡显存峰值："+(m==null?"未记录":(m.UsedMiB.Value/1024).ToString("0.00")+" GiB"+(m.TotalMiB.HasValue?" / "+(m.TotalMiB.Value/1024).ToString("0.00")+" GiB ("+(100*m.UsedMiB.Value/m.TotalMiB.Value).ToString("0.0")+"%)":"")));
        }
        return String.Join("\n",output.ToArray());
    }
    internal static bool Test(){
        var rows=Parse("0, NVIDIA GeForce RTX 4070 Laptop GPU, 72, 6144, 8192\n1, NVIDIA Other, N/A, 1024, 4096\nbad");
        if(rows.Count!=2||rows[0].Util!=72||rows[1].Util.HasValue||rows[0].UsedMiB!=6144)return false;
        string s=SummarizeLines(rows.Select(Line));
        return s.Contains("72.0%")&&s.Contains("75.0%")&&s.Contains("GPU 1")&&s.Contains("未记录");
    }
}
