using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Atelier;

internal sealed record MapPlace(Branch Branch,Point At,string? Company,bool Shop){
    internal string Name=>Branch.Name=="247"?"24/7":Branch.Name;
    internal string Terms=>Name+" "+Branch.Name+" "+Branch.Near+" "+Company+(Company=="Taco Bomb"?" Taco Bell":"");
}

// The viewport is in actual game metres with east to the right and north up.
internal sealed class MapViewport:FrameworkElement {
    private static readonly (int X,int Y,string Name,int Rank)[] Areas={
        (-977,-21,"Vice City",0),(-6300,4175,"Port Gellhorn",0),(-2556,-6053,"Key Lento",0),
        (-3192,6886,"Mount Kalaga",0),(-4391,-2991,"Grassrivers",0),(-6415,-6455,"Southwind",0),
        (-3028,4057,"Ambrosia",1),(-6321,35,"Capri",1),(1286,757,"Vice Beach",1),
        (-876,3393,"Belville",1),(-2785,-3393,"Hamlet",1),(-536,4695,"Waning Sands",1),
        (-3942,2644,"Emerald Springs",1),(-1351,6705,"Millport",1),(-5537,6878,"Grayson",1),
        (-522,34,"Downtown",2),(-1158,96,"Little Cuba",2),(1656,471,"Ocean Beach",2),
        (-730,1134,"Crosstown",2),(-2131,945,"Balsero",2),(1371,2109,"Washington Beach",2),
        (-1778,-2140,"Southside",2),(-864,-1083,"Tequesta",2),(-1267,904,"Rockridge",2),
        (-219,2188,"Decor District",2),(-306,1909,"Stockyard",2),(-2475,-752,"VCIA",2)
    };
    private sealed class Group {
        internal Point Center;
        internal readonly List<MapPlace> Sites=new();
        internal Group(Point p){Center=p;}
    }
    private readonly List<Group> markers=new();
    private readonly List<Rect> labels=new();
    private readonly Brush ink=StudioTheme.Paint("#182013"),light=StudioTheme.Paint("#C7FA75"),
        accent=StudioTheme.Paint("#83DAF1"),baseColor=StudioTheme.Paint("#101B24"),
        halo=StudioTheme.Paint("#E2101720"),pale=StudioTheme.Paint("#B7C9D6");
    private readonly Brush[] streets=new[]{"#243746","#324A5B","#466377","#7895A8"}.Select(StudioTheme.Paint).Cast<Brush>().ToArray();
    private readonly Pen grid=new(StudioTheme.Paint("#1B2A36"),0.7);
    private readonly Typeface face=new(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    private Point center;
    private Point offset;
    private double scale;
    private bool moved;
    private MapPlace[] locations=Array.Empty<MapPlace>();
    private MapPlace? selected;
    internal Action<MapPlace>? Choose;
    internal Action<string>? Hover;
    internal MapRoads.Tile[] Roads=Array.Empty<MapRoads.Tile>();
    internal int MarkerCount=>markers.Sum(m=>m.Sites.Count);
    internal double Scale=>scale;
    internal Point Middle=>new(ActualWidth/2,ActualHeight/2);
    private Point Project(Point world)=>new(Middle.X+(world.X-center.X)*scale,Middle.Y-(world.Y-center.Y)*scale);
    private Point World(Point p)=>new(center.X+(p.X-Middle.X)/scale,center.Y-(p.Y-Middle.Y)/scale);
    internal MapViewport(){
        ClipToBounds=true;Focusable=true;Cursor=Cursors.Hand;
        SizeChanged+=(_,_)=>{if(scale<=0)Fit();else InvalidateVisual();};
    }
    internal void Bind(MapPlace[] visible,MapPlace? focus){
        locations=visible;selected=focus;Fit();
    }
    internal void FocusPlace(MapPlace place,bool centerView){
        selected=place;
        if(centerView){center=place.At;scale=Math.Max(scale,0.58);}
        InvalidateVisual();
    }
    internal void Fit()=>Fit(locations);
    private void Fit(IReadOnlyList<MapPlace> sites){
        if(ActualWidth<30||ActualHeight<30){scale=0;return;}
        if(sites.Count==0){center=new Point(-2800,300);scale=Math.Min(ActualWidth/13000,ActualHeight/18000);}
        else{
            Rect bounds=Rect.Empty;
            foreach(var site in sites)bounds.Union(site.At);
            center=new Point(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2);
            scale=Math.Clamp(Math.Min((ActualWidth-140)/Math.Max(1,bounds.Width),
                (ActualHeight-130)/Math.Max(1,bounds.Height)),0.012,sites.Count==1?0.7:3);
        }
        InvalidateVisual();
    }
    internal void Zoom(double factor,Point at){
        if(scale<=0)return;
        Point start=World(at);
        scale=Math.Clamp(scale*factor,0.012,9);
        center+=start-World(at);Clamp();
    }
    private void Clamp(){
        center=new Point(Math.Clamp(center.X,-11500,5000),Math.Clamp(center.Y,-10500,11000));
        InvalidateVisual();
    }
    private Group? Hit(Point p)=>markers.LastOrDefault(m=>(m.Center-p).Length<=(m.Sites.Count>1?17:13));
    protected override void OnMouseWheel(MouseWheelEventArgs e){
        Zoom(Math.Pow(1.32,e.Delta/120d),e.GetPosition(this));e.Handled=true;
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        Focus();offset=e.GetPosition(this);moved=false;CaptureMouse();e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        Point p=e.GetPosition(this);
        if(IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed&&scale>0){
            var delta=p-offset;
            if(moved||delta.Length>=3){
                moved=true;center+=new Vector(-delta.X/scale,delta.Y/scale);offset=p;Clamp();
            }
            return;
        }
        var hit=Hit(p);
        Cursor=hit==null?Cursors.SizeAll:Cursors.Hand;
        Hover?.Invoke(hit==null?"":hit.Sites.Count==1?hit.Sites[0].Name+"   ·   "+hit.Sites[0].Branch.Near:
            $"{hit.Sites.Count} locations   ·   "+(scale>=8.99?"Click to cycle locations":"Click to zoom in"));
    }
    protected override void OnMouseLeave(MouseEventArgs e)=>Hover?.Invoke("");
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(!IsMouseCaptured)return;
        ReleaseMouseCapture();e.Handled=true;
        if(!moved)Pick(e.GetPosition(this));
    }
    internal void Pick(Point point){
        var hit=Hit(point);
        if(hit==null)return;
        if(hit.Sites.Count==1){Choose?.Invoke(hit.Sites[0]);return;}
        if(scale>=8.99){
            var index=selected==null?-1:hit.Sites.IndexOf(selected);
            Choose?.Invoke(hit.Sites[(index+1)%hit.Sites.Count]);return;
        }
        double old=scale;
        Fit(hit.Sites);
        scale=Math.Min(9,Math.Max(old*2,scale));InvalidateVisual();
    }
    protected override void OnKeyDown(KeyEventArgs e){
        switch(e.Key){
            case Key.Home:Fit();break;
            case Key.Add:case Key.OemPlus:Zoom(1.5,Middle);break;
            case Key.Subtract:case Key.OemMinus:Zoom(1/1.5,Middle);break;
            case Key.Left:case Key.Up:case Key.Right:case Key.Down:
                if(scale>0)center+=new Vector(e.Key==Key.Right?65:e.Key==Key.Left?-65:0,e.Key==Key.Up?65:e.Key==Key.Down?-65:0)/scale;
                Clamp();break;
            default:return;
        }
        e.Handled=true;
    }
    private FormattedText Text(string s,double size,Brush color)=>new(s,CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,face,size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);
    private bool Label(DrawingContext dc,string name,Point at,bool active,Point? anchor=null){
        var text=Text(name,active?12:11,active?Brushes.White:pale);
        var box=new Rect(at.X-text.Width/2-7,at.Y-11,text.Width+14,22);
        box.X=Math.Max(4,Math.Min(box.X,ActualWidth-box.Width-4));
        if(!active&&labels.Any(other=>other.IntersectsWith(box)))return false;
        if(anchor is {} foot){
            if(Math.Abs(foot.X-box.X-text.Width/2)<text.Width/2+12)return false;
            dc.DrawLine(new Pen(StudioTheme.Paint("#738A9AA8"),1),foot,new Point(foot.X<box.X?box.Left:box.Right,at.Y));
        }
        labels.Add(box);
        dc.DrawRoundedRectangle(halo,null,box,5,5);
        dc.DrawText(text,new Point(box.X+7,box.Y+(22-text.Height)/2));
        return true;
    }
    private void DrawMarkers(DrawingContext dc){
        markers.Clear();labels.Clear();
        labels.Add(new Rect(0,0,180,44));
        labels.Add(new Rect(ActualWidth-55,0,55,183));
        labels.Add(new Rect(0,ActualHeight-42,193,42));
        foreach(var place in locations){
            var p=Project(place.At);
            if(p.X<0||p.Y<0||p.X>ActualWidth||p.Y>ActualHeight)continue;
            var group=markers.FirstOrDefault(m=>(m.Center-p).Length<30);
            if(group==null){group=new Group(p);markers.Add(group);}
            group.Sites.Add(place);
        }
        foreach(var g in markers)labels.Add(new Rect(g.Center.X-18,g.Center.Y-18,36,36));
        var active=markers.FirstOrDefault(m=>selected!=null&&m.Sites.Contains(selected));
        if(active!=null&&selected!=null&&active.Sites.Count==1){
            Label(dc,selected.Name,active.Center+new Vector(0,active.Center.Y<55?32:-32),true);
        }
        foreach(var (x,y,name,rank) in Areas){
            if(rank==1&&scale<0.065||rank==2&&scale<0.28)continue;
            var p=Project(new Point(x,y));
            if(p.X<10||p.X>ActualWidth-10||p.Y<15||p.Y>ActualHeight-15)continue;
            var title=name.ToUpperInvariant();
            if(!Label(dc,title,p,false)&&rank==0&&scale<.062){
                // At region scale, make space for city names beyond the dense
                // central groups. Keep each label tied to its own map position.
                var sign=p.X<Middle.X?-1:1;
                for(int dx=86;dx<=225;dx+=20)
                    if(Label(dc,title,p+new Vector(dx*sign,0),false,p))break;
            }
        }
        foreach(var g in markers.OrderBy(m=>m==active)){
            Point p=g.Center;bool single=g.Sites.Count==1;
            var color=g.Sites.All(s=>s.Shop)?light:g.Sites.All(s=>!s.Shop)?accent:Brushes.White;
            double radius=single?(g==active?10:7):13;
            if(g==active)dc.DrawEllipse(null,new Pen(light,1.7),p,radius+4,radius+4);
            dc.DrawEllipse(color,new Pen(baseColor,2),p,radius,radius);
            if(single)dc.DrawEllipse(ink,null,p,2.5,2.5);
            else{
                var text=Text(g.Sites.Count.ToString(),11,ink);
                dc.DrawText(text,new Point(p.X-text.Width/2,p.Y-text.Height/2));
            }
        }
    }
    protected override void OnRender(DrawingContext dc){
        var bounds=new Rect(RenderSize);
        dc.DrawRectangle(baseColor,null,bounds);
        if(scale<=0)return;
        double step=new[]{1d,2,5,10,20,50,100,200,500,1000,2000,5000,10000}.First(s=>s*scale>62);
        double spacing=step*scale;
        var o=Project(new Point(0,0));
        for(double x=o.X%spacing;x<ActualWidth;x+=spacing)dc.DrawLine(grid,new Point(x,0),new Point(x,ActualHeight));
        for(double y=o.Y%spacing;y<ActualHeight;y+=spacing)dc.DrawLine(grid,new Point(0,y),new Point(ActualWidth,y));
        var view=new Rect((-o.X)/scale,(-o.Y)/scale,ActualWidth/scale,ActualHeight/scale);
        dc.PushTransform(new MatrixTransform(scale,0,0,scale,o.X,o.Y));
        var widths=new[]{Math.Max(.9,scale*3),Math.Max(1,scale*4),Math.Max(1.45,scale*6),Math.Max(2.25,scale*8)};
        var pens=streets.Select((b,i)=>new Pen(b,widths[i]/scale){
            StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round}).ToArray();
        foreach(var tile in Roads){
            if(!tile.Bounds.IntersectsWith(view)||tile.Layer==0&&scale<.09)continue;
            dc.DrawGeometry(null,pens[tile.Layer],tile.Shape);
        }
        dc.Pop();
        DrawMarkers(dc);
        var meter=Text(step>=1000?(step/1000)+" km":step+" m",11,pale);
        double bottom=ActualHeight-16;
        dc.DrawRoundedRectangle(halo,null,new Rect(10,bottom-20,spacing+16,29),6,6);
        dc.DrawLine(new Pen(pale,1.5),new Point(18,bottom+3),new Point(18+spacing,bottom+3));
        dc.DrawText(meter,new Point(18+(spacing-meter.Width)/2,bottom-15));
    }
}
