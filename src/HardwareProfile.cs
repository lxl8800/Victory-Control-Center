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
            var m=Regex.Match(Name??"",@"\bGeForce\s+RTX\s+([2-9])\d{3}\b",RegexOptions.IgnoreCase);
            return Vendor==0x10de&&m.Success?Int32.Parse(m.Groups[1].Value):0;
        }
    }
    internal bool Dlss {get{return Vendor==0x10de&&Regex.IsMatch(Name??"",@"\bRTX\b",RegexOptions.IgnoreCase);}}
    internal bool HasVram(int gb){return MemoryKnown&&gb>0&&Dedicated>=((ulong)gb*HardwareProfile.GB-256UL*1024*1024);}
    internal ulong LocalRoom{get{return LocalBudget>LocalUsage?LocalBudget-LocalUsage:0;}}
    internal ulong SharedRoom{get{return SharedBudget>SharedUsage?SharedBudget-SharedUsage:0;}}
    internal int RtxTier{
        get{
            var m=Regex.Match(Name??"",@"\bGeForce\s+RTX\s+[2-9](\d{3})\b",RegexOptions.IgnoreCase);
            return Vendor==0x10de&&m.Success?Int32.Parse(m.Groups[1].Value):0;
        }
    }
    internal bool SharedBoostTier{get{return HighTier||(RtxSeries>=4&&RtxSeries<=5&&RtxTier>=60);}}
    internal bool HighTier{
        get{
            var m=Regex.Match(Name??"",@"\bGeForce\s+RTX\s+([2-9])(\d{3})\b",RegexOptions.IgnoreCase);
            if(!m.Success||Vendor!=0x10de)return false;
            int generation=Int32.Parse(m.Groups[1].Value),tier=Int32.Parse(m.Groups[2].Value);
            return generation>=3&&generation<=5&&tier>=70;
        }
    }
    internal bool AmdDiscrete{get{return Vendor==0x1002&&!Integrated;}}
    internal bool AmdHighTier{
        get{
            var m=Regex.Match(Name??"",@"\bRX\s+([679])(\d{3})\b",RegexOptions.IgnoreCase);
            if(!AmdDiscrete||!m.Success)return false;
            int generation=Int32.Parse(m.Groups[1].Value),tier=Int32.Parse(m.Groups[2].Value);
            return generation==6?tier>=800:generation==7?tier>=700:tier>=700;
        }
    }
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
    internal string Source="未检测";
    internal string Cpu="";
    internal static string Gib(ulong bytes){return ((double)bytes/GB).ToString("0.#",CultureInfo.InvariantCulture);}
    internal string Footer{
        get{return "● "+(Gpu==null?"未识别显卡":Gpu.Name+" · "+Gpu.MemoryText)+" · 内存 "+(Ram>0?Gib(Ram)+" GB":"未知");}
    }
    internal string MemoryBudgetDetails{
        get{
            var a=Gpu;if(a==null||!a.MemoryKnown)return "共享 GPU 内存：未知；不启用共享内存加分。";
            return "共享 GPU 内存容量："+Gib(a.Shared)+" GiB（系统允许上限，不是独立显存）\n"
                +"当前 VCC 进程 DXGI 本地预算："+(a.LocalBudgetKnown?Gib(a.LocalBudget)+" GiB；预算余量 "+Gib(a.LocalRoom)+" GiB":"未知")+"\n"
                +"当前 VCC 进程 DXGI 非本地预算："+(a.SharedBudgetKnown?Gib(a.SharedBudget)+" GiB；预算余量 "+Gib(a.SharedRoom)+" GiB":"未知")+"\n"
                +"系统当前可用物理内存："+(AvailableRam>0?Gib(AvailableRam)+" GiB":"未知")+"\n"
                +"共享内存辅助升档："+(SharedBoostReady?"条件满足（仅推荐尝试）":"条件未满足或未知")+"。预算随系统负载及进程变化，实际游戏用量以日志为准。";
        }
    }
    internal bool EnoughRam{get{return Ram>=24*GB-512UL*1024*1024;}}
    internal bool SharedBoostReady{
        get{
            var a=Gpu;
            return a!=null&&!a.Integrated&&a.MemoryKnown&&EnoughRam&&AvailableRam>=10*GB
                &&a.Shared>=8*GB&&a.SharedBudgetKnown&&a.SharedRoom>=8*GB
                &&a.LocalBudgetKnown&&a.LocalRoom>=6*GB;
        }
    }
    bool Dedicated2K{
        get{return Gpu!=null&&EnoughRam&&Gpu.HasVram(12)&&(!Gpu.LocalBudgetKnown||Gpu.LocalRoom>=8*GB);}
    }
    bool CanTry2K{
        get{return Gpu!=null&&EnoughRam&&Gpu.HasVram(8)&&((Gpu.HighTier&&Dedicated2K)||(Gpu.SharedBoostTier&&SharedBoostReady));}
    }
    bool Dedicated4K{
        get{return Gpu!=null&&Gpu.HighTier&&Gpu.RtxTier>=90&&Gpu.HasVram(24)&&EnoughRam&&Gpu.LocalBudgetKnown&&Gpu.LocalRoom>=16*GB;}
    }
    internal string Details {
        get {
            var all=Adapters.Select(x=>x.Name+" · "+x.MemoryText+(x.Integrated?" · 核显":"")).ToArray();
            return "检测方式："+Source+"\n"+(String.IsNullOrEmpty(Cpu)?"":"CPU："+Cpu+"\n")+"物理内存："+(Ram>0?Gib(Ram)+" GB":"未知")+"\n"+(all.Length==0?"未发现硬件显卡":String.Join("\n",all))+"\n\n"+MemoryBudgetDetails+"\n推荐依据优先使用独显；实际运行显卡由系统和兼容层决定。";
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
    internal string RecommendationReason(LauncherPreferences recommended=null){
        var a=Gpu;if(a==null)return "未识别显卡：采用保守设置，不自动启用 DLSS 或插帧。";
        if(a.Integrated)return "核显 / 共享内存：仅建议 Series S 低负载尝试，不能保证游戏可运行。";
        if(a.AmdDiscrete)return (a.AmdHighTier&&Dedicated2K?"AMD 高性能独显：建议 Series X 1440P 试运行。":"AMD 独显：建议 Series S 1080P 试运行。")+" 默认使用游戏自身缩放，FSR 3 插帧在此上游版本依赖 DLSS；PC FSR 可单独实验，非 NVIDIA 兼容性尚未验证。";
        if(!a.Dlss)return a.VendorName+"：使用游戏自身缩放，默认关闭 DLSS 与插帧；运行兼容性需实测。";
        if(!a.MemoryKnown)return "显存未可靠识别：保守使用 Series S，关闭插帧。";
        if(!EnoughRam)return "系统内存偏少：采用 Series S 保守设置，建议系统管理虚拟内存。";
        if(!a.HasVram(8))return "显存未达到约 8 GB 档位：优先降低渲染负载，关闭插帧以节约显存。";
        var p=recommended??Recommend();
        string resolution=p.ConsoleMode=="series-x"?(p.Resolution=="4k"?"Series X 4K":"Series X 1440P"):"Series S 1080P";
        string fg=p.FrameType=="fsr"?"FSR 3 2X（需 DLSS 及两套组件）":p.FrameType=="dlss"?"DLSS 2X":"关闭插帧";
        return "推荐 "+resolution+" / DLSS "+p.Dlss+" / "+fg+"。"+(p.ConsoleMode=="series-x"&&!Dedicated2K?"共享内存条件允许尝试升档，仍可能显存超预算；可切换流畅优先。":p.ConsoleMode=="series-s"&&a.SharedBoostTier&&!SharedBoostReady?"共享预算或可用系统内存不足/未知，保守推荐；可手动调整。":"实际性能以游戏测试为准。");
    }
    internal LauncherPreferences Recommend(){
        var p=new LauncherPreferences{ConsoleMode="series-s",Resolution="1440",Dlss="off",FrameType="auto",FrameCount=0,Fps="1000",Preload=false,MouseKeyboard=false,AutoGraphics=true};
        var a=Gpu;if(a==null||a.Integrated)return p;
        if(a.AmdDiscrete){if(a.AmdHighTier&&Dedicated2K)p.ConsoleMode="series-x";return p;}
        if(!a.Dlss)return p;
        bool enoughRam=EnoughRam;
        bool medium=a.HasVram(8)&&enoughRam;
        bool x=CanTry2K;
        p.Dlss=x?(a.HasVram(16)?"quality":a.HasVram(12)?"balanced":"performance"):medium?"balanced":"performance";
        p.ConsoleMode=x?"series-x":"series-s";
        if(x&&Dedicated4K){p.Resolution="4k";p.Dlss="balanced";}
        if(medium&&a.RtxSeries>=4&&a.RtxSeries<=5){p.FrameType="dlss";p.FrameCount=2;}
        else if(medium&&(a.RtxSeries==2||a.RtxSeries==3)){p.FrameType="fsr";p.FrameCount=2;}
        return p;
    }
    internal LauncherPreferences Preset(int kind){
        var p=Recommend();p.AutoGraphics=false;
        var a=Gpu;
        if(a!=null&&!a.Integrated&&a.Dlss){
            if(kind==0){p.ConsoleMode="series-s";p.Dlss="performance";}
            else if(kind==2&&CanTry2K){
                p.ConsoleMode="series-x";p.Resolution="1440";p.Dlss=a.HasVram(16)?"quality":"balanced";
                if(Dedicated4K||(a.RtxTier>=80&&a.HighTier&&a.HasVram(16)&&SharedBoostReady&&a.LocalRoom>=12*GB)){p.Resolution="4k";p.Dlss="balanced";}
            }
        }
        if(a!=null&&a.AmdDiscrete&&kind==0)p.ConsoleMode="series-s";
        return p;
    }
    internal static bool Test(){
        var i=new GraphicsAdapter{Name="AMD Radeon(TM) 880M Graphics",Vendor=0x1002,Integrated=true,MemoryKnown=true,Dedicated=512*1024*1024};
        var n=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4070 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=8*GB,Shared=16*GB,LocalBudgetKnown=true,LocalBudget=7*GB,SharedBudgetKnown=true,SharedBudget=15*GB};
        var h=new HardwareProfile{Ram=32*GB,AvailableRam=20*GB,Gpu=Choose(new[]{i,n})};
        var p=h.Recommend();if(h.Gpu!=n||p.ConsoleMode!="series-x"||p.Dlss!="performance"||p.FrameType!="dlss"||p.FrameCount!=2)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4070 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=8*GB-220*1024*1024,Shared=16*GB,LocalBudgetKnown=true,LocalBudget=7*GB,SharedBudgetKnown=true,SharedBudget=15*GB};p=h.Recommend();
        if(!h.Gpu.HasVram(8)||p.ConsoleMode!="series-x"||p.Dlss!="performance"||p.FrameType!="dlss"||p.FrameCount!=2)return false;
        p=h.Preset(0);if(p.ConsoleMode!="series-s"||p.Dlss!="performance"||p.FrameCount!=2)return false;
        p=h.Preset(2);if(p.ConsoleMode!="series-x"||p.Dlss!="balanced"||p.FrameCount!=2)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 3070 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=8*GB,Shared=16*GB,LocalBudgetKnown=true,LocalBudget=7*GB,SharedBudgetKnown=true,SharedBudget=15*GB};p=h.Recommend();if(p.ConsoleMode!="series-x"||p.Dlss!="performance"||p.FrameType!="fsr"||p.FrameCount!=2)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4060 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=8*GB,Shared=16*GB,LocalBudgetKnown=true,LocalBudget=7*GB,SharedBudgetKnown=true,SharedBudget=15*GB};p=h.Recommend();if(p.ConsoleMode!="series-x"||p.Dlss!="performance"||p.FrameType!="dlss"||p.FrameCount!=2)return false;
        h.Gpu.SharedBudgetKnown=false;p=h.Recommend();if(p.ConsoleMode!="series-s"||h.Preset(2).ConsoleMode!="series-s")return false;
        h.Gpu.SharedBudgetKnown=true;h.Gpu.SharedBudget=4*GB;if(h.Recommend().ConsoleMode!="series-s")return false;
        h.Gpu.SharedBudget=15*GB;h.Gpu.LocalBudget=5*GB;if(h.Recommend().ConsoleMode!="series-s")return false;
        h.Gpu.LocalBudget=7*GB;h.AvailableRam=8*GB;if(h.Recommend().ConsoleMode!="series-s")return false;
        h.AvailableRam=20*GB;
        h.Gpu=n;n.Shared=0;if(h.Recommend().ConsoleMode!="series-s"||h.Preset(2).ConsoleMode!="series-s")return false;n.Shared=16*GB;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4090",Vendor=0x10de,MemoryKnown=true,Dedicated=24*GB,LocalBudgetKnown=true,LocalBudget=20*GB};if(h.Recommend().Resolution!="4k"||h.Preset(2).Resolution!="4k")return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4080",Vendor=0x10de,MemoryKnown=true,Dedicated=16*GB,Shared=16*GB,LocalBudgetKnown=true,LocalBudget=14*GB,SharedBudgetKnown=true,SharedBudget=15*GB};if(h.Recommend().Resolution!="1440"||h.Preset(2).Resolution!="4k")return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4050 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=6*GB};p=h.Recommend();if(h.Gpu.HasVram(8)||p.FrameCount!=0||p.Dlss!="performance")return false;
        h.Gpu=i;p=h.Recommend();if(p.Dlss!="off"||p.FrameCount!=0||p.ConsoleMode!="series-s")return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 3060",Vendor=0x10de,MemoryKnown=true,Dedicated=12*GB};p=h.Recommend();if(p.ConsoleMode!="series-s"||p.Dlss!="balanced"||p.FrameType!="fsr"||p.FrameCount!=2)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4070",Vendor=0x10de,MemoryKnown=true,Dedicated=12*GB-4*1024*1024};p=h.Recommend();if(p.ConsoleMode!="series-x"||p.Dlss!="balanced"||p.FrameCount!=2)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA RTX A4000",Vendor=0x10de,MemoryKnown=true,Dedicated=16*GB};p=h.Recommend();if(p.ConsoleMode!="series-s"||p.FrameCount!=0)return false;
        h.Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4060 Laptop GPU",Vendor=0x10de,MemoryKnown=false};p=h.Recommend();if(p.ConsoleMode!="series-s"||p.Dlss!="performance"||p.FrameCount!=0)return false;
        h.Gpu=new GraphicsAdapter{Name="AMD Radeon RX 7900 XTX",Vendor=0x1002,MemoryKnown=true,Dedicated=24*GB};p=h.Recommend();if(p.Dlss!="off"||p.FrameCount!=0||p.ConsoleMode!="series-x")return false;
        h.Gpu=new GraphicsAdapter{Name="AMD Radeon RX 6600",Vendor=0x1002,MemoryKnown=true,Dedicated=8*GB};p=h.Recommend();if(p.Dlss!="off"||p.FrameCount!=0||p.ConsoleMode!="series-s")return false;
        h.Gpu=n;h.Ram=16*GB;p=h.Recommend();return p.ConsoleMode=="series-s"&&p.FrameCount==0&&p.Dlss=="performance";
    }
}
