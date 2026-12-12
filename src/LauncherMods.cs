using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    BackgroundWorker ghstDownload;
    string ModRoot{get{return testMode?Program.TestState:AppDomain.CurrentDomain.BaseDirectory;}}
    string GhstLayerName{get{return UsesLarp?"Larp":"Darner";}}
    string GhstDestination{get{return UsesLarp?GhstMod.LarpInstalledDll(LarpLayer.Root):
        GhstMod.InstalledDll(CacheLocation.WorkingDirectory(game.Text.Trim()));}}

    string GhstAlternateConflict(){
        return UsesLarp?GhstMod.LarpModConflict(LarpLayer.Root,
            testMode?ModRoot:Environment.GetEnvironmentVariable("LOCALAPPDATA")):"";
    }

    void InitMods(){
        On("OpenModLibrary",delegate{OpenModFolder(GhstMod.Library(ModRoot));});
        On("OpenGhstManualFolder",delegate{OpenModFolder(GhstMod.ManualFolder(ModRoot));});
        On("RefreshMods",RefreshMods);
        On("DownloadGhst",DownloadGhst);
        On("InstallGhst",InstallGhst);
        var release=Find<Button>("GhstReleases");
        On("GhstReleases",delegate{OpenProjectPage((string)release.Tag);});
        Find<CheckBox>("GhstMoney").Click+=ToggleGhstMoney;
        SetGhstVersion("");
        Find<TextBlock>("ModLibraryPath").Text=GhstMod.Library(ModRoot);
        Find<TextBlock>("GhstManualHelp").Text="把解压后的 "+GhstMod.Dll+
            " 放到下方模组库。v0.5.2 汉化版请把 "+GhstMod.PreviewArchive+
            " 一起放入，再点「刷新状态」和安装。";
        Find<TextBox>("GhstManualPath").Text=GhstMod.ManualFolder(ModRoot);
    }

    void RefreshMods(){
        if(ghstDownload!=null)return;
        var status=Find<TextBlock>("GhstStatus");
        var download=Find<Button>("DownloadGhst");
        var install=Find<Button>("InstallGhst");
        var location=Find<TextBlock>("GhstLoadPath");
        string layer=GhstLayerName;
        download.IsEnabled=false;
        install.IsEnabled=false;
        install.Content="安装到 "+layer;
        location.Text="";
        RefreshGhstMoney("");
        try{
            string cached=GhstMod.CachedDll(ModRoot);
            string libraryHash=GhstMod.TrustedHash(cached);
            SetGhstVersion(libraryHash);
            bool downloaded=cached!="";
            bool cachedFile=File.Exists(GhstMod.DownloadPath(ModRoot));
            download.IsEnabled=!downloaded&&!cachedFile;
            status.Text=downloaded?"模组库文件已校验，可离线安装。":
                cachedFile||File.Exists(GhstMod.ManualDll(ModRoot))||File.Exists(GhstMod.LocalDll(ModRoot))||
                    File.Exists(GhstMod.VehicleDll(ModRoot))||File.Exists(GhstMod.LatestVehicleDll(ModRoot))||
                    File.Exists(GhstMod.PreviewDll(ModRoot))?
                    "模组库中的 DLL 未通过校验，请换成受支持的版本。":"尚未下载";
            string destination=GhstDestination;
            location.Text=layer+" 加载目录  "+Path.GetDirectoryName(destination);
            string alternate=GhstAlternateConflict();
            if(alternate!=""){
                status.Text+="\n"+alternate;
                return;
            }
            string installed=GhstMod.InstalledHash(destination),problem;
            string english=GhstMod.EnglishReplacement(destination,out problem);
            if(GhstMod.HasPreviews(installed))SetGhstVersion(installed);
            bool current=GhstMod.IsCurrent(installed);
            bool hasUpdate=current&&GhstMod.HasUpdate(installed,cached);
            if(current)RefreshGhstMoney(destination);
            install.Content=GhstInstallAction(layer,current&&!hasUpdate,english,installed);
            if(current){
                status.Text="已安装 GHST "+GhstMod.VersionLabel(installed)+"。通过 "+layer+" 进游戏后按 F4。";
                if(!UsesLarp&&binary.UsesDarnerSettingsV3){
                    string notice;
                    GhstMod.DarnerLaunchArgument(destination,out notice);
                    if(notice!="")status.Text+="\n"+notice;
                }
                if(hasUpdate)status.Text+="\n可更新到 GHST "+GhstMod.VersionLabel(libraryHash)+"。";
                install.IsEnabled=!hasUpdate||problem=="";
            }
            else if(installed==""&&File.Exists(destination))status.Text+="\n加载目录已有未经校验的 GHST 中文版。";
            else{
                if(english!=""){
                    status.Text+="\n已检测到英文版。替换时会保留一份停用备份。";
                }else if(installed!=""){
                    status.Text+="\n可更新到 "+GhstMod.VersionLabel(libraryHash)+"。";
                }
                install.IsEnabled=problem==""&&(downloaded||english!=""||installed!="");
            }
            if(problem!="")status.Text+="\n"+problem;
        }catch(Exception e){status.Text=e.Message;install.IsEnabled=false;}
    }

    void SetGhstVersion(string hash){
        Find<TextBlock>("GhstVersion").Text=GhstMod.VersionLabel(hash);
        var release=Find<Button>("GhstReleases");
        bool withPreviews=GhstMod.HasPreviews(hash);
        release.Content=withPreviews?"上游发布页":"中文版发布页";
        release.Tag=withPreviews?GhstMod.PreviewReleasePage:GhstMod.ReleasePage;
    }

    void RefreshGhstMoney(string destination){
        var toggle=Find<CheckBox>("GhstMoney");
        var detail=Find<TextBlock>("GhstMoneyDetail");
        toggle.IsChecked=false;
        toggle.IsEnabled=false;
        detail.Text="在 "+GhstLayerName+" 安装 GHST 中文版后可设置。";
        if(destination=="")return;
        try{
            toggle.IsChecked=GhstMod.MoneyEnabled(destination);
            toggle.IsEnabled=ghstDownload==null;
            detail.Text="仅用于故事模式。退出游戏后更改，重新进入后按 F4 → 玩家 → 金钱。";
        }catch(Exception e){detail.Text="无法读取 GHST 配置："+e.Message;}
    }

    void ToggleGhstMoney(object sender,RoutedEventArgs e){
        bool enabled=((CheckBox)sender).IsChecked==true;
        try{
            bool larp=UsesLarp;
            string dll=GhstDestination;
            CheckGhstTarget(larp,dll);
            if(!GhstMod.Matches(dll))throw new InvalidOperationException("请先安装并校验 GHST 中文版。");
            if(enabled&&ModernDialog.Show(window,"开启后，游戏内金钱功能可以改变故事模式的存档余额，也会解锁直接改写现金的选项。",
                "启用金钱功能",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            CheckGhstTarget(larp,dll);
            if(!GhstMod.Matches(dll))
                throw new InvalidOperationException("模组或运行状态已变化，请刷新后重试。");
            GhstMod.SetMoneyEnabled(dll,enabled);
        }catch(Exception ex){Error(ex.Message);}
        finally{RefreshMods();}
    }

    static string GhstInstallAction(string layer,bool uninstall,string english,string installed){
        if(uninstall)return "取消安装";
        if(english!="")return "替换为中文版";
        return installed!=""?"更新中文版":"安装到 "+layer;
    }

    void CheckGhstTarget(bool larp,string destination){
        if(updating||Running()||ghstDownload!=null)
            throw new InvalidOperationException("请等下载完成，并退出游戏及兼容层任务后再操作。");
        if(larp!=UsesLarp||!RuntimeManager.SamePath(destination,GhstDestination))
            throw new InvalidOperationException("所选兼容层或加载目录已变化，请重新确认。");
        string conflict=GhstAlternateConflict();
        if(conflict!="")throw new IOException(conflict);
    }

    void CheckGhstInstallLayer(bool larp){
        if(!larp){
            if(!binary.Darner||!binary.CanRun)throw new InvalidOperationException("请先安装或确认可信的 Darner。");
            return;
        }
        string version,hash;
        string problem=LarpLayer.Inspect(out version,out hash);
        if(problem!="")throw new InvalidOperationException(problem);
        if(version==""&&!VictoryUpdater.EqualHash(hash,confirmedLarpHash))
            throw new InvalidOperationException("请先安装受支持的 Larp，或从首页启动时确认这个手动版本。");
    }

    void OpenModFolder(string path){
        try{
            Directory.CreateDirectory(path);
            Process.Start("explorer.exe",Program.Quote(path));
        }catch(Exception e){Error(e.Message);}
    }

    void DownloadGhst(){DownloadGhst(null);}

    void DownloadGhst(Action<string> install){
        if(ghstDownload!=null)return;
        var worker=new BackgroundWorker{WorkerReportsProgress=true};
        ghstDownload=worker;
        string destination=GhstMod.DownloadPath(ModRoot);
        Find<Button>("DownloadGhst").IsEnabled=false;
        Find<Button>("InstallGhst").IsEnabled=false;
        Find<CheckBox>("GhstMoney").IsEnabled=false;
        var status=Find<TextBlock>("GhstStatus");
        status.Text="正在从 GitHub 下载 GHST 简体中文版…";
        worker.DoWork+=delegate{GhstMod.Download(destination,delegate(long n,long total){worker.ReportProgress((int)(n*100/total));});};
        worker.ProgressChanged+=delegate(object sender,ProgressChangedEventArgs e){status.Text="正在下载 GHST · "+e.ProgressPercentage+"%";};
        worker.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
            ghstDownload=null;
            RefreshMods();
            if(e.Error!=null)status.Text="下载失败："+e.Error.Message;
            else if(install!=null)install(destination);
        };
        worker.RunWorkerAsync();
    }

    void InstallGhst(){
        if(ghstDownload!=null)return;
        try{
            bool larp=UsesLarp;
            string layer=GhstLayerName;
            string destination=GhstDestination;
            CheckGhstTarget(larp,destination);
            string installed=GhstMod.InstalledHash(destination),english="",problem;
            string cached=GhstMod.CachedDll(ModRoot);
            bool uninstall=GhstMod.IsCurrent(installed)&&!GhstMod.HasUpdate(installed,cached);
            if(!uninstall){
                CheckGhstInstallLayer(larp);
                english=GhstMod.EnglishReplacement(destination,out problem);
                if(problem!="")throw new IOException(problem);
            }
            string action=GhstInstallAction(layer,uninstall,english,installed);
            string prompt=uninstall?layer+" 下次启动时将跳过该插件。":
                "安装 GHST "+GhstMod.VersionLabel(GhstMod.TrustedHash(cached))+" 后，进游戏按 F4 打开。";
            if(english!="")prompt+="\n旧英文 DLL 会停用并保留备份。";
            if(!uninstall&&installed!="")prompt+="\n旧中文 DLL 会保留一份回退文件。";
            if(ModernDialog.Show(window,action+"？\n"+prompt+"\n\n"+destination,action,
                MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            Action<string> apply=delegate(string source){
                try{
                    CheckGhstTarget(larp,destination);
                    if(uninstall)GhstMod.Uninstall(destination);
                    else{
                        CheckGhstInstallLayer(larp);
                        GhstMod.Install(source,destination,english,installed);
                    }
                    RefreshMods();
                    if(uninstall)Find<TextBlock>("GhstStatus").Text="已取消安装。"+layer+" 下次启动时将跳过 GHST。";
                }catch(Exception e){RefreshMods();Error(e.Message);}
            };
            if(uninstall||cached!="")apply(cached);
            else DownloadGhst(apply);
        }catch(Exception e){Error(e.Message);}
    }
}
