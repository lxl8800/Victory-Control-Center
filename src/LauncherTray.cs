using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

sealed partial class LauncherWindow {
    Forms.NotifyIcon tray;
    Forms.ContextMenuStrip trayMenu;
    Forms.ToolStripMenuItem trayOpen,trayExit;
    System.Drawing.Icon trayIcon;
    bool exitAllowed,exitPending,hideQueued,firstTrayHide=true;
#if VCC_PAGE_TESTS
    Func<string,bool> testConfirmTrayExit;
    Action testTrayExitReady;
#endif
    void InitTray(){
        if(tray!=null)return;
        try{
            trayIcon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            if(trayIcon==null)throw new InvalidOperationException("无法读取程序图标。");
            trayMenu=new Forms.ContextMenuStrip();
            trayOpen=new Forms.ToolStripMenuItem("打开控制中心");
            trayExit=new Forms.ToolStripMenuItem("退出");
            trayMenu.Items.Add(trayOpen);trayMenu.Items.Add(new Forms.ToolStripSeparator());trayMenu.Items.Add(trayExit);
            trayOpen.Click+=delegate{window.Dispatcher.BeginInvoke(new Action(RestoreFromTray));};
            trayExit.Click+=delegate{window.Dispatcher.BeginInvoke(new Action(RequestTrayExit));};
            tray=new Forms.NotifyIcon{Icon=trayIcon,Text="Victory Control Center",ContextMenuStrip=trayMenu,Visible=true};
            tray.MouseDoubleClick+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left)window.Dispatcher.BeginInvoke(new Action(RestoreFromTray));};
        }catch(Exception e){DisposeTray();Error("无法创建系统托盘图标，关闭窗口将改为确认退出。\n"+e.Message);}
    }
    void DisposeTray(){
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(trayMenu!=null){trayMenu.Dispose();trayMenu=null;}
        if(trayIcon!=null){trayIcon.Dispose();trayIcon=null;}
    }
    void OnMainClosing(object sender,CancelEventArgs e){
        if(exitAllowed||(testMode&&tray==null)){
            if(!testMode){saveTimer.Stop();SavePreferencesQuietly();}
            runtime.StopTimer();return;
        }
        e.Cancel=true;
        if(exitPending||hideQueued)return;
        hideQueued=true;
        window.Dispatcher.BeginInvoke(new Action(delegate{
            hideQueued=false;
            if(exitPending||exitAllowed)return;
            if(tray==null)RequestTrayExit();else HideToTray();
        }));
    }
    void HideToTray(){
        if(tray==null||exitPending)return;
        if(!testMode){saveTimer.Stop();SavePreferencesQuietly();}
        var children=new List<Window>();foreach(Window child in window.OwnedWindows)if(child.IsVisible)children.Add(child);
        foreach(var child in children)child.Hide();
        window.Hide();
        if(firstTrayHide){firstTrayHide=false;if(!testMode)try{tray.ShowBalloonTip(2500,"Victory Control Center","程序仍在托盘运行，双击图标打开，右键退出。",Forms.ToolTipIcon.Info);}catch{}}
    }
    void RestoreFromTray(){
        if(exitPending||exitAllowed)return;
        if(!window.IsVisible)window.Show();
        if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
        window.Activate();
    }
    void SetExitPending(bool value){
        exitPending=value;window.IsEnabled=!value;
        if(trayOpen!=null)trayOpen.Enabled=!value;
        if(trayExit!=null)trayExit.Enabled=!value;
    }
    bool ConfirmExit(string text){
#if VCC_PAGE_TESTS
        if(testMode&&testConfirmTrayExit!=null)return testConfirmTrayExit(text);
#endif
        return ModernDialog.Show(window,text,"退出 Victory Control Center",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    void RequestTrayExit(){
        if(exitPending||exitAllowed)return;
        if(cacheWindow!=null&&cacheWindow.Copying){Error("正在复制缓存，请等待完成或取消复制后再退出。");return;}
        if(updating){Error("正在更新程序或兼容层。请先完成更新或取消下载，再退出。");return;}
        if(runtime.Stopping){Error("正在结束任务，请稍后再退出。");return;}
        try{
            var targets=runtime.ExitTargets(GameFile());
            if(targets.Count==0&&!runtime.OwnActive){CompleteTrayExit();return;}
            var lines=new List<string>();foreach(var t in targets)lines.Add(t.ToString());
            string text="游戏或兼容层任务正在运行。退出控制中心也将结束以下任务及其子进程，未保存的游戏进度可能丢失。\n\n"+String.Join("\n",lines.ToArray())+"\n\n将尝试正常关闭，必要时强制结束。是否继续退出？";
            // Prevent repeated tray actions during the modal confirmation.
            exitPending=true;if(trayExit!=null)trayExit.Enabled=false;if(trayOpen!=null)trayOpen.Enabled=false;
            bool confirmed=false;
            try{confirmed=ConfirmExit(text);}finally{SetExitPending(false);}
            if(!confirmed)return;
            if(updating||runtime.Stopping){Error("任务状态已变化，请重新确认退出。");return;}
            SetExitPending(true);
            runtime.StopForExit(targets,delegate(Exception error){
                if(error!=null){ExitFailed(error.Message);return;}
                WaitForExitTasks();
            });
        }catch(Exception e){ExitFailed(e.Message);}
    }
    void WaitForExitTasks(){
        var clock=Stopwatch.StartNew();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        timer.Tick+=delegate{
            try{
                if(runtime.OwnActive&&clock.ElapsedMilliseconds<12000)return;
                timer.Stop();
                if(runtime.OwnActive||runtime.ExitTargets(GameFile()).Count>0){ExitFailed("仍有相关任务未退出或出现新的任务。已保留启动器，请查看运行任务后重试。");return;}
                CompleteTrayExit();
            }catch(Exception e){timer.Stop();ExitFailed(e.Message);}
        };
        timer.Start();
    }
    void ExitFailed(string reason){SetExitPending(false);RestoreFromTray();Error("未能安全退出："+reason);}
    void CompleteTrayExit(){
#if VCC_PAGE_TESTS
        if(testMode&&testTrayExitReady!=null){SetExitPending(false);testTrayExitReady();return;}
#endif
        exitAllowed=true;
        if(!testMode){saveTimer.Stop();SavePreferencesQuietly();}
        runtime.StopTimer();DisposeTray();
        if(Application.Current!=null)Application.Current.Shutdown();else window.Close();
    }
}
