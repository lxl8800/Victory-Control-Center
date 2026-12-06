using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;

sealed class DiagnosticItem {
    internal string Name,Status,Details;
    internal DiagnosticItem(string name,string status,string details){Name=name;Status=status;Details=details;}
}
sealed class CommitInfo {
    [StructLayout(LayoutKind.Sequential)] struct PERF {
        internal uint Size;
        internal UIntPtr CommitTotal,CommitLimit,CommitPeak,PhysicalTotal,PhysicalAvailable,SystemCache,KernelTotal,KernelPaged,KernelNonpaged,PageSize;
        internal uint HandleCount,ProcessCount,ThreadCount;
    }
    [DllImport("psapi.dll",SetLastError=true)] static extern bool GetPerformanceInfo(out PERF p,uint size);
    internal ulong Used,Limit,Peak,Ram,Available;
    internal bool Known;
    internal static CommitInfo Read(){
        var result=new CommitInfo();
        try{PERF p;uint sz=(uint)Marshal.SizeOf(typeof(PERF));if(GetPerformanceInfo(out p,sz)){
            ulong unit=p.PageSize.ToUInt64();result.Used=p.CommitTotal.ToUInt64()*unit;result.Limit=p.CommitLimit.ToUInt64()*unit;result.Peak=p.CommitPeak.ToUInt64()*unit;
            result.Ram=p.PhysicalTotal.ToUInt64()*unit;result.Available=p.PhysicalAvailable.ToUInt64()*unit;result.Known=unit>0&&result.Limit>0;
        }}catch{}
        return result;
    }
    internal ulong Headroom{get{return Limit>Used?Limit-Used:0;}}
    internal string Level{get{return !Known?"未知":Headroom<4*HardwareProfile.GB?"风险":Headroom<12*HardwareProfile.GB?"注意":"正常";}}
    internal string Advice{
        get{
            if(!Known)return "无法读取 Windows 提交内存计数器；请在任务管理器检查内存的“已提交”。";
            return "已提交 "+HardwareProfile.Gib(Used)+" / "+HardwareProfile.Gib(Limit)+" GiB；余量 "+HardwareProfile.Gib(Headroom)+" GiB；物理可用 "+HardwareProfile.Gib(Available)+" GiB。\n"
              +(Headroom<4*HardwareProfile.GB?"提交余量很低，启动或预编译可能因分配失败而退出。":Headroom<12*HardwareProfile.GB?"提交余量偏低，建议关闭占内存程序并检查分页文件。":"当前提交余量尚可，但启动后仍可能变化。")
              +"\n上游建议：提交上限约为 RAM + 32 GiB；系统管理分页文件优先。该值是经验建议，不保证运行成功。";
        }
    }
}
sealed class GraphicsFiles {
    internal string Name,Directory;
    internal string[] Missing;
    internal bool Required;
    internal string Status{get{return !Required?"无需安装":Present?"已发现":"未齐全";}}
    internal bool Present{get{return Missing.Length==0;}}
    internal static GraphicsFiles Check(string name,IEnumerable<string> candidates,string[] required,string selector){
        var dirs=candidates.Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string selected=null;
        foreach(string d in dirs){
            try{if(selector!=null?File.Exists(Path.Combine(d,selector)):required.All(f=>File.Exists(Path.Combine(d,f)))){selected=d;break;}}catch{}
        }
        if(selected==null)selected=dirs.FirstOrDefault(d=>System.IO.Directory.Exists(d))??dirs.FirstOrDefault()??"";
        return new GraphicsFiles{Name=name,Directory=selected,Missing=required.Where(f=>String.IsNullOrEmpty(selected)||!File.Exists(Path.Combine(selected,f))).ToArray()};
    }
    internal static bool[] Requirements(LauncherPreferences p,HardwareProfile hw,bool currentDarner=false){
        var gpu=hw==null?null:hw.Gpu;
        bool pcFsr=DarnerOptions.PcFsr(p.FrameType,hw,currentDarner);
        return new[]{!pcFsr&&p.Dlss!="off",pcFsr||p.FrameCount>0&&(p.FrameType=="fsr"||p.FrameType=="auto"&&(gpu==null||gpu.RtxSeries<4))};
    }
    internal static GraphicsFiles[] Detect(string cwd,LauncherPreferences p,HardwareProfile hw,bool darner,bool currentDarner=false){
        string here=AppDomain.CurrentDomain.BaseDirectory;
        string stream=Program.LayerVariable(darner,"STREAMLINE_DIR"),fsr=Program.LayerVariable(darner,"FIDELITYFX_DIR");
        string home=Program.DataHome(darner,cwd);
        const string upscaler="amd_fidelityfx_upscaler_dx12.dll";
        bool pcFsr=currentDarner&&DarnerOptions.PcFsr(p.FrameType,hw,true);
        var fsrFiles=new List<string>();
        if(pcFsr)fsrFiles.Add(upscaler);
        if(!pcFsr||p.FrameCount>0)fsrFiles.AddRange(new[]{"amd_fidelityfx_loader_dx12.dll","amd_fidelityfx_framegeneration_dx12.dll"});
        var files=new[]{
            Check("NVIDIA DLSS / Streamline",new[]{ResolveDir(stream,cwd),Path.Combine(home,"nvidia-sdk","Streamline","bin","x64"),Path.Combine(here,"nvidia-sdk","Streamline","bin","x64"),here},new[]{"sl.interposer.dll","sl.common.dll","sl.dlss.dll","sl.dlss_g.dll","sl.reflex.dll","sl.pcl.dll","nvngx_dlss.dll","nvngx_dlssg.dll"},"sl.interposer.dll"),
            Check(pcFsr?"AMD FSR 4 / 3.1":"AMD FSR 3",new[]{ResolveDir(fsr,cwd),Path.Combine(home,"amd-fidelityfx"),Path.Combine(here,"fidelityfx"),Path.Combine(here,"amd-sdk","FidelityFX","bin"),here},fsrFiles.ToArray(),pcFsr?upscaler:null)
        };
        var required=Requirements(p,hw,currentDarner);
        for(int i=0;i<files.Length;i++)files[i].Required=required[i];
        return files;
    }
    static string ResolveDir(string p,string cwd){try{return String.IsNullOrWhiteSpace(p)?null:Path.GetFullPath(Path.IsPathRooted(p)?p:Path.Combine(cwd,p));}catch{return null;}}
    internal DiagnosticItem Item(string optional){
        if(!Required)return new DiagnosticItem(Name,Status,"当前画质设置未使用该组件，无需安装。"+(Present?"（已检测到可选组件）":""));
        return new DiagnosticItem(Name,Status,(String.IsNullOrWhiteSpace(Directory)?"未发现目录":Directory)+"\n"+(Present?"必要文件名均存在；未验证签名、版本或运行能力。":"当前设置需要，缺少："+String.Join(", ",Missing))+optional);
    }
    internal static bool Test(){
        var hw=new HardwareProfile{Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4070 Laptop GPU",Vendor=0x10de}};
        var p=new LauncherPreferences{Dlss="performance",FrameType="dlss",FrameCount=2};
        var needs=Requirements(p,hw);if(!needs[0]||needs[1])return false;
        var missing=new GraphicsFiles{Name="AMD FSR 3",Directory="fixture",Missing=new[]{"amd.dll"},Required=needs[1]};
        var item=missing.Item(" required");if(item.Status!="无需安装"||item.Details.Contains("amd.dll"))return false;
        p.FrameType="auto";if(Requirements(p,hw)[1])return false;
        hw.Gpu.Name="NVIDIA GeForce RTX 3060";if(!Requirements(p,hw)[1])return false;
        p.FrameType="fsr";needs=Requirements(p,hw);if(!needs[0]||!needs[1])return false;
        missing.Required=true;if(missing.Item("").Status!="未齐全"||!missing.Item("").Details.Contains("amd.dll"))return false;
        p.FrameCount=0;if(Requirements(p,hw)[1])return false;
        p.Dlss="off";p.FrameType="auto";needs=Requirements(p,hw);if(needs[0]||needs[1])return false;
        p.FrameType="fsr4";needs=Requirements(p,hw);return !needs[0]&&needs[1];
    }
}
sealed class LogDiagnosis {
    internal string Path="",Summary="",Evidence="";
    internal static string Latest(IEnumerable<string> directories){
        try{
            return directories.Concat(new[]{RuntimeManager.LogDirectory}).Where(Directory.Exists)
                .SelectMany(dir=>Directory.EnumerateFiles(dir,"*.log")).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()??"";
        }catch{return "";}
    }
    internal static LogDiagnosis Analyze(string path){
        if(String.IsNullOrWhiteSpace(path)||!File.Exists(path))return new LogDiagnosis{Summary="暂无日志。运行游戏后刷新，或选择已有 .log 文件。"};
        var report=Parse(RuntimeManager.ReadTail(path));report.Path=path;return report;
    }
    internal static LogDiagnosis Parse(string content){
        var r=new LogDiagnosis();var hits=new List<string>();var notes=new List<string>();
        string[] lines=(content??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        Action<string,string> find=delegate(string pattern,string note){
            var m=lines.LastOrDefault(l=>Regex.IsMatch(l,pattern,RegexOptions.IgnoreCase));
            if(m!=null){notes.Add(note);hits.Add(m.Length>360?m.Substring(0,360)+"…":m);}
        };
        find(@"\b(?:0x8007000e|0xc0000017|0xc000012d|E_OUTOFMEMORY)\b|paging file is too small|not enough (?:virtual memory|memory|commit)|out of (?:video )?memory","内存分配失败迹象：检查提交余量、分页文件及显存；关闭占内存应用，尝试低负载配置。不能仅凭错误码断定是显存还是系统内存。");
        find(@"Exceeded VRAM budget|warning: out of VRAM|memory past its budget","显存超预算：DLSS 插帧可能间歇失效或卡顿。可切换流畅优先（1080P）或关闭插帧对比，不等同于系统提交内存不足。");
        find(@"\b(?:0x887a0005|0x887a0006|0x887a0007|DXGI_ERROR_DEVICE_REMOVED|DXGI_ERROR_DEVICE_HUNG|DXGI_ERROR_DEVICE_RESET)\b","图形设备丢失、挂起或重置迹象：检查驱动与温度，尝试关闭插帧、降低负载。");
        find(@"\b(?:0xc0000005|0xc0000409|0xc0000374)\b|access violation|stack buffer overrun|heap corruption","访问异常或进程内存错误迹象：可能涉及兼容层、组件或驱动；记录版本与原始日志，不能直接认定为内存不足。");
        find(@"(?:DLSS|Streamline|FidelityFX|D3D12Core).{0,100}(?:missing|not found|failed to load|could not load)|(?:missing|failed to load).{0,100}(?:DLSS|Streamline|FidelityFX|D3D12Core)","图形组件缺失或加载异常迹象：核对文件与上游下载命令，必要时先测试 DLSS。");
        find(@"[1-9][\d,]* do not translate|malformed shader|shader.*(?:not supported|unsupported)","发现着色器转换未支持或异常项：可能是上游兼容性限制，并不必然造成闪退；单纯清缓存不一定解决。");
        find(@"\[启动器\] 进程退出码 -?[1-9]\d*|fatal error|panicked at","日志包含异常退出或致命错误记录：请保留原始日志，结合前后文进一步判断。");
        r.Summary=notes.Count==0?"在读取的日志末尾未发现已知错误特征。这不代表游戏没有异常，也不能证明是正常退出。":String.Join("\n\n",notes.ToArray());
        r.Evidence=hits.Count==0?"暂无匹配错误行。":String.Join("\n\n",hits.Distinct().ToArray());return r;
    }
    internal static bool Test(){
        var d=Parse("normal\nno shared buffer 0x8007000E\nDLSS frame gen 0x887A0005\n2073 do not translate");
        if(!d.Summary.Contains("内存分配")||!d.Summary.Contains("图形设备")||!d.Summary.Contains("转换")||!d.Evidence.Contains("0x8007000E"))return false;
        if(!Parse("正常").Summary.Contains("未发现"))return false;
        var m=new CommitInfo{Known=true,Limit=64*HardwareProfile.GB,Used=61*HardwareProfile.GB};
        return m.Level=="风险"&&m.Headroom==3*HardwareProfile.GB;
    }
}
sealed class EnvironmentReport {
    internal List<DiagnosticItem> Items=new List<DiagnosticItem>();
    internal static EnvironmentReport Read(string game,VictoryBinary binary,HardwareProfile hw,LauncherPreferences settings=null){
        var report=new EnvironmentReport();var list=report.Items;
        string cwd=CacheLocation.WorkingDirectory(game),here=AppDomain.CurrentDomain.BaseDirectory;
        list.Add(new DiagnosticItem("Windows / CPU",Environment.Is64BitOperatingSystem?"已识别":"风险",(Environment.Is64BitOperatingSystem?"64 位":"32 位")+" · "+(hw.Cpu??"未知")+"\n"+WindowsVersion()));
        list.Add(new DiagnosticItem("显卡与驱动",hw.Gpu==null?"未知":hw.Gpu.Integrated?"注意":"已识别",hw.Footer+"\n"+Drivers()));
        list.Add(new DiagnosticItem("共享 GPU 内存预算","参考",hw.MemoryBudgetDetails));
        var commit=CommitInfo.Read();list.Add(new DiagnosticItem("物理内存 / 提交内存",commit.Level,commit.Advice));
        list.Add(PageFile());
        list.Add(new DiagnosticItem("GPU 硬件加速调度","参考",Hags()));
        list.Add(new DiagnosticItem("兼容层",binary.Usable?(binary.Verified?"已验证":"注意"):"风险",binary.Usable?(String.IsNullOrEmpty(binary.Tag)?"手动版本（未识别）":binary.Tag)+"\nSHA-256: "+binary.Hash:"未找到有效兼容层："+binary.Error));
        string exe="";try{if(!String.IsNullOrWhiteSpace(game))exe=Path.Combine(game,Program.GameName);}catch{}
        list.Add(new DiagnosticItem("游戏主程序",File.Exists(exe)?"已发现":"注意",File.Exists(exe)?exe+"\n仅检查主程序是否存在，不代表全部游戏资源完整。":"未选择有效游戏目录或主程序不存在。"));
        var loc=CacheLocation.Resolve(cwd,binary);
        list.Add(new DiagnosticItem("缓存目录与剩余磁盘",loc.Known?"已识别":"未知",loc.Known?loc.Root+"\n"+Disk(loc.Root):loc.Error));
        var components=GraphicsFiles.Detect(cwd,settings??hw.Recommend(),hw,binary.Darner,binary.HasDarnerOptions);var dlss=components[0];var amd=components[1];
        list.Add(dlss.Item("\n当前设置使用 DLSS 超分或相关插帧功能；实际支持请运行 DLSS 检测。"));
        list.Add(amd.Item("\n普通 FSR 3 插帧依赖 DLSS；AMD FSR 4 / 3.1 使用自己的超分组件。存在文件不代表可运行。"));
        string d3d=Path.Combine(here,"D3D12","D3D12Core.dll");
        list.Add(new DiagnosticItem("D3D12 Agility SDK",File.Exists(d3d)?"已发现":"按需",""+d3d+"\nWindows 11 未安装此额外组件不一定异常；上游按需下载。"));
        return report;
    }
    static string Relative(string p,string cwd){try{return String.IsNullOrWhiteSpace(p)?null:Path.GetFullPath(Path.IsPathRooted(p)?p:Path.Combine(cwd,p));}catch{return null;}}
    static string Disk(string path){try{return "可用空间 "+CacheSize.Format(new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace);}catch{return "磁盘剩余空间无法读取";}}
    static string WindowsVersion(){
        try{using(var q=new ManagementObjectSearcher("SELECT Caption,BuildNumber FROM Win32_OperatingSystem"))using(var rows=q.Get())foreach(ManagementObject m in rows)using(m)return Convert.ToString(m["Caption"])+" · Build "+Convert.ToString(m["BuildNumber"]);}catch{}return "Windows 版本读取失败";
    }
    static string Drivers(){
        try{var list=new List<string>();using(var q=new ManagementObjectSearcher("SELECT Name,DriverVersion FROM Win32_VideoController"))using(var rows=q.Get())foreach(ManagementObject m in rows)using(m)list.Add(Convert.ToString(m["Name"])+" · 驱动 "+Convert.ToString(m["DriverVersion"]));return list.Count==0?"驱动未识别":String.Join("\n",list.ToArray());}catch{return "驱动信息读取失败";}
    }
    static DiagnosticItem PageFile(){
        try{
            bool? auto=null;
            using(var q=new ManagementObjectSearcher("SELECT AutomaticManagedPagefile FROM Win32_ComputerSystem"))using(var rows=q.Get())foreach(ManagementObject m in rows)using(m){if(m["AutomaticManagedPagefile"] is bool)auto=(bool)m["AutomaticManagedPagefile"];}
            ulong mb=0;var names=new List<string>();
            using(var q=new ManagementObjectSearcher("SELECT Name,AllocatedBaseSize,CurrentUsage FROM Win32_PageFileUsage"))using(var rows=q.Get())foreach(ManagementObject m in rows)using(m){uint size=Convert.ToUInt32(m["AllocatedBaseSize"]);mb+=size;names.Add(Convert.ToString(m["Name"])+" · 当前分配 "+size+" MiB · 使用 "+Convert.ToString(m["CurrentUsage"])+" MiB");}
            return new DiagnosticItem("分页文件",mb==0?"注意":auto==true?"系统管理":"已分配",(auto==true?"系统自动管理":auto==false?"自动管理关闭（可能手动或每盘系统管理）":"管理方式未知")+" · 当前总分配 "+(mb/1024.0).ToString("0.##")+" GiB\n"+(names.Count==0?"未检测到分页文件":String.Join("\n",names.ToArray()))+"\n建议优先系统自动管理；固定大小需结合磁盘余量，修改可能需要重启。点击上方虚拟内存设置后，选择“高级 → 虚拟内存 → 更改”。");
        }catch(Exception e){return new DiagnosticItem("分页文件","未知","WMI 读取失败："+e.Message);}
    }
    static string Hags(){
        try{using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")){
            object value=key==null?null:key.GetValue("HwSchMode");int mode=value is int?(int)value:0;
            return (mode==2?"注册表设置：请求启用":mode==1?"注册表设置：请求关闭":"注册表：系统默认 / 未显式配置")+"。这不是实际生效状态；建议在 Windows 图形设置核实，改动后可能需重启。";
        }}catch{return "无法读取调度配置，请在 Windows 图形设置查看。";}
    }
}
sealed class DiagnosticWindow:Window {
    readonly Window parent;
    readonly Func<string> game;
    readonly Func<VictoryBinary> binary;
    readonly Func<HardwareProfile> hardware;
    readonly Func<LauncherPreferences> settings;
    readonly Func<bool> blocked;
    readonly Action<string> execute;
    readonly StackPanel items;
    readonly TextBlock summary,evidence,logPath;
    readonly Button refresh;
    readonly List<Button> componentButtons=new List<Button>();
    bool loading,closed;
    string selectedLog="";
    Border Card(StackPanel host){return UiStyle.Card(host,13);}
    Button Btn(string title,Action action){return UiStyle.Button(this,parent,title,action,"环境诊断",34,10,6);}
    void Task(string cmd){if(blocked()){ModernDialog.Show(this,"请等待当前任务结束。");return;}Close();execute(cmd);}
    internal DiagnosticWindow(Window owner,Func<string> getGame,Func<VictoryBinary> getBinary,Func<HardwareProfile> getHardware,Func<bool> isBlocked,Action<string> onExecute,Func<IEnumerable<string>> logFolders,bool test=false,Func<LauncherPreferences> getSettings=null){
        parent=owner;Owner=owner;game=getGame;binary=getBinary;hardware=getHardware;blocked=isBlocked;execute=onExecute;settings=getSettings??delegate{return hardware().Recommend();};
        Title="Victory Control Center · 环境自检与闪退诊断";Icon=owner.Icon;Width=830;Height=Math.Min(800,SystemParameters.WorkArea.Height-20);MinWidth=620;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;Background=UiStyle.Brush("#101216");Foreground=UiStyle.Brush("#ECEEF2");FontFamily=new FontFamily("Microsoft YaHei UI");
        UiStyle.DarkCaption(this);
        var outer=new Border{Background=UiStyle.Brush("#101216")};Content=outer;
        var root=new Grid{Margin=new Thickness(20)};outer.Child=root;
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        var top=new StackPanel{Margin=new Thickness(0,0,0,12)};root.Children.Add(top);
        var title=UiStyle.Text("环境自检与闪退诊断",22,"#A8E05F");title.FontWeight=FontWeights.Bold;top.Children.Add(title);
        var note=UiStyle.Text("只读检测 · 不自动修改系统、下载组件、清理缓存或启动游戏。结果不等于兼容性保证。",12,"#A0A7B2");note.Margin=new Thickness(0,7,0,10);top.Children.Add(note);
        var tools=new WrapPanel();top.Children.Add(tools);
        refresh=Btn("刷新检测",delegate{Load();});tools.Children.Add(refresh);
        tools.Children.Add(Btn("虚拟内存设置",delegate{Process.Start("SystemPropertiesPerformance.exe");}));
        tools.Children.Add(Btn("Windows 图形设置",delegate{Process.Start("ms-settings:display-advancedgraphics");}));
        var tabs=new TabControl{Background=UiStyle.Brush("#101216"),BorderBrush=UiStyle.Brush("#30353E"),Foreground=UiStyle.Brush("#ECEEF2")};Grid.SetRow(tabs,1);root.Children.Add(tabs);
        var tabStyle=(Style)System.Windows.Markup.XamlReader.Parse(@"<Style xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" TargetType=""TabItem""><Setter Property=""Foreground"" Value=""#A0A7B2""/><Setter Property=""Padding"" Value=""16,10""/><Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""TabItem""><Border x:Name=""Face"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" Background=""#1A1D23"" BorderBrush=""#30353E"" BorderThickness=""1"" CornerRadius=""7,7,0,0"" Padding=""{TemplateBinding Padding}"" Margin=""0,0,5,0""><ContentPresenter ContentSource=""Header"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/></Border><ControlTemplate.Triggers><Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Face"" Property=""Background"" Value=""#252A32""/></Trigger><Trigger Property=""IsSelected"" Value=""True""><Setter TargetName=""Face"" Property=""Background"" Value=""#283824""/><Setter TargetName=""Face"" Property=""BorderBrush"" Value=""#A8E05F""/><Setter Property=""Foreground"" Value=""#B9EB80""/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
        tabs.ItemContainerStyle=tabStyle;
        var env=new TabItem{Header="环境与图形组件",Style=tabStyle};tabs.Items.Add(env);
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};env.Content=scroll;
        var body=new StackPanel{Margin=new Thickness(10)};scroll.Content=body;
        var panel=new StackPanel();Card(body).Child=panel;
        panel.Children.Add(UiStyle.Text("按需下载 / 检测（调用上游原生命令）",14,"#ECEEF2"));
        var desc=UiStyle.Text("按当前画质判断所需组件；未使用的组件无需安装。可手动按需下载，联网前会确认。DLSS 检测不启动游戏。",12,"#A0A7B2");desc.Margin=new Thickness(0,6,0,9);panel.Children.Add(desc);
        var buttons=new WrapPanel();panel.Children.Add(buttons);
        foreach(var p in new[]{new[]{"下载 DLSS","get-dlss"},new[]{"下载 AMD FSR","get-fsr"},new[]{"下载 D3D12","get-d3d12"},new[]{"检测 DLSS","upscaler-check"}}){string cmd=p[1];var b=Btn(p[0],delegate{Task(cmd);});buttons.Children.Add(b);componentButtons.Add(b);}
        items=new StackPanel();body.Children.Add(items);
        var diag=new TabItem{Header="闪退日志分析",Style=tabStyle};tabs.Items.Add(diag);
        var ds=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};diag.Content=ds;var db=new StackPanel{Margin=new Thickness(10)};ds.Content=db;
        var l=new StackPanel();Card(db).Child=l;l.Children.Add(UiStyle.Text("选择要分析的运行日志",14,"#ECEEF2"));
        logPath=UiStyle.Text("未选择",12,"#A0A7B2");logPath.Margin=new Thickness(0,7,0,9);l.Children.Add(logPath);
        var lb=new WrapPanel();l.Children.Add(lb);
        lb.Children.Add(Btn("最新运行日志",delegate{selectedLog=LogDiagnosis.Latest(logFolders());RefreshLog();}));
        lb.Children.Add(Btn("选择日志文件",delegate{var fd=new Microsoft.Win32.OpenFileDialog{Filter="运行日志|*.log;*.txt|所有文件|*.*"};if(fd.ShowDialog(this)==true){selectedLog=fd.FileName;RefreshLog();}}));
        lb.Children.Add(Btn("打开原始日志",delegate{if(File.Exists(selectedLog))Process.Start("notepad.exe",Program.Quote(selectedLog));}));
        var sc=new StackPanel();Card(db).Child=sc;sc.Children.Add(UiStyle.Text("可能原因与处理建议",14,"#A8E05F"));summary=UiStyle.Text("",13,"#D2D9E0");summary.Margin=new Thickness(0,8,0,0);sc.Children.Add(summary);
        var ec=new StackPanel();Card(db).Child=ec;ec.Children.Add(UiStyle.Text("匹配的原始错误行",14,"#ECEEF2"));evidence=UiStyle.Text("",12,"#A0A7B2");evidence.FontFamily=new FontFamily("Consolas, Microsoft YaHei UI");evidence.Margin=new Thickness(0,8,0,0);ec.Children.Add(evidence);
        db.Children.Add(UiStyle.Text("仅分析所选日志末尾最多 64 KiB，并匹配已知错误特征；无法确定真实根因时不会给出确定结论。日志不上传。",12,"#A0A7B2"));
        Closed+=delegate{closed=true;};Loaded+=delegate{if(test)Display(EnvironmentReport.Read(game(),binary(),hardware(),settings()));else Load();selectedLog=LogDiagnosis.Latest(logFolders());RefreshLog();};SetButtons();
    }
    void SetButtons(){refresh.IsEnabled=!loading;foreach(var b in componentButtons)b.IsEnabled=!loading&&!blocked();}
    void RefreshLog(){var r=LogDiagnosis.Analyze(selectedLog);logPath.Text=String.IsNullOrEmpty(r.Path)?"未找到日志":r.Path;summary.Text=r.Summary;evidence.Text=r.Evidence;}
    void Display(EnvironmentReport report){
        items.Children.Clear();foreach(var x in report.Items){
            var content=new StackPanel();Card(items).Child=content;
            string color=x.Status=="风险"?"#F29C85":x.Status=="注意"||x.Status=="未齐全"?"#E7BB79":x.Status=="未知"||x.Status=="参考"||x.Status=="按需"||x.Status=="无需安装"?"#A0A7B2":"#A8E05F";
            var h=UiStyle.Text(x.Name+"  ·  "+x.Status,14,color);h.FontWeight=FontWeights.SemiBold;content.Children.Add(h);
            var d=UiStyle.Text(x.Details,12,"#BCC7D2");d.Margin=new Thickness(0,6,0,0);content.Children.Add(d);
        }SetButtons();
    }
    void Load(){
        if(loading)return;loading=true;SetButtons();items.Children.Clear();items.Children.Add(UiStyle.Text("正在读取本机环境…",13,"#A0A7B2"));
        string g=game();var b=binary();var hw=hardware();var p=settings();var w=new BackgroundWorker();
        w.DoWork+=delegate(object s,DoWorkEventArgs e){e.Result=EnvironmentReport.Read(g,b,hw,p);};
        w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){loading=false;if(closed)return;if(e.Error!=null){items.Children.Clear();items.Children.Add(UiStyle.Text("检测失败："+e.Error.Message,13,"#F29C85"));SetButtons();}else Display((EnvironmentReport)e.Result);};
        w.RunWorkerAsync();
    }
}
