using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Atelier;

public partial class WorldBrowser {
    // Runs on the local Taco Bomb interior. This exercises the actual shader
    // material table, renderer, WPF navigation and draft binding without Apply.
    internal void CheckSurfacePicking(Action<string,int,int> renderShot){
        void Check(bool ok,string reason){
            if(!ok)throw new InvalidOperationException($"Surface pick · {reason} · {selected?.Key} · {Status.Text} · {ModelStatus.Text}");
        }
        void Wait(Func<bool> ready){
            var deadline=DateTime.UtcNow.AddSeconds(90);
            var frame=new DispatcherFrame();
            var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
            tick.Tick+=(_,_)=>{if(ready()||DateTime.UtcNow>=deadline)frame.Continue=false;};
            tick.Start();Dispatcher.PushFrame(frame);tick.Stop();
            Check(ready(),"Timed out");
        }
        void Ready(){
            Wait(()=>!searching&&current!=null&&(pickingFrame!=null||ModelStatus.Text.StartsWith("No ")));
            ObjectImage.UpdateLayout();
            Check(pickingFrame!=null,"No frame");
        }
        Point Coords(SurfaceFrame f,int pixel){
            int w=f.Image.PixelWidth,h=f.Image.PixelHeight;
            double scale=Math.Min(ObjectImage.ActualWidth/w,ObjectImage.ActualHeight/h);
            return new Point(ObjectImage.ActualWidth/2+(pixel%w+.5-w*.5)*scale,
                ObjectImage.ActualHeight/2+(pixel/w+.5-h*.5)*scale);
        }
        Wait(()=>!loading&&!searching&&selected!=null&&current!=null);
        Check(Drafts==0,"Expected clean drafts");
        var t=lib.Textures.Single(t=>t.Key=="ttdb_interiors_2_3.ttpf#323");
        OpenFilter("all",t.Pack.Name+" #"+t.Id,t.Key);
        Wait(()=>!searching&&selected==t&&current!=null);
        Check(filtered.Length==1&&t.HasModel,"Need a single linked Taco Bomb poster");
        drafts.Add(t.Key,new WorldDraft{Source=current,File="Surface test.png"});
        BindDraft(true);
        Check(CanApply,"Missing draft");
        ModelClick(this,new RoutedEventArgs());UpdateLayout();
        Ready();
        WholeModel(this,new RoutedEventArgs());
        var first=pickingFrame;
        Wait(()=>pickingFrame!=first&&pickingFrame!=null);
        Ready();
        renderShot("PickBefore",1380,910);
        Wait(()=>frameToken==null);
        var start=pickingFrame!;
        var visible=start.Ids.Distinct().Where(id=>id!=0)
            .Select(id=>(id,options:SurfaceChoices(start,id)))
            .Where(hit=>hit.options.Count==1).ToArray();
        var other=visible.FirstOrDefault(hit=>hit.options[0].Texture!=t);
        Check(other.id!=0,"Need another visible material");
        var pick=other.options![0];
        Point point=Coords(start,Array.IndexOf(start.Ids,other.id));
        Check(start.At(point,ObjectImage.ActualWidth,ObjectImage.ActualHeight)==other.id,"Wrong UV under cursor");
        Check(start.At(new Point(1,1),start.Image.PixelWidth*2,start.Image.PixelHeight)==0,"Letterbox hit");
        Check(!Moved(new Vector(0,0))&&Moved(new Vector(30,0)),"Drag threshold");
        PickSurface(new Point(-1,-1));
        Check(selected==t&&CanApply,"Empty click changed selection");
        SurfaceHint(point);
        Check(hoverBadge.Visibility==Visibility.Visible&&hoverText.Text.Contains(pick.Texture.Code),"Missing surface hint");
        renderShot("PickHover",1380,910);
        PickSurface(point);
        Wait(()=>!searching&&selected==pick.Texture);
        Ready();
        Check(selected!.Links![modelIndex].Asset==pick.Link.Asset&&Open3D,"Changed model");
        Check(orbit==start.Camera&&pickingFrame!.Framing==start.Framing,"Camera jump");
        Check(!CanApply&&Draft==null&&drafts.ContainsKey(t.Key)&&
            (Tiles.SelectedItem as Card)?.Item==selected,"Leaked draft or stale selection");
        renderShot("PickAfter",1380,910);
        Wait(()=>frameToken==null);
        var next=pickingFrame!;
        var old=next.Ids.Distinct().FirstOrDefault(id=>id!=0&&SurfaceChoices(next,id) is {Count:1} choices&&choices[0].Texture==t);
        Check(old!=0,"Initial surface became unavailable");
        PickSurface(Coords(next,Array.IndexOf(next.Ids,old)));
        Wait(()=>!searching&&selected==t);Ready();
        Check(CanApply&&Draft?.File=="Surface test.png","Draft lost on return");
        SelectSurface(start,pick);
        Check(selected==t,"Stale hit changed selection");
        ResetDraft(Discard,new RoutedEventArgs());
        BackToLibrary(this,new RoutedEventArgs());
        Check(!Open3D&&pickingFrame==null&&Drafts==0,"Stale preview");
    }
}
