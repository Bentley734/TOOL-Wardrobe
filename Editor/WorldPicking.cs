using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class WorldBrowser {
    // Keep the hit map tied to the displayed frame. A camera change or
    // cancelled background render must never swap just one of the two.
    private sealed record SurfaceFrame(BitmapSource Image,int[] Ids,Camera Camera,WorldGeometry.Framing Framing){
        internal int At(Point p,double width,double height){
            // Account for the letterboxing of Image.Stretch="Uniform".
            double scale=Math.Min(width/Image.PixelWidth,height/Image.PixelHeight);
            if(!double.IsFinite(scale)||scale<=0)return 0;
            int x=(int)Math.Floor((p.X-width/2)/scale+Image.PixelWidth*.5);
            int y=(int)Math.Floor((p.Y-height/2)/scale+Image.PixelHeight*.5);
            return (uint)x<Image.PixelWidth&&(uint)y<Image.PixelHeight?Ids[y*Image.PixelWidth+x]:0;
        }
    }
    private sealed record SurfaceSelection(WorldTexture Texture,WorldLink Link,Camera Camera,WorldGeometry.Framing Framing);
    private SurfaceFrame? pickingFrame;
    private SurfaceSelection? pendingSurface;
    private WorldGeometry.Framing? fixedFraming;
    private ILookup<string,(WorldTexture Texture,WorldLink Link)>? surfaceLinks;
    private bool dragging;
    private static bool Moved(Vector delta)=>Math.Abs(delta.X)>=SystemParameters.MinimumHorizontalDragDistance||
        Math.Abs(delta.Y)>=SystemParameters.MinimumVerticalDragDistance;

    // Build a small index once on model load, never scan the catalog on
    // mouse movement. Replaced along with the image when changing models.
    private static ILookup<string,(WorldTexture Texture,WorldLink Link)> SurfaceIndex(WorldLibrary library,string asset){
        IEnumerable<(WorldTexture Texture,WorldLink Link)> Links(){
            foreach(var t in library.Textures){
                if(t.Links==null)continue;
                foreach(var link in t.Links)
                    if(link.Hash.Length>0&&link.Asset==asset)yield return (t,link);
            }
        }
        return Links().ToLookup(pair=>pair.Link.Hash,StringComparer.OrdinalIgnoreCase);
    }
    // The catalog re-checks each link against the pack's key table at load.
    // Intersect that list with the actual material on this exact model. A
    // name, a store-local number or a similar-looking image is insufficient.
    private List<SurfaceSelection> SurfaceChoices(SurfaceFrame frame,int id){
        var choices=new List<SurfaceSelection>();
        if(scene==null||selected?.Links==null||id==0)return choices;
        var here=selected.Links[modelIndex];
        var layers=scene.LayersAt(id).ToArray();
        if(layers.Length==0)return choices;
        if(here.Slot=="plate"){
            // All plate designs share a dynamic binding with no texture hash.
            if(layers.Any(l=>l.Slot=="plate"))choices.Add(new(selected,here,frame.Camera,frame.Framing));
            return choices;
        }
        if(surfaceLinks==null)return choices;
        foreach(var layer in layers){
            foreach(var (t,link) in surfaceLinks[layer.Hash]){
                if(layer.Store.Length!=0&&!string.Equals(layer.Store,t.Pack.Name,StringComparison.OrdinalIgnoreCase))continue;
                choices.Add(new(t,link,frame.Camera,frame.Framing));
            }
        }
        return choices;
    }
    private int hoverId;
    private readonly TextBlock hoverText=new(){
        Foreground=Brushes.White,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis
    };
    private readonly Border hoverBadge=new(){
        IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center,
        Margin=new Thickness(10,12,10,0),Padding=new Thickness(12,7,12,7),CornerRadius=new CornerRadius(7),
        Background=new SolidColorBrush(Color.FromArgb(235,32,34,39)),Visibility=Visibility.Collapsed
    };
    private void EnableSurfaceHints(){
        if(hoverBadge.Parent!=null||Orbit.Child is not Grid panel)return;
        hoverBadge.Child=hoverText;
        panel.Children.Add(hoverBadge);
        ObjectImage.MouseLeave+=(_,_)=>ClearSurfaceHint();
        Orbit.LostMouseCapture+=(_,_)=>{
            if(grabbed==null||Orbit.IsMouseCaptured)return;
            grabbed=null;RenderObject();
        };
    }
    private void ClearSurfaceHint(){
        hoverId=0;hoverBadge.Visibility=Visibility.Collapsed;
    }
    private void SurfaceHint(Point p){
        var frame=pickingFrame;
        if(frame==null||searching||Working)return;
        int id=frame.At(p,ObjectImage.ActualWidth,ObjectImage.ActualHeight);
        if(id==hoverId)return;
        if(id==0){ClearSurfaceHint();return;}
        hoverId=id;
        var choices=SurfaceChoices(frame,id);
        string Describe(WorldTexture t)=>t.Name+"   ·   "+t.Code;
        hoverText.Text=choices.Count switch{
            0=>"No linked color texture",
            1=>(ReferenceEquals(choices[0].Texture,selected)?"Selected   ·   ":"")+Describe(choices[0].Texture),
            _=>choices.Count+" textures   ·   Click to choose a layer"
        };
        hoverBadge.Visibility=Visibility.Visible;
    }
    private void PickSurface(Point location){
        if(!Open3D||loading||searching||Working||scene==null||selected==null)return;
        var frame=pickingFrame;
        if(frame==null||!ReferenceEquals(ObjectImage.Source,frame.Image)){
            Report("The model is updating. Click again when it settles.");return;
        }
        int id=frame.At(location,ObjectImage.ActualWidth,ObjectImage.ActualHeight);
        if(id==0){Report("Click a visible surface on the model to select its texture.");return;}
        var choices=SurfaceChoices(frame,id);
        if(choices.Count==0){
            Report("No editable color texture is linked to this surface. The current selection is unchanged.");
            return;
        }
        if(choices.Count==1){SelectSurface(frame,choices[0]);return;}
        // Several layers can share a surface. Never silently choose between
        // the graphic and its backing, or among duplicate store records.
        var menu=new ContextMenu{PlacementTarget=Orbit,Placement=PlacementMode.MousePoint};
        foreach(var choice in choices){
            var t=choice.Texture;
            string role=choice.Link.Slot switch{
                "diffusetex2" or "diffusetex3" or "dirtdiffusetex"=>"Overlay",
                "emissivetex" or "emissiveanimatedtexture"=>"Illumination",
                _=>"Color"
            };
            var item=new MenuItem{
                Header=new TextBlock{Text=$"{role}   ·   {t.Name}   ·   {t.Code}",MaxWidth=500,
                    TextTrimming=TextTrimming.CharacterEllipsis},
                ToolTip=t.Key+"   ·   "+t.Size,IsChecked=ReferenceEquals(t,selected)
            };
            item.Click+=(_,_)=>SelectSurface(frame,choice);
            menu.Items.Add(item);
        }
        Report("Several textures share this surface. Choose a layer to edit.");
        menu.IsOpen=true;
    }
    private void SelectSurface(SurfaceFrame frame,SurfaceSelection pick){
        if(!Open3D||loading||searching||Working||!ReferenceEquals(frame,pickingFrame))return;
        var target=pick.Texture;
        if(ReferenceEquals(target,selected)){
            Report("Already selected   ·   "+target.Name+"   ·   "+target.Code);return;
        }
        // Always route through the normal tile selection path. This cancels a
        // pending decode, binds the correct draft and gates Apply until ready.
        pendingSurface=pick;
        int pos=Array.FindIndex(filtered,t=>ReferenceEquals(t,target));
        if(pos<0)OpenFilter("all","",keep:target.Key,stayOnModel:true);
        else if(pos/PerPage==page)Tiles.SelectedIndex=pos%PerPage;
        else ShowPage(pos/PerPage,pos%PerPage);
        Report((pos<0?"Switched to All textures":"Selected surface")+"   ·   "+target.Name+"   ·   "+target.Code);
    }
}
