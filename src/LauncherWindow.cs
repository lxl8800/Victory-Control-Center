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
    T Find<T>(string n) where T:FrameworkElement{
        var c=window.FindName(n) as T;
        if(c==null)throw new InvalidOperationException("Missing XAML element: "+n);
        return c;
    }
    public LauncherWindow(bool test){
        testMode=test;
        window=LauncherResources.LoadWindow();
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
        Fill(fgType,GraphicsOptions.FrameTypes,"自动 Auto","NVIDIA DLSS 插帧","FSR 3 插帧（需 DLSS）","PC FSR / FSR 4（实验）");
        Fill(framegen,GraphicsOptions.FrameCounts,"关闭（便于排查卡顿或闪黑）","2X（可先试）","3X","4X","5X","6X");
        Fill(fps,GraphicsOptions.FrameLimits,"无上限","30 FPS","60 FPS","120 FPS");
        Find<Button>("Minimize").Click+=delegate{window.WindowState=WindowState.Minimized;};
        Find<Button>("Maximize").Click+=delegate{window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;};
        Find<Button>("CloseWindow").Click+=delegate{window.Close();};
        Find<Button>("Browse").Click+=delegate{Choose();};
        hardware=testMode?new HardwareProfile{Gpu=new GraphicsAdapter{Name="NVIDIA GeForce RTX 4070 Laptop GPU",Vendor=0x10de,MemoryKnown=true,Dedicated=8*HardwareProfile.GB,Shared=16*HardwareProfile.GB,LocalBudgetKnown=true,LocalBudget=7*HardwareProfile.GB,SharedBudgetKnown=true,SharedBudget=15*HardwareProfile.GB},Ram=32*HardwareProfile.GB,AvailableRam=20*HardwareProfile.GB}:HardwareProfile.Detect();
        hardwareStatus=Find<TextBlock>("HardwareStatus");hardwarePreset=Find<TextBlock>("HardwarePreset");
        Find<Button>("RestoreDefaults").Click+=delegate{if(!testMode)hardware=HardwareProfile.Detect();Defaults();};
        Find<Button>("HardwareInfo").Click+=delegate{ModernDialog.Show(window,hardware.Details+"\n\n"+hardware.RecommendationReason(),"本机硬件检测",MessageBoxButton.OK,MessageBoxImage.Information);};
        Find<Button>("OpenDataFolder").Click+=delegate{OpenData();};
        Find<Button>("ClearShaders").Click+=delegate{ShowCache();};
        Find<Button>("GitHub").Click+=delegate{OpenUrl();};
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
        game.TextChanged+=delegate{RefreshCacheNotice();RefreshState();RefreshGraphicsComponents();QueueSave();};
        preload.Checked+=delegate{QueueSave();};preload.Unchecked+=delegate{QueueSave();};
        mnk.Checked+=delegate{QueueSave();};mnk.Unchecked+=delegate{QueueSave();};
        runtime=new RuntimeManager(window,delegate{return updating;},delegate{return binary.Darner;},
            delegate{return CacheLocation.WorkingDirectory(game.Text.Trim());},RefreshState,testMode);
        window.Loaded+=delegate{if(!testMode)StartCapabilityProbe();};
        window.Activated+=delegate{if(!updating){runtime.RefreshProcesses();RefreshBinary();RefreshGraphicsComponents();}};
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
    void Select(ComboBox c,object value){
        foreach(ComboBoxItem item in c.Items)if(Equals(item.Tag,value)){c.SelectedItem=item;return;}
    }
    T Choice<T>(ComboBox c){return (T)((ComboBoxItem)c.SelectedItem).Tag;}
    void Defaults(){ApplyGraphicsOnly(hardware.Recommend());}
    void LoadLegacyMenu(string menu,string prefix){
        var d=Program.ReadSettings(menu);
        Select(console,Get(d,prefix+"MENU_CONSOLE","series-s"));
        seriesXRes=Math.Max(0,Array.IndexOf(GraphicsOptions.Resolutions,Get(d,prefix+"MENU_RES","1440")));
        seriesSOutput=Get(d,prefix+"MENU_S_OUT","")=="1440"?"1440":"1080";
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
        bool pcFsr=frameType=="fsr4";
        if(pcFsr)Select(dlss,"off");
        else if(s&&Choice<string>(dlss)=="dlaa")Select(dlss,"quality");
        Find<TextBlock>("DlssLabel").Text=s?"内部渲染尺寸 / DLSS":"DLSS 超分辨率（NVIDIA）";
        for(int i=0;i<dlss.Items.Count;i++){
            var item=(ComboBoxItem)dlss.Items[i];
            string value=(string)item.Tag;
            item.Content=!s?DlssLabels[i]:value=="dlaa"?"DLAA（Series S 不支持）":Program.SeriesSRenderPixels(value)+"（"+SeriesSDlssLabels[i]+"）";
        }
        dlss.IsEnabled=!pcFsr;
        string dlssMode=Choice<string>(dlss);
        bool off=dlssMode=="off",dlaa=dlssMode=="dlaa";
        if(s){
            if(res.Items.Count!=GraphicsOptions.SeriesSOutputs.Length){
                res.Items.Clear();Fill(res,GraphicsOptions.SeriesSOutputs,"1080P · 默认输出","1440P · 需要 DLSS");
            }
            Select(res,GraphicsOptions.SeriesSOutputFor(seriesSOutput,dlssMode,frameType));
        }else{
            if(res.Items.Count!=GraphicsOptions.Resolutions.Length){
                res.Items.Clear();Fill(res,GraphicsOptions.Resolutions,"1440P · 原生输出","1080P 场景 → 1440P（较省）","4K · 更清晰、负载更高");
            }
            res.SelectedIndex=seriesXRes;
        }
        framegen.IsEnabled=pcFsr||(!off&&(!dlaa||frameType=="dlss"));
        if(!framegen.IsEnabled)Select(framegen,0);
        else if((frameType=="fsr"||pcFsr)&&Choice<int>(framegen)>2)Select(framegen,2);
        var suggested=hardware.Recommend();
        string reason=hardware.RecommendationReason(suggested);
        string output=Choice<string>(res);
        string outputText=s?output+"P 输出":"Series X · "+(output=="4k"?"4K 输出":output=="1080to1440"?"1080P 场景 → 1440P":"1440P 输出");
        string renderText=pcFsr?"PC FSR 实验模式（上游固定 Quality）":off?"游戏自身缩放":"DLSS "+(s?SeriesSDlssLabels[dlss.SelectedIndex]:dlssMode);
        if(s&&!pcFsr)renderText=Program.SeriesSRenderPixels(dlssMode)+" 渲染（"+renderText+"）";
        string mode=outputText+" · "+renderText;
        hint.Text=mode+" | "+(pcFsr?"实验路径，不保证可用；与 FSR 3 组件不同，可能黑屏或闪退。":reason);
        RefreshGraphicsComponents();
        hardwareStatus.Text=hardware.Footer;hardwareStatus.ToolTip=hardware.Details;
        hardwareStatus.Foreground=UiStyle.Brush(hardware.Gpu==null||hardware.Gpu.Integrated?"#E7BB79":"#A8E05F");
        hardwarePreset.Text=(autoGraphics?"自动配置":"手动设置")+" · 推荐 "+(suggested.ConsoleMode=="series-s"?"1080P":suggested.Resolution=="4k"?"4K":"1440P")+" / "+(suggested.Dlss=="off"?"游戏自身缩放":"DLSS "+suggested.Dlss)+" / "+(suggested.FrameCount==0?"关闭插帧":(suggested.FrameType=="fsr"?"FSR 3 ":"DLSS ")+suggested.FrameCount+"X");
        hardwarePreset.ToolTip=reason;
        int frames=Choice<int>(framegen);
        Find<TextBlock>("HomeGraphics").Text=mode+" · "+(frames==0?"插帧关闭":frames+"X 插帧");
        busy=false;RefreshCapabilityUi();if(runtime!=null)RefreshState();
    }
    string GameFile(){try{return String.IsNullOrWhiteSpace(game.Text)?"":Path.Combine(game.Text.Trim(),Program.GameName);}catch{return "";}}
    void RefreshCacheNotice(){cacheNotice=CacheHistory.ShortNotice(binary,game.Text.Trim());}
    void RefreshBinary(){
        binary=VictoryUpdater.Inspect(Program.Exe);
        if(!VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash))capabilities=new VictoryCapabilities();
        RefreshCacheNotice();RefreshState();RefreshCapabilityUi();if(window.IsLoaded&&!testMode)StartCapabilityProbe();
    }
    void StartCapabilityProbe(){
        if(testMode||capabilityLoading||updating||!binary.CanRun||VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash)||Running())return;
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
        if(problem!=""){Error(problem);return false;}return true;
    }
    void SetSupportedValues(ComboBox combo,string flag,bool known){
        foreach(ComboBoxItem item in combo.Items)
            if(item.Tag is string)item.IsEnabled=!known||capabilities.Value(flag,(string)item.Tag);
    }
    void RefreshCapabilityUi(){
        bool known=capabilities.Known&&VictoryUpdater.EqualHash(capabilities.Hash,binary.Hash);
        var label=Find<TextBlock>("CapabilityStatus");
        label.Text=capabilityLoading?"正在检测兼容层命令行…":known?capabilities.Summary:capabilities.Error!=""?capabilities.Summary:"参数能力待检测 · 仅执行可信兼容层";
        var graphics=Find<TextBlock>("CapabilityWarning");
        graphics.Text=known?capabilities.PlayProblem(CapturePreferences()):"尚未确认当前兼容层参数；启动前将检查。";
        if(graphics.Text=="")graphics.Text="当前画质参数均在兼容层帮助中声明（不代表运行一定成功）。";
        foreach(ComboBoxItem item in console.Items)
            if(Equals(item.Tag,"series-s"))item.IsEnabled=!known||capabilities.Flag("--series-s");
        bool seriesS=Choice<string>(console)=="series-s";
        res.IsEnabled=!seriesS||Choice<string>(dlss)!="off";
        res.ToolTip=seriesS?"Darner 开启 DLSS 超分辨率后可输出 1440P；关闭 DLSS 时输出 1080P。":null;
        if(!seriesS)SetSupportedValues(res,"--res",known);
        SetSupportedValues(dlss,"--dlss",known);
        if(seriesS)foreach(ComboBoxItem item in dlss.Items)
            if(Equals(item.Tag,"dlaa"))item.IsEnabled=false;
        SetSupportedValues(fgType,"--fg-type",known);
        foreach(ComboBoxItem item in framegen.Items)
            if((int)item.Tag>0)item.IsEnabled=!known||capabilities.Flag("--framegen");
        SetSupportedValues(fps,"--fps",known);
        preload.IsEnabled=!known||capabilities.Flag("--preload");
        Find<Button>("ExperimentalFsr").IsEnabled=!known||capabilities.Value("--fg-type","fsr4");
    }
    void RefreshState(){
        bool g=File.Exists(GameFile());
        bool occupied=runtime!=null&&runtime.IsBusy;
        launch.IsEnabled=binary.Usable&&g&&!updating&&!occupied;
        precompile.IsEnabled=binary.Usable&&g&&!updating&&!occupied&&(!capabilities.Known||capabilities.CommandProblem("preload",true)=="");update.IsEnabled=!updating&&!occupied;
        Find<Button>("RollbackVersion").IsEnabled=!updating&&!occupied&&File.Exists(VictoryUpdater.RollbackPath);
        Find<Button>("SelectRelease").IsEnabled=!updating&&!occupied;
        Find<Button>("CancelUpdate").IsEnabled=updating&&!vccUpdating&&updateWorker!=null;
        Find<Button>("CancelVccUpdate").IsEnabled=updating&&vccUpdating&&updateWorker!=null;
        Find<Button>("ClearShaders").IsEnabled=!updating;
        Find<Button>("UpdateVcc").IsEnabled=!updating&&!occupied;
        Find<TextBox>("VccRepo").IsEnabled=!updating;
        if(runtime!=null){taskStatus.Text=runtime.Summary;taskStatus.Foreground=UiStyle.Brush(occupied||updating?"#E7BB79":"#A8E05F");cacheStatus.Text=cacheNotice;Find<TextBlock>("TasksSummary").Text=runtime.Summary;}
        placeholder.Visibility=String.IsNullOrEmpty(game.Text)?Visibility.Visible:Visibility.Collapsed;
        versionLabel.Text=binary.Verified?(binary.Darner?"Darner ":"VIctory ")+binary.Tag:binary.Usable?"手动版本（未识别）":"未安装";
        badge.Text=binary.Verified?"● SHA-256 校验通过":binary.Usable?(binary.UserTrusted?"● 手动版本 · 已确认":"● 手动版本 · 待确认"):"● 兼容层不可用";
        badge.Foreground=UiStyle.Brush(binary.Verified?"#A8E05F":"#F2A077");
        status.Foreground=UiStyle.Brush(binary.Usable&&g?"#B0D98A":"#D7AF79");
        status.Text=!binary.Usable?binary.Error+" · 可点击更新兼容层。":g?"已检测到游戏主程序 · 画质设置已独立保存在启动器。":"请选择自己的游戏数据目录后启动。";
    }
    LauncherPreferences CapturePreferences(){
        return new LauncherPreferences{GameDirectory=game.Text.Trim(),CacheDirectory=CacheLocation.OverrideDirectory,ConsoleMode=Choice<string>(console),Resolution=GraphicsOptions.Resolutions[seriesXRes],SeriesSOutput=seriesSOutput,Dlss=Choice<string>(dlss),FrameType=Choice<string>(fgType),FrameCount=Choice<int>(framegen),Fps=Choice<string>(fps),Preload=preload.IsChecked==true,MouseKeyboard=mnk.IsChecked==true,AutoGraphics=autoGraphics};
    }
    void ApplyPreferences(LauncherPreferences p){
        autoGraphics=p.AutoGraphics;game.Text=p.GameDirectory??"";seriesXRes=Math.Max(0,Array.IndexOf(GraphicsOptions.Resolutions,p.Resolution));seriesSOutput=p.SeriesSOutput;
        Select(console,p.ConsoleMode);Select(dlss,p.Dlss);
        Select(fgType,p.FrameType);Select(fps,p.Fps);Select(framegen,p.FrameCount);
        preload.IsChecked=p.Preload;mnk.IsChecked=p.MouseKeyboard;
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
    bool Running(){return (runtime!=null&&runtime.OwnActive)||RuntimeProcess.Any();}
    bool ConfirmBinary(){
        RefreshBinary();if(!binary.Usable){Error(binary.Error);return false;}
        if(binary.CanRun)return true;
        string displayedHash=binary.Hash;
        if(ModernDialog.Show(window,"检测到手动放入的 "+Path.GetFileName(Program.Exe)+"。文件结构有效，尚未与发布记录匹配。请确认文件来自可信发布页。\n\nSHA-256: "+binary.Hash+"\n\n确认后允许使用此文件？","确认手动版本",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return false;
        RefreshBinary();
        if(!binary.Usable||!VictoryUpdater.EqualHash(displayedHash,binary.Hash)){Error("确认期间兼容层文件已变化，请重新确认。");return false;}
        VictoryUpdater.TrustManual(displayedHash,binary.Darner);RefreshBinary();
        return binary.CanRun&&VictoryUpdater.EqualHash(displayedHash,binary.Hash);
    }
    void UpdateLatest(){CheckReleases(false);}
    void Launch(){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            if(!File.Exists(GameFile())||!ConfirmBinary())return;
            if(autoGraphics&&!testMode){hardware=HardwareProfile.Detect();Defaults();}
            var selected=CapturePreferences();
            if(selected.FrameType=="fsr4"&&ModernDialog.Show(window,"当前选择 PC FSR / FSR 4 实验模式。此模式不能保证在 AMD 或其他显卡上正常运行；出现异常请恢复本机自动推荐。是否继续？","实验性图形模式",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!EnsureCapabilities("play",selected))return;
            if(!EnsureGameComponents(selected))return;
            string cwd=Path.GetDirectoryName(Path.GetFullPath(GameFile()));
            if(!PrepareLayer(cwd))return;
            SavePreferences();
            // Upstream F1 menu can override CLI flags. Sync only settings owned by this launcher.
            Program.WriteSettings(Program.MenuPath(binary.Darner,cwd),selected.MenuValues(binary.Darner));
            runtime.Start(binary,"游戏 / 启动任务",selected.Arguments(GameFile(),binary.Darner),cwd,true,null);
        }catch(Exception e){Error(e.Message);}
    }
    bool PrepareLayer(string cwd){
        string exe=Program.Exe;
        if(!ConfirmBinaryIdentity(exe))return false;
        if(binary.Darner)Program.MigrateDarnerData(exe,cwd);
        return true;
    }
    bool EnsureGameComponents(LauncherPreferences p){
        var files=GraphicsFiles.Detect(CacheLocation.WorkingDirectory(game.Text.Trim()),p,hardware,binary.Darner);
        var missing=new List<string>();
        foreach(var file in files)if(file.Required&&!file.Present)missing.Add(file.Name+"："+String.Join(", ",file.Missing));
        if(missing.Count==0)return true;
        ModernDialog.Show(window,"内置任务控制台模式不会弹出上游交互下载提示。请先在环境诊断下载所需组件，或关闭相关功能再启动。\n\n"+String.Join("\n",missing.ToArray()),"图形组件未齐全",MessageBoxButton.OK,MessageBoxImage.Warning);
        return false;
    }
    void Precompile(){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            if(!File.Exists(GameFile())){Error("请先选择有效的游戏目录。");return;}
            if(!ConfirmBinary()||!EnsureCapabilities("preload",null,true))return;
            SavePreferences();
            if(ModernDialog.Show(window,"将调用上游全量着色器预编译，不会进入游戏。\n\n中文任务窗口显示真实进度和日志；中断后可继续。部分依赖画质的变体可能在启动游戏时补充编译。是否开始？","预编译着色器",MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            string path=Path.GetDirectoryName(Path.GetFullPath(GameFile()));
            if(!PrepareLayer(path))return;
            var loc=CacheLocation.Resolve(path,binary);
            var record=BeginCacheRecord("preload",loc,path);
            runtime.Start(binary,"全量预编译着色器","preload "+Program.Quote(path.TrimEnd('\\'))+" --all",path,true,delegate{
                if(File.Exists(GameFile())&&String.Equals(path,Path.GetDirectoryName(Path.GetFullPath(GameFile())),StringComparison.OrdinalIgnoreCase))Launch();
                else Error("游戏目录已改变，为避免启动错误游戏，未自动启动。");
            },delegate(int code,bool stopped,CompileProgress progress){FinishCacheRecord(record,code,stopped,progress);});
        }catch(Exception e){Error(e.Message);}
    }
    void OpenData(){try{string home=Program.DataHome(binary.Darner,CacheLocation.WorkingDirectory(game.Text.Trim()));Directory.CreateDirectory(home);Process.Start("explorer.exe",Program.Quote(home));}catch(Exception e){Error(e.Message);}}
    void OpenProgramFolder(){try{Process.Start("explorer.exe",Program.Quote(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')));}catch(Exception e){Error(e.Message);}}
    void ShowDiagnostics(){
        RefreshBinary();
        var view=new DiagnosticWindow(window,delegate{return game.Text.Trim();},delegate{return binary;},delegate{return hardware;},delegate{return updating||Running();},RunDiagnosticCommand,runtime.GameLogFolders,false,CapturePreferences);
        view.ShowDialog();
    }
    void RunDiagnosticCommand(string cmd){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            string name,description;
            switch(cmd){
                case "get-dlss":name="下载 NVIDIA DLSS";description="调用上游 get-dlss，从 NVIDIA 的发布源获取图形组件（约 70 MB，实际大小以版本为准）。";break;
                case "get-fsr":name="下载 AMD FSR 3";description="调用上游 get-fsr，从 AMD 的发布源获取 FSR 3 插帧组件（约 30 MB）。";break;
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
    readonly string[] pageNames={"Home","Graphics","Cache","Diagnostics","Performance","Tasks","Version"};
    readonly string[] pageTitles={"游戏主页","画质设置","着色器缓存","环境诊断","性能报告","运行任务","版本与文件"};
    readonly string[] pageSubtitles={"HOME","GRAPHICS","SHADERS","DIAGNOSTICS","PERFORMANCE","TASKS","VERSIONS"};
    bool perfLoading=false,perfSelecting=false;
    PerformanceReport perfReport;
    string perfPath="";
    internal const string VideoDemoUrl="https://www.bilibili.com/video/BV1s61XzRENf";
    const string DomesticShareUrl="https://pan.quark.cn/s/c53acbc13f3a";
    internal const string MagnetShareUri="magnet:?xt=urn:btih:465d6a0eac381e68ca77115f44f19f0c968b9590&tr=udp://open.tracker.cl:1337/announce";
    void On(string name,Action action){Find<Button>(name).Click+=delegate{action();};}
    void WireNavigation(){
        var shortcuts=new[]{"","HomeGraphicsNav","HomeCache","HomeDiagnostics","HomePerformance","HomeTasks","HomeVersion"};
        for(int i=0;i<pageNames.Length;i++){int ix=i;Action go=delegate{Navigate(ix);};On("Nav"+pageNames[i],go);if(i>0)On(shortcuts[i],go);}
        On("VideoDemo",delegate{try{Process.Start(new ProcessStartInfo(VideoDemoUrl){UseShellExecute=true});}catch(Exception e){Error("无法打开视频演示："+e.Message);}});
        Find<Button>("DomesticShare").ToolTip="在浏览器中打开夸克网盘分享页";
        On("DomesticShare",OpenDomesticShare);
        On("MagnetShare",delegate{ModernDialog.ShowMagnet(window,MagnetShareUri);});
        On("PresetFast",delegate{ApplyPreset(0);});On("PresetBalanced",delegate{ApplyPreset(1);});On("PresetQuality",delegate{ApplyPreset(2);});
        Find<Button>("ExperimentalFsr").Click+=delegate{EnableExperimentalFsr();};
        Find<Button>("GraphicsComponents").Click+=delegate{ShowDiagnostics();RefreshGraphicsComponents();};
        Find<Button>("SavePreset").Click+=delegate{SavePreset();};
        Find<Button>("LoadPreset").Click+=delegate{LoadPreset();};
        Find<Button>("OpenWindowsMemory").Click+=delegate{try{Process.Start("SystemPropertiesPerformance.exe");}catch(Exception e){Error(e.Message);}};
        Find<Button>("OpenTaskLogs").Click+=delegate{try{runtime.OpenLogs(false);}catch(Exception e){Error(e.Message);}};
        Find<Button>("OpenGameLogs").Click+=delegate{try{runtime.OpenLogs(true);}catch(Exception e){Error(e.Message);}};
        Find<Button>("HistoryReleases").Click+=delegate{try{Process.Start(VictoryUpdater.LoadSource()+"/releases");}catch(Exception e){Error(e.Message);}};
        Find<Button>("SelectRelease").Click+=delegate{CheckReleases(true);};
        Find<Button>("RollbackVersion").Click+=delegate{RollbackVersion();};
        On("CancelUpdate",CancelCurrentUpdate);On("CancelVccUpdate",CancelCurrentUpdate);
        Find<Button>("CheckCapabilities").Click+=delegate{if(!updating&&!Running()&&ConfirmBinary()){capabilities=new VictoryCapabilities();StartCapabilityProbe();}};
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
    }
    void RefreshGraphicsComponents(){
        var label=Find<TextBlock>("ComponentsStatus");
        try{
            var list=GraphicsFiles.Detect(CacheLocation.WorkingDirectory(game.Text.Trim()),CapturePreferences(),hardware,binary.Darner);
            label.Text="DLSS： "+list[0].Status+"    |    FSR 3： "+list[1].Status;
            label.ToolTip="按当前画质及上游搜索顺序检测（不代表实际运行能力）";
            foreach(var file in list)label.ToolTip+="\n"+file.Name+"："+(file.Required?file.Directory:"当前未使用，无需安装。");
        }catch{label.Text="图形组件：无法读取";}
    }
    void EnableExperimentalFsr(){
        if(capabilities.Known&&!capabilities.Value("--fg-type","fsr4")){Error("当前版本未声明支持 PC FSR 实验模式。");return;}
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
        ApplyAndRefresh(p);QueueSave();
    }
    void ApplyAndRefresh(LauncherPreferences p){
        bool old=busy;busy=true;try{ApplyPreferences(p);}finally{busy=old;}UpdateOptions();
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
            var loc=CacheLocation.Resolve(cwd,binary,true);
            if(!loc.Known){Error("实际缓存路径未确认，已取消清理："+loc.Error);return;}
            if(ModernDialog.Show(window,"将调用上游 clear-shaders，清理下列实际缓存目录中的 shaders 与 pipelines（包含仍有效的缓存）：\n\n"+loc.Root+"\n\n下次游戏运行或预编译需要重建。按当前上游命令设计，游戏存档、配置、日志、images 和显卡驱动自身缓存不受影响。\n\n这不是仅清理过期项，是否确认清理全部？","清理全部着色器缓存",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(!PrepareLayer(cwd))return;
            var checkedLoc=CacheLocation.Resolve(cwd,binary,true);
            if(!checkedLoc.Known||!String.Equals(checkedLoc.Root,loc.Root,StringComparison.OrdinalIgnoreCase)){Error("缓存路径发生变化或无法确认，已取消清理。");return;}
            var record=BeginCacheRecord("clear",loc,game.Text.Trim());
            runtime.Start(binary,"清理着色器","clear-shaders",cwd,true,null,delegate(int code,bool stopped,CompileProgress progress){FinishCacheRecord(record,code,stopped,progress);});
        }catch(Exception e){Error(e.Message);}
    }
    void OpenDomesticShare(){
        try{Process.Start(new ProcessStartInfo(DomesticShareUrl){UseShellExecute=true});}catch(Exception e){Error("无法打开国内网盘："+e.Message);}
    }
    void OpenUrl(){try{Process.Start(VictoryUpdater.LoadSource()+"/releases/latest");}catch(Exception e){Error(e.Message);}}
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
