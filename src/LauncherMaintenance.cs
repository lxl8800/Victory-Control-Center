using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    bool ConfirmBinaryIdentity(string exe){
        var current=VictoryUpdater.Inspect(exe);
        if(!current.CanRun||!current.Matches(binary)){
            RefreshBinary();Error("兼容层文件发生变化，已取消操作，请重新检测并确认。");return false;
        }
        if(updating||Running()){runtime.Refresh();runtime.Show();return false;}
        return true;
    }
    void SetUpdateState(BackgroundWorker worker,string message){
        updateWorker=worker;updating=worker!=null;
        update.Content=updating?"处理中…":"更新兼容层";
        Find<TextBlock>("UpdateProgress").Text=message;RefreshState();
    }
    void CancelCurrentUpdate(){if(updateWorker!=null){updateWorker.CancelAsync();Find<TextBlock>(vccUpdating?"VccUpdateStatus":"UpdateProgress").Text="正在取消，等待当前网络操作返回…";}}
    void CheckReleases(bool history,string retrySource=null){
        if(updating)return;
        try{
            if(Running()){runtime.Refresh();runtime.Show();return;}
            string source=retrySource??VictoryUpdater.LoadSource();
            bool official=source==VictoryUpdater.Repo;
            var w=new BackgroundWorker{WorkerSupportsCancellation=true};
            w.DoWork+=delegate(object sender,DoWorkEventArgs e){
                var releases=history?VictoryUpdater.History(source):new List<VictoryRelease>{VictoryUpdater.Latest(source)};
                if(releases.Count==0)throw new InvalidDataException("这个仓库没有提供带 Darner SHA-256 的正式发布。");
                if(w.CancellationPending){e.Cancel=true;return;}
                e.Result=releases;
            };
            w.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
                SetUpdateState(null,e.Cancelled?"查询已取消":e.Error!=null?"查询失败":"版本查询完成");
                if(e.Cancelled)return;
                try{
                    if(e.Error!=null){
                        var networkError=e.Error as WebException;
                        var response=networkError==null?null:networkError.Response as HttpWebResponse;
                        bool notFound=response!=null&&response.StatusCode==HttpStatusCode.NotFound;
                        string next=ModernDialog.RetryReleaseSource(window,e.Error.Message,source,notFound,()=>OpenProjectPage(VictoryUpdater.Releases));
                        if(next!=null)CheckReleases(history,next);
                        return;
                    }
                    var list=(List<VictoryRelease>)e.Result;
                    if(retrySource!=null&&source!=VictoryUpdater.LoadSource()){
                        try{VictoryUpdater.SaveSource(source);}
                        catch(Exception ex){ModernDialog.Show(window,"查询成功，但无法保存地址："+ex.Message,"兼容层发布源",MessageBoxButton.OK,MessageBoxImage.Warning);}
                    }
                    var local=VictoryUpdater.Inspect(Program.Exe);
                    if(official)foreach(var r in list)if(local.Usable&&VictoryUpdater.EqualHash(local.Hash,r.Hash)){VictoryUpdater.Remember(r);break;}
                    RefreshBinary();
                    if(!history&&list.Count==1&&binary.CanRun&&VictoryUpdater.EqualHash(binary.Hash,list[0].Hash)){
                        string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
                        if(official&&binary.Darner&&Program.NeedsDarnerMigration(cwd)){
                            if(!PrepareLayer(cwd))return;
                            Find<TextBlock>("UpdateProgress").Text="已完成 Darner 数据迁移";
                        }
                        ModernDialog.Show(window,"当前已是最新正式版："+list[0].Tag,"版本检查");return;
                    }
                    var release=ReleasePicker.Choose(window,list,binary);
                    if(release!=null){
                        if(!official&&ModernDialog.Show(window,"此 Darner 版本来自你手动指定的仓库：\n"+source+"\n\n安装后程序可能会运行该 EXE 来迁移设置。确认信任此来源并继续？","确认兼容层来源",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
                        InstallRelease(release);
                    }
                }catch(Exception ex){Error(ex.Message);}
            };
            SetUpdateState(w,"正在查询 Darner 正式发布："+source);w.RunWorkerAsync();
        }catch(Exception e){SetUpdateState(null,"查询失败");Error(e.Message);}
    }
    void InstallRelease(VictoryRelease release){
        if(!release.CanDownload){Error("此版本仅提供手动下载，请查看 Darner 官方发布页。");return;}
        if(updating||Running()){runtime.Refresh();runtime.Show();return;}
        string destination=Program.Exe;
        string current=VictoryUpdater.Inspect(destination).Hash;
        string cwd=CacheLocation.WorkingDirectory(game.Text.Trim());
        var w=new BackgroundWorker{WorkerReportsProgress=true,WorkerSupportsCancellation=true};
        w.DoWork+=delegate(object sender,DoWorkEventArgs e){
            string temp=destination+"."+Guid.NewGuid().ToString("N")+".download";
            var watch=Stopwatch.StartNew();
            try{
                VictoryUpdater.DownloadVerified(release,temp,delegate(long done,long size){
                    w.ReportProgress((int)(done*100/size),String.Format("{0:0.0}/{1:0.0} MiB · 平均 {2:0.0} MiB/s",done/1048576.0,size/1048576.0,done/1048576.0/Math.Max(0.1,watch.Elapsed.TotalSeconds)));
                },delegate{return w.CancellationPending;});
                if(w.CancellationPending){e.Cancel=true;return;}
                if(Running())throw new InvalidOperationException("检测到兼容层任务正在运行，未替换文件。");
                var local=VictoryUpdater.Inspect(destination);
                if(!RuntimeManager.SamePath(destination,Program.Exe)||!String.Equals(current,local.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("下载期间兼容层已被其他程序修改，取消替换。");
                VictoryUpdater.Remember(release);
                if(w.CancellationPending){e.Cancel=true;return;}
                VictoryUpdater.InstallDarner(temp,destination,Program.DarnerExe,VictoryUpdater.RollbackPath);
                try{Program.MigrateDarnerData(Program.DarnerExe,cwd);}
                catch(Exception ex){e.Result=ex.Message;return;}
            }catch(OperationCanceledException){e.Cancel=true;}
            finally{if(File.Exists(temp))File.Delete(temp);}
        };
        w.ProgressChanged+=delegate(object sender,ProgressChangedEventArgs e){
            if(updateWorker!=w||w.CancellationPending)return;
            update.Content="下载 "+e.ProgressPercentage+"%";
            Find<TextBlock>("UpdateProgress").Text=release.Tag+" · "+e.ProgressPercentage+"% · "+e.UserState;
        };
        w.RunWorkerCompleted+=delegate(object sender,RunWorkerCompletedEventArgs e){
            if(e.Cancelled){SetUpdateState(null,"已取消，未替换兼容层");RefreshBinary();return;}
            if(e.Error!=null){SetUpdateState(null,"安装失败");RefreshBinary();Error("下载或安装失败："+e.Error.Message);return;}
            string migrationError=(string)e.Result;
            SetUpdateState(null,migrationError==null?"安装完成":"新版已安装，数据迁移待完成");
            RefreshBinary();
            if(migrationError!=null){
                Error("Darner "+release.Tag+" 已安装，旧数据迁移未完成。\n"+migrationError+"\n解决问题后可点击「更新兼容层」重试迁移。");
                return;
            }
            ModernDialog.Show(window,"已安装 Darner "+release.Tag+"\n本地文件：darner.exe\n已校验 SHA-256。原有可执行文件有效时会留存一份备份。"+
                (VictoryUpdater.EqualHash(release.Hash,DarnerOptions.SettingsV3Hash)?"\n\n"+DarnerOptions.SettingsV3Notice:""),"兼容层更新");
        };
        SetUpdateState(w,"正在下载 "+release.Tag+"；取消会在原子替换之前尽力生效。");w.RunWorkerAsync();
    }
    void RollbackVersion(){
        try{
            if(updating||Running()){runtime.Refresh();runtime.Show();return;}
            var prior=VictoryUpdater.Inspect(VictoryUpdater.RollbackPath);
            if(!prior.Usable){Error("未找到有效的回退版本。");return;}
            if(!prior.CanRun){Error("回退文件未匹配已验证或已确认的哈希。请从版本列表重新下载可信版本。");return;}
            if(ModernDialog.Show(window,"将使用上一份本地版本："+(prior.Verified?prior.Tag:"已确认手动版本")+"\nSHA-256: "+prior.Hash+"\n\n当前版本如有效将保留为下一次回退项。不会清理缓存。","回退兼容层",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(Running()||updating){Error("当前有运行任务，已取消。");return;}
            VictoryUpdater.RestorePrevious(Program.Exe,VictoryUpdater.RollbackPath,prior.Hash);
            RefreshBinary();ModernDialog.Show(window,"已回退。参数能力将重新检测，现有画质与缓存保留。","版本回退");
        }catch(Exception e){Error(e.Message);}
    }
    void WriteExportedSettings(string path){
        var p=CapturePreferences();p.CacheDirectory="";p.Validate();File.WriteAllText(path,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(p),Program.UTF8);
    }
    void ApplyImportedSettings(LauncherPreferences p){
        p.Validate();var previous=CapturePreferences();
        try{ApplyAndRefresh(p);SavePreferences();}catch{ApplyAndRefresh(previous);throw;}
    }
    void ExportSettings(){
        try{
            var f=new Microsoft.Win32.SaveFileDialog{Filter="启动器配置|*.json",FileName="vcc-settings.json"};
            if(f.ShowDialog(window)!=true)return;
            if(String.Equals(Path.GetFullPath(f.FileName),Path.GetFullPath(LauncherPreferences.PathName),StringComparison.OrdinalIgnoreCase)){Error("请选择与当前配置不同的导出文件。");return;}
            WriteExportedSettings(f.FileName);
            ModernDialog.Show(window,"已导出画质、路径及启动选项。文件可能包含本机游戏目录，请勿未经检查公开上传。","导出配置");
        }catch(Exception e){Error(e.Message);}
    }
    void ImportSettings(){
        try{
            if(updating||Running()){Error("请先退出运行任务。");return;}
            if(preferencesLocked){Error("当前配置保护已启用，请先检查原文件并重启。");return;}
            var f=new Microsoft.Win32.OpenFileDialog{Filter="启动器配置|*.json"};
            if(f.ShowDialog(window)!=true)return;
            var p=LauncherPreferences.Load(f.FileName);if(p==null)throw new InvalidDataException("配置文件不存在。");
            if(ModernDialog.Show(window,"导入会替换当前游戏路径与画质选项，原有效配置会保留一份备份。\n游戏目录："+p.GameDirectory+"\n是否导入？","导入配置",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            if(updating||Running())return;
            ApplyImportedSettings(p);
            ModernDialog.Show(window,"配置已导入。请核对游戏路径与本机硬件；启动前仍会验证参数。","导入配置");
        }catch(Exception e){Error(e.Message);}
    }
}
