using System;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

static class ReleasePicker {
    internal static VictoryRelease Choose(Window owner,List<VictoryRelease> releases,VictoryBinary local){
        if(releases==null||releases.Count==0){ModernDialog.Show(owner,"没有找到附带有效 SHA-256 的正式发布版本。","兼容层版本");return null;}
        VictoryRelease selected=null;
        var view=new Window{Title="Victory Control Center · 选择兼容层版本",Owner=owner,Icon=owner.Icon,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=670,Height=Math.Min(610,SystemParameters.WorkArea.Height-30),MinWidth=480,MinHeight=340,Background=UiStyle.Brush("#101216"),Foreground=UiStyle.Brush("#ECEEF2"),FontFamily=new FontFamily("Microsoft YaHei UI")};
        var panel=new Grid{Margin=new Thickness(20)};view.Content=panel;
        foreach(var h in new[]{GridLength.Auto,GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})panel.RowDefinitions.Add(new RowDefinition{Height=h});
        var title=new TextBlock{Text="兼容层正式版本",FontSize=22,FontWeight=FontWeights.Bold,Foreground=UiStyle.Brush("#A8E05F")};panel.Children.Add(title);
        var current=new TextBlock{Text="本机："+(local==null||!local.Usable?"未安装":local.Verified?local.Tag:"手动版本")+" · 安装 Darner 时会自动迁移旧设置、存档和缓存。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,12),Foreground=UiStyle.Brush("#B8C3CE")};Grid.SetRow(current,1);panel.Children.Add(current);
        var combo=new ComboBox{Margin=new Thickness(0,0,0,12),MinHeight=38};
        var style=owner.TryFindResource(typeof(ComboBox)) as Style;if(style!=null)combo.Style=style;
        foreach(var r in releases)combo.Items.Add(new ComboBoxItem{Content=r.Tag+"  ·  "+(r.Size/1048576.0).ToString("0.0")+" MiB"+(local!=null&&VictoryUpdater.EqualHash(local.Hash,r.Hash)?" · 当前版本":""),Tag=r});
        Grid.SetRow(combo,2);panel.Children.Add(combo);
        var details=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=UiStyle.Brush("#181C22"),Foreground=UiStyle.Brush("#D7DEE6"),BorderBrush=UiStyle.Brush("#414955"),Padding=new Thickness(12),FontSize=13};
        Grid.SetRow(details,3);panel.Children.Add(details);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};Grid.SetRow(footer,4);panel.Children.Add(footer);
        var cancel=new Button{Content="取消",Padding=new Thickness(20,9,20,9),Margin=new Thickness(0,0,8,0)};
        var install=new Button{Content="下载并安装",Padding=new Thickness(20,9,20,9),Background=UiStyle.Brush("#A8E05F"),Foreground=UiStyle.Brush("#16210D")};
        var bs=owner.TryFindResource(typeof(Button)) as Style;if(bs!=null){cancel.Style=bs;install.Style=bs;}
        footer.Children.Add(cancel);footer.Children.Add(install);
        combo.SelectionChanged+=delegate{
            var item=combo.SelectedItem as ComboBoxItem;var r=item==null?null:item.Tag as VictoryRelease;
            if(r==null)return;details.Text="发布日期："+r.Published+"\nSHA-256："+r.Hash+"\n\n上游发布说明（原文）\n"+r.Notes;
            install.IsEnabled=local==null||!VictoryUpdater.EqualHash(local.Hash,r.Hash);
        };
        cancel.Click+=delegate{view.Close();};install.Click+=delegate{var item=combo.SelectedItem as ComboBoxItem;if(item!=null){selected=(VictoryRelease)item.Tag;view.Close();}};
        combo.SelectedIndex=0;view.ShowDialog();return selected;
    }
}
