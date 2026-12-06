using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Management;
using System.Globalization;

sealed class GraphicsAdapter {
    internal string Name="";
    internal uint Vendor;
    internal ulong Dedicated,Shared;
    internal bool MemoryKnown,Integrated,LocalBudgetKnown,SharedBudgetKnown;
    internal ulong LocalBudget,LocalUsage,SharedBudget,SharedUsage;
    internal int RtxSeries {
        get {
            if(Vendor!=0x10de)return 0;
            string name=Regex.Replace(Name??"",@"[^A-Za-z0-9]+"," ");
            if(Regex.IsMatch(name,@"\bRTX\s+PRO\b|\bRTX\b.*\bBlackwell\b",RegexOptions.IgnoreCase))return 5;
            if(Regex.IsMatch(name,@"\bRTX\b.*\bAda\b",RegexOptions.IgnoreCase))return 4;
            if(Regex.IsMatch(name,@"\bRTX\s+A\d",RegexOptions.IgnoreCase))return 3;
            var m=Regex.Match(name,@"\bRTX\s+(?:(?:TM|R)\s+)?([2-9])\d{3}\b",RegexOptions.IgnoreCase);
            return !m.Success?0:Regex.IsMatch(name,@"\bQuadro\b",RegexOptions.IgnoreCase)?2:Int32.Parse(m.Groups[1].Value);
        }
    }
    internal bool Dlss{get{return RtxSeries!=0;}}
    internal ulong LocalRoom{get{return LocalBudget>LocalUsage?LocalBudget-LocalUsage:0;}}
    internal ulong SharedRoom{get{return SharedBudget>SharedUsage?SharedBudget-SharedUsage:0;}}
    internal string VendorName {get{return Vendor==0x10de?"NVIDIA":Vendor==0x1002?"AMD":Vendor==0x8086?"Intel":"未知";}}
    internal string MemoryText {get{return !MemoryKnown?"显存未知":(Integrated?"专用/预留 ":"显存 ")+HardwareProfile.Gib(Dedicated)+" GB";}}
    internal static bool IsIntegrated(string name,ulong memory,bool known,uint vendor){
        return Regex.IsMatch(name??"",@"\b(?:UHD|Iris|HD Graphics|Radeon(?:\(TM\))?\s+\d{3,4}M|Radeon(?:\(TM\))?\s+Graphics|Radeon\s+Vega\s+\d+)\b",RegexOptions.IgnoreCase)
          || (known&&memory<=2UL*1024*1024*1024&&vendor!=0x10de&&!Regex.IsMatch(name??"",@"\b(?:RX|Arc)\s+[AB]?\d{3,4}",RegexOptions.IgnoreCase));
    }
}
sealed class HardwareProfile {
    internal const ulong GB=1024UL*1024*1024;
    internal List<GraphicsAdapter> Adapters=new List<GraphicsAdapter>();
    internal GraphicsAdapter Gpu;
    internal ulong Ram,AvailableRam;
    internal uint MonitorHeight,MonitorHz;
    internal bool HagsEnabled;
    internal string Source="未检测";
    internal string Cpu="";
    internal static string Gib(ulong bytes){return ((double)bytes/GB).ToString("0.#",CultureInfo.InvariantCulture);}
    internal string Footer{
        get{return "● "+(Gpu==null?"未识别显卡":Gpu.Name+" · "+Gpu.MemoryText)+" · 内存 "+(Ram>0?Gib(Ram)+" GB":"未知");}
    }
    internal string MemoryBudgetDetails{
        get{
            var a=Gpu;if(a==null||!a.MemoryKnown)return "共享 GPU 内存：未知。";
            return "共享 GPU 内存容量："+Gib(a.Shared)+" GiB（系统允许上限，不是独立显存）\n"
                +"当前 VCC 进程 DXGI 本地预算："+(a.LocalBudgetKnown?Gib(a.LocalBudget)+" GiB；预算余量 "+Gib(a.LocalRoom)+" GiB":"未知")+"\n"
                +"当前 VCC 进程 DXGI 非本地预算："+(a.SharedBudgetKnown?Gib(a.SharedBudget)+" GiB；预算余量 "+Gib(a.SharedRoom)+" GiB":"未知")+"\n"
                +"系统当前可用物理内存："+(AvailableRam>0?Gib(AvailableRam)+" GiB":"未知")+"\n"
                +"实际游戏用量以日志为准。";
        }
    }
    internal string Details {
        get {
            var all=Adapters.Select(x=>x.Name+" · "+x.MemoryText+(x.Integrated?" · 核显":"")).ToArray();
            return "检测方式："+Source+"\n"+(String.IsNullOrEmpty(Cpu)?"":"CPU："+Cpu+"\n")+"物理内存："+(Ram>0?Gib(Ram)+" GB":"未知")+"\n"+(all.Length==0?"未发现硬件显卡":String.Join("\n",all))+"\n\n"+MemoryBudgetDetails+"\n主屏："+(MonitorHeight>0?MonitorHeight+" 像素高，"+MonitorHz+" Hz":"未知")+"；GPU 硬件调度："+(HagsEnabled?"开启":"未开启或未知")+"。\n推荐优先按独显计算；实际运行显卡由系统和兼容层决定。";
        }
    }
    internal static HardwareProfile Detect(){
        var h=new HardwareProfile();
        try{var memory=new MEMORYSTATUSEX();memory.Length=(uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));if(GlobalMemoryStatusEx(ref memory)){h.Ram=memory.TotalPhys;h.AvailableRam=memory.AvailPhys;}}catch{}
        try{h.Adapters=ReadDxgi();if(h.Adapters.Count>0)h.Source="DXGI (64 位专用/共享容量、Adapter3 预算)";}catch{}
        if(h.Adapters.Count==0){
            try{
                using(var query=new ManagementObjectSearcher("SELECT Name,PNPDeviceID,AdapterRAM FROM Win32_VideoController"))
                using(var rows=query.Get())foreach(ManagementObject row in rows)using(row){
                    string name=Convert.ToString(row["Name"]);if(String.IsNullOrWhiteSpace(name)||IsVirtual(name))continue;
                    string id=Convert.ToString(row["PNPDeviceID"]);var m=Regex.Match(id,@"VEN_([0-9A-F]{4})",RegexOptions.IgnoreCase);
                    uint v=m.Success?UInt32.Parse(m.Groups[1].Value,NumberStyles.HexNumber):GuessVendor(name);
                    // WMI AdapterRAM is a 32-bit field and may wrap for modern graphics cards.
                    var a=new GraphicsAdapter{Name=name,Vendor=v,MemoryKnown=false};
                    a.Integrated=GraphicsAdapter.IsIntegrated(name,0,false,v);h.Adapters.Add(a);
                }
                if(h.Adapters.Count>0)h.Source="WMI (显存不可靠，保守推荐)";
            }catch{}
        }
        try{using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))if(key!=null)h.Cpu=Convert.ToString(key.GetValue("ProcessorNameString","")).Trim();}catch{}
        try{
            var mode=new DISPLAY_MODE{Size=(ushort)Marshal.SizeOf(typeof(DISPLAY_MODE))};
            if(EnumDisplaySettings(null,-1,ref mode)){h.MonitorHeight=mode.Height;h.MonitorHz=mode.Refresh;}
        }catch{}
        try{
            using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers"))
                h.HagsEnabled=key!=null&&Equals(key.GetValue("HwSchMode"),2);
        }catch{}
        h.Gpu=Choose(h.Adapters);return h;
    }
    internal static GraphicsAdapter Choose(IEnumerable<GraphicsAdapter> adapters){
        return adapters.OrderByDescending(a=>a.Integrated?0:1).ThenByDescending(a=>a.MemoryKnown?a.Dedicated:0).ThenByDescending(a=>a.Dlss?1:0).FirstOrDefault();
    }
    static bool IsVirtual(string n){return Regex.IsMatch(n??"",@"Microsoft Basic|Remote Display|Virtual Display|Virtual GPU|VMware|VirtualBox|Hyper-V|Citrix|Parsec|Indirect Display",RegexOptions.IgnoreCase);}
    static uint GuessVendor(string name){return Regex.IsMatch(name,"NVIDIA|GeForce",RegexOptions.IgnoreCase)?0x10deu:Regex.IsMatch(name,"AMD|Radeon",RegexOptions.IgnoreCase)?0x1002u:Regex.IsMatch(name,"Intel",RegexOptions.IgnoreCase)?0x8086u:0;}
    [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX {
        internal uint Length,Load;
        internal ulong TotalPhys,AvailPhys,TotalPage,AvailPage,TotalVirtual,AvailVirtual,AvailExtended;
    }
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
    // Fields used from Windows DEVMODEW (including the display union).
    [StructLayout(LayoutKind.Explicit,Size=220)] struct DISPLAY_MODE {
        [FieldOffset(68)] internal ushort Size;
        [FieldOffset(176)] internal uint Height;
        [FieldOffset(184)] internal uint Refresh;
    }
    [DllImport("user32.dll",EntryPoint="EnumDisplaySettingsW",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool EnumDisplaySettings(string device,int mode,ref DISPLAY_MODE settings);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct DXGI_ADAPTER_DESC1 {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] internal string Description;
        internal uint VendorId,DeviceId,SubSysId,Revision;
        internal UIntPtr DedicatedVideoMemory,DedicatedSystemMemory,SharedSystemMemory;
        internal uint LuidLow;internal int LuidHigh;internal uint Flags;
    }
    [DllImport("dxgi.dll",PreserveSig=true)] static extern int CreateDXGIFactory1(ref Guid riid,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1(IntPtr self,uint index,out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1(IntPtr self,out DXGI_ADAPTER_DESC1 desc);
    [StructLayout(LayoutKind.Sequential)] struct VIDEO_MEMORY_INFO{
        internal ulong Budget,CurrentUsage,AvailableForReservation,CurrentReservation;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QueryVideoMemoryInfo(IntPtr self,uint node,uint segment,out VIDEO_MEMORY_INFO info);
    static void ReadBudgets(IntPtr adapter,GraphicsAdapter a){
        IntPtr adapter3=IntPtr.Zero;
        try{
            Guid iid=new Guid("645967a4-1392-4310-a798-8053ce3e93fd");
            if(Marshal.QueryInterface(adapter,ref iid,out adapter3)<0||adapter3==IntPtr.Zero)return;
            // IDXGIAdapter3::QueryVideoMemoryInfo is vtable slot 14 (zero based).
            var query=(QueryVideoMemoryInfo)Marshal.GetDelegateForFunctionPointer(Slot(adapter3,14),typeof(QueryVideoMemoryInfo));
            VIDEO_MEMORY_INFO info;
            if(query(adapter3,0,0,out info)>=0){a.LocalBudgetKnown=true;a.LocalBudget=info.Budget;a.LocalUsage=info.CurrentUsage;}
            if(query(adapter3,0,1,out info)>=0){a.SharedBudgetKnown=true;a.SharedBudget=info.Budget;a.SharedUsage=info.CurrentUsage;}
        }catch{}finally{if(adapter3!=IntPtr.Zero)Marshal.Release(adapter3);}
    }
    static IntPtr Slot(IntPtr obj,int slot){return Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size);}
    static List<GraphicsAdapter> ReadDxgi(){
        var list=new List<GraphicsAdapter>();
        Guid iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");IntPtr factory;
        int hr=CreateDXGIFactory1(ref iid,out factory);if(hr<0||factory==IntPtr.Zero)return list;
        try{
            var enumerate=(EnumAdapters1)Marshal.GetDelegateForFunctionPointer(Slot(factory,12),typeof(EnumAdapters1));
            for(uint i=0;i<32;i++){
                IntPtr adapter;if(enumerate(factory,i,out adapter)<0||adapter==IntPtr.Zero)break;
                try{
                    var get=(GetDesc1)Marshal.GetDelegateForFunctionPointer(Slot(adapter,10),typeof(GetDesc1));DXGI_ADAPTER_DESC1 d;
                    if(get(adapter,out d)<0||(d.Flags&3)!=0||String.IsNullOrWhiteSpace(d.Description)||IsVirtual(d.Description))continue;
                    var a=new GraphicsAdapter{Name=d.Description.Trim(),Vendor=d.VendorId,Dedicated=d.DedicatedVideoMemory.ToUInt64(),Shared=d.SharedSystemMemory.ToUInt64(),MemoryKnown=true};
                    a.Integrated=GraphicsAdapter.IsIntegrated(a.Name,a.Dedicated,true,a.Vendor);ReadBudgets(adapter,a);list.Add(a);
                }finally{Marshal.Release(adapter);}
            }
        }finally{Marshal.Release(factory);}
        return list;
    }
    const ulong MiB=1024*1024;
    ulong BudgetMiB{
        get{return Gpu==null?0:Gpu.LocalBudgetKnown?Gpu.LocalBudget/MiB:Gpu.MemoryKnown?(Gpu.Dedicated/MiB)*933/1000:0;}
    }
    int GraphicsTier(List<string> reasons=null){
        ulong budget=BudgetMiB;
        int tier=budget<5500?0:budget<9000?1:budget<14000?2:budget<20000?3:4;
        if(reasons!=null)reasons.Add((Gpu!=null&&Gpu.LocalBudgetKnown?"DXGI 本地预算 "+budget+" MiB":budget>0?"按专用显存的 93.3% 估算预算 "+budget+" MiB":"显存预算未知")+" → 档位 "+tier);
        if(tier>1&&Ram/MiB>0&&Ram/MiB<=16896){tier=1;if(reasons!=null)reasons.Add("物理内存不超过 16.5 GiB，最高档位 1");}
        if(tier>1&&Gpu!=null&&Gpu.Name.IndexOf("laptop",StringComparison.OrdinalIgnoreCase)>=0){tier=1;if(reasons!=null)reasons.Add("笔记本显卡，最高档位 1");}
        if(tier>2&&RtxSeries<4){tier=2;if(reasons!=null)reasons.Add("RTX 20/30 或未识别到 RTX，最高档位 2");}
        return tier;
    }
    int RtxSeries{get{return Gpu==null?0:Gpu.RtxSeries;}}
    internal string RecommendationReason(){
        var reasons=new List<string>();
        int tier=GraphicsTier(reasons);
        if(RtxSeries==0)reasons.Add("未识别到 RTX，使用 Series S 720P 场景和游戏自身缩放");
        else if(tier>=3)reasons.Add(MonitorHeight>0?"按主屏 "+MonitorHeight+" 像素高度选择输出":"主屏高度未知，按档位选择输出");
        if(RtxSeries<4)reasons.Add("自动关闭插帧");
        else if(!HagsEnabled)reasons.Add("未检测到 GPU 硬件调度开启，关闭插帧");
        else if(tier<2)reasons.Add("档位较低，关闭插帧以保留纹理空间");
        else reasons.Add("RTX 40 或更新且已开启 GPU 硬件调度，推荐 DLSS 2X");
        if(MonitorHz>=100)reasons.Add(MonitorHz+" Hz 主屏，推荐不限帧");
        return String.Join("；",reasons)+"。关闭光追。";
    }
    internal LauncherPreferences Recommend(){
        // Darner v2026.12.03.01, crates/darner-gpu/src/rig.rs. Windows data is collected by VCC.
        int tier=GraphicsTier(),rtx=RtxSeries;
        var p=new LauncherPreferences{
            ConsoleMode=tier>=3?"series-x":"series-s",
            Resolution=tier<3||MonitorHeight>0&&MonitorHeight<1440?"1080to1440":
                tier==4&&(MonitorHeight==0||MonitorHeight>=2160)?"4k":"1440",
            Dlss=rtx==0?"off":tier==0?"ultraperformance":tier==1?"performance":tier==4?"dlaa":"quality",
            FrameType=rtx==0?"native":"auto",
            FrameCount=rtx>=4&&HagsEnabled&&tier>=2?2:0,
            Fps="1000",
            AutoGraphics=true
        };
        // Send individual rows so the upstream named preset cannot override e.g. the 360P scene.
        p.DarnerRigRows["DARNER_MENU_PRESET"]="custom";
        p.DarnerRigRows["DARNER_MENU_RT"]="off";
        p.DarnerRigRows["DARNER_TEXTURE_QUALITY"]=tier==0?"low":tier<=2?"half":"";
        p.DarnerRigRows["DARNER_AMBIENT"]=tier==0?"":"0.8";
        p.DarnerRigRows["DARNER_AMBIENT_SPECULAR"]=tier==0?"":"1";
        p.DarnerRigRows["DARNER_AMBIENT_AIR"]=tier==0?"":"1";
        p.DarnerRigRows["DARNER_PAINTED_EVERY"]=tier==4?"4":"";
        return p;
    }
    internal LauncherPreferences Preset(int kind){
        var p=Recommend();p.AutoGraphics=false;
        if(kind==0){
            p.ConsoleMode="series-s";p.FrameCount=0;
            if(RtxSeries!=0&&p.Dlss!="ultraperformance")p.Dlss="performance";
            p.DarnerRigRows["DARNER_TEXTURE_QUALITY"]="low";
            p.DarnerRigRows["DARNER_PAINTED_EVERY"]="";
        }else if(kind==2&&RtxSeries!=0)p.Dlss=p.ConsoleMode=="series-x"?"dlaa":"quality";
        return p;
    }
    internal static HardwareProfile TestDesktop(){
        return new HardwareProfile{Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4080",Vendor=0x10de,MemoryKnown=true,
            Dedicated=16*GB,LocalBudgetKnown=true,LocalBudget=14000*MiB},Ram=32*GB,MonitorHeight=1600,MonitorHz=165,HagsEnabled=true};
    }
    internal static bool Test(){
        var h=TestDesktop();
        var reference=h.Gpu;
        var budgets=new ulong[]{0,5499,5500,8999,9000,13999,14000,19999,20000};
        var tiers=new[]{0,0,1,1,2,2,3,3,4};
        for(int i=0;i<budgets.Length;i++){reference.LocalBudget=budgets[i]*MiB;if(h.GraphicsTier()!=tiers[i])return false;}
        var p=h.Recommend();
        if(p.Resolution!="1440"||p.Dlss!="dlaa"||p.FrameCount!=2||p.Fps!="1000")return false;
        h.MonitorHeight=2160;if(h.Recommend().Resolution!="4k")return false;
        h.MonitorHeight=1080;h.MonitorHz=60;h.HagsEnabled=false;p=h.Recommend();
        if(p.Resolution!="1080to1440"||p.Fps!="1000"||p.FrameCount!=0)return false;
        h.HagsEnabled=true;h.Ram=16896*MiB;p=h.Recommend();
        if(p.ConsoleMode!="series-s"||p.FrameCount!=0||p.Dlss!="performance")return false;
        h.Ram=32*GB;reference.Name="NVIDIA GeForce RTX 4070 Laptop GPU";if(h.GraphicsTier()!=1||h.Recommend().FrameCount!=0)return false;
        reference.Name="NVIDIA RTX A4000";if(h.GraphicsTier()!=2||h.Recommend().Dlss!="quality"||h.Recommend().FrameCount!=0)return false;
        reference.Name="NVIDIA RTX(TM) 4070";reference.LocalBudgetKnown=false;
        reference.Dedicated=8*GB;if(h.GraphicsTier()!=1||h.BudgetMiB!=7643)return false;
        reference.LocalBudgetKnown=true;reference.LocalBudget=5499*MiB;p=h.Recommend();
        if(p.Dlss!="ultraperformance"||p.DarnerRigRows["DARNER_TEXTURE_QUALITY"]!="low")return false;
        var amd=new GraphicsAdapter{Name="AMD Radeon(TM) 880M Graphics",Vendor=0x1002,Integrated=true,MemoryKnown=true,Dedicated=512*MiB,LocalBudgetKnown=true,LocalBudget=15*GB};
        if(Choose(new[]{amd,reference})!=reference)return false;
        h.Gpu=amd;p=h.Recommend();
        if(h.GraphicsTier()!=2||p.FrameType!="native"||p.Dlss!="off"||p.FrameCount!=0||p.SeriesSOutput!="1080"||
            p.DarnerRigRows["DARNER_TEXTURE_QUALITY"]!="half"||p.DarnerRigRows["DARNER_MENU_RT"]!="off")return false;
        h.Gpu=null;return h.Recommend().ConsoleMode=="series-s"&&h.Recommend().FrameType=="native";
    }
}
