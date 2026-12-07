using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    BackgroundWorker ghstDownload;
    string ModRoot{get{return testMode?Program.TestState:AppDomain.CurrentDomain.BaseDirectory;}}
    string GhstDestination{get{return GhstMod.InstalledDll(CacheLocation.WorkingDirectory(game.Text.Trim()));}}

    void InitMods(){
        On("OpenModLibrary",delegate{OpenModFolder(GhstMod.Library(ModRoot));});
        On("OpenGhstManualFolder",delegate{OpenModFolder(GhstMod.ManualFolder(ModRoot));});
        On("RefreshMods",RefreshMods);
        On("DownloadGhst",DownloadGhst);
        On("InstallGhst",InstallGhst);
        On("GhstReleases",delegate{OpenProjectPage(GhstMod.ReleasePage);});
        Find<TextBlock>("GhstVersion").Text=GhstMod.Version;
        Find<TextBlock>("ModLibraryPath").Text=GhstMod.Library(ModRoot);
        Find<TextBlock>("GhstManualHelp").Text="从网盘下载后，如是压缩包，先解压。将 "+GhstMod.Dll+
            " 放到下面的目录，再点「刷新状态」和「安装到 Darner」。";
        Find<TextBox>("GhstManualPath").Text=GhstMod.ManualFolder(ModRoot);
    }

    void RefreshMods(){
        if(ghstDownload!=null)return;
        var status=Find<TextBlock>("GhstStatus");
        var download=Find<Button>("DownloadGhst");
        var install=Find<Button>("InstallGhst");
        var location=Find<TextBlock>("DarnerModPath");
        download.IsEnabled=false;
        install.IsEnabled=false;
        install.Content="安装到 Darner";
        location.Text="";
        try{
            bool downloaded=GhstMod.CachedDll(ModRoot)!="";
            bool cachedFile=File.Exists(GhstMod.DownloadPath(ModRoot));
            download.IsEnabled=!downloaded&&!cachedFile;
            status.Text=downloaded?"模组库文件已校验，可离线安装。":
                cachedFile||File.Exists(GhstMod.ManualDll(ModRoot))?"模组库中的 DLL 与 "+GhstMod.Version+" 发布版不符，请换成对应版本。":"尚未下载";
            if(UsesLarp){
                location.Text="当前选中 Larp。请在游戏主页切换到 Darner 后安装。";
                return;
            }
            string destination=GhstDestination;
            location.Text="Darner 加载目录： "+Path.GetDirectoryName(destination);
            string installed=GhstMod.InstalledHash(destination),problem;
            string english=GhstMod.EnglishReplacement(destination,out problem);
            bool current=GhstMod.IsCurrent(installed);
            install.Content=GhstInstallAction(current,english,installed);
            if(current){
                status.Text="已安装 GHST "+GhstMod.Version+"。通过 Darner 进游戏后按 F4。";
                install.IsEnabled=true;
            }
            else if(installed==""&&File.Exists(destination))status.Text+="。Darner 目录已有未经校验的 GHST 中文版。";
            else{
                if(english!=""){
                    status.Text+="\n已检测到英文版。替换时会保留一份停用备份。";
                }else if(installed!=""){
                    status.Text+="\n可更新到 "+GhstMod.Version+"。";
                }
                install.IsEnabled=problem==""&&(downloaded||english!=""||installed!="");
            }
            if(problem!="")status.Text+="\n"+problem;
        }catch(Exception e){status.Text=e.Message;install.IsEnabled=false;}
    }

    static string GhstInstallAction(bool uninstall,string english,string installed){
        if(uninstall)return "取消安装";
        if(english!="")return "替换为中文版";
        return installed!=""?"更新中文版":"安装到 Darner";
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
        if(UsesLarp||ghstDownload!=null)return;
        try{
            if(updating||Running())throw new InvalidOperationException("请先退出游戏及兼容层任务。");
            string destination=GhstDestination;
            string installed=GhstMod.InstalledHash(destination),english="",problem;
            bool uninstall=GhstMod.IsCurrent(installed);
            if(!uninstall){
                if(!binary.Darner||!binary.CanRun)throw new InvalidOperationException("请先安装或确认可信的 Darner。");
                english=GhstMod.EnglishReplacement(destination,out problem);
                if(problem!="")throw new IOException(problem);
            }
            string action=GhstInstallAction(uninstall,english,installed);
            string prompt=uninstall?"Darner 下次启动时将跳过该插件。":
                "安装 GHST "+GhstMod.Version+" 后，进游戏按 F4 打开。";
            if(english!="")prompt+="\n旧英文 DLL 会停用并保留备份。";
            if(!uninstall&&installed!="")prompt+="\n旧中文 DLL 会保留一份回退文件。";
            if(ModernDialog.Show(window,action+"？\n"+prompt+"\n\n"+destination,action,
                MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
            Action<string> apply=delegate(string source){
                try{
                    if(updating||Running()||UsesLarp||!RuntimeManager.SamePath(destination,GhstDestination))
                        throw new InvalidOperationException("检测到运行任务或加载目录变化，请重新确认。");
                    if(uninstall)GhstMod.Uninstall(destination);
                    else GhstMod.Install(source,destination,english,installed);
                    RefreshMods();
                    if(uninstall)Find<TextBlock>("GhstStatus").Text="已取消安装。Darner 下次启动时将跳过 GHST。";
                }catch(Exception e){RefreshMods();Error(e.Message);}
            };
            string cached=uninstall?"":GhstMod.CachedDll(ModRoot);
            if(uninstall||cached!="")apply(cached);
            else DownloadGhst(apply);
        }catch(Exception e){Error(e.Message);}
    }
}
