using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    ComboBox darnerLanguage,sharpener,sharpness,padPrompts;
    CheckBox hdr,dualSense;
    Dictionary<string,string> darnerRigRows=new Dictionary<string,string>();

    void WireDarnerOptions(){
        darnerLanguage=Find<ComboBox>("DarnerLanguage");sharpener=Find<ComboBox>("DarnerSharpener");sharpness=Find<ComboBox>("DarnerSharpness");padPrompts=Find<ComboBox>("DarnerPadPrompts");
        hdr=Find<CheckBox>("DarnerHdr");dualSense=Find<CheckBox>("DarnerDualSense");
        Fill(darnerLanguage,DarnerOptions.Languages,"简体中文（默认）","English","跟随 Windows");
        Fill(sharpener,DarnerOptions.Sharpeners,"NVIDIA NIS","AMD CAS");
        Fill(padPrompts,DarnerOptions.Prompts,"自动识别","PlayStation","Xbox");
        for(int i=0;i<=30;i++){
            decimal value=i<=20?i/20m:1+(i-20)/10m;
            sharpness.Items.Add(new ComboBoxItem{Tag=value,Content=i==0?"关闭 · 0":DarnerOptions.SharpnessText(value)});
        }
        sharpness.SelectedIndex=0;
        foreach(var control in new[]{darnerLanguage,sharpener,sharpness,padPrompts})control.SelectionChanged+=delegate{QueueSave();};
        foreach(var control in new[]{hdr,dualSense}){control.Checked+=delegate{QueueSave();};control.Unchecked+=delegate{QueueSave();};}
    }
    void ReadDarnerOptions(LauncherPreferences p){
        p.DarnerLanguage=Choice<string>(darnerLanguage);p.Sharpener=Choice<string>(sharpener);p.Sharpness=Choice<decimal>(sharpness);
        p.Hdr=hdr.IsChecked==true;p.ControllerPrompts=Choice<string>(padPrompts);p.DualSenseTriggers=dualSense.IsChecked==true;
    }
    void SetDarnerOptions(LauncherPreferences p){
        Select(darnerLanguage,p.DarnerLanguage);Select(sharpener,p.Sharpener);Select(sharpness,p.Sharpness);
        hdr.IsChecked=p.Hdr;Select(padPrompts,p.ControllerPrompts);dualSense.IsChecked=p.DualSenseTriggers;
        darnerRigRows=new Dictionary<string,string>(p.DarnerRigRows);
    }
    void RefreshDarnerOptions(){
        var current=binary.HasDarnerOptions;
        Find<FrameworkElement>("DarnerAdvanced").IsEnabled=current;
        Find<TextBlock>("DarnerOptionsStatus").Text=current
            ?"下次启动生效。HDR10 需要支持的显示器和 Windows HDR。锐化强度为 0 时关闭。"
            :"请先通过「更新兼容层」安装已适配的 Darner "+DarnerOptions.Release+"，以使用这些设置。";
    }
}
