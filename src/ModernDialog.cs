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
        internal Button Accept,Reject;
        internal Dialog(Window owner,string message,string title,MessageBoxButton buttons,MessageBoxImage image){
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
            var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(100,Math.Min(380,SystemParameters.WorkArea.Height-220))};Grid.SetRow(scroll,1);root.Children.Add(scroll);
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,22,0,0)};Grid.SetRow(footer,2);root.Children.Add(footer);
            if(ask){
                Reject=Make(buttons==MessageBoxButton.YesNo?"取消":"取消",false);Reject.Margin=new Thickness(0,0,9,0);
                Reject.Click+=delegate{Result=buttons==MessageBoxButton.YesNo?MessageBoxResult.No:MessageBoxResult.Cancel;Close();};footer.Children.Add(Reject);
                if(buttons==MessageBoxButton.YesNoCancel){var no=Make("否",false);no.Margin=new Thickness(0,0,9,0);no.Click+=delegate{Result=MessageBoxResult.No;Close();};footer.Children.Add(no);}
            }
            Accept=Make(ask?"确认":"确定",true);Accept.Click+=delegate{Result=buttons==MessageBoxButton.YesNo||buttons==MessageBoxButton.YesNoCancel?MessageBoxResult.Yes:MessageBoxResult.OK;Close();};footer.Children.Add(Accept);
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
            Loaded+=delegate{(Reject??Accept).Focus();};
        }
        Button Make(string label,bool primary){
            return new Button{Content=label,Style=ButtonStyle(),Foreground=UiStyle.Brush(primary?"#16210D":"#E9EDF2"),Background=UiStyle.Brush(primary?"#A8E05F":"#252A32"),BorderBrush=UiStyle.Brush(primary?"#A8E05F":"#414955"),FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal};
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
        confirm.ShowDialog();return confirm.Result==MessageBoxResult.Yes;
    }
}
