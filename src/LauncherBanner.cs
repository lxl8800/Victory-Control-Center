using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

sealed partial class LauncherWindow {
    void InitHomeBanner(){
        var hero=Find<Border>("HomeHero");
        var art=LauncherResources.LoadBanner();
        RenderOptions.SetBitmapScalingMode(hero,BitmapScalingMode.HighQuality);
        Action repaint=delegate{
            double w=Math.Max(1,hero.ActualWidth),h=Math.Max(1,hero.ActualHeight);
            var bounds=new Rect(0,0,w,h);
            var group=new DrawingGroup();
            group.Children.Add(new GeometryDrawing((Brush)window.FindResource("SunsetHero"),null,new RectangleGeometry(bounds)));
            var image=new ImageBrush(art){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,Viewbox=new Rect(.14,0,.86,1),ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
            group.Children.Add(new GeometryDrawing(image,null,new RectangleGeometry(new Rect(w*.50,0,w*.50,h))));
            var shade=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(255,36,23,45),0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(255,43,24,52),.46));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(255,47,25,55),.50));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(35,50,27,53),.65));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(8,50,27,53),1));
            group.Children.Add(new GeometryDrawing(shade,null,new RectangleGeometry(bounds)));
            var brush=new DrawingBrush(group){Stretch=Stretch.Fill};if(brush.CanFreeze)brush.Freeze();
            hero.Background=brush;
        };
        hero.SizeChanged+=delegate{repaint();};repaint();
    }
}
