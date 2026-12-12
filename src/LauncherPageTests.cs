#if VCC_PAGE_TESTS
using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

sealed partial class LauncherWindow {
    static void Check(bool condition,string name){if(!condition)throw new InvalidOperationException(name);}
    void Click(string name){var b=Find<Button>(name);Check(b.IsEnabled,"Disabled: "+name);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    void CheckLaunchNotice(string expected){CheckActionNotice("LaunchGame","Victory Control Center",expected);}
    void CheckActionNotice(string button,string title,string expected){
        bool shown=false;
        var close=window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            Window dialog=null;
            foreach(Window candidate in Application.Current.Windows)
                if(candidate!=window&&candidate.IsVisible&&candidate.Title==title){dialog=candidate;break;}
            if(dialog!=null){shown=FindChild<TextBlock>(dialog,t=>t.Text.Contains(expected))!=null;dialog.Close();}
        }));
        Click(button);close.Abort();Check(shown,button+" explains: "+expected);
    }
    static void Snapshot(FrameworkElement element,string file){
        element.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),96,96,PixelFormats.Pbgra32);
        bmp.Render(element);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,file)))enc.Save(fs);
    }
    static T FindChild<T>(DependencyObject root,Func<T,bool> match) where T:DependencyObject{
        var item=root as T;if(item!=null&&match(item))return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var child=FindChild<T>(VisualTreeHelper.GetChild(root,i),match);if(child!=null)return child;
        }
        return null;
    }
    static ScrollBar CheckSlimScroll(ScrollViewer viewer,string name){
        var bar=viewer==null?null:viewer.Template.FindName("PART_VerticalScrollBar",viewer) as ScrollBar;
        Check(bar!=null&&bar.Style==LauncherResources.ScrollBarStyle&&bar.Width==7&&bar.ActualWidth<=7.01
            &&bar.Background is SolidColorBrush&&((SolidColorBrush)bar.Background).Color.A==0,name+" uses the shared transparent 7 DIP scrollbar");
        return bar;
    }
    void WaitFor(Func<bool> done,string label){
        var clock=Stopwatch.StartNew();
        while(!done()&&clock.ElapsedMilliseconds<8000){
            window.Dispatcher.Invoke(DispatcherPriority.Background,new Action(delegate{}));
            System.Threading.Thread.Sleep(25);
        }
        Check(done(),label+" timeout");
    }
    void TestPages(List<string> results){
        Check(!String.IsNullOrEmpty(Program.TestState),"Use src/Test.ps1 -WithVictory for isolated page tests");
        string root=Program.TestState;Directory.CreateDirectory(root);
        var original=CapturePreferences();
        var fixture=Path.Combine(root,"test-game");Directory.CreateDirectory(fixture);
        var gameFile=Path.Combine(fixture,Program.GameName);
        File.WriteAllText(gameFile,"TEST FIXTURE — not a game executable");
        var view=(FrameworkElement)window.Content;
        var shortcuts=new[]{"","HomeGraphicsNav","HomeCache","HomeDiagnostics","HomePerformance","HomeTasks","HomeMods","HomeVersion"};
        for(int i=0;i<pageNames.Length;i++){
            Click("Nav"+pageNames[i]);window.UpdateLayout();
            for(int j=0;j<pageNames.Length;j++)Check(Find<FrameworkElement>("Page"+pageNames[j]).Visibility==(i==j?Visibility.Visible:Visibility.Collapsed),"Navigation "+i+"/"+j);
            Check(Find<TextBlock>("PageTitle").Text==pageTitles[i],"Page title "+i);
            for(int j=0;j<pageNames.Length;j++){
                var glyph=Find<TextBlock>("Nav"+pageNames[j]+"Icon");
                Check(j==i?glyph.Foreground is LinearGradientBrush:glyph.Foreground is SolidColorBrush,"Sunset navigation "+i+"/"+j);
            }
            Snapshot(view,"page-"+pageNames[i]+".png");
            if(i>0&&i<shortcuts.Length){Click("NavHome");Click(shortcuts[i]);Check(Find<TextBlock>("PageTitle").Text==pageTitles[i],"Home shortcut "+i);}
        }
        Click("NavAiTutorial");
        var aiPage=Find<StackPanel>("PageAiTutorial");
        Check(FindChild<TextBlock>(aiPage,t=>t.Text=="找人代充 AI 会员")!=null&&
            FindChild<TextBlock>(aiPage,t=>t.Text=="自己开卡付费")!=null,"AI tutorial section headings");
        var aiLinks=new Dictionary<string,string>{
            {"AiTopUp","https://wzyp.cn/shop/gptcodex"},
            {"AiCardVideo","https://www.bilibili.com/video/BV1Xh3Q6AEa1/"},
            {"AiCardBlog","https://lxl8800.com/html/index.html#/main/article/fc933e58-8387-449f-971c-da4fe3bb84e2"},
            {"AiRoogooRegister","https://wap.roogoo.shop/register?inviteCode=tsz9c5"},
            {"AiOkxRegister","https://www.okx.com/join/92524947"},
            {"AiRechargeVideo","https://www.bilibili.com/video/BV1x13Q6XE5b"},
            {"AiPhoneVideo","https://www.bilibili.com/video/BV11BGg6gEDt"},
            {"AiPhoneCard","https://h5.kitesim.co/register?invite=C72VXG"}
        };
        foreach(var link in aiLinks){
            testProjectUrl=null;
            Click(link.Key);
            Check(testProjectUrl==link.Value,"AI tutorial link "+link.Key);
        }
        Check(((TextBlock)Find<Button>("AiRoogooRegister").Content).Text=="Roogoo 注册入口："+aiLinks["AiRoogooRegister"]&&
            ((TextBlock)Find<Button>("AiPhoneCard").Content).Text=="电话卡："+aiLinks["AiPhoneCard"]&&
            Find<TextBlock>("AiOkxProvidedAddress").Text=="欧易注册地址 ： https://www.rwzqhxmcpvk.org/join/92524947","AI tutorial displays full addresses");
        Check(Find<TextBox>("AiRoogooCode").Text=="tsz9c5"&&Find<TextBox>("AiRoogooCode").IsReadOnly&&
            Find<TextBlock>("AiRoogooTerms").Text=="通过本链接注册，可按页面活动享受免费开卡、7 天 0 费率试用等权益；具体活动、费率和权益以 Roogoo 页面实时显示为准。",
            "Roogoo activation code and exact offer terms");
        results.Add("PASS AI TUTORIAL: sidebar, two sections, eight links, full addresses and Roogoo activation details.");
        Click("NavMods");
        Check(Find<Button>("DownloadGhst").IsEnabled&&!Find<Button>("InstallGhst").IsEnabled&&
            Find<TextBlock>("ModLibraryPath").Text==GhstMod.Library(root),"Empty GHST library and disabled install");
        var money=Find<CheckBox>("GhstMoney");
        Check(!money.IsEnabled&&money.IsChecked==false,"GHST money switch is off and unavailable before install");
        Click("GhstReleases");
        Check(testProjectUrl==GhstMod.ReleasePage,"GHST Chinese release link");
        Check(Find<TextBox>("GhstManualPath").Text==GhstMod.ManualFolder(root)&&
            Find<TextBlock>("GhstManualHelp").Text.Contains(GhstMod.Dll)&&Find<Button>("OpenGhstManualFolder").IsEnabled,
            "GHST card shows its offline folder and DLL name");
        Click("NavHome");game.Text="";Check(precompile.IsEnabled&&placeholder.Visibility==Visibility.Visible,"Precompile can explain a missing game directory");
        CheckActionNotice("Precompile","Victory Control Center","请先选择有效的游戏目录。");
        CheckLaunchNotice("尚未选择游戏目录");
        game.Text=Path.Combine(root,"missing-game");CheckLaunchNotice("当前游戏目录不存在或无法访问");
        game.Text=root;CheckLaunchNotice("找不到 "+Program.GameName);
        game.Text=fixture;Check(launch.IsEnabled&&precompile.IsEnabled&&placeholder.Visibility==Visibility.Collapsed,"Game directory state");
        string layer=Program.Exe,parked=layer+".test-hold";
        Check(RuntimeManager.SamePath(Path.GetDirectoryName(layer),Path.GetDirectoryName(root)),"Isolated layer fixture");
        File.Move(layer,parked);
        try{
            CheckLaunchNotice("未找到 darner.exe");
            CheckActionNotice("Precompile","Victory Control Center","未找到 darner.exe");
            File.WriteAllText(layer,"invalid layer fixture");CheckLaunchNotice("不是有效的 Windows x64 EXE");
            File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location,layer,true);
            RefreshBinary();
            Check(binary.Usable&&!binary.CanRun&&precompile.IsEnabled,"Unconfirmed manual layers can open the precompile prompt");
            CheckActionNotice("Precompile","确认手动版本","确认后允许使用此文件");
            Check(!VictoryUpdater.Inspect(layer).CanRun&&!runtime.OwnActive,"Cancel leaves the manual layer untrusted and idle");
        }finally{File.Delete(layer);File.Move(parked,layer);RefreshBinary();}
        capabilities=VictoryCapabilities.Parse("Commands:\n  play   Play\nOptions:\n","Usage: darner play [EXE]\n  --set <VALUE>  Set\n","");
        capabilities.Hash=binary.Hash;
        RefreshState();
        Check(precompile.IsEnabled,"Unsupported preload remains clickable for an explanation");
        CheckActionNotice("Precompile","Victory Control Center","未声明支持 preload 命令");
        Check(!runtime.OwnActive,"Unsupported preload does not start a task");
        capabilities=new VictoryCapabilities();
        RefreshBinary();
        var beforeSwitch=CapturePreferences();
        Click("NavVersion");
        foreach(string button in new[]{"GitHub","HistoryReleases"}){
            testProjectUrl=null;
            Click(button);
            Check(testProjectUrl=="https://git.gtahub.st/TrustNo1/Darner/releases/",button+" opens the official Darner releases list");
        }
        Select(layerChoice,"larp");
        Check(UsesLarp&&Find<FrameworkElement>("LarpGraphics").Visibility==Visibility.Visible&&
            Find<FrameworkElement>("DarnerGraphics").Visibility==Visibility.Collapsed,"Larp has a separate graphics panel");
        Click("NavMods");
        Check(Convert.ToString(Find<Button>("InstallGhst").Content)=="安装到 Larp"&&
            Find<TextBlock>("GhstLoadPath").Text.Contains(Path.Combine(LarpLayer.Root,"mods"))&&
            !Find<Button>("InstallGhst").IsEnabled&&!money.IsEnabled,
            "The GHST card shows the Larp destination with no verified source");
        Click("NavHome");
        Check(precompile.IsEnabled&&!Find<Button>("RollbackVersion").IsEnabled,"Larp precompile is clickable for an explanation");
        CheckActionNotice("Precompile","Victory Control Center","Larp 暂不支持全量预编译，请直接进入游戏。");
        string larpReleases="https://github.com/larpcity/larp/releases";
        Click("UpdateLatest");
        Check(testProjectUrl==larpReleases,"Get Larp opens the official releases list");
        Click("NavVersion");
        foreach(string button in new[]{"GitHub","HistoryReleases"}){
            testProjectUrl=null;
            Click(button);
            Check(testProjectUrl==larpReleases,button+" opens the official Larp releases list");
        }
        Click("NavHome");
        results.Add("PASS LARP LINKS: Get Larp and both version page buttons open the official releases list.");
        CheckLaunchNotice("Larp Windows NVIDIA 完整包");
        try{
            string bin=Path.Combine(LarpLayer.Root,"bin");
            foreach(string folder in new[]{"D3D12","shader-replace","fsr","dlss"})Directory.CreateDirectory(Path.Combine(bin,folder));
            File.Copy(typeof(Program).Assembly.Location,LarpLayer.Executable);
            RefreshBinary();
            Check(larpProblem==""&&larpVersion==""&&launch.IsEnabled&&
                Find<TextBlock>("CapabilityStatus").Text.Contains("启动时可确认继续"),"Manual Larp is available with a warning");
            CheckActionNotice("LaunchGame","确认手动 Larp",larpHash);
            Check(!runtime.OwnActive&&!LarpManualConfirmed,"Cancelling manual Larp leaves it idle");
        }finally{Directory.Delete(LarpLayer.Root,true);RefreshBinary();}
        window.UpdateLayout();Snapshot(view,"page-LarpHome.png");
        Click("HomeGraphicsNav");window.UpdateLayout();Snapshot(view,"page-LarpGraphics.png");
        Check(Convert.ToString(((ComboBoxItem)larpScale.Items[0]).Content).Contains("性能")&&
            Convert.ToString(((ComboBoxItem)larpFrameLimit.Items[0]).Content).Contains("60 FPS"),
            "Larp displays resolved graphics settings instead of a generic default");
        Check(!larpSuperUltrawide.IsEnabled&&Convert.ToString(((ComboBoxItem)larpSharpening.Items[0]).Content).Contains("关闭")&&
            Convert.ToString(((ComboBoxItem)larpExposure.Items[0]).Content).Contains("0.0 EV")&&
            Convert.ToString(((ComboBoxItem)larpReflex.Items[0]).Content).Contains("开启"),
            "Larp shows actual advanced defaults and locks 32:9 before verification");
        larpVersion=LarpLayer.Release;
        RefreshLarpOptions();
        Select(larpResolution,LarpGraphicsOptions.SuperUltrawide);
        Check(larpSuperUltrawide.IsEnabled&&CaptureLarpGraphics().Resolution==LarpGraphicsOptions.SuperUltrawide,
            "The current verified Larp release exposes 32:9");
        larpVersion=LarpLayer.PreviousRelease;
        RefreshLarpOptions();
        Check(!larpSuperUltrawide.IsEnabled&&Find<TextBlock>("LarpGraphicsNotice").Visibility==Visibility.Visible,
            "Larp reports an incompatible saved 32:9 setting after downgrade");
        larpVersion="";
        Select(larpSharpening,"0.3");Select(larpExposure,"-0.25");Select(larpReflex,"boost");
        Select(larpResolution,"2560x1440");Select(larpUpscaler,"off");Select(larpFrameMode,"dlss:2x");
        Check(Find<TextBlock>("LarpGraphicsNotice").Visibility==Visibility.Visible,"Larp detects disabled upscaling with frame generation");
        Select(larpUpscaler,"dlss");Select(larpFrameLimit,"40");
        Check(Find<TextBlock>("LarpGraphicsNotice").Visibility==Visibility.Collapsed&&CapturePreferences().LarpGraphics.FrameLimit=="40",
            "Larp graphics selections are captured");
        var advancedPanel=Find<Expander>("LarpAdvanced");
        advancedPanel.IsExpanded=true;window.UpdateLayout();Snapshot(view,"page-LarpAdvanced.png");
        Check(larpSharpening.IsVisible&&larpSharpening.IsEnabled&&larpExposure.IsVisible&&larpReflex.IsVisible,"Larp advanced graphics expand");
        advancedPanel.IsExpanded=false;
        Click("NavCache");
        Check(Find<TextBlock>("CachePageDetail").Text.Contains("暂不支持全量预编译")&&precompile.Visibility==Visibility.Visible,
            "Larp cache page explains incremental compilation");
        larpVersion=LarpLayer.ScopedCacheRelease;
        larpProblem="";
        RefreshLayerUi();RefreshState();
        Check(Find<TextBlock>("CachePageDetail").Text.Contains("10–30 分钟")&&LarpVerificationStatus().Contains(LarpLayer.ScopedCacheNotice)&&
            precompile.IsEnabled&&precompile.ToolTip.Equals(TestPrecompileNotice)&&!runtime.OwnActive,
            "Larp RC keeps precompile clickable and explains that it runs in-game");
        larpVersion=LarpLayer.ScopedCacheStableRelease;
        RefreshLayerUi();RefreshState();
        Check(versionLabel.Text=="Larp "+LarpLayer.ScopedCacheStableRelease&&
            Find<TextBlock>("CachePageDetail").Text.Contains("1.3.0-rc.1 升级可直接沿用缓存"),
            "Larp 1.3.0 is shown as stable and explains RC cache reuse");
        larpVersion=LarpLayer.Stable131Release;
        RefreshLayerUi();RefreshState();
        Check(versionLabel.Text=="Larp "+LarpLayer.Stable131Release&&
            Find<TextBlock>("CachePageDetail").Text.Contains("v1.3.1-rc.4 升级可沿用")&&
            precompile.IsEnabled&&Convert.ToString(precompile.ToolTip).Contains("暂不支持全量预编译"),
            "Larp 1.3.1 is shown as stable, explains RC cache reuse, and retains its precompile notice");
        Check(CapturePreferences().GameDirectory==beforeSwitch.GameDirectory&&
            CapturePreferences().Dlss==beforeSwitch.Dlss,"Layer selection preserves the shared path and Darner graphics");
        Select(layerChoice,"darner");
        Check(!UsesLarp&&Find<FrameworkElement>("DarnerGraphics").Visibility==Visibility.Visible,"Switch back to Darner");
        if(binary.Tag==DarnerOptions.SettingsV3Release){
            Check(binary.HasDarnerOptions&&binary.UsesDarnerSettingsV3&&
                Find<TextBlock>("LayerUpdateHelp").Text.Contains("before-v3")&&Find<TextBlock>("CachePageDetail").Text.Contains("重新编译"),
                "Verified Darner v3 retains graphics options and shows the first start notice");
        }
        Click("NavMods");
        Check(Convert.ToString(Find<Button>("InstallGhst").Content)=="安装到 Darner"&&
            Find<TextBlock>("GhstLoadPath").Text.Contains(Path.GetDirectoryName(GhstMod.InstalledDll(fixture))),
            "Switching back restores the Darner GHST destination");
        Check(CapturePreferences().LarpGraphics.Resolution=="2560x1440","Switching back keeps Larp graphics");
        var advanced=CapturePreferences().LarpGraphics;
        Check(advanced.Sharpening=="0.3"&&advanced.Exposure=="-0.25"&&advanced.Reflex=="boost",
            "Switching back keeps Larp advanced graphics");
        SetLarpGraphics(beforeSwitch.LarpGraphics);
        Click("NavHome");
        Check(VideoDemoUrl=="https://www.bilibili.com/video/BV1s61XzRENf"&&Find<Button>("VideoDemo").IsEnabled,"Video demo URL");
        Click("ProjectUpdates");Check(testProjectUrl==VccUpdater.ProjectUrl(true),"Header project updates link");
        double savedWidth=window.Width;window.Width=window.MinWidth;window.UpdateLayout();
        var pageTitle=Find<TextBlock>("PageTitle");
        var titleBounds=pageTitle.TransformToAncestor(view).TransformBounds(new Rect(new Point(0,0),pageTitle.RenderSize));
        var bounds=new List<Rect>();
        foreach(Button button in Find<WrapPanel>("HeaderActions").Children){
            var box=button.TransformToAncestor(view).TransformBounds(new Rect(new Point(0,0),button.RenderSize));
            Check(box.Width>=84.5&&box.Left>=titleBounds.Right-.5&&box.Right<=view.ActualWidth+.5,"Header action fits minimum width: "+button.Name+" "+box+"; page title "+titleBounds+"; window width "+view.ActualWidth);
            foreach(var other in bounds)Check(!box.IntersectsWith(other),"Header actions do not overlap");
            bounds.Add(box);
        }
        Check(bounds.Count==5&&Find<Button>("MagnetShare").IsEnabled,"Share entry is visible and enabled");
        Snapshot(view,"page-Home-min-width.png");
        window.Width=savedWidth;window.UpdateLayout();
        results.Add("PASS HOME: navigation, shortcuts, launch notices for paths and compatibility layer, links, minimum width.");
        Check(Find<Border>("HomeHero").Background is DrawingBrush&&window.FindName("HeroIcon")==null,"Illustrated hero with no large icon");
        var banner=LauncherResources.LoadBanner();
        Check(banner.PixelWidth>=2400&&banner.PixelHeight>=600&&Math.Abs((double)banner.PixelWidth/banner.PixelHeight-4.0)<0.05,"Embedded panoramic HD artwork");
        Check(RenderOptions.GetBitmapScalingMode(Find<Border>("HomeHero"))==BitmapScalingMode.HighQuality,"High quality banner scaling");
        var themeArt=new FormatConvertedBitmap((BitmapSource)window.Icon,PixelFormats.Bgra32,null,0);
        var corner=new byte[4];var glass=new byte[4];var mark=new byte[4];
        themeArt.CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);
        themeArt.CopyPixels(new Int32Rect(128,128,1,1),glass,4,0);
        themeArt.CopyPixels(new Int32Rect(128,180,1,1),mark,4,0);
        Check(corner[3]==0&&glass[3]>0&&glass[3]<40&&mark[3]>=240,"Clear glass center and solid gradient mark");
        var scroll=Find<ScrollViewer>("PageScroll");scroll.ApplyTemplate();
        double savedHeight=window.Height;window.Width=window.MinWidth;window.Height=window.MinHeight;window.UpdateLayout();
        var nav=Find<ScrollViewer>("NavScroll");
        Check(CheckSlimScroll(nav,"Navigation").IsVisible&&nav.ScrollableHeight>0,"Navigation overflows with a slim scrollbar");
        nav.ScrollToEnd();window.UpdateLayout();Check(nav.VerticalOffset>0,"Navigation scrolls to end");nav.ScrollToTop();
        Click("NavGraphics");window.UpdateLayout();
        Check(CheckSlimScroll(scroll,"Main page").IsVisible,"Visible main page scrollbar");
        scroll.ScrollToEnd();window.UpdateLayout();Check(scroll.VerticalOffset>0,"Page scrolls to end");
        scroll.ScrollToTop();window.UpdateLayout();Check(scroll.VerticalOffset<0.01,"Page scrolls to top");
        Snapshot(view,"page-Graphics-min-size.png");
        window.Width=savedWidth;window.Height=savedHeight;window.UpdateLayout();
        double savedDropHeight=dlss.MaxDropDownHeight;dlss.MaxDropDownHeight=135;dlss.IsDropDownOpen=true;
        var popup=(Popup)dlss.Template.FindName("PART_Popup",dlss);
        WaitFor(delegate{return popup.Child.IsVisible;},"DLSS popup");
        var dropScroll=FindChild<ScrollViewer>(popup.Child,delegate{return true;});
        ((FrameworkElement)popup.Child).UpdateLayout();
        Check(CheckSlimScroll(dropScroll,"Dropdown").IsVisible,"Dropdown scrollbar appears on overflow");
        dlss.IsDropDownOpen=false;dlss.MaxDropDownHeight=savedDropHeight;
        results.Add("PASS THEME: embedded HD panorama, clear glass icon, and slim transparent scrollbars in the navigation, page and dropdown.");
        Click("NavGraphics");preload.IsChecked=true;mnk.IsChecked=true;
        Click("PresetFast");var p=CapturePreferences();
        Check(p.ConsoleMode=="series-s"&&p.Dlss=="performance"&&p.FrameCount==0&&p.GameDirectory==fixture&&p.Preload&&p.MouseKeyboard,"Fast preset retains paths");
        Click("PresetBalanced");p=CapturePreferences();Check(p.ConsoleMode=="series-x"&&p.Dlss=="quality"&&p.FrameCount==2,"Balanced preset");
        Click("PresetQuality");p=CapturePreferences();Check(p.ConsoleMode=="series-x"&&p.Dlss=="dlaa"&&p.FrameCount==2,"Quality preset");
        string custom=Path.Combine(root,"custom-preset.json");SaveGraphicsPreset(custom);
        Click("PresetFast");Check(LoadGraphicsPreset(custom),"Load custom preset");
        p=CapturePreferences();Check(p.ConsoleMode=="series-x"&&p.Dlss=="dlaa"&&p.GameDirectory==fixture&&p.Preload&&p.MouseKeyboard,"Custom preset roundtrip");
        var originalBudget=hardware.Gpu.LocalBudget;
        hardware.Gpu.LocalBudget=7*HardwareProfile.GB;Click("RestoreDefaults");Check(CapturePreferences().ConsoleMode=="series-s","Low local budget");
        hardware.Gpu.LocalBudget=originalBudget;Click("RestoreDefaults");
        Check(CapturePreferences().ConsoleMode=="series-x"&&CapturePreferences().AutoGraphics,"Auto profile");
        results.Add("PASS GRAPHICS: three actual preset buttons, custom preset serialization/restore, auto/manual, budget fallback, controls retained.");
        Click("NavCache");
        var cache=CacheScan.Read(fixture,binary);
        Check(cache.Location.Known&&cache.Shaders!=null&&cache.Pipelines!=null,"Actual isolated config/cache query");
        var untrusted=CacheLocation.Resolve(fixture,new VictoryBinary{Usable=true,Hash=new string('a',64)});
        Check(!untrusted.Known,"Untrusted cache query");
        if(binary.Darner){
            string oldCache=Path.Combine(root,"old test cache"),customCache=Path.Combine(root,"test cache with spaces");
            Directory.CreateDirectory(Path.Combine(oldCache,"shaders"));Directory.CreateDirectory(Path.Combine(oldCache,"pipelines","driver"));Directory.CreateDirectory(customCache);
            string keep=Path.Combine(oldCache,"shaders","keep.bin");File.WriteAllText(keep,"preserve");
            File.WriteAllText(Path.Combine(oldCache,"pipelines","driver","pipeline.bin"),"pipeline");
            File.WriteAllText(Path.Combine(oldCache,"unrelated.txt"),"leave in old location");
            SetCacheDirectory(oldCache);
            try{
                bool cancelled=false;
                try{using(var copy=CacheTransfer.Prepare(oldCache,customCache,()=>Directory.GetFileSystemEntries(customCache).Length>0,delegate{})){}}
                catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&Directory.GetFileSystemEntries(customCache).Length==0,"Cancel discards the temporary copy");
                bool rejected=false;
                using(var copy=CacheTransfer.Prepare(oldCache,customCache,()=>false,delegate{})){
                    try{copy.Commit(delegate{throw new InvalidOperationException("fixture: settings not saved");});}catch(InvalidOperationException){rejected=true;}
                }
                Check(rejected&&Directory.GetFileSystemEntries(customCache).Length==0&&CacheLocation.OverrideDirectory==oldCache,"Save failure leaves the old location and rolls back staged files");
                using(var copy=CacheTransfer.Prepare(oldCache,customCache,()=>false,delegate{}))copy.Commit(delegate{SetCacheDirectory(customCache);});
                Check(File.ReadAllText(Path.Combine(customCache,"shaders","keep.bin"))=="preserve"&&File.ReadAllText(Path.Combine(customCache,"pipelines","driver","pipeline.bin"))=="pipeline"&&!File.Exists(Path.Combine(customCache,"unrelated.txt")),"Only shader and pipeline cache files are copied");
                bool occupied=false;
                try{using(var copy=CacheTransfer.Prepare(oldCache,customCache,()=>false,delegate{})){}}
                catch(IOException){occupied=true;}
                Check(occupied&&File.ReadAllText(Path.Combine(customCache,"shaders","keep.bin"))=="preserve","Copy never overwrites existing caches");
                var customScan=CacheScan.Read(fixture,binary);
                Check(RuntimeManager.SamePath(customScan.Location.Root,customCache)&&customScan.Shaders.Bytes>0,"Darner config and cache statistics use the selected location");
                var child=VictoryCapabilities.Probe(Program.Exe,"preload --help",fixture);Program.ConfigureLayer(child,true);
                Check(child.EnvironmentVariables["DARNER_CACHE_DIR"]==customCache,"Darner tasks inherit the selected cache location");
            }finally{SetCacheDirectory("");}
            Check(RuntimeManager.SamePath(CacheLocation.Resolve(fixture,binary).Root,cache.Location.Root)&&File.ReadAllText(keep)=="preserve","Reset restores the original location without touching cached files");
        }
        Check(CacheHistory.Test(),"Cache history and size fixtures");
        results.Add("PASS CACHE: real config lookup, Darner location override and reset, cache copy/rollback/cancellation, cache size/history fixtures, untrusted executable guard.");
        Click("NavDiagnostics");
        var env=EnvironmentReport.Read(fixture,binary,hardware,CapturePreferences());
        Check(env.Items.Exists(x=>x.Name=="AMD FSR 3"&&x.Status=="无需安装"&&!x.Details.Contains("缺少")),"Unused FSR diagnosis on DLSS RTX");
        Check(Find<TextBlock>("ComponentsStatus").Text.Contains("FSR 3： 无需安装"),"Graphics page unused FSR status");
        var fsr=CapturePreferences();fsr.FrameType="fsr";fsr.FrameCount=2;
        var otherEnv=EnvironmentReport.Read(fixture,binary,hardware,fsr);
        Check(otherEnv.Items.Exists(x=>x.Name=="AMD FSR 3"&&x.Status!="无需安装"),"Explicit FSR must be checked");
        Check(env.Items.Count>=10&&env.Items.Exists(x=>x.Name=="共享 GPU 内存预算"),"Environment report");
        Directory.CreateDirectory(runtime.GameLogs);Directory.CreateDirectory(RuntimeManager.LogDirectory);
        string old=Path.Combine(runtime.GameLogs,"old-fixture.log"),newest=Path.Combine(RuntimeManager.LogDirectory,"new-fixture.log");
        File.WriteAllText(old,"old");File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddMinutes(-5));
        File.WriteAllText(newest,"WARN Exceeded VRAM budget");Check(LogDiagnosis.Latest(runtime.GameLogFolders())==newest&&LogDiagnosis.Analyze(newest).Summary.Contains("显存超预算"),"Newest log across folders");
        results.Add("PASS DIAGNOSTICS: live environment, shared memory, latest log selection, VRAM warning, settings-aware optional components.");
        Click("NavPerformance");
        string sample=Path.Combine(runtime.GameLogs,"darner-play-20261202-080000-999.log");
        File.WriteAllText(sample,"DARNER_MENU_CONSOLE=series-x DARNER_MENU_FG_TYPE=dlss DARNER_MENU_FRAMEGEN=2\nframe times: 30 frames, median 33.333 ms\nframe times: 24 frames, median 41.667 ms\nDLSS Frame Generation: 12 presents with it on, 0 off, 24 frames shown by it (status 0x0)\nWARN Exceeded VRAM budget");
        Click("PerfRefresh");WaitFor(delegate{return !perfLoading;},"Performance refresh");
        Check(perfReport!=null&&perfReport.Path==sample&&perfReport.Samples==2&&perfReport.ExtraFrameIntervals==1&&perfReport.VramWarnings==1&&perfReport.RequestedType=="dlss","Performance log list and parse");
        string oldHome=Environment.GetEnvironmentVariable("DARNER_HOME");
        try{
            Environment.SetEnvironmentVariable("DARNER_HOME","layer-home");
            string relativeLogs=Path.Combine(fixture,"layer-home","logs");
            Directory.CreateDirectory(relativeLogs);
            string relativeLog=Path.Combine(relativeLogs,"darner-play-20261202-080000-998.log");
            File.WriteAllText(relativeLog,"frame times: 24 frames, median 41.667 ms");
            Check(Array.IndexOf(PerformanceReport.Logs(runtime.GameLogFolders()),relativeLog)>=0,"Relative Darner log home uses the game directory");
        }finally{Environment.SetEnvironmentVariable("DARNER_HOME",oldHome);}
        Check(Find<Button>("PerfOpen").IsEnabled&&Find<Button>("PerfExport").IsEnabled,"Performance actions");
        string exported=Path.Combine(root,"report.txt");WritePerfReport(exported,perfReport);
        Check(File.ReadAllText(exported).Contains("显存超预算")&&File.ReadAllText(exported).Contains("DLSS"),"Performance export");
        DisplayPerf(PerformanceReport.Read(Path.Combine(root,"absent.log")));Check(!Find<Button>("PerfExport").IsEnabled&&!Find<Button>("PerfOpen").IsEnabled,"Missing performance log");
        DisplayPerf(PerformanceReport.Read(sample));window.UpdateLayout();DrawPerf();Check(Find<Canvas>("PerfGraph").Children.Count>0,"Performance graph");
        Snapshot(view,"page-Performance.png");
        results.Add("PASS PERFORMANCE: actual refresh button, log selection/read, counters, graph, export core, missing log guard.");
        Click("NavTasks");Click("TaskManager");
        runtime.StartTestConsole();Check(runtime.OwnActive&&runtime.CanInput&&!update.IsEnabled&&!precompile.IsEnabled,"Task busy protection");
        CheckLaunchNotice("已有游戏或兼容层任务");
        var taskView=(TaskWindow)window.OwnedWindows[0];taskView.UpdateLayout();
        taskView.Close();Check(runtime.OwnActive&&!taskView.IsVisible,"Hide task without stopping process");
        runtime.Show();taskView.UpdateLayout();
        var entry=FindChild<TextBox>(taskView,x=>x.MaxLength==256);
        var send=FindChild<Button>(taskView,x=>Convert.ToString(x.Content)=="发送 / 回车");
        Check(entry!=null&&send!=null&&send.IsEnabled,"Task console input controls");
        entry.Text="VCC";send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(delegate{return !runtime.OwnActive;},"Task exit");
        string taskLog=File.ReadAllText(runtime.CurrentLog);
        Check(runtime.WasSuccessful&&taskLog.Contains("Input?")&&taskLog.Contains("RECEIVED=VCC")&&taskLog.Contains("STDERR")&&taskLog.Contains("进程退出码 0"),"Task console real capture");
        Check(launch.IsEnabled&&update.IsEnabled&&!runtime.CanInput,"Task finished state");Snapshot((FrameworkElement)taskView.Content,"task-preview.png");taskView.Close();
        results.Add("PASS TASKS: actual RuntimeManager child process, stdin/stdout/stderr, hide/reopen, exit code, busy guards.");
        Click("NavVersion");
        var c=VictoryCapabilities.Detect(binary);Check(c.Known&&c.PlayProblem(new LauncherPreferences())==""&&c.CommandProblem("preload",true)=="","Real CLI help");
        capabilities=c;RefreshCapabilityUi();RefreshState();
        if(binary.UsesDarnerRun){
            string title=Path.Combine(fixture,Program.GameName);
            string command=c.PreloadArguments(title,fixture,"zh-CN");
            Check(c.UsesRun&&command=="preload "+Program.Quote(title)+" --all --lang zh-CN"&&
                c.GameArguments(title,new LauncherPreferences(),binary).Contains(" --execute --console series-s"),
                "New Darner uses run and sends preload the game executable");
            Check(FindChoice(fps,"144").IsEnabled&&FindChoice(fps,"240").IsEnabled&&
                Find<TextBlock>("CachePageDetail").Text.Contains("cache-next"),"New Darner frame rates and cache notice");
            Click("NavCache");
            CheckActionNotice("Precompile","预编译着色器","将调用上游全量着色器预编译");
            Check(!runtime.OwnActive,"Canceling .05 precompile leaves the runtime idle");
            Click("NavVersion");
        }
        Check(Find<TextBlock>("CapabilityStatus").Text.Contains("已读取")&&Find<Button>("SelectRelease").IsEnabled&&!Find<Button>("CancelUpdate").IsEnabled,"Version action state");
        Check(Find<Button>("UpdateVcc").IsEnabled&&Find<TextBlock>("VccVersion").Text.Contains(VccUpdater.CurrentVersion)&&Find<TextBox>("VccRepo").Text==VccUpdater.ProjectRepo,"VCC update entry and preset repository");
        Click("ViewProject");Check(testProjectUrl==VccUpdater.ProjectUrl(false),"Project home link");Click("VccReleases");Check(testProjectUrl==VccUpdater.ProjectUrl(true),"VCC release link");
        var vccWorker=new BackgroundWorker{WorkerSupportsCancellation=true};VccState(vccWorker,"test");Check(Find<Button>("CancelVccUpdate").IsEnabled&&!Find<Button>("CancelUpdate").IsEnabled&&!Find<Button>("UpdateVcc").IsEnabled,"VCC update cancellation state");Click("CancelVccUpdate");Check(vccWorker.CancellationPending,"VCC update cancellation");VccState(null,"test complete");
        var worker=new BackgroundWorker{WorkerSupportsCancellation=true};SetUpdateState(worker,"test");
        Check(Find<Button>("CancelUpdate").IsEnabled&&!Find<Button>("SelectRelease").IsEnabled&&!Find<Button>("UpdateVcc").IsEnabled&&!Find<TextBox>("VccRepo").IsEnabled,"Update protection");
        CheckLaunchNotice("兼容层正在更新或查询版本");
        Click("CancelUpdate");Check(worker.CancellationPending,"Cancel handler");SetUpdateState(null,"test complete");
        string cfg=Path.Combine(root,"export.json");WriteExportedSettings(cfg);var saved=LauncherPreferences.Load(cfg);
        Check(saved.GameDirectory==fixture&&saved.Preload&&saved.MouseKeyboard,"Export settings");
        Click("NavGraphics");Click("PresetFast");ApplyImportedSettings(saved);
        Check(CapturePreferences().ConsoleMode==saved.ConsoleMode&&CapturePreferences().Dlss==saved.Dlss&&CapturePreferences().GameDirectory==fixture,"Import settings");
        results.Add("PASS VERSION: real CLI help, action enable/disable, actual cancel handler, export/import core; updater fixture tested separately.");
        ApplyAndRefresh(original);Navigate(0);
        TestTray(results);
    }
    void TestTray(List<string> results){
        InitTray();Check(tray!=null&&tray.Visible,"Tray icon");
        Click("CloseWindow");WaitFor(delegate{return !window.IsVisible;},"Chrome close to tray");
        trayOpen.PerformClick();WaitFor(delegate{return window.IsVisible;},"Tray reopen");
        runtime.StartTestConsole();Check(runtime.OwnActive,"Tray running task fixture");
        var targets=runtime.ExitTargets(GameFile());Check(targets.Count==1&&targets[0].StillSame(),"Tray exit identity");
        window.Close();WaitFor(delegate{return !window.IsVisible;},"System close to tray");
        Check(runtime.OwnActive&&tray.Visible,"Closing keeps game and tray alive");
        bool prompted=false,finished=false;
        testConfirmTrayExit=delegate(string text){prompted=text.Contains("正在运行")&&text.Contains("未保存");return false;};
        testTrayExitReady=delegate{finished=true;};
        trayExit.PerformClick();WaitFor(delegate{return prompted&&!exitPending;},"Tray cancel confirmation");
        Check(runtime.OwnActive&&targets[0].StillSame()&&!finished,"Cancel leaves task running");
        testConfirmTrayExit=delegate{return true;};
        trayExit.PerformClick();WaitFor(delegate{return finished;},"Confirmed exit stops task");
        Check(!runtime.OwnActive&&!targets[0].StillSame()&&File.ReadAllText(runtime.CurrentLog).Contains("进程退出码"),"Tray exit stops task and flushes log");
        finished=false;trayExit.PerformClick();WaitFor(delegate{return finished;},"Idle tray exit");
        testConfirmTrayExit=null;testTrayExitReady=null;DisposeTray();RestoreFromTray();
        results.Add("PASS TRAY: actual close button and system close, restore, running task confirmation/cancel, confirmed process-tree termination and log flush, idle exit.");
    }
    int RunPageTests(Application app){
        {
            window.Loaded+=delegate{
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                    try{
                        var results=new List<string>();
                        window.UpdateLayout();
                        if(console.Items.Count!=2||dlss.Items.Count!=6||framegen.Items.Count!=6||!binary.Usable||window.Icon==null||((BitmapSource)window.Icon).PixelWidth!=256||Find<Image>("AppIcon").Source==null||update==null||precompile==null)throw new Exception("UI initial state");
                        console.SelectedIndex=1;dlss.SelectedIndex=4;
                        if(dlss.SelectedIndex!=0||Choice<string>(res)!="1080")throw new Exception("Series S validation");
                        string[] sPixels={"1280 × 720","1113 × 626","960 × 540","640 × 360",null,"1280 × 720"};
                        for(int i=0;i<sPixels.Length;i++){
                            var item=(ComboBoxItem)dlss.Items[i];
                            if(sPixels[i]==null)Check(!item.IsEnabled,"Series S DLAA is unavailable");
                            else Check(item.Content.ToString().StartsWith(sPixels[i]+"（",StringComparison.Ordinal),"Series S pixels match render preset "+item.Tag);
                        }
                        dlss.SelectedIndex=2;var render=CapturePreferences();
                        Check(Find<TextBlock>("HomeGraphics").Text.Contains("1080P 输出 · 960 × 540 渲染")&&render.MenuValues(true)["DARNER_MENU_S_RES"]=="540"&&render.Arguments("test.exe",true).Contains("--dlss performance"),"Series S summary, menu value and launch option agree");
                        var locks=Find<TextBlock>("GraphicsLocks");
                        fgType.SelectedIndex=2;framegen.SelectedIndex=5;if(framegen.SelectedIndex!=1)throw new Exception("FSR validation");
                        Check(!((ComboBoxItem)framegen.Items[2]).IsEnabled&&locks.Text.Contains("当前 FSR 最多 2X"),"FSR greys out higher multipliers and explains why");
                        dlss.SelectedIndex=5;if(framegen.IsEnabled||framegen.SelectedIndex!=0)throw new Exception("DLSS off validation");
                        Defaults();var p=CapturePreferences();
                        Check(((ComboBoxItem)dlss.Items[4]).IsEnabled&&!((ComboBoxItem)dlss.Items[2]).Content.ToString().Contains("960 × 540"),"Series X restores DLSS options");
                        if(p.ConsoleMode!="series-x"||p.Dlss!="quality"||p.FrameType!="auto"||p.FrameCount!=2||p.Fps!="1000"||p.Preload||!p.AutoGraphics)throw new Exception("Desktop recommendation");
                        if(!hardwareStatus.Text.Contains("4080")||!hardwarePreset.Text.Contains("1440P"))throw new Exception("Hardware status");
                        ApplyPreset(0);p=CapturePreferences();if(p.ConsoleMode!="series-s"||p.Dlss!="performance"||p.FrameCount!=0)throw new Exception("Fast preset");
                        ApplyPreset(2);p=CapturePreferences();if(p.ConsoleMode!="series-x"||p.Dlss!="dlaa"||p.FrameCount!=2)throw new Exception("Quality preset");
                        hardware.Gpu.LocalBudget=7*HardwareProfile.GB;Defaults();if(CapturePreferences().ConsoleMode!="series-s"||!hardwarePreset.Text.Contains("1080P"))throw new Exception("Low local budget fallback");
                        hardware=HardwareProfile.TestDesktop();Defaults();
                        console.SelectedIndex=0;res.SelectedIndex=2;console.SelectedIndex=1;
                        Check(res.IsEnabled&&res.Items.Count==3&&Choice<string>(res)=="1080","Series S starts at 1080P and lists higher outputs");
                        Select(res,"1440");var sOutput=CapturePreferences();
                        Check(sOutput.ConsoleMode=="series-s"&&sOutput.MenuValues(true)["DARNER_MENU_S_OUT"]=="1440"&&sOutput.Arguments("test.exe",true).Contains(" --series-s ")&&Find<TextBlock>("HomeGraphics").Text.Contains("1440P 输出"),"Series S 1440P uses the Darner picture size without switching console mode");
                        string seriesSDlss=Choice<string>(dlss);Select(dlss,"off");
                        Check(!res.IsEnabled&&Choice<string>(res)=="1080"&&CapturePreferences().MenuValues(true)["DARNER_MENU_S_OUT"]==""&&Find<TextBlock>("HomeGraphics").Text.Contains("1080P 输出"),"Series S falls back to 1080P without DLSS");
                        Check(locks.Visibility==Visibility.Visible&&locks.Text.Contains("Series S 只输出 1080P")&&locks.Text.Contains("在 DLSS 菜单选择一个超分档位")&&locks.Text.Contains("插帧可继续关闭"),"RTX Series S lists how to unlock higher output");
                        Select(dlss,seriesSDlss);
                        Check(res.IsEnabled&&Choice<string>(res)=="1440"&&!locks.Text.Contains("输出模式："),"Re-enabling DLSS restores the output and removes its lock note");
                        if(binary.HasDarnerOptions){
                            Check(Find<FrameworkElement>("DarnerAdvanced").IsEnabled&&Choice<string>(darnerLanguage)=="zh-CN","Darner settings enabled and Chinese default");
                            Select(res,"4k");hdr.IsChecked=true;Select(sharpener,"cas");Select(sharpness,1.5m);Select(padPrompts,"playstation");dualSense.IsChecked=true;
                            var advanced=CapturePreferences();var menu=advanced.MenuValues(true,true);
                            string arguments=advanced.Arguments("test.exe",true,true);
                            Check(menu["DARNER_MENU_S_OUT"]=="4k"&&Find<TextBlock>("HomeGraphics").Text.Contains("4K 输出")&&arguments.Contains("--language zh-CN"),"Series S 4K and F1 language");
                            Check(menu["DARNER_HDR"]=="1"&&menu["DARNER_SHARPEN"]=="1.5"&&arguments.Contains("--set DARNER_SHARPENER=cas")&&menu["DARNER_PROMPTS"]=="playstation"&&menu["DARNER_DS_TRIGGERS"]=="1","Darner graphics and controller controls reach launch settings");
                            string advancedPath=Path.Combine(Program.TestState,"new-darner.json");advanced.Save(advancedPath);var reloaded=LauncherPreferences.Load(advancedPath);
                            Check(reloaded.Hdr&&reloaded.Sharpness==1.5m&&reloaded.ControllerPrompts=="playstation"&&reloaded.DualSenseTriggers,"Darner settings survive save and reopen");
                            Check(reloaded.DarnerRigRows.ContainsKey("DARNER_TEXTURE_QUALITY")&&reloaded.Hdr,"Native recommendation rows survive save and reopen");
                            SetDarnerOptions(sOutput);Select(res,"1440");
                        }
                        string selectedDlss=Choice<string>(dlss);int selectedFrames=Choice<int>(framegen);
                        console.SelectedIndex=0;if(!res.IsEnabled||res.SelectedIndex!=2||res.Items.Count!=3)throw new Exception("Series X resolution restore");
                        res.SelectedIndex=1;p=CapturePreferences();string scaledArgs=p.Arguments("test.exe",binary.Darner);
                        if(p.ConsoleMode!="series-x"||p.Resolution!="1080to1440"||p.Dlss!=selectedDlss||p.FrameCount!=selectedFrames||scaledArgs.Contains("--series-s")||!scaledArgs.Contains("--res 1080to1440")||!Find<TextBlock>("HomeGraphics").Text.Contains("1080P 场景 → 1440P"))throw new Exception("Series X scaled output arguments");
                        hardware=new HardwareProfile{Gpu=new GraphicsAdapter{Name="AMD Radeon RX 7800 XT",Vendor=0x1002,MemoryKnown=true,Dedicated=16*HardwareProfile.GB},Ram=32*HardwareProfile.GB};Defaults();
                        if(CapturePreferences().Dlss!="off"||CapturePreferences().FrameCount!=0||CapturePreferences().ConsoleMode!="series-s"||CapturePreferences().FrameType!="native"||!hardwareStatus.Text.Contains("7800"))throw new Exception("AMD preset");
                        if(binary.HasDarnerOptions){
                            Check(!res.IsEnabled&&!dlss.IsEnabled&&!framegen.IsEnabled&&locks.Visibility==Visibility.Visible&&
                                locks.Text.Contains("改为「AMD FSR 4 / 3.1」")&&locks.Text.Contains("内部渲染 / DLSS：")&&
                                locks.Text.Contains("插帧倍数："),"AMD Series S native mode explains all three disabled fields");
                            var installed=binary;binary=new VictoryBinary();RefreshCapabilityUi();
                            Check(locks.Text.Contains("更新兼容层")&&!locks.Text.Contains("改为「AMD FSR 4 / 3.1」"),"Missing layer explains the update prerequisite");
                            binary=installed;RefreshCapabilityUi();
                            Select(fgType,"fsr4");Select(res,"1440");
                            Check(res.IsEnabled&&Choice<string>(res)=="1440"&&Choice<int>(framegen)==0&&!locks.Text.Contains("输出模式：")&&
                                locks.Text.Contains("当前使用 AMD FSR 超分"),"AMD FSR unlocks 1440P even with frame generation off");
                            Select(fgType,"auto");Select(res,"4k");Select(framegen,2);
                            var amd=CapturePreferences();var amdMenu=amd.MenuValues(true,true,true);
                            Check(amd.FrameType=="auto"&&amd.FrameCount==2&&amdMenu["DARNER_MENU_FG_TYPE"]==null&&amdMenu["DARNER_MENU_S_OUT"]=="4k"&&!dlss.IsEnabled,"AMD Auto selects the native FSR path and allows Series S 4K");
                        }
                        EnableExperimentalFsr();if(CapturePreferences().FrameType!="fsr4"||CapturePreferences().FrameCount!=0||!framegen.IsEnabled||dlss.IsEnabled)throw new Exception("Experimental FSR");
                        framegen.SelectedIndex=5;if(CapturePreferences().FrameCount!=2||!CapturePreferences().Arguments("test.exe").Contains("--dlss off --fg-type fsr4"))throw new Exception("Experimental FSR arguments");
                        Defaults();if(CapturePreferences().FrameType=="fsr4"||CapturePreferences().FrameCount!=0)throw new Exception("Restore safe AMD preset");
                        hardware=HardwareProfile.TestDesktop();Defaults();window.UpdateLayout();
                        if(taskStatus==null||cacheStatus==null||runtime==null)throw new Exception("Runtime controls missing");
                        runtime.Show();
                        var taskView=window.OwnedWindows[0];taskView.UpdateLayout();
                        var taskElement=(FrameworkElement)taskView.Content;
                        if(taskElement.ActualHeight<200||taskElement.ActualWidth<300)throw new Exception("Task view layout");
                        var logBox=FindChild<TextBox>(taskElement,box=>box.AcceptsReturn);
                        logBox.Text=String.Join("\n",new string[100]);taskView.UpdateLayout();
                        Check(CheckSlimScroll(FindChild<ScrollViewer>(logBox,delegate{return true;}),"Task log").IsVisible,"Task log overflows with a slim scrollbar");
                        Snapshot(taskElement,"task-preview.png");taskView.Close();
                        var cacheView=new CacheWindow(window,delegate{return "";},delegate{return binary;},delegate{return false;},delegate{},delegate{},delegate{},delegate{},true);cacheView.Show();cacheView.UpdateLayout();
                        var cacheElement=(FrameworkElement)cacheView.Content;
                        Snapshot(cacheElement,"cache-preview.png");cacheView.Close();
                        var diagnosticView=new DiagnosticWindow(window,delegate{return "";},delegate{return binary;},delegate{return HardwareProfile.Detect();},delegate{return false;},delegate(string cmd){},runtime.GameLogFolders,true,CapturePreferences);diagnosticView.Show();diagnosticView.UpdateLayout();
                        var diagnosticElement=(FrameworkElement)diagnosticView.Content;
                        Snapshot(diagnosticElement,"diagnostic-preview.png");diagnosticView.Close();
                        Defaults();Navigate(4);DisplayPerf(new PerformanceReport{Samples=4,Median=30,Low=12,Average=28,FrameMs=33.3,Stalls=1,Graph=new List<double>{12,30,24,36}});
                        window.UpdateLayout();DrawPerf();window.UpdateLayout();
                        if(Find<TextBlock>("PerfMedian").Text!="30.0 FPS"||Find<Canvas>("PerfGraph").Children.Count==0||!Find<TextBlock>("PerfGraphics").Text.Contains("插帧运行")||!Find<TextBlock>("PerfResources").Text.Contains("显存"))throw new Exception("Performance page");
                        Snapshot((FrameworkElement)window.Content,"performance-preview.png");
                        TestPages(results);
                        Navigate(0);window.UpdateLayout();
                        if(!ModernDialog.Test(window,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dialog-preview.png")))throw new Exception("Dialog cancel default");
                        Check(ModernDialog.TestShare(window,XunleiShareUrl,MagnetShareUri),"Share dialog defaults to Xunlei and expands magnet actions on demand");
                        var element=(FrameworkElement)window.Content;
                        Snapshot(element,"launcher-preview.png");
                        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-test.txt"),String.Join("\n",results.ToArray())+"\nPASS: graphics parameter constraints, AMD/experimental presets, dialog cancellation, all page renders. Window "+element.ActualWidth+"x"+element.ActualHeight,Program.UTF8);
                        InitTray();Check(tray!=null&&tray.Visible,"Final tray");trayExit.PerformClick();
                    }catch(Exception e){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-test.txt"),e.ToString());app.Shutdown(4);}
                }));
            };
        }
        return app.Run(window);
    }
}

#endif
