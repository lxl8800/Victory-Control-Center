using System;
using System.IO;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    bool vccUpdating;
#if VCC_PAGE_TESTS
    string testProjectUrl;
#endif
    void OpenProjectPage(string url){
#if VCC_PAGE_TESTS
        if(testMode){testProjectUrl=url;return;}
#endif
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception e){Error("无法打开项目网页："+e.Message);}
    }
    string VccVersionText{get{return "当前 VCC 版本：v"+VccUpdater.CurrentVersion;}}
    void InitVccUpdate(){
        Find<TextBox>("VccRepo").Text=testMode?VccUpdater.ProjectRepo:VccUpdater.LoadRepo();
        Find<TextBlock>("VccVersion").Text=VccVersionText;
        string result=testMode?"":VccUpdater.LastResult();
        if(result!="")Find<TextBlock>("VccUpdateStatus").Text=result;
        if(!testMode)VccUpdater.Cleanup();
        On("UpdateVcc",CheckVccUpdate);
        On("ProjectUpdates",delegate{OpenProjectPage(VccUpdater.ProjectUrl(true));});
        On("ViewProject",delegate{OpenProjectPage(VccUpdater.ProjectUrl(false));});
        On("VccReleases",delegate{try{OpenProjectPage("https://github.com/"+VccUpdater.NormalizeRepo(Find<TextBox>("VccRepo").Text)+"/releases");}catch(Exception e){Error(e.Message);}});
    }
    void VccState(BackgroundWorker worker,string message){
        vccUpdating=worker!=null;SetUpdateState(worker,vccUpdating?"VCC 程序更新进行中；兼容层未更新。":"兼容层未更新。");
        Find<TextBlock>("VccUpdateStatus").Text=message;
        Find<Button>("UpdateVcc").Content=vccUpdating?"处理中…":"检查并更新 VCC";
    }
    void CheckVccUpdate(){
        if(updating||Running()){Error("请先退出游戏和兼容层任务，再更新 VCC 程序。");return;}
        try{
            string repo=VccUpdater.NormalizeRepo(Find<TextBox>("VccRepo").Text);
            if(!testMode)VccUpdater.SaveRepo(repo);
            Find<TextBox>("VccRepo").Text=repo;
            var w=new BackgroundWorker{WorkerSupportsCancellation=true};
            w.DoWork+=delegate(object s,DoWorkEventArgs e){var r=VccUpdater.Latest(repo);if(w.CancellationPending)e.Cancel=true;else e.Result=r;};
            w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){
                VccState(null,e.Cancelled?"查询已取消":e.Error!=null?"查询失败："+e.Error.Message:"查询完成");
                if(e.Cancelled)return;if(e.Error!=null){Error(e.Error.Message);return;}
                try{
                    var r=(VictoryRelease)e.Result;
                    if(!VccUpdater.Newer(r)){Find<TextBlock>("VccUpdateStatus").Text="当前已是最新版本或高于发布版（"+r.Tag+"）。";ModernDialog.Show(window,Find<TextBlock>("VccUpdateStatus").Text,"VCC 版本检查");return;}
                    if(ModernDialog.Show(window,"发现 VCC 新版 "+r.Tag+"\n仓库：https://github.com/"+repo+"\n仅更新 "+VccUpdater.Asset+"，保留设置、victory.exe、DLSS/FSR 和缓存。\nSHA-256: "+r.Hash+"\n\n下载安装并自动重启？","更新 VCC 程序",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)==MessageBoxResult.Yes)DownloadVcc(r);
                }catch(Exception ex){Error(ex.Message);}
            };
            VccState(w,"正在查询 VCC GitHub Releases…");w.RunWorkerAsync();
        }catch(Exception e){Error(e.Message);}
    }
    void DownloadVcc(VictoryRelease release){
        if(updating||Running()){Error("有任务运行，取消程序更新。");return;}
        var w=new BackgroundWorker{WorkerSupportsCancellation=true,WorkerReportsProgress=true};
        string folder=null;
        w.DoWork+=delegate(object s,DoWorkEventArgs e){
            try{folder=VccUpdater.Stage(release,delegate(long n,long size){w.ReportProgress((int)(n*100/size));},delegate{return w.CancellationPending;});if(w.CancellationPending)e.Cancel=true;}
            catch(OperationCanceledException){e.Cancel=true;}
        };
        w.ProgressChanged+=delegate(object s,ProgressChangedEventArgs e){if(updateWorker==w&&!w.CancellationPending)Find<TextBlock>("VccUpdateStatus").Text="正在下载 "+release.Tag+" · "+e.ProgressPercentage+"%";};
        w.RunWorkerCompleted+=delegate(object s,RunWorkerCompletedEventArgs e){
            VccState(null,e.Cancelled?"下载已取消":e.Error!=null?"下载失败："+e.Error.Message:"下载校验完成");
            if(e.Cancelled||e.Error!=null){DeleteVccStage(folder);if(e.Error!=null)Error(e.Error.Message);return;}
            try{
                if(Running()||runtime.Stopping)throw new InvalidOperationException("检测到运行任务，未替换程序。");
                saveTimer.Stop();SavePreferences();
                VccUpdater.StartInstaller(folder,release);
                CompleteTrayExit();
            }catch(Exception ex){DeleteVccStage(folder);Error(ex.Message);}
        };
        VccState(w,"正在下载独立 VCC EXE…");w.RunWorkerAsync();
    }
    static void DeleteVccStage(string folder){if(!String.IsNullOrEmpty(folder))try{Directory.Delete(folder,true);}catch{}}
}
