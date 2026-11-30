using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

// Shared dark UI primitives. Frozen brushes are reusable across windows.
static class UiStyle {
    static readonly Dictionary<string,Brush> Brushes=new Dictionary<string,Brush>(StringComparer.OrdinalIgnoreCase);
    internal static Brush Brush(string hex){
        lock(Brushes){
            Brush value;if(Brushes.TryGetValue(hex,out value))return value;
            value=(Brush)new BrushConverter().ConvertFromString(hex);if(value.CanFreeze)value.Freeze();Brushes.Add(hex,value);return value;
        }
    }
    internal static TextBlock Text(string text,int size,string hex){
        return new TextBlock{Text=text,FontSize=size,Foreground=Brush(hex),TextWrapping=TextWrapping.Wrap};
    }
    internal static Border Card(StackPanel host,int padding){
        var b=new Border{Background=Brush("#1A1D23"),BorderBrush=Brush("#30353E"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(padding),Margin=new Thickness(0,0,0,10)};
        host.Children.Add(b);return b;
    }
    internal static Button Button(Window dialog,Window parent,string title,Action action,string errorTitle,int height,int padding,int bottomMargin){
        var b=new Button{Content=title,MinHeight=height,Padding=new Thickness(padding,6,padding,6),Margin=new Thickness(0,0,8,bottomMargin)};
        var style=parent.TryFindResource(typeof(Button)) as Style;if(style!=null)b.Style=style;
        b.Click+=delegate{try{action();}catch(Exception e){ModernDialog.Show(dialog,e.Message,errorTitle,MessageBoxButton.OK,MessageBoxImage.Warning);}};
        return b;
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    internal static void DarkCaption(Window window){
        window.SourceInitialized+=delegate{try{int dark=1;DwmSetWindowAttribute(new WindowInteropHelper(window).Handle,20,ref dark,4);}catch{}};
    }
}
