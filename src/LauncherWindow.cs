using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Reflection;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

sealed partial class LauncherWindow {
    static readonly string[] DlssLabels={"质量 Quality（更清晰）","平衡 Balanced（画质与帧率折中）","性能 Performance（更省）","超级性能 Ultra Performance（最省）","DLAA（原生抗锯齿）","关闭 Off（不用 DLSS）"};
    static readonly string[] SeriesSDlssLabels={"质量","均衡","性能","超级性能","","游戏原生 · DLSS 关闭"};
    readonly Window window;
    readonly TextBox game;
    readonly TextBlock status,hint,badge,placeholder,versionLabel;
    readonly Button launch,update,precompile;
    readonly ComboBox console,res,dlss,fgType,framegen,fps;
    readonly CheckBox preload,mnk;
    readonly bool testMode;
    bool busy=true,updating=false;
    int seriesXRes=0;
    string seriesSOutput="1080";
    VictoryBinary binary=new VictoryBinary();
    DispatcherTimer saveTimer;
    RuntimeManager runtime;
    TextBlock taskStatus,cacheStatus,hardwareStatus,hardwarePreset;
    HardwareProfile hardware;
    bool autoGraphics=true,preferencesLocked=false,capabilityLoading=false;
    VictoryCapabilities capabilities=new VictoryCapabilities();
    BackgroundWorker updateWorker;
    string cacheNotice="缓存管理 · 更新不会主动清理缓存";
    CacheWindow cacheWindow;
    ComboBox layerChoice,larpConsole;
    string larpProblem="",larpVersion="",darnerHomeGraphics="",larpSaveStatus="";
    string larpHash="",confirmedLarpHash="";
    bool LarpManualConfirmed{get{return VictoryUpdater.EqualHash(larpHash,confirmedLarpHash);}}
    bool UsesLarp{get{return Choice<string>(layerChoice)=="larp";}}
    T Find<T>(string n) where T:FrameworkElement{
        var c=window.FindName(n) as T;
        if(c==null)throw new InvalidOperationException("Missing XAML element: "+n);
        return c;
    }
    public LauncherWindow(bool test){
        testMode=test;
        window=LauncherResources.LoadWindow();
        string version=Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        Find<TextBlock>("SidebarVersion").Text="VCC / "+version;
        Find<TextBlock>("FooterVersion").Text="UI "+version+"  /  独立启动器";
        var best=LauncherResources.LoadIcon();
        window.Icon=best;Find<Image>("AppIcon").Source=best;InitHomeBanner();
        var area=SystemParameters.WorkArea;
        window.Width=Math.Min(window.Width,area.Width-24);
        window.Height=Math.Min(window.Height,area.Height-24);window.MaxHeight=area.Height;
        game=Find<TextBox>("GameDirectory");status=Find<TextBlock>("Status");
        hint=Find<TextBlock>("Hint");badge=Find<TextBlock>("VerifyBadge");
        placeholder=Find<TextBlock>("Placeholder");versionLabel=Find<TextBlock>("VersionLabel");
        launch=Find<Button>("LaunchGame");update=Find<Button>("UpdateLatest");precompile=Find<Button>("Precompile");
        console=Find<ComboBox>("ConsoleMode");res=Find<ComboBox>("Resolution");dlss=Find<ComboBox>("DlssMode");
        fgType=Find<ComboBox>("FrameType");framegen=Find<ComboBox>("FrameCount");fps=Find<ComboBox>("FrameLimit");
        preload=Find<CheckBox>("Preload");mnk=Find<CheckBox>("MouseKeyboard");
        preload.ToolTip="勾选后，每次启动都会主动请求预编译。未勾选时，兼容层仍可能在首次启动或缓存缺失时自动预热。";
        framegen.ToolTip="高倍数需要硬件和兼容层支持。开启后若出现闪黑、卡顿或操作延迟，可先关闭插帧对照。";
        fps.ToolTip="帧率波动明显时，可以试一个游戏能持续达到的上限。";
        Fill(console,GraphicsOptions.ConsoleModes,"Series X · 画质优先","Series S · 负载较低");
        Fill(dlss,GraphicsOptions.DlssModes,DlssLabels);
        Fill(fgType,GraphicsOptions.FrameTypes,"自动（按显卡选择）","NVIDIA DLSS 插帧","FSR 3 插帧（需 DLSS）","AMD FSR 4 / 3.1","游戏自身缩放（关闭插帧）");
        Fill(framegen,GraphicsOptions.FrameCounts,"关闭（便于排查卡顿或闪黑）","2X（可先试）","3X","4X","5X","6X");
        Fill(fps,GraphicsOptions.FrameLimits,"无上限","30 FPS","40 FPS","60 FPS","120 FPS","144 FPS","240 FPS");
        WireDarnerOptions();
        layerChoice=Find<ComboBox>("CompatibilityLayer");
        larpConsole=Find<ComboBox>("LarpConsole");
        Fill(layerChoice,new[]{"darner","larp"},"Darner","Larp");
        Fill(larpConsole,GraphicsOptions.ConsoleModes,"Series X · 画质优先","Series S · 负载较低");
        Select(larpConsole,"series-s");
        WireLarpOptions();
        Find<Button>("Minimize").Click+=delegate{window.WindowState=WindowState.Minimized;};
        Find<Button>("Maximize").Click+=delegate{window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};
        Find<Button>("CloseWindow").Click+=delegate{window.Close();};
        Find<Button>("Browse").Click+=delegate{Choose();};
        hardware=testMode?HardwareProfile.TestDesktop():HardwareProfile.Detect();
        hardwareStatus=Find<TextBlock>("HardwareStatus");hardwarePreset=Find<TextBlock>("HardwarePreset");
        Find<Button>("RestoreDefaults").Click+=delegate{if(!testMode)hardware=HardwareProfile.Detect();Defaults();};
        Find<Button>("HardwareInfo").Click+=delegate{ModernDialog.Show(window,hardware.Details+"\n\n"+hardware.RecommendationReason(),"本机硬件检测",MessageBoxButton.OK,MessageBoxImage.Information);};
        Find<Button>("OpenDataFolder").Click+=delegate{OpenData();};
        Find<Button>("ClearShaders").Click+=delegate{ShowCache();};
        Find<Button>("GitHub").Click+=delegate{OpenLayerReleases();};
        Find<Button>("ProgramFolder").Click+=delegate{OpenProgramFolder();};
        launch.Click+=delegate{Launch();};update.Click+=delegate{UpdateLatest();};
        taskStatus=Find<TextBlock>("TaskStatus");cacheStatus=Find<TextBlock>("CacheStatus");
        Find<Button>("TaskManager").Click+=delegate{runtime.Show();};
        Find<Button>("EnvironmentCheck").Click+=delegate{ShowDiagnostics();};
        precompile.Click+=delegate{Precompile();};
        Defaults();
        try{
            string recovery="";var saved=testMode?null:LauncherPreferences.LoadRecover(LauncherPreferences.PathName,out recovery);
            if(recovery!="")ModernDialog.Show(window,recovery,"配置恢复");
            if(saved!=null){
                CacheLocation.OverrideDirectory=saved.CacheDirectory;
                ApplyPreferences(saved);
                if(saved.AutoGraphics)Defaults();
            }
            else if(!testMode&&recovery==""){
                if(File.Exists(Program.ShellPath))game.Text=File.ReadAllText(Program.ShellPath).Trim();
                string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
                string menu=Program.MenuPath(true,cwd);
                bool darner=VictoryUpdater.Inspect(Program.Exe).Darner;
                bool newSettings=darner&&File.Exists(menu);
                if(!newSettings)menu=Path.Combine(Program.DataHome(darner,cwd),"victory-settings.txt");
                if(File.Exists(menu)){LoadLegacyMenu(menu,newSettings?"DARNER_":"VICTORY_");autoGraphics=false;}
            }
        }catch(Exception e){if(!testMode){preferencesLocked=true;Error("配置无法安全读取或保留，已暂停自动写入。请先检查原配置文件。\n"+e.Message);}}
        saveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        saveTimer.Tick+=delegate{saveTimer.Stop();SavePreferencesQuietly();};
        foreach(ComboBox c in new[]{console,res,dlss,fgType,framegen,fps})c.SelectionChanged+=OnGraphicsSelection;
        game.TextChanged+=delegate{larpSaveStatus="";RefreshCacheNotice();RefreshState();RefreshGraphicsComponents();RefreshLarpOptions();QueueSave();};
        preload.Checked+=delegate{QueueSave();};preload.Unchecked+=delegate{QueueSave();};
        mnk.Checked+=delegate{QueueSave();};mnk.Unchecked+=delegate{QueueSave();};
        runtime=new RuntimeManager(window,delegate{return updating;},delegate{return binary.Darner;},
            delegate{return CacheLocation.WorkingDirectory(game.Text.Trim());},RefreshState,testMode);
        layerChoice.SelectionChanged+=delegate{if(!busy){RefreshBinary();CheckLarpSavesOnSelection();QueueSave();}};
        window.Loaded+=delegate{if(!testMode){StartCapabilityProbe();CheckLarpSavesOnSelection();}};
        window.Activated+=delegate{if(!updating){runtime.RefreshProcesses();RefreshBinary();RefreshGraphicsComponents();if(Find<FrameworkElement>("PageMods").IsVisible)RefreshMods();}};
        window.Closing+=OnMainClosing;
        window.Closed+=delegate{runtime.StopTimer();DisposeTray();};
        busy=false;UpdateOptions();RefreshBinary();WireNavigation();InitVccUpdate();if(!testMode)SavePreferencesQuietly();
    }
    void Fill<T>(ComboBox c,T[] values,params string[] labels){
        if(values.Length!=labels.Length)throw new ArgumentException("画质选项和显示名称数量不一致："+c.Name);
        for(int i=0;i<values.Length;i++)c.Items.Add(new ComboBoxItem{Tag=values[i],Content=labels[i]});
        c.SelectedIndex=0;
    }
    string Get(Dictionary<string,string> d,string key,string fallback){string v;return d.TryGetValue(key,out v)?v:fallback;}
    static ComboBoxItem FindChoice(ComboBox c,object value){
        foreach(ComboBoxItem item in c.Items)if(Equals(item.Tag,value))return item;
        return null;
    }
    void Select(ComboBox c,object value){
        var item=FindChoice(c,value);
        if(item!=null)c.SelectedItem=item;
    }
    T Choice<T>(ComboBox c){return (T)((ComboBoxItem)c.SelectedItem).Tag;}
    void Defaults(){
        var p=hardware.Recommend();
        if(hardware.MonitorHz<100&&fps.SelectedItem!=null)p.Fps=Choice<string>(fps);
        ApplyGraphicsOnly(p);
    }
    void LoadLegacyMenu(string menu,string prefix){
        var d=Program.ReadSettings(menu);
        Select(console,Get(d,prefix+"MENU_CONSOLE","series-s"));
        seriesXRes=Math.Max(0,Array.IndexOf(GraphicsOptions.Resolutions,Get(d,prefix+"MENU_RES","1440")));
        string output=Get(d,prefix+"MENU_S_OUT","");seriesSOutput=output=="1440"||output=="4k"?output:"1080";
        Select(dlss,Get(d,prefix+"MENU_DLSS","balanced"));
        Select(fgType,Get(d,prefix+"MENU_FG_TYPE","dlss"));
        int f;if(Int32.TryParse(Get(d,prefix+"MENU_FRAMEGEN","2"),out f))Select(framegen,f==1?2:f);
        Select(fps,Get(d,prefix+"MENU_FPS","1000"));mnk.IsChecked=Get(d,prefix+"MNK","0")=="1";
    }
    void OnGraphicsSelection(object sender,SelectionChangedEventArgs e){
        if(busy)return;
        if(sender==res){
            if(Choice<string>(console)=="series-s")seriesSOutput=Choice<string>(res);
            else seriesXRes=res.SelectedIndex;
        }
        autoGraphics=false;UpdateOptions();QueueSave();
    }
    void UpdateOptions(){
        if(busy)return;busy=true;
        bool s=Choice<string>(console)=="series-s";
        string frameType=Choice<string>(fgType);
        bool pcFsr=DarnerOptions.PcFsr(frameType,hardware,binary.HasDarnerOptions);
        bool native=frameType=="native";
        if(pcFsr||native)Select(dlss,"off");
        else if(s&&Choice<string>(dlss)=="dlaa")Select(dlss,"quality");
        Find<TextBlock>("DlssLabel").Text=s?"内部渲染尺寸 / DLSS":"DLSS 超分辨率（NVIDIA）";
        for(int i=0;i<dlss.Items.Count;i++){
            var item=(ComboBoxItem)dlss.Items[i];
            string value=(string)item.Tag;
            item.Content=!s?DlssLabels[i]:value=="dlaa"?"DLAA（Series S 不支持）":Program.SeriesSRenderPixels(value)+"（"+SeriesSDlssLabels[i]+"）";
        }
        dlss.IsEnabled=!pcFsr&&!native;
        string dlssMode=Choice<string>(dlss);
        bool off=dlssMode=="off",dlaa=dlssMode=="dlaa";
        if(s){
            if(res.Items.Count==0||!Equals(((ComboBoxItem)res.Items[0]).Tag,"1080")){
                res.Items.Clear();Fill(res,GraphicsOptions.SeriesSOutputs,"1080P · 默认输出","1440P · 需要超分","4K · 需要超分，负载更高");
            }
            Select(res,GraphicsOptions.SeriesSCanEnlarge(dlssMode,frameType,binary.HasDarnerOptions&&pcFsr)?seriesSOutput:"1080");
        }else{
            if(res.Items.Count==0||!Equals(((ComboBoxItem)res.Items[0]).Tag,"1440")){
                res.Items.Clear();Fill(res,GraphicsOptions.Resolutions,"1440P · 原生输出","1080P 场景 → 1440P（较省）","4K · 更清晰、负载更高");
            }
            res.SelectedIndex=seriesXRes;
        }
        bool dlssFg=frameType=="dlss"||frameType=="auto"&&hardware.Gpu!=null&&hardware.Gpu.RtxSeries>=4;
        framegen.IsEnabled=pcFsr||(!off&&(!dlaa||dlssFg));
        if(!framegen.IsEnabled)Select(framegen,0);
        else if(GraphicsOptions.UsesFsr(frameType,pcFsr)&&Choice<int>(framegen)>2)Select(framegen,2);
        var suggested=hardware.Recommend();
        string reason=hardware.RecommendationReason();
        string output=Choice<string>(res);
        string outputText=s?(output=="4k"?"4K 输出":output+"P 输出"):"Series X · "+(output=="4k"?"4K 输出":output=="1080to1440"?"1080P 场景 → 1440P":"1440P 输出");
        string renderText=pcFsr?(binary.HasDarnerOptions?"AMD FSR 4 / 3.1（质量）":"PC FSR 实验模式（质量）"):off?"游戏自身缩放":"DLSS "+(s?SeriesSDlssLabels[dlss.SelectedIndex]:dlssMode);
        if(s&&!pcFsr)renderText=Program.SeriesSRenderPixels(dlssMode)+" 渲染（"+renderText+"）";
        string mode=outputText+" · "+renderText;
        hint.Text=mode+" | "+(pcFsr?"使用 AMD 超分组件；插帧可关闭或设为 2X，实际支持以 Darner 日志为准。":reason);
        RefreshGraphicsComponents();
        hardwareStatus.Text=hardware.Footer;hardwareStatus.ToolTip=hardware.Details;
        hardwareStatus.Foreground=UiStyle.Brush(hardware.Gpu==null||hardware.Gpu.Integrated?"#E7BB79":"#A8E05F");
        string suggestedOutput=suggested.ConsoleMode=="series-s"?"Series S 1080P":suggested.Resolution=="4k"?"Series X 4K":suggested.Resolution=="1080to1440"?"Series X 1080P → 1440P":"Series X 1440P";
        hardwarePreset.Text=(autoGraphics?"自动配置":"手动设置")+" · 本机推荐 "+suggestedOutput+" / "+(suggested.Dlss=="off"?"游戏自身缩放":(suggested.Dlss=="dlaa"?"DLAA":"DLSS "+suggested.Dlss))+" / "+(suggested.FrameCount==0?"关闭插帧":"DLSS "+suggested.FrameCount+"X");
        hardwarePreset.ToolTip=reason;
        int frames=Choice<int>(framegen);
        darnerHomeGraphics=mode+" · "+(frames==0?"插帧关闭":frames+"X 插帧");
        if(!UsesLarp)Find<TextBlock>("HomeGraphics").Text=darnerHomeGraphics;
        busy=false;RefreshCapabilityUi();if(runtime!=null)RefreshState();
    }
    string GameFile(){try{return String.IsNullOrWhiteSpace(game.Text)?"":Path.Combine(game.Text.Trim(),Program.GameName);}catch{return "";}}
    void RefreshCacheNotice(){cacheNotice=UsesLarp?"Larp 缓存 · "+LarpLayer.Cache:CacheHistory.ShortNotice(binary,game.Text.Trim());}
    void RefreshBinary(){
        bool hadDarnerOptions=binary.HasDarnerOptions;
        if(UsesLarp)larpProblem=LarpLayer.Inspect(out larpVersion,out larpHash);
        else binary=VictoryUpdater.Inspect(Program.Exe);
        if(!VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash))capabilities=new VictoryCapabilities();
        if(binary.HasDarnerOptions!=hadDarnerOptions)UpdateOptions();
        RefreshLayerUi();RefreshCacheNotice();RefreshState();RefreshCapabilityUi();if(window.IsLoaded&&!testMode)StartCapabilityProbe();
    }
    const string TestPrecompileNotice="测试版本不能提前编译，请直接进入游戏。";
    string PrecompileNotice(){
        if(!UsesLarp)return "";
        return LarpLayer.IsCandidate(larpVersion)?TestPrecompileNotice:"Larp 暂不支持全量预编译，请直接进入游戏。";
    }
    void RefreshLayerUi(){
        bool larp=UsesLarp;
        Find<FrameworkElement>("LarpGraphics").Visibility=larp?Visibility.Visible:Visibility.Collapsed;
        Find<FrameworkElement>("DarnerGraphics").Visibility=larp?Visibility.Collapsed:Visibility.Visible;
        Find<Button>("OpenLarpFolder").Visibility=larp?Visibility.Visible:Visibility.Collapsed;
        Find<TextBlock>("CachePageTitle").Text=larp?"Larp 缓存":"着色器预编译";
        string precompileNotice=PrecompileNotice();
        Find<TextBlock>("CachePageDetail").Text=larp?precompileNotice+" 启动时可等待已知管线预热，首次遇到的新场景或特效会在游戏中补编。":
            "提前转换着色器和预热全部已知渲染管线，减少首次进入游戏时的卡顿。编译可以中断后继续，日志中可能出现上游不支持的转换项。";
        string cacheNotice=larp?LarpLayer.CacheNotice(larpVersion):"";
        if(cacheNotice!="")Find<TextBlock>("CachePageDetail").Text=cacheNotice+"\n"+Find<TextBlock>("CachePageDetail").Text;
        else if(!larp&&binary.UsesDarnerRun)
            Find<TextBlock>("CachePageDetail").Text+="\n"+DarnerOptions.RunNotice;
        else if(!larp&&binary.UsesDarnerSettingsV3)
            Find<TextBlock>("CachePageDetail").Text+="\n"+DarnerOptions.SettingsV3Notice;
        Find<FrameworkElement>("DarnerCacheHelp").Visibility=larp?Visibility.Collapsed:Visibility.Visible;
        Find<Button>("ClearShaders").Content=larp?"打开 Larp 缓存目录":"打开缓存管理";
        Find<TextBlock>("SettingsKey").Text=larp?"F10":"F1";
        Find<TextBlock>("MonitorKey").Text=larp?"F9":"F3";
        Find<Button>("GitHub").Content=larp?"Larp 发布页":"Darner 发布页";
        Find<TextBlock>("LayerUpdateHelp").Text=larp?"点击「获取 Larp」打开官方发布列表。首次安装请选择与你的系统和显卡匹配的 FULL 包。VCC 可校验 Windows NVIDIA 的 v1.3.1 正式版，也支持 v1.3.0 和已适配的候选版。升级请按发布说明保留 data 和 cache。":
            "顶部「更新兼容层」默认从 GTA HUB 查询 Darner 正式版。查询失败时可更换仓库地址；无 EXE 附件时，按发布页的说明下载。"+
            (binary.UsesDarnerRun?"\n"+DarnerOptions.RunNotice:binary.UsesDarnerSettingsV3?"\n"+DarnerOptions.SettingsV3Notice:"");
        update.Content=larp?"获取 Larp":"更新兼容层";
        if(larp){
            Find<TextBlock>("LarpRayTracingStatus").Text=LarpLayer.RayTracingStatus(RuntimeManager.LogDirectory);
            RefreshLarpOptions();
        }
        else Find<TextBlock>("HomeGraphics").Text=darnerHomeGraphics;
    }
    void StartCapabilityProbe(){
        if(UsesLarp||testMode||capabilityLoading||updating||!binary.CanRun||VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash)||Running())return;
        capabilityLoading=true;var b=binary;
        Find<TextBlock>("CapabilityStatus").Text="正在读取兼容层命令行帮助…";
        var worker=new BackgroundWorker();
        worker.DoWork+=delegate(object s,DoWorkEventArgs e){e.Result=VictoryCapabilities.Detect(b);};
        worker.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){
            capabilityLoading=false;if(e.Error==null&&b.Matches(binary))capabilities=(VictoryCapabilities)e.Result;
            RefreshCapabilityUi();RefreshState();
        };worker.RunWorkerAsync();
    }
    bool EnsureCapabilities(string cmd,LauncherPreferences p=null,bool all=false){
        if(!VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash)||!capabilities.Known)capabilities=VictoryCapabilities.Detect(binary);
        RefreshCapabilityUi();
        string problem=p!=null?capabilities.PlayProblem(p):capabilities.CommandProblem(cmd,all);
        if(problem!=""){
            Error(problem);return false;
        }
        return true;
    }
    bool SetSupportedValues(ComboBox combo,string flag,bool known){
        bool hasUnsupported=false;
        foreach(ComboBoxItem item in combo.Items)
            if(item.Tag is string){
                var value=(string)item.Tag;
                item.IsEnabled=!known||capabilities.Value(flag,flag=="--fg-type"?GraphicsOptions.DarnerFrameType(value):value);
                hasUnsupported|=!item.IsEnabled;
            }
        return hasUnsupported;
    }
    void RefreshCapabilityUi(){
        if(UsesLarp){
            Find<TextBlock>("CapabilityStatus").Text=LarpVerificationStatus();
            return;
        }
        bool known=capabilities.Known&&VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash);
        var label=Find<TextBlock>("CapabilityStatus");
        label.Text=capabilityLoading?"正在检测兼容层命令行…":known?capabilities.Summary:capabilities.Error!=""?capabilities.Summary:"参数能力待检测 · 仅执行可信兼容层";
        var selected=CapturePreferences();
        string problem=known?capabilities.PlayProblem(selected):"尚未确认当前兼容层参数；启动前将检查。";
        string skipped=known?capabilities.SkippedSettings(selected):"";
        SetGraphicsNotice("CapabilityWarning",problem!=""?problem:skipped!=""?"此版本将跳过："+skipped+"。":"");
        bool seriesS=Choice<string>(console)=="series-s";
        string dlssMode=Choice<string>(dlss),frameType=Choice<string>(fgType);
        bool pcFsr=DarnerOptions.PcFsr(frameType,hardware,binary.HasDarnerOptions);
        bool fsr=GraphicsOptions.UsesFsr(frameType,pcFsr);
        bool modern=binary.UsesDarnerRun;
        bool legacyKnown=known&&!modern;
        bool canSetFrames=!known||modern||capabilities.Flag("--framegen");
        bool canSelectSeriesS=!known||(capabilities.UsesRun?capabilities.Value("--console","series-s"):capabilities.Flag("--series-s"));
        ((ComboBoxItem)console.Items[1]).IsEnabled=canSelectSeriesS;
        res.IsEnabled=!seriesS||GraphicsOptions.SeriesSCanEnlarge(dlssMode,frameType,binary.HasDarnerOptions&&pcFsr);
        res.ToolTip=seriesS?"开 DLSS 或新版 AMD 超分后可选较高输出；游戏自身缩放使用 1080P。":null;
        if(seriesS)foreach(ComboBoxItem item in res.Items)if(Equals(item.Tag,"4k"))item.IsEnabled=binary.HasDarnerOptions;
        var unavailableGroups=new List<string>();
        if(!canSelectSeriesS)unavailableGroups.Add("Series S");
        if(!seriesS&&SetSupportedValues(res,"--res",legacyKnown))unavailableGroups.Add("输出模式");
        if(SetSupportedValues(dlss,"--dlss",legacyKnown)&&dlss.IsEnabled)unavailableGroups.Add("DLSS 档位");
        if(seriesS)foreach(ComboBoxItem item in dlss.Items)
            if(Equals(item.Tag,"dlaa"))item.IsEnabled=false;
        if(SetSupportedValues(fgType,"--fg-type",legacyKnown))unavailableGroups.Add("图形 / 插帧技术");
        foreach(ComboBoxItem item in framegen.Items){
            int count=(int)item.Tag;
            item.IsEnabled=count==0||canSetFrames&&(!fsr||count<=2);
        }
        if(SetSupportedValues(fps,"--fps",legacyKnown))unavailableGroups.Add("帧率上限");
        if(!modern)foreach(ComboBoxItem item in fps.Items)
            if(DarnerOptions.RunOnlyFps((string)item.Tag))item.IsEnabled=false;
        preload.IsEnabled=!known||modern||capabilities.Flag("--preload");
        bool canSelectFsr=!known||modern||capabilities.Value("--fg-type","fsr4");
        Find<Button>("ExperimentalFsr").IsEnabled=canSelectFsr;
        RefreshGraphicsLocks(seriesS,pcFsr,fsr,canSetFrames,binary.HasDarnerOptions&&canSelectFsr,unavailableGroups);
        RefreshDarnerOptions();
    }
    void RefreshGraphicsLocks(bool seriesS,bool pcFsr,bool fsr,bool canSetFrames,bool amdFsrReady,List<string> unavailableGroups){
        var notes=new List<string>();
        var gpu=hardware.Gpu;
        bool amd=DarnerOptions.AutoAmd(gpu);
        bool rtx=gpu!=null&&gpu.Dlss;
        const string upgrade="点「更新兼容层」，安装支持该选项的 Darner 版本。";
        string enableUpscaling=amd?(amdFsrReady?"将「图形 / 插帧技术」改为「AMD FSR 4 / 3.1」":
            "先通过「更新兼容层」安装支持 AMD 超分的版本，再选择 AMD FSR"):
            (dlss.IsEnabled?"":"将「图形 / 插帧技术」改为「NVIDIA DLSS 插帧」，再")+"在 DLSS 菜单选择一个超分档位";
        if(!res.IsEnabled){
            string action=amd||rtx?enableUpscaling+"，再选输出分辨率。":"需要支持 DLSS 或 AMD FSR 超分的显卡及兼容层。";
            notes.Add("输出模式：当前未使用兼容的超分，Series S 只输出 1080P。要选 1440P / 4K，"+action+"插帧可继续关闭。");
        }else if(seriesS&&!binary.HasDarnerOptions){
            notes.Add("4K 输出：当前兼容层未开放 Series S 4K。"+upgrade);
        }
        if(!dlss.IsEnabled){
            notes.Add("内部渲染 / DLSS："+(pcFsr?"当前使用 AMD FSR 超分":"「游戏自身缩放」使用游戏原生渲染")+"。要改 DLSS 档位，需要 NVIDIA RTX 并切换到 NVIDIA DLSS。");
        }else if(seriesS){
            notes.Add("DLAA：Series S 不支持原生抗锯齿档位。使用支持 DLAA 的兼容层，切换到 Series X 后即可选择。");
        }
        if(!canSetFrames){
            notes.Add("插帧倍数：当前兼容层未提供插帧选项。"+upgrade);
        }else if(!framegen.IsEnabled){
            if(Choice<string>(dlss)=="dlaa"){
                notes.Add("插帧倍数：DLAA 下仅支持 NVIDIA DLSS 插帧。RTX 40 或更新可选择 NVIDIA DLSS 插帧，或改用 DLSS 超分档位以使用其他支持的插帧方式。");
            }else{
                string action=amd?enableUpscaling+"，再选择 2X。":
                    rtx?enableUpscaling+"，再选显卡支持的插帧技术和倍数。":"需切换到显卡和兼容层支持的超分与插帧技术。";
                notes.Add("插帧倍数：当前未开启兼容的超分，插帧保持关闭。"+action);
            }
        }else if(fsr){
            notes.Add("更高插帧倍数：当前 FSR 最多 2X。要用更高倍数，需支持该倍数的显卡和 NVIDIA DLSS 插帧。");
        }
        if(unavailableGroups.Count>0)
            notes.Add(String.Join("、",unavailableGroups)+"：部分选项未获当前兼容层支持。"+upgrade);
        SetGraphicsNotice("GraphicsLocks",String.Join("\n",notes));
    }
    void SetGraphicsNotice(string name,string text){
        var notice=Find<TextBlock>(name);
        notice.Text=text;
        notice.Visibility=text==""?Visibility.Collapsed:Visibility.Visible;
    }
    void RefreshState(){
        bool hasGame=File.Exists(GameFile()),larp=UsesLarp;
        bool occupied=runtime!=null&&runtime.IsBusy;
        bool idle=!updating&&!occupied,darnerActions=idle&&!larp;
        precompile.IsEnabled=idle;
        string notice=PrecompileNotice();
        precompile.ToolTip=notice!=""?notice:!larp&&binary.Usable&&!binary.CanRun?
            "点击后先确认手动版本的来源，再检查全量预编译支持。":"点击后检查当前兼容层是否支持全量预编译。";
        Find<Button>("RollbackVersion").IsEnabled=darnerActions&&File.Exists(VictoryUpdater.RollbackPath);
        Find<Button>("SelectRelease").IsEnabled=darnerActions;
        bool canCancel=updating&&updateWorker!=null;
        Find<Button>("CancelUpdate").IsEnabled=canCancel&&!vccUpdating;
        Find<Button>("CancelVccUpdate").IsEnabled=canCancel&&vccUpdating;
        Find<Button>("ClearShaders").IsEnabled=!updating;
        Find<Button>("UpdateVcc").IsEnabled=idle;
        Find<TextBox>("VccRepo").IsEnabled=!updating;
        update.IsEnabled=layerChoice.IsEnabled=idle;
        Find<FrameworkElement>("LarpGraphicsFields").IsEnabled=idle;
        Find<FrameworkElement>("LarpAdvancedFields").IsEnabled=idle;
        Find<Button>("CheckCapabilities").IsEnabled=idle;
        if(runtime!=null){taskStatus.Text=runtime.Summary;taskStatus.Foreground=UiStyle.Brush(occupied||updating?"#E7BB79":"#A8E05F");cacheStatus.Text=cacheNotice;Find<TextBlock>("TasksSummary").Text=runtime.Summary;}
        placeholder.Visibility=String.IsNullOrEmpty(game.Text)?Visibility.Visible:Visibility.Collapsed;
        const string chooseGame="请选择自己的游戏数据目录后启动。";
        bool verified,usable;
        string gameStatus;
        if(larp){
            usable=larpProblem=="";
            verified=usable&&larpVersion!="";
            versionLabel.Text=verified?"Larp "+larpVersion+(LarpLayer.IsCandidate(larpVersion)?" · 测试版":""):usable?"Larp 手动版本":"Larp 待验证";
            badge.Text=verified?"● Larp SHA-256 校验通过":usable?(LarpManualConfirmed?"● 手动版本 · 已确认":"● 手动版本 · 哈希未匹配"):"● Larp 需要安装或验证";
            gameStatus=!usable?larpProblem:hasGame?"已检测到游戏主程序 · 可在 VCC 画质页设置 Larp。":chooseGame;
            if(usable&&!verified)gameStatus+="\n"+LarpVerificationStatus();
            if(usable&&hasGame&&larpSaveStatus!="")gameStatus+="\n"+larpSaveStatus;
        }else{
            verified=binary.Verified;usable=binary.Usable;
            versionLabel.Text=verified?(binary.Darner?"Darner ":"VIctory ")+binary.Tag:usable?"手动版本（未识别）":"未安装";
            badge.Text=verified?"● SHA-256 校验通过":usable?(binary.UserTrusted?"● 手动版本 · 已确认":"● 手动版本 · 待确认"):"● 兼容层不可用";
            gameStatus=!usable?binary.Error+" · 可点击更新兼容层。":hasGame?"已检测到游戏主程序 · 画质设置已独立保存在启动器。":chooseGame;
        }
        badge.Foreground=UiStyle.Brush(verified?"#A8E05F":"#F2A077");
        status.Foreground=UiStyle.Brush(usable&&hasGame?"#B0D98A":"#D7AF79");
        status.Text=gameStatus;
    }
    LauncherPreferences CapturePreferences(){
        var p=new LauncherPreferences{GameDirectory=game.Text.Trim(),CacheDirectory=CacheLocation.OverrideDirectory,ConsoleMode=Choice<string>(console),Resolution=GraphicsOptions.Resolutions[seriesXRes],SeriesSOutput=seriesSOutput,Dlss=Choice<string>(dlss),FrameType=Choice<string>(fgType),FrameCount=Choice<int>(framegen),Fps=Choice<string>(fps),Preload=preload.IsChecked==true,MouseKeyboard=mnk.IsChecked==true,AutoGraphics=autoGraphics};
        CaptureLayerOptions(p);
        p.DarnerRigRows=new Dictionary<string,string>(darnerRigRows);
        return p;
    }
    void ApplyPreferences(LauncherPreferences p){
        Select(layerChoice,p.CompatibilityLayer);Select(larpConsole,p.LarpConsoleMode);
        SetLarpGraphics(p.LarpGraphics);
        autoGraphics=p.AutoGraphics;game.Text=p.GameDirectory??"";seriesXRes=Math.Max(0,Array.IndexOf(GraphicsOptions.Resolutions,p.Resolution));seriesSOutput=p.SeriesSOutput;
        Select(console,p.ConsoleMode);Select(dlss,p.Dlss);
        Select(fgType,p.FrameType);Select(fps,p.Fps);Select(framegen,p.FrameCount);
        preload.IsChecked=p.Preload;mnk.IsChecked=p.MouseKeyboard;
        SetDarnerOptions(p);
    }
    void QueueSave(){if(busy||testMode||saveTimer==null)return;saveTimer.Stop();saveTimer.Start();}
    void SavePreferences(){if(!testMode){if(preferencesLocked)throw new InvalidOperationException("配置保护已启用，请先检查或移走不兼容的原配置，再重启。");CapturePreferences().Save(LauncherPreferences.PathName);}}
    void SavePreferencesQuietly(){try{SavePreferences();}catch(Exception e){status.Text="无法保存启动器设置："+e.Message;}}
    void Choose(){
        try{
            using(var d=new Forms.FolderBrowserDialog{Description="选择包含 "+Program.GameName+" 的游戏目录",ShowNewFolderButton=false}){
                if(Directory.Exists(game.Text))d.SelectedPath=game.Text;
                if(d.ShowDialog()==Forms.DialogResult.OK){game.Text=d.SelectedPath;SavePreferences();}
            }
        }catch(Exception e){Error(e.Message);}
    }
    bool Running(){return (runtime!=null&&runtime.OwnActive)||(!testMode&&RuntimeProcess.Any());}
    string LarpVerificationStatus(){
        string cacheNotice=LarpLayer.CacheNotice(larpVersion);
        if(larpProblem!="")return larpProblem;
        if(larpVersion!="")return "Larp "+larpVersion+" · Windows NVIDIA · SHA-256 验证通过"+
            (cacheNotice!=""?"\n"+cacheNotice:"");
        return LarpLayer.ManualNotice+(LarpManualConfirmed?" 已在本次打开 VCC 时确认。":" 启动时可确认继续。");
    }
    bool ConfirmManualLarp(string hash){
        if(larpVersion!=""||LarpManualConfirmed)return true;
        string message=LarpLayer.ManualNotice+"请确认这是你信任的 Windows 版 Larp。\n\n"+
            LarpLayer.Executable+"\nSHA-256 "+hash+"\n\n是否继续启动？";
        if(ModernDialog.Show(window,message,"确认手动 Larp",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        LarpLayer.ConfirmLaunchIdentity(hash);
        confirmedLarpHash=hash;
        return true;
    }
    bool ConfirmBinary(){
        RefreshBinary();
        if(!binary.Usable){
            Error(binary.Error+"。\n\n请通过「更新兼容层」安装，或把可信的 darner.exe 放到 GTA6Launcher.exe 同一目录。");
            return false;
        }
        if(binary.CanRun)return true;
        string displayedHash=binary.Hash;
        if(ModernDialog.Show(window,"检测到手动放入的 "+Path.GetFileName(Program.Exe)+"。文件结构有效，尚未与发布记录匹配。请确认文件来自可信发布页。\n\nSHA-256: "+binary.Hash+"\n\n确认后允许使用此文件？","确认手动版本",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return false;
        RefreshBinary();
        if(!binary.Usable||!VictoryUpdater.EqualHash(displayedHash,binary.Hash)){Error("确认期间兼容层文件已变化，请重新确认。");return false;}
        VictoryUpdater.TrustManual(displayedHash,binary.Darner);RefreshBinary();
        return binary.CanRun&&VictoryUpdater.EqualHash(displayedHash,binary.Hash);
    }
    void UpdateLatest(){if(UsesLarp)OpenLayerReleases();else CheckReleases(false);}
    void Launch(){
        try{
            if(updating){Error((vccUpdating?"VCC 启动器":"兼容层")+"正在更新或查询版本，请等操作完成后再启动。");return;}
            runtime.Refresh();
            if(runtime.IsBusy){Error("已有游戏或兼容层任务，暂时不能启动。\n\n"+runtime.Summary+"\n\n请等待任务结束，或到「运行任务」核对。");return;}
            string directory=game.Text.Trim(),gameFile=GameFile();
            if(directory==""){Error("尚未选择游戏目录。请点击「浏览目录」，选择包含 "+Program.GameName+" 的文件夹。");return;}
            if(!Directory.Exists(directory)){Error("当前游戏目录不存在或无法访问：\n"+directory+"\n\n请点击「浏览目录」重新选择。");return;}
            if(!File.Exists(gameFile)){Error("当前游戏目录中找不到 "+Program.GameName+"：\n"+directory+"\n\n请确认游戏文件已解压完整，然后选择包含该 EXE 的文件夹。");return;}
            if(UsesLarp){
                RefreshBinary();
                if(larpProblem!=""){Error(larpProblem);return;}
                var graphics=CaptureLarpGraphics();
                string configuredUpscaler=graphics.NeedsConfiguredUpscaler?ReadLarpPictureSettings().Upscaler:"";
                string problem=LarpLaunchProblem(graphics,configuredUpscaler);
                if(problem!=""){Error(problem);return;}
                string hash=larpHash;
                if(!ConfirmManualLarp(hash))return;
                SavePreferences();
                if(!testMode)PrepareLarpSaves(gameFile);
                runtime.StartLarp(Path.GetFullPath(gameFile),Choice<string>(larpConsole),graphics,hash);
                return;
            }
            if(capabilityLoading){Error("正在检测兼容层，请稍候再启动。");return;}
            if(!ConfirmBinary())return;
            if(autoGraphics&&!testMode){hardware=HardwareProfile.Detect();Defaults();}
            var selected=CapturePreferences();
            if(selected.ConsoleMode=="series-s"&&selected.SeriesSOutput=="4k"&&selected.Dlss!="off"&&!binary.HasDarnerOptions){Error("Series S 4K 输出需要 Darner "+DarnerOptions.Release+"。请更新兼容层，或改用 1440P / 1080P。");return;}
            if(selected.FrameType=="fsr4"&&ModernDialog.Show(window,"当前选择 PC FSR / FSR 4 实验模式。此模式不能保证在 AMD 或其他显卡上正常运行；出现异常请恢复本机自动推荐。是否继续？","实验性图形模式",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!EnsureCapabilities("play",selected))return;
            string skipped=capabilities.SkippedSettings(selected);
            if(skipped!=""&&ModernDialog.Show(window,"当前版本将跳过："+skipped+"。\n\n是否继续启动？",
                "兼容层参数",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.Yes)!=MessageBoxResult.Yes)return;
            if((!capabilities.UsesRun||binary.UsesDarnerRun)&&!EnsureGameComponents(selected))return;
            string cwd=Path.GetDirectoryName(Path.GetFullPath(gameFile));
            if(!PrepareLayer(cwd))return;
            SavePreferences();
            string arguments=capabilities.GameArguments(gameFile,selected,binary);
            if(capabilities.UsesRun){
                runtime.Start(binary,"游戏 / 启动任务",arguments,cwd,true,null,null,binary.UsesDarnerRun?selected:null,hardware);
                return;
            }
            string menuPath=binary.UsesDarnerSettingsV3?Path.Combine(Program.ConfiguredDarnerHome(cwd),"darner-settings.txt"):
                Program.MenuPath(binary.Darner,cwd);
            bool migrateMenu=false;
            if(binary.UsesDarnerSettingsV3&&File.Exists(menuPath)){
                uint version=DarnerOptions.ReadSettingsVersion(menuPath);
                if(version>3){Error("Darner 配置来自更新的格式，请使用兼容的 Darner 版本。");return;}
                migrateMenu=version<3;
            }
            if(migrateMenu&&ModernDialog.Show(window,DarnerOptions.SettingsV3Notice+
                "\n\n本次启动由 Darner 迁移配置，部分 F1 专用画质项将在下次从 VCC 启动时同步。继续吗？",
                "Darner 首次启动",MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            // Upstream F1 menu can override CLI flags. Sync only settings owned by this launcher.
            if(!migrateMenu&&skipped==""){
                var values=selected.MenuValues(binary.Darner,binary.HasDarnerOptions,DarnerOptions.PcFsr(selected.FrameType,hardware,binary.HasDarnerOptions));
                if(binary.UsesDarnerSettingsV3)values[DarnerOptions.SettingsVersionKey]="3";
                Program.WriteSettings(menuPath,values);
            }
            if(binary.UsesDarnerSettingsV3&&capabilities.Flag("--set")){
                string notice;
                arguments+=GhstMod.DarnerLaunchArgument(GhstMod.InstalledDll(cwd),out notice);
            }
            runtime.Start(binary,"游戏 / 启动任务",arguments,cwd,true,null);
        }catch(Exception e){Error(e.Message);}
    }
    bool PrepareLayer(string cwd){
        string exe=Program.Exe;
        if(!ConfirmBinaryIdentity(exe))return false;
        if(binary.Darner&&!binary.UsesDarnerRun&&!capabilities.UsesRun)Program.MigrateDarnerData(exe,cwd);
        return true;
    }
    void PrepareLarpSaves(string gameFile){
        try{
            string source=SharedSaves.Prepare(gameFile,Running);
            larpSaveStatus=source==""?"尚未验证 Darner 存档 · Larp 使用当前存档目录。":"已与 Darner 共用存档："+source;
        }catch(Exception e){
            larpSaveStatus="存档共享未建立："+e.Message.Split('\n')[0];
            throw;
        }finally{RefreshState();}
    }
    void CheckLarpSavesOnSelection(){
        if(!UsesLarp||testMode||preferencesLocked||larpProblem!=""||(larpVersion==""&&!LarpManualConfirmed)||updating||Running())return;
        string gameFile=GameFile();
        if(!File.Exists(gameFile))return;
        try{PrepareLarpSaves(gameFile);}catch{/* Status remains visible; Launch reports the same error. */}
    }
    bool EnsureGameComponents(LauncherPreferences p){
        var files=GraphicsFiles.Detect(CacheLocation.WorkingDirectory(game.Text.Trim()),p,hardware,binary.Darner,binary.HasDarnerOptions);
        var missing=new List<string>();
        foreach(var file in files)if(file.Required&&!file.Present)missing.Add(file.Name+"："+String.Join(", ",file.Missing));
        if(missing.Count==0)return true;
        ModernDialog.Show(window,"内置任务控制台模式不会弹出上游交互下载提示。请先在环境诊断下载所需组件，或关闭相关功能再启动。\n\n"+String.Join("\n",missing.ToArray()),"图形组件未齐全",MessageBoxButton.OK,MessageBoxImage.Warning);
        return false;
    }
    void Precompile(){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            RefreshBinary();
            string notice=PrecompileNotice();
            if(notice!=""){Error(notice);return;}
            if(!File.Exists(GameFile())){Error("请先选择有效的游戏目录。");return;}
            if(!ConfirmBinary()||!EnsureCapabilities("preload",null,true))return;
            SavePreferences();
            if(ModernDialog.Show(window,"将调用上游全量着色器预编译，不会进入游戏。\n\n中文任务窗口显示真实进度和日志；中断后可继续。部分依赖画质的变体可能在启动游戏时补充编译。是否开始？","预编译着色器",MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            string gameFile=Path.GetFullPath(GameFile());
            string path=Path.GetDirectoryName(gameFile);
            if(!PrepareLayer(path))return;
            var loc=CacheLocation.Resolve(path,binary);
            var record=BeginCacheRecord("preload",loc,path);
            runtime.Start(binary,"全量预编译着色器",capabilities.PreloadArguments(gameFile,path,Choice<string>(darnerLanguage)),path,true,delegate{
                if(File.Exists(GameFile())&&String.Equals(path,Path.GetDirectoryName(Path.GetFullPath(GameFile())),StringComparison.OrdinalIgnoreCase))Launch();
                else Error("游戏目录已改变，为避免启动错误游戏，未自动启动。");
            },delegate(int code,bool stopped,CompileProgress progress){FinishCacheRecord(record,code,stopped,progress);});
        }catch(Exception e){Error(e.Message);}
    }
    void OpenData(){try{string home=UsesLarp?LarpLayer.Data:Program.DataHome(binary.Darner,CacheLocation.WorkingDirectory(game.Text.Trim()));Directory.CreateDirectory(home);Process.Start("explorer.exe",Program.Quote(home));}catch(Exception e){Error(e.Message);}}
    void OpenProgramFolder(){try{Process.Start("explorer.exe",Program.Quote(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')));}catch(Exception e){Error(e.Message);}}
    void ShowDiagnostics(){
        RefreshBinary();
        if(UsesLarp){
            ModernDialog.Show(window,LarpVerificationStatus()+"\n\n安装："+LarpLayer.Root+"\n缓存："+LarpLayer.Cache+"\n存档："+LarpLayer.Data+"\nDLSS 模型："+LarpLayer.DlssDirectory(LarpLayer.Root)+"\n\nVCC 启动日志在「运行任务」中查看。","Larp 环境诊断");
            return;
        }
        var view=new DiagnosticWindow(window,delegate{return game.Text.Trim();},delegate{return binary;},delegate{return hardware;},delegate{return updating||Running();},RunDiagnosticCommand,runtime.GameLogFolders,false,CapturePreferences);
        view.ShowDialog();
    }
    void RunDiagnosticCommand(string cmd){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            string name,description;
            switch(cmd){
                case "get-dlss":name="下载 NVIDIA DLSS";description="调用上游 get-dlss，从 NVIDIA 的发布源获取图形组件（约 70 MB，实际大小以版本为准）。";break;
                case "get-fsr":name="下载 AMD FidelityFX";description="调用上游 get-fsr，从 AMD 的发布源获取当前版本所需的 FSR 组件。";break;
                case "get-d3d12":name="下载 D3D12 组件";description="调用上游 get-d3d12，从 NuGet 下载 D3D12 Agility SDK（约 22 MB）；Windows 11 通常不必额外安装。";break;
                case "upscaler-check":name="检测 NVIDIA DLSS";description="调用上游 upscaler-check，不进入游戏；检查 SDK 加载与硬件支持。不会自动下载组件。";break;
                default:throw new InvalidOperationException("不支持的诊断命令。");
            }
            if(!ConfirmBinary()||!EnsureCapabilities(cmd))return;
            if(ModernDialog.Show(window,description+"\n\n将使用当前兼容层的原生命令，结果见任务管理日志。是否继续？",name,MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
            if(!PrepareLayer(cwd))return;
            runtime.Start(binary,name,cmd,cwd,true,null);
        }catch(Exception e){Error(e.Message);}
    }
    readonly string[] pageNames={"Home","Graphics","Cache","Diagnostics","Performance","Tasks","Mods","Version","AiTutorial"};
    readonly string[] pageTitles={"游戏主页","画质设置","着色器缓存","环境诊断","性能报告","运行任务","模组","版本与文件","AI 教程"};
    readonly string[] pageSubtitles={"HOME","GRAPHICS","SHADERS","DIAGNOSTICS","PERFORMANCE","TASKS","MODS","VERSIONS","AI TUTORIALS"};
    bool perfLoading=false,perfSelecting=false;
    PerformanceReport perfReport;
    string perfPath="";
    internal const string VideoDemoUrl="https://www.bilibili.com/video/BV1s61XzRENf";
    const string DomesticShareUrl="https://pan.quark.cn/s/eef83650800d";
    internal const string XunleiShareUrl="https://pan.xunlei.com/s/VP8PAvA-FZkZIt75QH0D1XsOA1?pwd=m8au";
    internal const string MagnetShareUri="magnet:?xt=urn:btih:465d6a0eac381e68ca77115f44f19f0c968b9590&tr=udp://open.tracker.cl:1337/announce";
    void On(string name,Action action){Find<Button>(name).Click+=delegate{action();};}
    void WireNavigation(){
        var shortcuts=new[]{"","HomeGraphicsNav","HomeCache","HomeDiagnostics","HomePerformance","HomeTasks","HomeMods","HomeVersion"};
        for(int i=0;i<pageNames.Length;i++){int ix=i;Action go=delegate{Navigate(ix);};On("Nav"+pageNames[i],go);if(i>0&&i<shortcuts.Length)On(shortcuts[i],go);}
        On("AiTopUp",delegate{OpenProjectPage("https://wzyp.cn/shop/gptcodex");});
        On("AiCardVideo",delegate{OpenProjectPage("https://www.bilibili.com/video/BV1Xh3Q6AEa1/");});
        On("AiCardBlog",delegate{OpenProjectPage("https://lxl8800.com/html/index.html#/main/article/fc933e58-8387-449f-971c-da4fe3bb84e2");});
        On("AiRoogooRegister",delegate{OpenProjectPage("https://wap.roogoo.shop/register?inviteCode=tsz9c5");});
        On("AiOkxRegister",delegate{OpenProjectPage("https://www.okx.com/join/92524947");});
        On("AiRechargeVideo",delegate{OpenProjectPage("https://www.bilibili.com/video/BV1x13Q6XE5b");});
        On("AiPhoneVideo",delegate{OpenProjectPage("https://www.bilibili.com/video/BV11BGg6gEDt");});
        On("AiPhoneCard",delegate{OpenProjectPage("https://h5.kitesim.co/register?invite=C72VXG");});
        On("VideoDemo",delegate{try{Process.Start(new ProcessStartInfo(VideoDemoUrl){UseShellExecute=true});}catch(Exception e){Error("无法打开视频演示："+e.Message);}});
        Find<Button>("DomesticShare").ToolTip="在浏览器中打开夸克网盘分享页";
        On("DomesticShare",OpenDomesticShare);
        On("MagnetShare",delegate{ModernDialog.ShowShare(window,XunleiShareUrl,MagnetShareUri);});
        On("PresetFast",delegate{ApplyPreset(0);});On("PresetBalanced",delegate{ApplyPreset(1);});On("PresetQuality",delegate{ApplyPreset(2);});
        Find<Button>("ExperimentalFsr").Click+=delegate{EnableExperimentalFsr();};
        Find<Button>("GraphicsComponents").Click+=delegate{ShowDiagnostics();RefreshGraphicsComponents();};
        Find<Button>("SavePreset").Click+=delegate{SavePreset();};
        Find<Button>("LoadPreset").Click+=delegate{LoadPreset();};
        Find<Button>("OpenWindowsMemory").Click+=delegate{try{Process.Start("SystemPropertiesPerformance.exe");}catch(Exception e){Error(e.Message);}};
        Find<Button>("OpenTaskLogs").Click+=delegate{try{runtime.OpenLogs(false);}catch(Exception e){Error(e.Message);}};
        Find<Button>("OpenGameLogs").Click+=delegate{try{if(UsesLarp)runtime.OpenLogs(false);else runtime.OpenLogs(true);}catch(Exception e){Error(e.Message);}};
        Find<Button>("HistoryReleases").Click+=delegate{OpenLayerReleases();};
        Find<Button>("SelectRelease").Click+=delegate{CheckReleases(true);};
        Find<Button>("RollbackVersion").Click+=delegate{RollbackVersion();};
        On("CancelUpdate",CancelCurrentUpdate);On("CancelVccUpdate",CancelCurrentUpdate);
        Find<Button>("CheckCapabilities").Click+=delegate{if(updating||Running())return;if(UsesLarp){RefreshBinary();return;}if(ConfirmBinary()){capabilities=new VictoryCapabilities();StartCapabilityProbe();}};
        On("OpenLarpFolder",delegate{try{Directory.CreateDirectory(LarpLayer.Root);Process.Start("explorer.exe",Program.Quote(LarpLayer.Root));}catch(Exception e){Error(e.Message);}});
        Find<Button>("ExportSettings").Click+=delegate{ExportSettings();};
        Find<Button>("ImportSettings").Click+=delegate{ImportSettings();};
        Find<Button>("OpenPrefs").Click+=delegate{try{SavePreferences();Process.Start("notepad.exe",Program.Quote(LauncherPreferences.PathName));}catch(Exception e){Error(e.Message);}};
        Find<Button>("PerfRefresh").Click+=delegate{RefreshPerfList(true);};
        Find<Button>("PerfChoose").Click+=delegate{
            var picker=new Microsoft.Win32.OpenFileDialog{Filter="游戏日志|*.log;*.txt|所有文件|*.*"};
            if(picker.ShowDialog(window)==true){perfPath=picker.FileName;RefreshPerfList(false);}
        };
        Find<Button>("PerfOpen").Click+=delegate{try{if(File.Exists(perfPath))Process.Start("notepad.exe",Program.Quote(perfPath));}catch(Exception e){Error(e.Message);}};
        Find<Button>("PerfExport").Click+=delegate{ExportPerf();};
        Find<ComboBox>("PerfLogs").SelectionChanged+=delegate{
            if(perfSelecting||perfLoading)return;
            var item=Find<ComboBox>("PerfLogs").SelectedItem as ComboBoxItem;
            if(item!=null){perfPath=Convert.ToString(item.Tag);AnalyzePerf();}
        };
        Find<Canvas>("PerfGraph").SizeChanged+=delegate{DrawPerf();};
        InitMods();
        Navigate(0);
    }
    void Navigate(int index){
        for(int i=0;i<pageNames.Length;i++){
            bool selected=i==index;Find<FrameworkElement>("Page"+pageNames[i]).Visibility=selected?Visibility.Visible:Visibility.Collapsed;
            var nav=Find<Button>("Nav"+pageNames[i]);nav.Background=UiStyle.Brush(selected?"#332630":"#15181D");nav.BorderBrush=selected?(Brush)window.FindResource("SunsetHeroBorder"):UiStyle.Brush("#15181D");nav.Foreground=UiStyle.Brush(selected?"#F2DCE8":"#B8C3CE");
            Find<TextBlock>("Nav"+pageNames[i]+"Icon").Foreground=selected?(Brush)window.FindResource("SunsetAccent"):UiStyle.Brush("#A0A7B2");
        }
        Find<TextBlock>("PageTitle").Text=pageTitles[index];Find<TextBlock>("PageSubtitle").Text=pageSubtitles[index];Find<ScrollViewer>("PageScroll").ScrollToTop();
        if(index==4&&!testMode&&!perfLoading&&perfReport==null)RefreshPerfList(true);
        if(pageNames[index]=="Mods")RefreshMods();
    }
    void RefreshGraphicsComponents(){
        var label=Find<TextBlock>("ComponentsStatus");
        try{
            var list=GraphicsFiles.Detect(CacheLocation.WorkingDirectory(game.Text.Trim()),CapturePreferences(),hardware,binary.Darner,binary.HasDarnerOptions);
            label.Text="DLSS： "+list[0].Status+"    |    "+list[1].Name+"： "+list[1].Status;
            label.ToolTip="按当前画质及上游搜索顺序检测（不代表实际运行能力）";
            foreach(var file in list)label.ToolTip+="\n"+file.Name+"："+(file.Required?file.Directory:"当前未使用，无需安装。");
        }catch{label.Text="图形组件：无法读取";}
    }
    void EnableExperimentalFsr(){
        if(capabilities.Known&&!binary.UsesDarnerRun&&!capabilities.Value("--fg-type","fsr4")){Error("当前版本未声明支持 PC FSR 实验模式。");return;}
        if(!testMode&&ModernDialog.Show(window,"此功能使用上游 --fg-type fsr4 的 PC FSR 实验路径，而非普通 FSR 3。\n当前版本未保证 AMD 显卡可正常渲染或启动；可能出现黑屏、闪退或画面异常。\n\n先仅尝试超分（插帧关闭），成功后可手动选 2X 插帧。是否应用实验配置？","PC FSR 实验模式",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var p=CapturePreferences();p.Dlss="off";p.FrameType="fsr4";p.FrameCount=0;p.AutoGraphics=false;ApplyGraphicsOnly(p);
    }
    void ApplyPreset(int kind){
        try{
            if(!testMode)hardware=HardwareProfile.Detect();
            ApplyGraphicsOnly(hardware.Preset(kind));
        }catch(Exception e){Error(e.Message);}
    }
    void ApplyGraphicsOnly(LauncherPreferences p){
        p.GameDirectory=game.Text??"";p.Preload=preload.IsChecked==true;p.MouseKeyboard=mnk.IsChecked==true;
        CaptureLayerOptions(p);
        ApplyAndRefresh(p);QueueSave();
    }
    void CaptureLayerOptions(LauncherPreferences p){
        p.CompatibilityLayer=Choice<string>(layerChoice);
        p.LarpConsoleMode=Choice<string>(larpConsole);
        p.LarpGraphics=CaptureLarpGraphics();
        ReadDarnerOptions(p);
    }
    void ApplyAndRefresh(LauncherPreferences p){
        bool old=busy,wasLarp=UsesLarp;busy=true;try{ApplyPreferences(p);}finally{busy=old;}UpdateOptions();
        if(wasLarp!=UsesLarp)RefreshBinary();
        else RefreshLayerUi();
    }
    static string CustomPresetPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"custom-preset.json");}}
    void SavePreset(){
        try{
            if(File.Exists(CustomPresetPath)&&ModernDialog.Show(window,"覆盖已保存的自定义画质预设？","保存预设",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
            SaveGraphicsPreset(CustomPresetPath);
            ModernDialog.Show(window,"已保存当前画质参数。游戏目录与控制选项不包含在预设内。","自定义预设");
        }catch(Exception e){Error(e.Message);}
    }
    void SaveGraphicsPreset(string path){
        var p=CapturePreferences();p.GameDirectory="";p.CacheDirectory="";p.Preload=false;p.MouseKeyboard=false;p.AutoGraphics=false;p.Save(path);
    }
    void LoadPreset(){
        try{
            if(!LoadGraphicsPreset(CustomPresetPath))ModernDialog.Show(window,"尚未保存自定义预设。","自定义预设");
        }catch(Exception e){Error(e.Message);}
    }
    bool LoadGraphicsPreset(string path){
        var p=LauncherPreferences.Load(path);if(p==null)return false;
        p.AutoGraphics=false;ApplyGraphicsOnly(p);return true;
    }
    void RefreshPerfList(bool latest){
        if(perfLoading)return;
        var logs=PerformanceReport.Logs(runtime.GameLogFolders());if(latest)perfPath=logs.Length==0?"":logs[0];
        var combo=Find<ComboBox>("PerfLogs");perfSelecting=true;combo.Items.Clear();
        if(!String.IsNullOrEmpty(perfPath)&&Array.IndexOf(logs,perfPath)<0){var item=new ComboBoxItem{Content=Path.GetFileName(perfPath),Tag=perfPath};combo.Items.Add(item);}
        foreach(string path in logs)combo.Items.Add(new ComboBoxItem{Content=Path.GetFileName(path),Tag=path});
        foreach(ComboBoxItem item in combo.Items)if(String.Equals(Convert.ToString(item.Tag),perfPath,StringComparison.OrdinalIgnoreCase)){combo.SelectedItem=item;break;}
        if(combo.Items.Count==0)combo.Items.Add(new ComboBoxItem{Content="暂无游戏日志",Tag=""});
        if(combo.SelectedIndex<0)combo.SelectedIndex=0;perfSelecting=false;AnalyzePerf();
    }
    void AnalyzePerf(){
        if(perfLoading)return;
        perfLoading=true;Find<Button>("PerfRefresh").IsEnabled=false;Find<Button>("PerfChoose").IsEnabled=false;Find<ComboBox>("PerfLogs").IsEnabled=false;Find<Button>("PerfExport").IsEnabled=false;Find<Button>("PerfOpen").IsEnabled=false;
        Find<TextBlock>("PerfPath").Text=String.IsNullOrEmpty(perfPath)?"未找到游戏日志":perfPath;Find<TextBlock>("PerfStatus").Text="正在读取实际运行日志…";
        string path=perfPath;var worker=new BackgroundWorker();
        worker.DoWork+=delegate(object s,DoWorkEventArgs e){e.Result=PerformanceReport.Read(path);};
        worker.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){perfLoading=false;Find<Button>("PerfRefresh").IsEnabled=true;Find<Button>("PerfChoose").IsEnabled=true;Find<ComboBox>("PerfLogs").IsEnabled=true;DisplayPerf(e.Error!=null?new PerformanceReport{Path=path,Error=e.Error.Message}:(PerformanceReport)e.Result);};
        worker.RunWorkerAsync();
    }
    static string Metric(double? n,string suffix){return n.HasValue?n.Value.ToString("0.0")+suffix:"—";}
    void DisplayPerf(PerformanceReport p){
        perfReport=p;
        Find<TextBlock>("PerfMedian").Text=Metric(p.Median," FPS");Find<TextBlock>("PerfLow").Text=Metric(p.Low," FPS");Find<TextBlock>("PerfMs").Text=Metric(p.FrameMs," ms");Find<TextBlock>("PerfStalls").Text=p.Samples>0?p.Stalls.ToString("N0")+" 次":"—";
        Find<TextBlock>("PerfStatus").Text=!String.IsNullOrEmpty(p.Error)?p.Error:p.Samples>0?"有效帧时间采样 "+p.Samples.ToString("N0")+" 条 · 排除高速采样 "+p.Skipped.ToString("N0")+" 条":"已读取日志，但未找到符合条件的帧时间采样。";
        Find<TextBlock>("PerfDetail").Text=PerfStatsText(p);
        Find<TextBlock>("PerfGraphics").Text=p.GraphicsText();
        Find<TextBlock>("PerfResources").Text=p.ResourceText();
        Find<Button>("PerfOpen").IsEnabled=File.Exists(p.Path);Find<Button>("PerfExport").IsEnabled=String.IsNullOrEmpty(p.Error)&&File.Exists(p.Path);
        DrawPerf();
    }
    string PerfText(PerformanceReport p){return PerfStatsText(p)+"\n\n【超分与插帧验证】\n"+p.GraphicsText()+"\n\n【资源与负载】\n"+p.ResourceText();}
    string PerfStatsText(PerformanceReport p){
        return "启动参数（日志记录）："+p.Settings+"\n平均采样帧率："+Metric(p.Average," FPS")+"  ·  最低提交余量："+(p.MinCommitMiB.HasValue?Metric(p.MinCommitMiB/1024," GiB"):"未记录")+"\n内存压力警告："+p.Pressure+"  ·  内存分配错误行："+p.OutOfMemory+"  ·  ERROR 行："+p.Errors+"\n"+p.End;
    }
    void DrawPerf(){
        var c=Find<Canvas>("PerfGraph");c.Children.Clear();double w=c.ActualWidth,h=c.ActualHeight;if(w<40||h<30)return;
        var p=perfReport;
        if(p==null||p.Graph.Count==0){
            var empty=new TextBlock{Text="暂无有效帧率采样",Foreground=UiStyle.Brush("#77818D"),FontSize=13};c.Children.Add(empty);Canvas.SetLeft(empty,Math.Max(3,(w-130)/2));Canvas.SetTop(empty,h/2-10);return;
        }
        double high=Math.Max(30,Math.Ceiling(System.Linq.Enumerable.Max(p.Graph)/30)*30), left=39,right=8,top=7,bottom=17;
        for(int i=0;i<=3;i++){
            double y=top+(h-top-bottom)*i/3;var grid=new System.Windows.Shapes.Line{X1=left,X2=w-right,Y1=y,Y2=y,Stroke=UiStyle.Brush("#30353E"),StrokeThickness=1};c.Children.Add(grid);
            var label=new TextBlock{Text=(high*(3-i)/3).ToString("0"),Foreground=UiStyle.Brush("#8995A3"),FontSize=10};c.Children.Add(label);Canvas.SetLeft(label,1);Canvas.SetTop(label,y-5);
        }
        var line=new System.Windows.Shapes.Polyline{Stroke=UiStyle.Brush("#A8E05F"),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round};
        for(int i=0;i<p.Graph.Count;i++)line.Points.Add(new Point(left+(w-left-right)*(p.Graph.Count==1?0.5:(double)i/(p.Graph.Count-1)),top+(h-top-bottom)*(1-p.Graph[i]/high)));
        if(line.Points.Count==1){var point=line.Points[0];var dot=new System.Windows.Shapes.Ellipse{Width=5,Height=5,Fill=UiStyle.Brush("#A8E05F")};c.Children.Add(dot);Canvas.SetLeft(dot,point.X-2.5);Canvas.SetTop(dot,point.Y-2.5);}else c.Children.Add(line);
    }
    void WritePerfReport(string path,PerformanceReport p){
        File.WriteAllText(path,"Victory Control Center 性能报告\n日志："+p.Path+"\n有效采样："+p.Samples+"，过滤采样："+p.Skipped+"\n渲染帧率中位数："+Metric(p.Median," FPS")+"\n低 5% 采样："+Metric(p.Low," FPS")+"\n帧时间中位数："+Metric(p.FrameMs," ms")+"\n低于 10 FPS 采样："+p.Stalls+"\n"+PerfText(p)+"\n说明：使用 frame times 中位帧时间换算，过滤 <8 ms 样本；不是逐帧 1% Low。",Program.UTF8);
    }
    void ExportPerf(){
        if(perfReport==null||!String.IsNullOrEmpty(perfReport.Error))return;
        try{
            var f=new Microsoft.Win32.SaveFileDialog{Filter="文本报告|*.txt",FileName="VIctory-performance-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt"};
            if(f.ShowDialog(window)==true){WritePerfReport(f.FileName,perfReport);ModernDialog.Show(window,"报告已保存："+f.FileName,"导出性能报告");}
        }catch(Exception e){Error(e.Message);}
    }


    void ShowCache(){
        if(UsesLarp){
            try{
                if(!Directory.Exists(LarpLayer.Cache)){ModernDialog.Show(window,"Larp 将在首次启动时创建缓存。\n\n"+LarpLayer.Cache,"Larp 缓存");return;}
                Process.Start("explorer.exe",Program.Quote(LarpLayer.Cache));
            }catch(Exception e){Error(e.Message);}
            return;
        }
        RefreshBinary();
        cacheWindow=new CacheWindow(window,delegate{return game.Text.Trim();},delegate{return binary;},delegate{return updating||Running();},ClearCache,Precompile,ValidateCacheDirectory,SetCacheDirectory);
        try{cacheWindow.ShowDialog();}finally{cacheWindow=null;RefreshCacheNotice();RefreshState();}
    }
    void ValidateCacheDirectory(string directory){
        if(updating||Running())throw new InvalidOperationException("请先结束当前运行任务。");
        if(preferencesLocked)throw new InvalidOperationException("当前配置保护已启用，无法保存缓存位置。");
        string next=CacheLocation.NormalizeOverride(directory);
        if(next!=""){
            if(!binary.Darner||!binary.CanRun)throw new InvalidOperationException("请先安装或确认可信的 Darner。");
            string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
            var actual=CacheLocation.Resolve(cwd,binary,true,next);
            if(!actual.Known)throw new InvalidOperationException("未能验证新缓存位置："+actual.Error);
            CacheLocation.CheckWritable(next,cwd);
        }
        if(updating||Running())throw new InvalidOperationException("请先结束当前运行任务。");
    }
    void SetCacheDirectory(string directory){
        ValidateCacheDirectory(directory);
        string next=CacheLocation.NormalizeOverride(directory);
        var p=CapturePreferences();p.CacheDirectory=next;
        if(!testMode)p.Save(LauncherPreferences.PathName);
        CacheLocation.OverrideDirectory=next;
    }
    CacheEvent BeginCacheRecord(string kind,CacheLocation loc,string gamePath){
        var record=CacheHistory.Begin(kind,loc,gamePath,binary);
        try{CacheHistory.Save(CacheHistory.FileName,record);}catch(Exception e){Error("缓存记录无法保存，任务仍可运行："+e.Message);}
        RefreshCacheNotice();return record;
    }
    void FinishCacheRecord(CacheEvent record,int code,bool stopped,CompileProgress progress){
        CacheHistory.Finish(record,code,stopped,progress);
        CacheHistory.Save(CacheHistory.FileName,record);
        RefreshCacheNotice();
    }
    void ClearCache(){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            if(!ConfirmBinary()||!EnsureCapabilities("clear-shaders")||!EnsureCapabilities("config"))return;
            string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
            string args="clear-shaders";
            if(binary.UsesDarnerRun){
                DarnerOptions.RunFolder(cwd,true,CacheLocation.OverrideDirectory,true);
                string file=GameFile();
                if(!File.Exists(file)){Error("请先选择有效的游戏目录。");return;}
                var settings=Path.Combine(DarnerOptions.RunFolder(cwd,false),LarpLayer.TitleId(cwd).ToString("X8"),"settings.ini");
                if(!String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DARNER_PIPELINE_CACHE_DIR"))||
                    File.Exists(settings)&&Array.Exists(File.ReadAllLines(settings),line=>line.TrimStart().StartsWith("pipeline_cache_dir",StringComparison.OrdinalIgnoreCase))){
                    Error("单独的管线目录需要在 Darner F1 的工具页核对后清理。");return;
                }
                args+=" "+Program.Quote(Path.GetFullPath(file));
            }
            var loc=CacheLocation.Resolve(cwd,binary,true);
            if(!loc.Known){Error("实际缓存路径未确认，已取消清理："+loc.Error);return;}
            if(ModernDialog.Show(window,"将调用上游 clear-shaders，清理下列实际缓存目录中的 shaders 与 pipelines（包含仍有效的缓存）：\n\n"+loc.Root+"\n\n下次游戏运行或预编译需要重建。按当前上游命令设计，游戏存档、配置、日志、images 和显卡驱动自身缓存不受影响。\n\n这不是仅清理过期项，是否确认清理全部？","清理全部着色器缓存",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!PrepareLayer(cwd))return;
            var checkedLoc=CacheLocation.Resolve(cwd,binary,true);
            if(!checkedLoc.Known||!String.Equals(checkedLoc.Root,loc.Root,StringComparison.OrdinalIgnoreCase)){Error("缓存路径发生变化或无法确认，已取消清理。");return;}
            if(binary.UsesDarnerRun)DarnerOptions.RunFolder(cwd,true,CacheLocation.OverrideDirectory,true);
            var record=BeginCacheRecord("clear",loc,game.Text.Trim());
            runtime.Start(binary,"清理着色器",args,cwd,true,null,delegate(int code,bool stopped,CompileProgress progress){FinishCacheRecord(record,code,stopped,progress);});
        }catch(Exception e){Error(e.Message);}
    }
    void OpenDomesticShare(){
        try{Process.Start(new ProcessStartInfo(DomesticShareUrl){UseShellExecute=true});}catch(Exception e){Error("无法打开国内网盘："+e.Message);}
    }
    void OpenLayerReleases(){OpenProjectPage(UsesLarp?LarpLayer.Releases:VictoryUpdater.Releases);}
    void Error(string m){ModernDialog.Show(window,m,"Victory Control Center",MessageBoxButton.OK,MessageBoxImage.Warning);}
    internal int Run(bool test){
        var app=new Application{ShutdownMode=test?ShutdownMode.OnLastWindowClose:ShutdownMode.OnExplicitShutdown};
        app.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=LauncherResources.ScrollBarStyle;
#if VCC_PAGE_TESTS
        if(test)return RunPageTests(app);
#else
        if(test)throw new InvalidOperationException("Run src/Test.ps1 -WithVictory to build the page-test executable.");
#endif
        window.Loaded+=delegate{InitTray();};
        return app.Run(window);
    }
}
