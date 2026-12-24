using System;
using System.Windows;
using System.Windows.Media;

namespace Atelier;

// The only flat alternative is the artwork itself. No substitute silhouettes.
public sealed class FlatView : FrameworkElement {
    private ImageSource? art;
    private readonly Brush checks;
    public FlatView(){
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        var tile=new DrawingGroup();
        using(var dc=tile.Open()){
            var dark=new SolidColorBrush(Color.FromRgb(98,102,108));
            var light=new SolidColorBrush(Color.FromRgb(121,125,132));
            dc.DrawRectangle(dark,null,new Rect(0,0,24,24));
            dc.DrawRectangle(light,null,new Rect(0,0,12,12));
            dc.DrawRectangle(light,null,new Rect(12,12,12,12));
        }
        checks=new DrawingBrush(tile){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,24,24)};
        checks.Freeze();
    }
    public void Show(ImageSource? source){art=source;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){
        if(art==null||art.Width<1||art.Height<1)return;
        double scale=Math.Min(ActualWidth/art.Width,ActualHeight/art.Height);
        double w=art.Width*scale,h=art.Height*scale;
        var box=new Rect((ActualWidth-w)/2,(ActualHeight-h)/2,w,h);
        dc.DrawRectangle(checks,null,box);dc.DrawImage(art,box);
    }
}
