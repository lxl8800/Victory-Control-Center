using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    ComboBox larpResolution,larpUpscaler,larpScale,larpFrameMode,larpTexture,larpFrameLimit;
    ComboBox larpSharpening,larpExposure,larpReflex;
    ComboBoxItem larpSuperUltrawide;

    void WireLarpOptions(){
        larpResolution=WireLarpChoice("LarpResolution",LarpGraphicsOptions.Resolutions,"720P","936P","1080P","1440P","3440 × 1440（超宽）","4K","5120 × 1440（32:9）");
        larpUpscaler=WireLarpChoice("LarpUpscaler",LarpGraphicsOptions.Upscalers,"游戏自身缩放","NVIDIA DLSS","AMD FSR");
        larpScale=WireLarpChoice("LarpScale",LarpGraphicsOptions.Scales,"原生（仅抗锯齿）","超高质量","质量","平衡","性能","超高性能");
        larpFrameMode=WireLarpChoice("LarpFrameMode",LarpGraphicsOptions.FrameModes,"关闭","NVIDIA DLSS 2×","AMD FSR 2×","Larp MVFG 2×","Larp MVFG 3×","Larp MVFG 4×");
        larpTexture=WireLarpChoice("LarpTexture",LarpGraphicsOptions.TextureDetails,"完整纹理","降低一级","降低两级");
        larpFrameLimit=WireLarpChoice("LarpFrameLimit",LarpGraphicsOptions.FrameLimits,"30 FPS","40 FPS","60 FPS");
        larpSharpening=WireLarpChoice("LarpSharpening",LarpGraphicsOptions.SharpeningLevels,"关闭","0.1","0.2","0.3","0.4","0.5","0.6","0.7","0.8","0.9","1.0");
        larpExposure=WireLarpChoice("LarpExposure",LarpGraphicsOptions.ExposureLevels,
            LarpGraphicsOptions.ExposureLevels.Skip(1).Select(value=>value+" EV").ToArray());
        larpReflex=WireLarpChoice("LarpReflex",LarpGraphicsOptions.ReflexModes,"关闭","开启","增强");
        larpConsole.SelectionChanged+=OnLarpSelection;
        larpSuperUltrawide=FindChoice(larpResolution,LarpGraphicsOptions.SuperUltrawide);
        larpSuperUltrawide.ToolTip="原生 32:9 适用于 VCC 已适配并校验通过的 Larp Windows NVIDIA（从 v1.1.8 起）与游戏 1.0.2.1。";
        ToolTipService.SetShowOnDisabled(larpSuperUltrawide,true);
    }

    ComboBox WireLarpChoice(string name,string[] values,params string[] labels){
        var box=Find<ComboBox>(name);
        var display=new string[labels.Length+1];
        display[0]="未确认";
        labels.CopyTo(display,1);
        Fill(box,values,display);
        box.SelectionChanged+=OnLarpSelection;
        return box;
    }

    void OnLarpSelection(object sender,SelectionChangedEventArgs e){
        if(busy)return;
        RefreshLarpOptions();
        QueueSave();
    }

    LarpGraphicsOptions CaptureLarpGraphics(){
        return new LarpGraphicsOptions{
            Resolution=Choice<string>(larpResolution),
            Upscaler=Choice<string>(larpUpscaler),
            Scale=Choice<string>(larpScale),
            FrameMode=Choice<string>(larpFrameMode),
            TextureDetail=Choice<string>(larpTexture),
            FrameLimit=Choice<string>(larpFrameLimit),
            Sharpening=Choice<string>(larpSharpening),
            Exposure=Choice<string>(larpExposure),
            Reflex=Choice<string>(larpReflex)
        };
    }

    void SetLarpGraphics(LarpGraphicsOptions options){
        Select(larpResolution,options.Resolution);
        Select(larpUpscaler,options.Upscaler);
        Select(larpScale,options.Scale);
        Select(larpFrameMode,options.FrameMode);
        Select(larpTexture,options.TextureDetail);
        Select(larpFrameLimit,options.FrameLimit);
        Select(larpSharpening,options.Sharpening);
        Select(larpExposure,options.Exposure);
        Select(larpReflex,options.Reflex);
    }

    void RefreshLarpOptions(){
        if(!UsesLarp)return;
        var options=CaptureLarpGraphics();
        var picture=ReadLarpPictureSettings();
        string cap="",optionsProblem="";
        try{cap=LarpLayer.FrameRateFromOptions(LarpLayer.Root);}
        catch(InvalidDataException e){optionsProblem=e.Message;}
        catch(IOException){}catch(UnauthorizedAccessException){}

        string upscaler=options.EffectiveUpscaler(picture.Upscaler);
        bool upscaling=upscaler!="off";
        SetConfiguredLabel(larpResolution,ChoiceLabel(larpResolution,picture.Resolution),"游戏配置");
        SetConfiguredLabel(larpUpscaler,picture.Upscaler=="dittosr"?"DittoSR":ChoiceLabel(larpUpscaler,picture.Upscaler),"游戏配置");
        SetConfiguredLabel(larpScale,upscaling?ChoiceLabel(larpScale,picture.Scale):"不适用","游戏配置");
        string frameLabel=picture.FrameMode=="ditto:2x"?"DittoSR 2×":ChoiceLabel(larpFrameMode,picture.FrameMode);
        SetConfiguredLabel(larpFrameMode,upscaling?frameLabel:"关闭","游戏配置");
        SetConfiguredLabel(larpTexture,ChoiceLabel(larpTexture,picture.TextureDetail),"游戏配置");
        SetConfiguredLabel(larpFrameLimit,ChoiceLabel(larpFrameLimit,cap),"启动配置");
        SetConfiguredLabel(larpSharpening,picture.Sharpening=="off"?"关闭":NumericPictureLabel(picture.Sharpening,0,1,""),"游戏配置");
        SetConfiguredLabel(larpExposure,NumericPictureLabel(picture.Exposure=="off"?"0":picture.Exposure,-2,2," EV"),"游戏配置");
        SetConfiguredLabel(larpReflex,ChoiceLabel(larpReflex,picture.Reflex),"游戏配置");
        larpSuperUltrawide.IsEnabled=LarpLayer.SupportsSuperUltrawide(larpVersion);
        larpSuperUltrawide.Opacity=larpSuperUltrawide.IsEnabled?1:0.6;
        larpSharpening.IsEnabled=upscaler=="dlss"||upscaler=="fsr";
        larpScale.IsEnabled=upscaling;
        SetGraphicsNotice("LarpGraphicsNotice",optionsProblem==""?LarpLaunchProblem(options,picture.Upscaler):optionsProblem);
        string mode=Choice<string>(larpConsole)=="series-x"?"Series X":"Series S";
        string resolution=options.Resolution==""?picture.Resolution:options.Resolution;
        Find<TextBlock>("HomeGraphics").Text=mode+" · "+ChoiceLabel(larpResolution,resolution)+" · "+ChoiceLabel(larpUpscaler,upscaler);
    }

    LarpGraphicsOptions ReadLarpPictureSettings(){
        string console=Choice<string>(larpConsole);
        string defaultUpscaler=hardware!=null&&hardware.Gpu!=null?(hardware.Gpu.Dlss?"dlss":"fsr"):"";
        try{return LarpLayer.ResolvePictureSettings(game.Text.Trim(),LarpLayer.Root,console,defaultUpscaler);}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Xml.XmlException){}catch(ArgumentException){}catch(NotSupportedException){}
        return new LarpGraphicsOptions();
    }

    static string ChoiceLabel(ComboBox box,string value){
        var item=value==""?null:FindChoice(box,value);
        return item==null?"未确认":Convert.ToString(item.Content);
    }

    static void SetConfiguredLabel(ComboBox box,string label,string source){
        ((ComboBoxItem)box.Items[0]).Content=label=="未确认"?label:label+"（"+source+"）";
    }

    static string NumericPictureLabel(string value,double min,double max,string unit){
        double number;
        if(!Double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out number)||!(number>=min&&number<=max))return "未确认";
        if(min==0&&number==0)return "关闭";
        string format=min<0?"+0.0########;-0.0########;0.0":"0.0########";
        return number.ToString(format,CultureInfo.InvariantCulture)+unit;
    }

    string LarpLaunchProblem(LarpGraphicsOptions options,string configuredUpscaler){
        string problem=options.LaunchProblem(configuredUpscaler,larpVersion);
        if(problem!=""||hardware==null||hardware.Gpu==null)return problem;
        if(options.FrameMode.StartsWith("dlss:",StringComparison.Ordinal)&&hardware.Gpu.RtxSeries>0&&hardware.Gpu.RtxSeries<4)
            return "NVIDIA DLSS 插帧需要 RTX 40 系列或更新显卡。";
        return "";
    }
}
