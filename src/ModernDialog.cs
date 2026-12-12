using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;

static class ModernDialog {
    static Style buttonStyle;
    static Style ButtonStyle(){
        if(buttonStyle!=null)return buttonStyle;
        return buttonStyle=(Style)XamlReader.Parse(@"<Style xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button""><Setter Property=""Cursor"" Value=""Hand""/><Setter Property=""Padding"" Value=""18,10""/><Setter Property=""FontSize"" Value=""13""/><Setter Property=""MinWidth"" Value=""96""/><Setter Property=""Template""><Setter.Value><ControlTemplate TargetType=""Button""><Border x:Name=""Face"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}"" BorderThickness=""1"" CornerRadius=""7"" Padding=""{TemplateBinding Padding}""><ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/></Border><ControlTemplate.Triggers><Trigger Property=""IsMouseOver"" Value=""True""><Setter TargetName=""Face"" Property=""Opacity"" Value=""0.8""/></Trigger><Trigger Property=""IsKeyboardFocused"" Value=""True""><Setter TargetName=""Face"" Property=""BorderBrush"" Value=""#B9EB80""/></Trigger><Trigger Property=""IsPressed"" Value=""True""><Setter TargetName=""Face"" Property=""Opacity"" Value=""0.65""/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>");
    }
    sealed class Dialog:Window {
        internal MessageBoxResult Result;
        internal Button Accept,Reject,Alternative;
        internal TextBox Input;
        internal TextBlock Validation;
        internal string InputValue;
        readonly StackPanel content;
        readonly WrapPanel footer;
        internal Dialog(Window owner,string message,string title,MessageBoxButton buttons,MessageBoxImage image,string repository=null){
            if(Application.Current==null)Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=LauncherResources.ScrollBarStyle;
            bool ask=buttons==MessageBoxButton.YesNo||buttons==MessageBoxButton.YesNoCancel||buttons==MessageBoxButton.OKCancel;
            Result=buttons==MessageBoxButton.YesNo?MessageBoxResult.No:ask?MessageBoxResult.Cancel:MessageBoxResult.OK;
            Title=title;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
            FontFamily=new FontFamily("Microsoft YaHei UI");Foreground=UiStyle.Brush("#ECEEF2");SizeToContent=SizeToContent.Height;
            Width=Math.Min(560,Math.Max(320,SystemParameters.WorkArea.Width-32));MaxHeight=Math.Max(260,SystemParameters.WorkArea.Height-32);
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            if(owner!=null&&owner.IsVisible){Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;Icon=owner.Icon;}
            var border=new Border{Background=UiStyle.Brush("#1A1D23"),BorderBrush=UiStyle.Brush("#424951"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(23)};
            Content=border;var root=new Grid();border.Child=root;
            root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            string color=image==MessageBoxImage.Error?"#F29C85":image==MessageBoxImage.Warning?"#E7BB79":"#A8E05F";
            var top=new Grid{Margin=new Thickness(0,0,0,17)};root.Children.Add(top);
            top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            var icon=new Border{Width=40,Height=40,CornerRadius=new CornerRadius(11),Background=UiStyle.Brush(image==MessageBoxImage.Warning?"#3B3326":image==MessageBoxImage.Error?"#3C2827":"#293C24")};
            icon.Child=new TextBlock{Text=image==MessageBoxImage.Warning?"!":image==MessageBoxImage.Error?"×":ask?"?":"i",FontSize=23,FontWeight=FontWeights.Bold,Foreground=UiStyle.Brush(color),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};top.Children.Add(icon);
            var head=new StackPanel{Margin=new Thickness(13,0,8,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(head,1);top.Children.Add(head);
            head.Children.Add(new TextBlock{Text=title,FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=UiStyle.Brush("#ECEEF2"),TextWrapping=TextWrapping.Wrap});
            head.Children.Add(new TextBlock{Text="VICTORY CONTROL CENTER  /  "+(ask?"操作确认":image==MessageBoxImage.Error?"错误":image==MessageBoxImage.Warning?"注意事项":"信息"),FontSize=10,Foreground=UiStyle.Brush("#A0A7B2"),Margin=new Thickness(0,3,0,0)});
            var close=Make("×",false);close.MinWidth=32;close.Padding=new Thickness(7,2,7,2);close.FontSize=20;close.Background=Brushes.Transparent;close.BorderBrush=Brushes.Transparent;close.Click+=delegate{Close();};Grid.SetColumn(close,2);top.Children.Add(close);
            top.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left&&!(e.OriginalSource is Button)){try{DragMove();}catch{}}};
            var body=new TextBlock{Text=message,FontSize=13,Foreground=UiStyle.Brush("#D7DEE6"),TextWrapping=TextWrapping.Wrap,LineHeight=22,Margin=new Thickness(0,0,8,0)};
            var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(100,Math.Min(380,SystemParameters.WorkArea.Height-220))};
            content=new StackPanel();Grid.SetRow(content,1);root.Children.Add(content);content.Children.Add(scroll);
            if(repository!=null){
                scroll.MaxHeight=Math.Max(85,Math.Min(240,SystemParameters.WorkArea.Height-365));
                var label=new Label{Content="Darner 仓库地址",Padding=new Thickness(0),Margin=new Thickness(0,12,0,6),Foreground=UiStyle.Brush("#D7DEE6")};content.Children.Add(label);
                Input=new TextBox{Text=repository,MinHeight=34,Padding=new Thickness(8,4,8,4),VerticalContentAlignment=VerticalAlignment.Center,Background=UiStyle.Brush("#121519"),Foreground=UiStyle.Brush("#ECEEF2"),BorderBrush=UiStyle.Brush("#414955"),CaretBrush=UiStyle.Brush("#ECEEF2")};label.Target=Input;content.Children.Add(Input);
                Validation=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=UiStyle.Brush("#F29C85"),Visibility=Visibility.Collapsed,Margin=new Thickness(0,6,0,0)};content.Children.Add(Validation);
                Input.TextChanged+=delegate{Validation.Visibility=Visibility.Collapsed;};
            }
            footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,22,0,0)};Grid.SetRow(footer,2);root.Children.Add(footer);
            if(ask){
                Reject=Make("取消",false);Reject.Margin=new Thickness(0,0,9,0);
                Reject.Click+=delegate{Result=buttons==MessageBoxButton.YesNo?MessageBoxResult.No:MessageBoxResult.Cancel;Close();};footer.Children.Add(Reject);
                if(buttons==MessageBoxButton.YesNoCancel){Alternative=Make("否",false);Alternative.Margin=new Thickness(0,0,9,0);Alternative.Click+=delegate{Result=MessageBoxResult.No;Close();};footer.Children.Add(Alternative);}
            }
            Accept=Make(Input!=null?"重新查询":ask?"确认":"确定",true);Accept.Click+=delegate{
                if(Input!=null)try{InputValue=VictoryUpdater.NormalizeSource(Input.Text);}catch(System.IO.InvalidDataException ex){Validation.Text=ex.Message;Validation.Visibility=Visibility.Visible;Input.Focus();return;}
                Result=buttons==MessageBoxButton.YesNo||buttons==MessageBoxButton.YesNoCancel?MessageBoxResult.Yes:MessageBoxResult.OK;Close();
            };footer.Children.Add(Accept);
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
            if(Input!=null)Accept.IsDefault=true;
            Loaded+=delegate{if(Input!=null){Input.Focus();Input.SelectAll();}else (Reject??Accept).Focus();};
        }
        Button Make(string label,bool primary){
            return new Button{Content=label,Style=ButtonStyle(),Foreground=UiStyle.Brush(primary?"#16210D":"#E9EDF2"),Background=UiStyle.Brush(primary?"#A8E05F":"#252A32"),BorderBrush=UiStyle.Brush(primary?"#A8E05F":"#414955"),FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal};
        }
        internal TextBox AddLink(Panel section,Panel actions,string name,string link,string copyLabel,string openLabel,string openError,bool primary,Action<string> copy,Action<string> open){
            var linkBox=new TextBox{Text=link,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),Padding=new Thickness(9),Margin=new Thickness(0,10,0,0),Background=UiStyle.Brush("#121519"),Foreground=UiStyle.Brush("#ECEEF2"),BorderBrush=UiStyle.Brush("#414955")};
            System.Windows.Automation.AutomationProperties.SetName(linkBox,name);
            section.Children.Add(linkBox);
            var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
            section.Children.Add(status);
            Action<string> showStatus=delegate(string message){status.Text=message;status.Visibility=Visibility.Visible;};
            var copyButton=Make(copyLabel,false);
            copyButton.Margin=new Thickness(0,0,9,0);
            copyButton.Click+=delegate{
                try{copy(link);showStatus("已复制链接。");}
                catch(System.Runtime.InteropServices.ExternalException){showStatus("暂时无法写入剪贴板，请选中链接后按 Ctrl+C。");}
            };
            var openButton=Make(openLabel,primary);
            openButton.Click+=delegate{
                try{open(link);Close();}
                catch(System.ComponentModel.Win32Exception){showStatus(openError);}
                catch(InvalidOperationException){showStatus(openError);}
            };
            actions.Children.Add(copyButton);actions.Children.Add(openButton);
            return linkBox;
        }
        internal Button AddReleasePageButton(Action open){
            var button=Make("打开 Darner 发布页",false);
            button.Margin=new Thickness(0,0,9,0);
            button.Click+=delegate{open();};
            footer.Children.Insert(footer.Children.IndexOf(Accept),button);
            return button;
        }
        internal void AddShareLinks(string share,string magnet,Action<string> copy,Action<string> open){
            footer.Children.Clear();
            Reject=Make("关闭",false);
            Reject.Margin=new Thickness(0,0,9,0);
            Reject.Click+=delegate{Close();};
            var more=Make("更多",false);
            more.Margin=new Thickness(0,0,9,0);
            footer.Children.Add(more);footer.Children.Add(Reject);
            AddLink(content,footer,"迅雷网盘分享链接",share,"复制链接","打开迅雷网盘",
                "无法打开浏览器。请复制链接后在浏览器中打开。",true,copy,open).Name="CloudShareLink";

            var section=new StackPanel{Margin=new Thickness(0,16,0,0),Visibility=Visibility.Collapsed,Name="MagnetSection"};
            section.Children.Add(new TextBlock{Text="磁力链接",FontWeight=FontWeights.SemiBold});
            section.Children.Add(new TextBlock{Text="可复制下方链接，粘贴到迅雷或其他 BT 客户端。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});
            var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
            AddLink(section,actions,"磁力链接",magnet,"复制磁力链接","用客户端打开",
                "无法打开默认磁力客户端。请复制链接，到迅雷或其他 BT 客户端新建下载任务。",false,copy,open).Name="MagnetLink";
            section.Children.Add(actions);
            content.Children.Add(section);
            more.Click+=delegate{
                bool expand=section.Visibility==Visibility.Collapsed;
                section.Visibility=expand?Visibility.Visible:Visibility.Collapsed;
                more.Content=expand?"收起":"更多";
            };
        }
    }
    internal static MessageBoxResult Show(Window owner,string message,string title="Victory Control Center",MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.Information,MessageBoxResult defaultResult=MessageBoxResult.None){
        try{
            if(Application.Current!=null){foreach(Window w in Application.Current.Windows)if(w.IsActive&&w.IsVisible){owner=w;break;}}
            var d=new Dialog(owner,message,title,buttons,image);
            d.ShowDialog();return d.Result;
        }catch{
            // Only an exceptional startup/rendering failure may need the native fallback.
            return MessageBox.Show(message,title,buttons,image,defaultResult);
        }
    }
    internal static MessageBoxResult Show(string message,string title="Victory Control Center"){return Show(null,message,title);}
    internal static MessageBoxResult ChooseCacheCopy(Window owner,string message){
        var d=new Dialog(owner,message,"修改缓存位置",MessageBoxButton.YesNoCancel,MessageBoxImage.Information);
        d.Accept.Content="复制旧缓存";d.Alternative.Content="只切换位置";
        d.ShowDialog();return d.Result;
    }
    internal static string RetryReleaseSource(Window owner,string failure,string attempted,bool notFound,Action openReleasePage){
        string manual="手动更新：可从顶部「国内网盘」获取新版 darner.exe。核对来源和 SHA-256 后，先退出游戏、编译任务和 VCC，再用新版 darner.exe 替换启动器目录里的旧文件。";
        string reason=notFound?"Darner 仓库地址当前不可访问（404），暂时无法在线查询。":"版本查询失败："+failure;
        var d=new Dialog(owner,manual+"\n\n"+reason+"\n\n也可以粘贴可信的 Darner 仓库主页重新查询。验证成功的地址将保存。","查询兼容层版本",MessageBoxButton.OKCancel,MessageBoxImage.Warning,attempted);
        d.AddReleasePageButton(openReleasePage);
        d.ShowDialog();return d.InputValue;
    }
    static Dialog ShareDialog(Window owner,string share,string magnet,Action<string> copy,Action<string> open){
        var d=new Dialog(owner,"迅雷网盘分享链接","大葱哥分享",MessageBoxButton.OK,MessageBoxImage.Information);
        d.AddShareLinks(share,magnet,copy,open);
        return d;
    }
    internal static void ShowShare(Window owner,string share,string magnet){
        ShareDialog(owner,share,magnet,Clipboard.SetText,value=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(value){UseShellExecute=true})).ShowDialog();
    }
    internal static bool Test(Window owner,string preview){
        var dialog=new Dialog(owner,"将调用上游全量着色器预编译，不会进入游戏。\n\n编译日志与实际进度将显示在任务窗口中。是否开始？","预编译着色器",MessageBoxButton.YesNo,MessageBoxImage.Information);
        dialog.Loaded+=delegate{
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                dialog.UpdateLayout();var el=(FrameworkElement)dialog.Content;
                var b=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth),(int)Math.Ceiling(el.ActualHeight),96,96,PixelFormats.Pbgra32);
                b.Render(el);var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
                using(var f=System.IO.File.Create(preview))enc.Save(f);
                dialog.Close();
            }));
        };
        dialog.ShowDialog();if(dialog.Result!=MessageBoxResult.No)return false;
        var confirm=new Dialog(owner,"测试确认按钮","测试",MessageBoxButton.YesNo,MessageBoxImage.Information);
        confirm.Loaded+=delegate{confirm.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{confirm.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}));};
        confirm.ShowDialog();if(confirm.Result!=MessageBoxResult.Yes)return false;
        bool invalidShown=false,releasePageOpened=false;
        var retry=new Dialog(owner,"版本查询失败：404","查询兼容层版本",MessageBoxButton.OKCancel,MessageBoxImage.Warning,"https://codeberg.org/TrustNo1-Coder/Darner");
        var releasePage=retry.AddReleasePageButton(()=>releasePageOpened=true);
        retry.Loaded+=delegate{retry.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            releasePage.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            retry.Input.Text="file:///C:/darner.exe";retry.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            invalidShown=retry.IsVisible&&retry.Validation.Visibility==Visibility.Visible&&retry.InputValue==null;
            if(retry.IsVisible){retry.Input.Text="  "+VictoryUpdater.Repo+"/  ";retry.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        }));};
        retry.ShowDialog();return releasePageOpened&&invalidShown&&retry.InputValue==VictoryUpdater.Repo;
    }
    internal static bool TestShare(Window owner,string share,string magnet){
        string copied=null,opened=null;
        bool passed=false;
        var d=ShareDialog(owner,share,magnet,value=>copied=value,value=>{
            opened=value;
            if(value==share)throw new System.ComponentModel.Win32Exception();
        });
        d.Loaded+=delegate{d.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
            var cloudBox=FindControl<TextBox>(d,box=>box.Name=="CloudShareLink");
            var section=FindControl<StackPanel>(d,panel=>panel.Name=="MagnetSection");
            var more=FindButton(d,"更多");
            bool defaults=cloudBox.IsVisible&&cloudBox.IsReadOnly&&cloudBox.Text==share&&section.Visibility==Visibility.Collapsed;
            Click(FindButton(d,"复制链接"));
            Click(FindButton(d,"打开迅雷网盘"));
            bool cloudActions=copied==share&&opened==share&&d.IsVisible;
            Click(more);
            d.UpdateLayout();
            var magnetBox=FindControl<TextBox>(section,box=>box.Name=="MagnetLink");
            bool expanded=section.IsVisible&&magnetBox.IsReadOnly&&magnetBox.Text==magnet;
            Click(more);
            bool collapsed=!magnetBox.IsVisible;
            Click(more);
            Click(FindButton(d,"复制磁力链接"));
            Click(FindButton(d,"用客户端打开"));
            passed=defaults&&cloudActions&&expanded&&collapsed&&copied==magnet&&opened==magnet&&!d.IsVisible;
            if(d.IsVisible)d.Close();
        }));};
        d.ShowDialog();
        return passed;
    }
    static Button FindButton(DependencyObject parent,string label){return FindControl<Button>(parent,button=>Equals(button.Content,label));}
    static T FindControl<T>(DependencyObject parent,Func<T,bool> match) where T:DependencyObject{
        var control=parent as T;
        if(control!=null&&match(control))return control;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=FindControl<T>(VisualTreeHelper.GetChild(parent,i),match);
            if(child!=null)return child;
        }
        return null;
    }
    static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
}
