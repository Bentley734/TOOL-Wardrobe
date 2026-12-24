using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class Studio {
    private ModelView? model;
    private Look? fit;
    private CancellationTokenSource? meshLoad,painting;
    private bool picking,dragging,panning,extracting,autoFace,moved,paintingOrbit,orbitAgain;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,Raster> previewPixels=new();
    private Point start;
    private Camera camera=new(0,0,1,0,0);
    private ViewFrame? shown;
    private int revision,displayed;
    private string? jumpFit,jumpMesh;
    private string reason="";
    private void SelectGarment(Print? p){
        picking=true;
        var looks=p?.VisibleLooks??Array.Empty<Look>();
        Fits.ItemsSource=looks;
        var terms=Search.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        Fits.SelectedItem=looks.FirstOrDefault(l=>l.item==jumpFit&&(jumpMesh==null||l.drawable==jumpMesh))??looks.OrderByDescending(l=>
            terms.Count(t=>l.Tags.Contains(t,StringComparison.OrdinalIgnoreCase))).FirstOrDefault();
        jumpFit=jumpMesh=null;
        picking=false;
        Pick();
    }
    private void GarmentChanged(object s,SelectionChangedEventArgs e){if(!picking&&ready)Pick();}
    private void CycleFit(object s,RoutedEventArgs e){
        int n=Fits.Items.Count;if(n>1)Fits.SelectedIndex=(Fits.SelectedIndex+(s==PrevFit?-1:1)+n)%n;
    }
    private void EditGarment(object sender,RoutedEventArgs e){
        if(fit==null||Archives.Working||!Archives.CanClose())return;
        Archives.FindGarment(fit.item,fit.source=="shop",fit.resource);
        ArchiveTab.IsChecked=true;
    }
    private void GarmentInfo(){
        var g=fit;
        GarmentShade.Visibility=g==null?Visibility.Collapsed:Visibility.Visible;
        GarmentShade.Content=g?.Category switch{
            "Caps" or "Other hats"=>"Hat color",
            "Shirts" or "Polos" or "T-shirts"=>"Shirt color",
            _=>"Color…"
        };
        FitCount.Text=g==null?"Flat print":$"{Fits.SelectedIndex+1} of {Fits.Items.Count}";
        NextFit.IsEnabled=PrevFit.IsEnabled=Fits.Items.Count>1;
        GarmentPicker.Visibility=g==null?Visibility.Collapsed:Visibility.Visible;
        Buy.Set(g?.item,g?.source=="shop");
        RefreshLayers();
        if(g!=null){
            var baked=Catalog.Styled(g)!=null;
            Material.Text=EmployeeFit(g)??((g.source=="shop"?"Shop":"Outfit")+"   ·   "+(baked?"Game fabric":"Preset shade"));
            Material.ToolTip=Fits.ToolTip=g.drawable+"\n"+g.Choice;
            Fabric.Visibility=!baked&&g.source=="shop"?Visibility.Visible:Visibility.Collapsed;
            Fabric.IsEnabled=!extracting;
            Fabric.Content=extracting?"Loading…":"Load fabric";
        }else{
            Material.Text=reason;Material.ToolTip=null;Fabric.Visibility=Visibility.Collapsed;
        }
    }
    private async void Pick(){
        var g=Fits.SelectedItem as Look;
        if(g!=null&&SameFit(g,fit)&&model!=null&&model.Styled==(Catalog.Styled(g)!=null)
            &&ReferenceEquals(g.All,model.Look.All)&&model.Canvases.ContainsKey(g.Key)){
            // The layer selection changed on the same model. Keep the current orbit.
            fit=g;GarmentInfo();Draw();return;
        }
        meshLoad?.Cancel();painting?.Cancel();
        var cancel=(meshLoad=new CancellationTokenSource()).Token;
        fit=g;
        model=null;shown=null;Surface.Source=null;
        reason=item==null?"":item.RawPage?"Full decoration texture   ·   Flat view":Catalog.Unclear.Contains(item.Key)?"The mesh had no visible print. Placement is unconfirmed.":Catalog.Kind(item.Key) switch{
            "skin"=>"Body or head graphic. No garment is linked.",
            "auxiliary"=>"Supporting texture. No direct garment print.",
            _=>"No verified garment for this print."
        };
        GarmentInfo();
        foreach(RadioButton b in Views.Children)b.IsEnabled=g!=null||b.Content.ToString()=="Print";
        bool prior=block;block=true;
        SetView(g==null?"Print":"Front");ResetCamera();
        block=prior;autoFace=g!=null;
        Waiting.Text=g==null?"":"Reading garment…";
        if(g==null)return;
        Draw();
        try{
            var linked=g.All.Select(d=>d.Key).Distinct().Select(key=>rows.Single(p=>p.Key==key)).ToArray();
            await Task.Delay(65,cancel);
            var next=await Task.Run(()=>new ModelView(g,linked,reader,cancel),cancel);
            if(cancel.IsCancellationRequested)return;
            model=next;Waiting.Text="";
            Draw();
        }catch(OperationCanceledException){}catch(Exception e){
            if(cancel.IsCancellationRequested)return;
            Waiting.Text="";
            reason="Model unavailable. "+e.Message.Split('\n')[0];
            Status.Text=reason;Material.Text=reason;SetView("Print");Draw();
        }
    }
    private async void GetFabric(object s,RoutedEventArgs e){
        if(fit is not Look target||extracting)return;
        extracting=true;GarmentInfo();Status.Text="Reading local fabric and stock artwork…";
        try{
            await Catalog.LoadFabric(target);
            if(Catalog.Styled(target)==null)throw new IOException("Matching fabric was not found for this cut.");
            if(SameFit(fit,target))Pick();
            Status.Text="Fabric cached on this PC.";
        }catch(Exception ex){Status.Text="Fabric unavailable   ·   "+ex.Message.Split('\n')[0];}
        finally{extracting=false;GarmentInfo();}
    }
    private void ResetCamera(){
        moved=false;
        float yaw=view switch{"Back"=>MathF.PI,"Left"=>MathF.PI*.5f,"Right"=>-MathF.PI*.5f,_=>0};
        camera=new Camera(yaw,view=="Top"?MathF.PI/2:view=="Bottom"?-MathF.PI/2:fit?.slot=="Hats"?.20f:0,1,0,0);autoFace=false;
    }
    private void FindInk(object s,RoutedEventArgs e){
        if(fit==null)return;
        SetView("Front");ResetCamera();autoFace=true;DrawSurface();
    }
    private void StartOrbit(object sender,MouseButtonEventArgs e){
        if(model==null||view=="Print")return;
        if(e.ClickCount>1){ResetCamera();DrawSurface();return;}
        autoFace=false;panning=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        start=e.GetPosition(Orbit);Orbit.CaptureMouse();dragging=true;e.Handled=true;
    }
    private void EndOrbit(object sender,MouseButtonEventArgs e){if(dragging)Orbit.ReleaseMouseCapture();}
    private void LostOrbit(object sender,MouseEventArgs e){if(dragging){dragging=false;DrawSurface();}}
    private void MoveOrbit(object sender,MouseEventArgs e){
        if(!dragging||e.LeftButton!=MouseButtonState.Pressed)return;
        var next=e.GetPosition(Orbit);var move=next-start;start=next;
        float side=(float)Math.Max(1,Math.Min(Orbit.ActualHeight,Orbit.ActualWidth));
        camera=panning?camera with {PanX=camera.PanX+(float)move.X/side,PanY=camera.PanY+(float)move.Y/side}:
            camera with {Yaw=camera.Yaw+(float)move.X*.012f,Tilt=Math.Clamp(camera.Tilt+(float)move.Y*.012f,-1.56f,1.56f)};
        moved=true;
        if(paintingOrbit)orbitAgain=true;else DrawSurface();
    }
    private void ZoomView(object sender,MouseWheelEventArgs e){
        if(model==null||view=="Print")return;
        autoFace=false;
        var p=e.GetPosition(Orbit);
        double side=Math.Max(1,Math.Min(Orbit.ActualHeight,Orbit.ActualWidth));
        float x=(float)((p.X-Orbit.ActualWidth/2)/side),y=(float)((p.Y-Orbit.ActualHeight/2)/side);
        float scale=Math.Clamp(camera.Scale*MathF.Pow(1.15f,e.Delta/120f),.65f,6);
        float ratio=scale/camera.Scale;
        camera=camera with {Scale=scale,PanX=x+(camera.PanX-x)*ratio,PanY=y+(camera.PanY-y)*ratio};
        DrawSurface();e.Handled=true;
    }
    private async void DrawSurface(){
        int version=++revision;
        bool flat=view=="Print"||fit==null;
        Orbit.Cursor=flat?Cursors.Arrow:Cursors.SizeAll;
        Surface.Visibility=Waiting.Visibility=flat?Visibility.Collapsed:Visibility.Visible;
        Flat.Visibility=flat?Visibility.Visible:Visibility.Collapsed;
        Locate.Visibility=fit==null?Visibility.Collapsed:Visibility.Visible;
        Guides.Visibility=flat?Visibility.Collapsed:Visibility.Visible;
        painting?.Cancel();
        var trying=Before.IsChecked==true?null:trial;
        Locate.IsEnabled=fit!=null&&(trying!=null||!IsHidden(fit,fit.Key)&&(Before.IsChecked==true||(item?.Pending?.Mode??item?.Installed)!="HIDE"));
        if(flat){
            Flat.Show(VisiblePrint());
            OrbitHelp.Text=fit==null?reason:"Flat artwork   ·   Select a camera angle for placement";
            displayed=version;return;
        }
        Flat.Show(null);
        if(model is not ModelView scene){OrbitHelp.Text="";return;}
        var cancel=(painting=new CancellationTokenSource()).Token;
        bool stock=Before.IsChecked==true,area=Guides.IsChecked==true;
        var pose=camera;
        bool fast=dragging;
        if(fast)paintingOrbit=true;
        var active=fit!;
        bool selectedOff=trying==null&&IsHidden(active,active.Key);
        bool orient=autoFace&&Locate.IsEnabled;
        var inputs=active.All.Where(d=>!IsHidden(active,d.Key)||trying!=null&&d.Key==active.Key).Select(d=>{
            var p=rows.Single(r=>r.Key==d.Key);
            var canvas=scene.Canvases[p.Key];
            var draft=p==item&&trying!=null?trying:p.Pending;
            var mode=stock?"STOCK":draft?.Mode??p.Installed;
            var raw=mode switch{"STOCK"=>canvas.Stock,"TOOL"=>canvas.Tool,_=>canvas.Live};
            var edit=mode=="IMAGE"?draft?.Preview:null;
            bool expanded=!stock&&(draft?.Expanded??(p==item&&installedLayout?.Expanded==true));
            var box=p.Area(expanded);
            return (d,p,raw,edit,box,expanded,blank:mode=="HIDE",ink:mode=="STOCK"?scene.StockColors.GetValueOrDefault(d):null);
        }).Where(a=>!a.blank).ToArray();
        try{
            var result=await Task.Run(()=>{
                var layers=inputs.Select(a=>new InkLayer(a.d,a.edit==null?a.raw:previewPixels.GetValue(a.edit,b=>new Raster(b)),
                    a.p.W,a.p.H,a.edit==null?0:a.box.X,a.edit==null?0:a.box.Y,a.d.Key==active.Key,a.p,a.ink,a.expanded)).ToArray();
                int face=0;
                if(orient){
                    int score=0;
                    Camera Facing(int n)=>n<4?pose with {Yaw=n*MathF.PI/2}:pose with {Yaw=0,Tilt=n==4?MathF.PI/2:-MathF.PI/2};
                    for(int idx=0;idx<6;idx++){
                        if(idx==4&&score>20&&!scene.Look.drawable.StartsWith("shoes"))break;
                        var trial=Facing(idx);
                        var sample=scene.Draw(trial,layers,false,false,164,cancel);
                        if(sample.InkPixels>score){score=sample.InkPixels;face=idx;}
                    }
                    pose=Facing(face);
                }
                return (face,image:scene.Draw(pose,layers,stock,area,fast?416:1100,cancel));
            },cancel);
            if(cancel.IsCancellationRequested||version!=revision)return;
            if(orient){
                bool was=block;block=true;
                SetView(new[]{"Front","Left","Back","Right","Top","Bottom"}[result.face]);
                camera=pose;block=was;autoFace=false;
            }
            shown=result.image;Surface.Source=shown.Image;displayed=version;
            OrbitHelp.Text=trying==null&&active.All.All(d=>IsHidden(active,d.Key))?"Prints hidden   ·   Choose Show all to see them":
                selectedOff?"Selected print hidden   ·   Use its eye to show it":
                !Locate.IsEnabled?"Blank print   ·   Drop an image to replace it":
                shown.InkPixels==0&&(!stock||!scene.Styled||scene.Aligned>0||active.Partner!=null)?
                "Print out of view   ·   Rotate or enable UV area":
                area&&inputs.Any(a=>a.d.Key==active.Key&&a.expanded)?"Green   ·   Original area      Cyan   ·   Extra mapped area":
                active.layers.Any(l=>l.Estimated)?"Estimated placement   ·   Check in game":
                shown.ExtraInkPixels>0?"Ink extends beyond the original print area":
                "Drag to rotate    ·    Scroll to zoom    ·    Shift + drag to pan";
            OrbitHelp.ToolTip="Double-click to reset the current angle.";
        }catch(OperationCanceledException){}catch(Exception ex){
            if(version==revision){Surface.Source=null;Status.Text=ex.Message;SetView("Print");}
        }finally{
            if(fast){
                paintingOrbit=false;bool more=orbitAgain;orbitAgain=false;
                if(more&&dragging&&version==revision)DrawSurface();
            }
        }
    }
}
