using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

sealed partial class LauncherWindow {
    ComboBox larpResolution,larpUpscaler,larpScale,larpFrameMode,larpTexture,larpFrameLimit;

    void WireLarpOptions(){
        larpResolution=Find<ComboBox>("LarpResolution");
        larpUpscaler=Find<ComboBox>("LarpUpscaler");
        larpScale=Find<ComboBox>("LarpScale");
        larpFrameMode=Find<ComboBox>("LarpFrameMode");
        larpTexture=Find<ComboBox>("LarpTexture");
        larpFrameLimit=Find<ComboBox>("LarpFrameLimit");
        Fill(larpResolution,LarpGraphicsOptions.Resolutions,"未确认","720P","936P","1080P","1440P","3440 × 1440（超宽）","4K");
        Fill(larpUpscaler,LarpGraphicsOptions.Upscalers,"未确认","游戏自身缩放","NVIDIA DLSS","AMD FSR");
        Fill(larpScale,LarpGraphicsOptions.Scales,"未确认","原生（仅抗锯齿）","超高质量","质量","平衡","性能","超高性能");
        Fill(larpFrameMode,LarpGraphicsOptions.FrameModes,"未确认","关闭","NVIDIA DLSS 2×","AMD FSR 2×","Larp MVFG 2×","Larp MVFG 3×","Larp MVFG 4×");
        Fill(larpTexture,LarpGraphicsOptions.TextureDetails,"未确认","完整纹理","降低一级","降低两级");
        Fill(larpFrameLimit,LarpGraphicsOptions.FrameLimits,"未确认","30 FPS","40 FPS","60 FPS");
        foreach(var control in new[]{larpConsole,larpResolution,larpUpscaler,larpScale,larpFrameMode,larpTexture,larpFrameLimit})
            control.SelectionChanged+=delegate{if(!busy){RefreshLarpOptions();QueueSave();}};
    }

    LarpGraphicsOptions CaptureLarpGraphics(){
        return new LarpGraphicsOptions{
            Resolution=Choice<string>(larpResolution),
            Upscaler=Choice<string>(larpUpscaler),
            Scale=Choice<string>(larpScale),
            FrameMode=Choice<string>(larpFrameMode),
            TextureDetail=Choice<string>(larpTexture),
            FrameLimit=Choice<string>(larpFrameLimit)
        };
    }

    void SetLarpGraphics(LarpGraphicsOptions options){
        Select(larpResolution,options.Resolution);
        Select(larpUpscaler,options.Upscaler);
        Select(larpScale,options.Scale);
        Select(larpFrameMode,options.FrameMode);
        Select(larpTexture,options.TextureDetail);
        Select(larpFrameLimit,options.FrameLimit);
    }

    void RefreshLarpOptions(){
        if(!UsesLarp)return;
        var options=CaptureLarpGraphics();
        var picture=ReadLarpPictureSettings();
        string cap="";
        try{cap=LarpLayer.FrameRateFromOptions(LarpLayer.Root);}
        catch(IOException){}catch(UnauthorizedAccessException){}

        string upscaler=options.Upscaler==""?picture.Upscaler:options.Upscaler;
        bool upscaling=upscaler!="off";
        SetConfiguredLabel(larpResolution,ChoiceLabel(larpResolution,picture.Resolution),"游戏配置");
        SetConfiguredLabel(larpUpscaler,picture.Upscaler=="dittosr"?"DittoSR":ChoiceLabel(larpUpscaler,picture.Upscaler),"游戏配置");
        SetConfiguredLabel(larpScale,upscaling?ChoiceLabel(larpScale,picture.Scale):"不适用","游戏配置");
        string frameLabel=picture.FrameMode=="ditto:2x"?"DittoSR 2×":ChoiceLabel(larpFrameMode,picture.FrameMode);
        SetConfiguredLabel(larpFrameMode,upscaling?frameLabel:"关闭","游戏配置");
        SetConfiguredLabel(larpTexture,ChoiceLabel(larpTexture,picture.TextureDetail),"游戏配置");
        SetConfiguredLabel(larpFrameLimit,ChoiceLabel(larpFrameLimit,cap),"启动配置");
        larpScale.IsEnabled=upscaling;
        SetGraphicsNotice("LarpGraphicsNotice",LarpLaunchProblem(options,picture.Upscaler));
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
        if(value!="")foreach(ComboBoxItem item in box.Items)
            if(Equals(item.Tag,value))return Convert.ToString(item.Content);
        return "未确认";
    }

    static void SetConfiguredLabel(ComboBox box,string label,string source){
        ((ComboBoxItem)box.Items[0]).Content=label=="未确认"?label:label+"（"+source+"）";
    }

    string LarpLaunchProblem(LarpGraphicsOptions options,string configuredUpscaler){
        string problem=options.LaunchProblem(configuredUpscaler);
        if(problem!=""||hardware==null||hardware.Gpu==null)return problem;
        if(options.FrameMode.StartsWith("dlss:",StringComparison.Ordinal)&&hardware.Gpu.RtxSeries>0&&hardware.Gpu.RtxSeries<4)
            return "NVIDIA DLSS 插帧需要 RTX 40 系列或更新显卡。";
        return "";
    }
}
