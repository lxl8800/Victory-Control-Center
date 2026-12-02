using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Text;

sealed class PerformanceReport {
    internal string Path="",Error="",Settings="未找到启动参数记录";
    internal int Samples,Skipped,Stalls,Pressure,OutOfMemory,Errors,VramWarnings;
    internal double? Median,Low,Average,FrameMs,MinCommitMiB;
    internal double? GpuMs,CpuMs,VramPeakMiB,VramBudgetMiB,SharedPeakMiB,DriverShownFps;
    internal int VramSamples,DriverRateSamples;
    internal long DlssOn,DlssOff,DlssShown,FsrOn,FsrOff,FsrFailed;
    internal int ExtraFrameIntervals;
    internal bool DlssRecorded,DlssLoaded,FsrLoaded,DlssFallback,DlssFgReady,DlssFgRejected,HasDlssCounters,HasFsrCounters;
    internal string RequestedType="未记录",RequestedCount="未记录",LiveRequest="",LastFgEvidence="",LastDlssEvidence="",DriverStatus="",FsrActualType="",Telemetry="未记录";
    internal string End="未确认结束";
    internal List<double> Graph=new List<double>();
    internal static string[] Logs(IEnumerable<string> directories){
        try{
            return directories.SelectMany(d=>RuntimeManager.PlayLogs(d))
                .Select(path=>new FileInfo(path)).OrderByDescending(file=>file.LastWriteTimeUtc)
                .GroupBy(file=>file.Name,StringComparer.OrdinalIgnoreCase).Take(100).Select(group=>group.First().FullName).ToArray();
        }catch{return new string[0];}
    }
    static double Num(string s){return Double.Parse(s,CultureInfo.InvariantCulture);}
    static long Count(Group g){long n;return Int64.TryParse(g.Value,NumberStyles.None,CultureInfo.InvariantCulture,out n)?n:0;}
    static double Pick(List<double> sorted,double q){return sorted[Math.Min(sorted.Count-1,(int)Math.Floor(q*sorted.Count))];}
    static double? Mean(List<double> list){return list.Count==0?(double?)null:list.Average();}
    static bool Contains(string line,string text){return line.IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0;}
    static string TypeName(string type){
        switch(type){case "dlss":return "NVIDIA DLSS";case "fsr":return "AMD FSR 3";case "fsr4":return "PC FSR / FSR 4（实验）";case "auto":return "Auto（由上游选择）";default:return type;}
    }
    static string CountName(string count){return count=="0"?"关闭":count=="未记录"?count:count+"X";}
    static string Metric(double? n,string suffix){return n.HasValue?n.Value.ToString("0.0")+suffix:"未记录";}
    static string GiB(double? n){return n.HasValue?(n.Value/1024).ToString("0.00")+" GiB":"未记录";}
    internal string DlssSummary{
        get{
            if(DlssFallback)return "日志记录 DLSS 回退到游戏自身缩放";
            if(DlssRecorded)return "已记录 DLSS 实际超分调用";
            if(DlssLoaded)return "组件已加载；未找到成功超分证据";
            return "未找到实际加载/超分证据";
        }
    }
    internal string FgSummary{
        get{
            if(ExtraFrameIntervals>0)return "DLSS 已报告额外呈现帧"+(VramWarnings>0?"；出现显存超预算警告，插帧可能不稳定":"");
            if(FsrOn>0)return FsrActualType+" 有开启呈现记录（无独立显示帧率测量）";
            if(DlssOn>0)return "DLSS 有开启呈现记录；额外帧尚未证实";
            if(HasDlssCounters||HasFsrCounters)return "采样中未记录开启呈现";
            if(DlssFgRejected)return "日志记录 DLSS 插帧未运行";
            if(DlssFgReady||FsrLoaded)return "已加载或准备插帧组件；实际呈现未证实";
            return RequestedCount=="0"?"启动请求关闭；无运行计数":"实际运行状态未记录";
        }
    }
    internal string GraphicsText(){
        string counts="启动请求："+TypeName(RequestedType)+" / "+CountName(RequestedCount);
        if(LiveRequest!="")counts+="\n最近 F1 请求："+LiveRequest+"（请求不代表生效）";
        counts+="\nDLSS 超分："+DlssSummary+"\n插帧运行："+FgSummary;
        if(HasDlssCounters)counts+="\nDLSS 计数：开启 "+DlssOn.ToString("N0")+" / 关闭 "+DlssOff.ToString("N0")+" 次呈现；驱动报告 "+DlssShown.ToString("N0")+" 帧"+(DriverStatus!=""?"；末次状态 "+DriverStatus:"");
        if(HasFsrCounters)counts+="\n"+FsrActualType+" 计数：开启 "+FsrOn.ToString("N0")+" / 关闭 "+FsrOff.ToString("N0")+" 次呈现；准备失败 "+FsrFailed.ToString("N0")+" 次";
        counts+="\n驱动报告呈现速率："+Metric(DriverShownFps," FPS")+(DriverRateSamples>0?"（"+DriverRateSamples+" 段连续 DLSS 开启采样；非屏幕实测）":"（没有可计算的连续 DLSS 驱动计数）");
        if(LastFgEvidence!="")counts+="\n最近插帧证据："+LastFgEvidence;
        if(LastDlssEvidence!="")counts+="\n最近超分证据："+LastDlssEvidence;
        return counts;
    }
    internal string ResourceText(){
        string s="上游日志 · CPU 准备耗时 "+Metric(CpuMs," ms/frame")+" / GPU 耗时 "+Metric(GpuMs," ms/frame")+"（均值；不是占用率）";
        s+="\n进程 DXGI 本地显存采样峰值："+GiB(VramPeakMiB);
        if(VramBudgetMiB.HasValue&&VramBudgetMiB.Value>0&&VramPeakMiB.HasValue)s+=" / 当时预算 "+GiB(VramBudgetMiB)+" ("+(100*VramPeakMiB.Value/VramBudgetMiB.Value).ToString("0.0")+"% 预算)";
        s+="\n共享显存采样峰值："+GiB(SharedPeakMiB)+" · "+VramSamples+" 条 DXGI 采样（预算并非显卡总容量）";
        s+="\n显存超预算警告："+VramWarnings+" 条"+(VramWarnings>0?"；建议尝试流畅优先，或关闭插帧后比较。":"（未匹配已知警告，不代表显存一定充足）");
        return s+"\n"+Telemetry;
    }
    internal static PerformanceReport Read(string path){
        var r=new PerformanceReport{Path=path};
        if(String.IsNullOrEmpty(path)||!File.Exists(path)){r.Error="没有可分析的游戏日志，请运行游戏后刷新或手动选择日志。";return r;}
        try{
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream,Encoding.UTF8,true))r.Scan(reader);
            r.Telemetry=PerformanceTelemetry.Summarize(path);
        }catch(Exception e){r.Error="读取失败："+e.Message;}
        return r;
    }
    void Scan(TextReader reader){
        var fps=new List<double>();var ms=new List<double>();var gpu=new List<double>();var cpu=new List<double>();
        var keys=new Dictionary<string,string>();string line;bool closed=false,header=true;
        var frameRx=new Regex(@"frame times:\s*\d+ frames,\s*median ([\d.]+) ms",RegexOptions.IgnoreCase);
        var commitRx=new Regex(@"available_commit_mib=(\d+)");
        var memRx=new Regex(@"video memory as the system counts it,.*?the card's own: budget (\d+) MB, in use (\d+) MB,.*?shared with the card: budget (\d+) MB, in use (\d+) MB",RegexOptions.IgnoreCase);
        var timeRx=new Regex(@"\b[\d.]+ fps, [\d.]+ ms/frame \(([\d.]+) preparing:.*?;\s*([\d.]+) on the\s+GPU;",RegexOptions.IgnoreCase);
        var dlssRx=new Regex(@"DLSS Frame Generation: (\d+) presents with it on, (\d+) off, (\d+) frames shown by it \(status (0x[0-9a-f]+)\)",RegexOptions.IgnoreCase);
        var fsrRx=new Regex(@"(FSR [34]) frame generation: (\d+) presents with it on \(\d+ with the colour without the interface\), (\d+) off, (\d+) prepare dispatches failed",RegexOptions.IgnoreCase);
        var upscaleRx=new Regex(@"DLSS per frame: [\d.]+ upscalings by DLSS, [\d.]+ failed, [\d.]+ left to the title's FidelityFX \((\d+) by DLSS so far\)",RegexOptions.IgnoreCase);
        DateTimeOffset? previousDlss=null;double rateFrames=0,rateSeconds=0;
        while((line=reader.ReadLine())!=null){
            if(header)foreach(Match kv in Regex.Matches(line,@"\b(?:VICTORY|DARNER)_MENU_(CONSOLE|RES|S_RES|DLSS|FG_TYPE|FRAMEGEN|FPS)=([A-Za-z0-9_-]+)"))keys[kv.Groups[1].Value]=kv.Groups[2].Value;
            var frame=frameRx.Match(line);
            if(frame.Success){
                header=false;
                double t; if(Double.TryParse(frame.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out t)&&!Double.IsInfinity(t)&&t>0){
                    if(t>=8){fps.Add(1000.0/t);ms.Add(t);Samples++;if(t>100)Stalls++;}
                    else Skipped++;
                }
            }
            var commit=commitRx.Match(line);
            if(commit.Success){double n=Num(commit.Groups[1].Value);if(!MinCommitMiB.HasValue||n<MinCommitMiB.Value)MinCommitMiB=n;}
            var m=memRx.Match(line);
            if(m.Success){
                VramSamples++;double b=Num(m.Groups[1].Value),u=Num(m.Groups[2].Value),sh=Num(m.Groups[4].Value);
                if(!VramPeakMiB.HasValue||u>VramPeakMiB.Value){VramPeakMiB=u;VramBudgetMiB=b;}
                if(!SharedPeakMiB.HasValue||sh>SharedPeakMiB.Value)SharedPeakMiB=sh;
            }
            m=timeRx.Match(line);if(m.Success){cpu.Add(Num(m.Groups[1].Value));gpu.Add(Num(m.Groups[2].Value));}
            m=dlssRx.Match(line);
            if(m.Success){
                HasDlssCounters=true;long on=Count(m.Groups[1]),off=Count(m.Groups[2]),shown=Count(m.Groups[3]);DlssOn+=on;DlssOff+=off;DlssShown+=shown;if(on>0&&shown>on)ExtraFrameIntervals++;DriverStatus=m.Groups[4].Value;LastFgEvidence=m.Value;
                DateTimeOffset time;var stamp=Regex.Match(line,@"^\S+");
                if(stamp.Success&&DateTimeOffset.TryParse(stamp.Value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out time)){
                    if(previousDlss.HasValue){
                        double seconds=(time-previousDlss.Value).TotalSeconds;
                        if(seconds>=0.2&&seconds<=30&&on>0&&off==0&&shown>=on&&shown<=on*6){rateFrames+=shown;rateSeconds+=seconds;DriverRateSamples++;}
                    }
                    previousDlss=time;
                }else previousDlss=null;
            }
            m=fsrRx.Match(line);
            if(m.Success){HasFsrCounters=true;FsrActualType=m.Groups[1].Value.ToUpperInvariant();FsrOn+=Count(m.Groups[2]);FsrOff+=Count(m.Groups[3]);FsrFailed+=Count(m.Groups[4]);LastFgEvidence=m.Value;}
            if(Contains(line,"Streamline: DLSS loaded")||Contains(line,"Streamline: DLSS Super Resolution loaded"))DlssLoaded=true;
            if(Contains(line,"DLSS: upscaling recorded in place of the title's FidelityFX")){DlssRecorded=true;LastDlssEvidence="DLSS upscaling recorded";}
            m=upscaleRx.Match(line);if(m.Success&&Count(m.Groups[1])>0){DlssRecorded=true;LastDlssEvidence=m.Value;}
            if(Contains(line,"DLSS and frame generation are off for this run")){DlssFallback=true;LastDlssEvidence="驱动拒绝超分，上游记录回退";}
            if(Contains(line,"Streamline: DLSS Frame Generation loaded")||Contains(line,"DLSS Frame Generation can run on its presents"))DlssFgReady=true;
            if(Contains(line,"FidelityFX frame generation: signed SDK libraries loaded"))FsrLoaded=true;
            if(Contains(line,"DLSS Frame Generation stays off")||Contains(line,"Streamline: DLSS Frame Generation is not supported here")){DlssFgRejected=true;LastFgEvidence="上游记录 DLSS 插帧不支持或未启动";}
            if(Contains(line,"frame generation: asked from the settings menu")){
                m=Regex.Match(line,@"\btimes=(\d+)");var k=Regex.Match(line,@"\bkind=""?([A-Za-z0-9 _-]+?)""?(?:\s+\w+=|$)");
                if(m.Success)LiveRequest=(k.Success?k.Groups[1].Value.Trim()+" / ":"")+CountName(m.Groups[1].Value);
            }
            if(Contains(line,"Exceeded VRAM budget")||Contains(line,"warning: out of VRAM")||Contains(line,"memory past its budget"))VramWarnings++;
            if(Contains(line,"host memory pressure"))Pressure++;
            if(Contains(line,"0x8007000E"))OutOfMemory++;
            if(Regex.IsMatch(line,@"^\S+\s+ERROR\s"))Errors++;
            if(line.Contains("title suspended; ending the title")||line.Contains("window closed: suspending the title"))closed=true;
        }
        if(keys.Count>0)Settings=String.Join("  /  ",keys.Select(x=>x.Key+": "+x.Value).ToArray());
        string v;if(keys.TryGetValue("FG_TYPE",out v))RequestedType=v;
        if(keys.TryGetValue("FRAMEGEN",out v))RequestedCount=v;
        if(Samples>0){
            int step=Math.Max(1,(int)Math.Ceiling(fps.Count/180.0));for(int i=0;i<fps.Count;i+=step)Graph.Add(fps.Skip(i).Take(step).Average());
            fps.Sort();ms.Sort();Median=Pick(fps,0.5);Low=Pick(fps,0.05);Average=fps.Average();FrameMs=Pick(ms,0.5);
        }
        CpuMs=Mean(cpu);GpuMs=Mean(gpu);if(rateSeconds>0)DriverShownFps=rateFrames/rateSeconds;
        End=closed?"日志记录了关闭游戏":OutOfMemory>0?"有内存分配失败记录，结束原因未确认":"日志未确认结束原因";
    }
    internal static bool Test(){
        var r=new PerformanceReport();using(var input=new StringReader("VICTORY_MENU_CONSOLE=series-s VICTORY_MENU_DLSS=balanced\nVICTORY_MENU_FG_TYPE=dlss VICTORY_MENU_FRAMEGEN=2\nframe times: 300 frames, median 4 ms\nframe times: 30 frames, median 33.333 ms\nframe times: 20 frames, median 50 ms\nframe times: 5 frames, median 200 ms\nhost memory pressure available_commit_mib=2048\nx ERROR 0x8007000E\nwindow closed: suspending the title"))r.Scan(input);
        if(!(r.Samples==3&&r.Skipped==1&&r.Stalls==1&&r.Median.HasValue&&Math.Abs(r.Median.Value-20)<0.01&&r.Low==5&&r.Pressure==1&&r.MinCommitMiB==2048&&r.OutOfMemory==1&&r.Graph.Count==3&&r.End.Contains("关闭")&&r.RequestedType=="dlss"&&r.RequestedCount=="2"&&!r.DriverShownFps.HasValue))return false;
        r=new PerformanceReport();using(var input=new StringReader("VICTORY_MENU_FG_TYPE=dlss VICTORY_MENU_FRAMEGEN=2\nStreamline: DLSS Super Resolution loaded\nWARN Exceeded VRAM budget\nWARN DLSS Frame Generation switched result=\"warning: out of VRAM\"\nDLSS: upscaling recorded in place of the title's FidelityFX\n2026-11-30T08:13:47Z INFO DLSS Frame Generation: 12 presents with it on, 0 off, 24 frames shown by it (status 0x0)\n2026-11-30T08:13:49Z INFO DLSS Frame Generation: 20 presents with it on, 0 off, 40 frames shown by it (status 0x0)\nvideo memory as the system counts it, with the frame memory sample: the card's own: budget 7000 MB, in use 6500 MB, 0 MB could still be reserved, 0 MB reserved; the PC's shared with the card: budget 16000 MB, in use 1024 MB, 0 MB could still be reserved, 0 MB reserved (the layer reserves none)\n12.0 fps, 83.3 ms/frame (42.1 preparing: copies 1.0 ms 0.0 MB, textures 1.0 ms 0.0 MB; 70.1 on the GPU; 1.0 copying back 0.0 MB), 9000 draws/frame,"))r.Scan(input);
        if(!r.DlssRecorded||!r.DlssLoaded||r.VramWarnings!=2||!r.FgSummary.Contains("超预算")||r.DlssOn!=32||r.DlssShown!=64||r.DriverShownFps!=20||r.VramPeakMiB!=6500||r.VramBudgetMiB!=7000||r.SharedPeakMiB!=1024||r.GpuMs!=70.1||!r.FgSummary.Contains("额外"))return false;
        r=new PerformanceReport();using(var input=new StringReader("VICTORY_MENU_FG_TYPE=fsr VICTORY_MENU_FRAMEGEN=2\nFidelityFX frame generation: signed SDK libraries loaded\nFSR 3 frame generation: 30 presents with it on (0 with the colour without the interface), 4 off, 2 prepare dispatches failed"))r.Scan(input);
        return r.FsrOn==30&&r.FsrOff==4&&r.FsrFailed==2&&r.FsrLoaded&&!r.DriverShownFps.HasValue&&r.FgSummary.Contains("FSR 3")&&PerformanceTelemetry.Test();
    }
}
