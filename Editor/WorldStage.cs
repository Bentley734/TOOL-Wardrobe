using System;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class WorldBrowser {
    private WorldGeometry? scene;
    private int modelIndex;
    private Camera orbit=new(0,0,1,0,0);
    private Point? grabbed;
    private bool focus=true;
    internal bool Indexing=>setup!=null;
    private static readonly Lazy<HashSet<string>> isolated=new(()=>{
        var path=WorldCatalog.Local("prefer-solo.tsv");
        return File.Exists(path)?File.ReadLines(path).ToHashSet():new HashSet<string>();
    });
    private CancellationTokenSource? meshToken,frameToken;
    private bool orbitPending,checkVisibility;
    private static string Node=>Path.Combine(Packs.Root,"tools","node","node.exe");
    private static string JoinScript=>Path.Combine(Packs.Root,"tools","catalog","world.cjs");
    private static bool SetupAvailable=>File.Exists(JoinScript)&&File.Exists(Node)&&File.Exists(WorldCatalog.Six)&&!File.Exists(Path.Combine(WorldCatalog.Home,"world.tsv"));
    private CancellationTokenSource? setup;
    private async void BuildModels(object sender,RoutedEventArgs e){
        if(setup!=null){setup.Cancel();return;}
        if(Working||loading)return;
        if(MessageBox.Show(Window.GetWindow(this),
            "Index local world models?\n\nViceLine Studio will read game archives to match textures to objects. The first scan takes several minutes. You can keep browsing while it runs. Models are loaded as needed.\n\nKeep the game closed while building the index.",
            "ViceLine Studio   ·   World models",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        setup=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var ct=setup.Token;
        Rescan.IsEnabled=false;
        IndexModels.Content="Cancel 3D setup";
        Sync();
        try{
            Directory.CreateDirectory(WorldCatalog.Home);
            var temp=WorldCatalog.Local(Guid.NewGuid().ToString("N")+".tsv");
            string[] args={"--game",WorldCatalog.Game,"--work",WorldCatalog.Cache,"--quiet"};
            Report("3D setup   ·   1 of 3   ·   Finding game objects…");
            await WorldGeometry.Command(WorldCatalog.Six,args.Concat(new[]{"index","levels","packs","textures","data","common"}),ct);
            Report("3D setup   ·   2 of 3   ·   Matching materials…");
            await WorldGeometry.Command(WorldCatalog.Six,args.Concat(new[]{"texture-users","levels","packs"}),ct);
            Report("3D setup   ·   3 of 3   ·   Organizing the catalog…");
            await WorldGeometry.Command(Node,new[]{JoinScript,WorldCatalog.Game,WorldCatalog.Cache,temp},ct);
            ct.ThrowIfCancellationRequested();
            if(!File.Exists(temp)||new FileInfo(temp).Length==0)throw new IOException("No object links were found.");
            File.Move(temp,WorldCatalog.Local("world.tsv"),true);
            Scan();
        }catch(OperationCanceledException){Report("3D setup cancelled. You can restart it later.");}
        catch(Exception ex){Failure(ex);}
        finally{setup.Dispose();setup=null;Rescan.IsEnabled=!loading;IndexModels.Content="Set up 3D models";Sync();}
    }
    private void StopObject(){
        grabbed=null;Orbit.ReleaseMouseCapture();
        pickingFrame=null;fixedFraming=null;surfaceLinks=null;ClearSurfaceHint();
        meshToken?.Cancel();frameToken?.Cancel();orbitPending=false;scene=null;ObjectImage.Source=null;
    }
    private bool Open3D=>Stage.Visibility==Visibility.Visible;
    private void BackToLibrary(object sender,RoutedEventArgs e){
        pendingSurface=null;
        Stage.Visibility=Visibility.Collapsed;
        StopObject();Solo.IsChecked=false;
        ViewModel.Content="View in 3D";
        if(selected!=null)ViewModel.Visibility=selected.HasModel?Visibility.Visible:Visibility.Collapsed;
    }
    private void OpenTile(object sender,MouseButtonEventArgs e){
        if(selected?.HasModel==true)ModelClick(sender,e);
        else Magnify(sender,e);
    }
    private void ModelClick(object sender,RoutedEventArgs e){
        if(Open3D){BackToLibrary(this,e);return;}
        if(searching||selected?.HasModel!=true)return;
        EnableSurfaceHints();
        Stage.Visibility=Visibility.Visible;
        ViewModel.Content="Back to texture library";
        Stage.Focusable=true;Stage.Focus();
        ChangeObject(selected);
    }
    private void ChangeObject(WorldTexture? t){
        var pick=pendingSurface;
        pendingSurface=null;
        StopObject();modelIndex=(Tiles.SelectedItem as Card)?.Preferred??0;
        ViewModel.Visibility=t?.HasModel==true||Open3D?Visibility.Visible:Visibility.Collapsed;
        PlateNote.Visibility=t?.IsPlate==true?Visibility.Visible:Visibility.Collapsed;
        if(!Open3D)return;
        if(t==null){BackToLibrary(this,new RoutedEventArgs());return;}
        int position=page*PerPage+Tiles.SelectedIndex;
        CursorLabel.Text=$"{position+1:N0} / {filtered.Length:N0}";
        LastTexture.IsEnabled=position>0;
        NextTexture.IsEnabled=position+1<filtered.Length;
        if(pick!=null&&ReferenceEquals(pick.Texture,t)&&t.Links?.IndexOf(pick.Link) is >=0 and var index){
            modelIndex=index;
            LoadObject(pick);
        }else LoadObject();
    }
    private void WalkTexture(object sender,RoutedEventArgs e){
        if(searching||Working||!Open3D)return;
        int pos=page*PerPage+Tiles.SelectedIndex+(sender==LastTexture?-1:1);
        if(pos<0||pos>=filtered.Length)return;
        if(pos/PerPage!=page)ShowPage(pos/PerPage,pos%PerPage);
        else Tiles.SelectedIndex=pos%PerPage;
    }
    private void CycleModel(object sender,RoutedEventArgs e){
        if(selected?.Links is not {Count:>1} list)return;
        modelIndex=(modelIndex+list.Count+(sender==PrevModel?-1:1))%list.Count;
        LoadObject();
    }
    private async void LoadObject(SurfaceSelection? pick=null){
        StopObject();
        var links=selected?.Links;
        NextModel.IsEnabled=PrevModel.IsEnabled=links?.Count>1;
        ModelCount.Text=links?.Count>0?$"{modelIndex+1} of {links.Count}":"";
        if(links==null||links.Count==0){
            ModelName.Text="Texture only";ModelName.ToolTip=null;ModelStatus.Text="No 3D surface is linked to this texture.";
            return;
        }
        var link=links[modelIndex];
        Solo.IsChecked=pick==null&&isolated.Value.Contains(link.Hash+"\t"+link.Asset);
        ModelName.Text=link.Caption;ModelName.ToolTip=link.Model+"\n"+link.Asset;
        ModelStatus.ToolTip=null;ModelStatus.Text="Loading geometry…";
        using var request=meshToken=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var ct=request.Token;
        var slow=SlowNotice(ct);
        try{
            var library=lib;
            var result=await WorldGeometry.Load(link,ct);
            var index=await Task.Run(()=>SurfaceIndex(library,link.Asset),ct);
            if(ct.IsCancellationRequested)return;
            surfaceLinks=index;
            scene=result;
            ModelStatus.Text="";
            if(pick!=null){
                // The new texture has a different bounding box. Preserve the
                // original projection as well as the camera until a reset.
                orbit=pick.Camera;fixedFraming=pick.Framing;
                focus=false;checkVisibility=false;
                RenderObject();
            }else ResetView(true);
        }catch(OperationCanceledException){if(!ct.IsCancellationRequested)ModelStatus.Text="The model took too long to load.";}
        catch(Exception ex){
            if(ct.IsCancellationRequested)return;
            ModelStatus.Text=links.Count>1?"No matching surface in this model.\nTry the next model below.":"No supported 3D surface here.\nThe full image is still available on the right.";
            ModelStatus.ToolTip=ex.Message;Report(ex.Message.Split('\n')[0]);
        }finally{
            if(meshToken==request)meshToken=null;
        }
    }
    private async Task SlowNotice(CancellationToken ct){
        try{await Task.Delay(950,ct);
            if(!ct.IsCancellationRequested&&scene==null&&ModelStatus.Text=="Loading geometry…")
                ModelStatus.Text="Reading this model from the game…\nViceLine Studio will keep it for next time.";
        }catch(OperationCanceledException){}
    }
    private void ResetView(bool target){
        if(scene==null)return;
        fixedFraming=null;
        focus=target;
        checkVisibility=target&&Solo.IsChecked!=true;
        // The menu boards are flat 16:9 panels. Face them squarely so
        // lettering is level and users can judge the actual on-screen fit.
        orbit=selected?.CounterScreen==true
            ?new Camera(scene.Front,scene.Tilt,1.12f,0,0)
            :new Camera(scene.Front-.32f,scene.Tilt+.13f,.97f,0,0);
        RenderObject();
    }
    private void AimModel(object sender,RoutedEventArgs e)=>ResetView(true);
    private void WholeModel(object sender,RoutedEventArgs e){Solo.IsChecked=false;ResetView(false);}
    private void Isolate(object sender,RoutedEventArgs e){checkVisibility=false;RenderObject();}
    private void StageSized(object sender,SizeChangedEventArgs e)=>RenderObject();
    private void GrabObject(object sender,MouseButtonEventArgs e){
        if(scene==null||e.Handled)return;
        if(e.ClickCount==2){ResetView(focus);return;}
        if(!Orbit.CaptureMouse())return;
        ClearSurfaceHint();
        checkVisibility=false;grabbed=e.GetPosition(Orbit);
        dragging=Keyboard.Modifiers!=ModifierKeys.None;e.Handled=true;
    }
    private void ReleaseObject(object sender,MouseButtonEventArgs e){
        if(grabbed==null)return;
        bool click=!dragging&&Orbit.IsMouseCaptured&&Keyboard.Modifiers==ModifierKeys.None&&
            !Moved(e.GetPosition(Orbit)-grabbed.Value);
        grabbed=null;Orbit.ReleaseMouseCapture();e.Handled=true;
        if(click)PickSurface(e.GetPosition(ObjectImage));
        else RenderObject();
    }
    private void OrbitObject(object sender,MouseEventArgs e){
        if(grabbed==null){
            if(ReferenceEquals(e.OriginalSource,ObjectImage))SurfaceHint(e.GetPosition(ObjectImage));
            return;
        }
        if(e.LeftButton!=MouseButtonState.Pressed||scene==null)return;
        var p=e.GetPosition(Orbit);var d=p-grabbed.Value;
        if(!dragging&&!Moved(d))return;
        dragging=true;grabbed=p;
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            orbit=orbit with {PanX=orbit.PanX+(float)(d.X/Orbit.ActualWidth),PanY=orbit.PanY+(float)(d.Y/Orbit.ActualHeight)};
        else orbit=orbit with {Yaw=orbit.Yaw+(float)d.X*.009f,Tilt=orbit.Tilt+(float)d.Y*.009f};
        RenderObject();
    }
    private void ZoomObject(object sender,MouseWheelEventArgs e){
        if(scene==null)return;
        if(grabbed!=null)dragging=true;
        orbit=orbit with {Scale=Math.Clamp(orbit.Scale*(e.Delta>0?1.16f:1/1.16f),.08f,40)};
        checkVisibility=false;e.Handled=true;RenderObject();
    }
    private async void RenderObject(){
        if(scene==null||!Open3D||Texture.Source is not BitmapSource im||Orbit.ActualWidth<1||Orbit.ActualHeight<1)return;
        // Finish a frame while dragging, then draw the newest position.
        // Cancelling on every mouse event can starve complex models.
        bool moving=grabbed!=null&&dragging;
        if(moving&&frameToken is {IsCancellationRequested:false}){orbitPending=true;return;}
        frameToken?.Cancel();orbitPending=false;
        using var request=frameToken=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var ct=request.Token;
        var mesh=scene;var camera=orbit;bool solo=Solo.IsChecked==true;
        var framing=fixedFraming??mesh.Frame(focus);
        double factor=Math.Min(moving?.88:1.65,(moving?680:1400)/Math.Max(Orbit.ActualWidth,Orbit.ActualHeight));
        int w=Math.Max(16,(int)(factor*Orbit.ActualWidth)),h=Math.Max(16,(int)(factor*Orbit.ActualHeight));
        try{
            if(!moving)await Task.Delay(25,ct);
            bool test=checkVisibility,obscured=false;
            int[]? ids=moving?null:new int[w*h];
            var result=await Task.Run(()=>mesh.Render(camera,im,framing,solo,w,h,ct,test?()=>obscured=true:null,ids),ct);
            if(ct.IsCancellationRequested)return;
            if(checkVisibility&&obscured){Solo.IsChecked=true;return;}
            ClearSurfaceHint();
            checkVisibility=false;ObjectImage.Source=result;ModelStatus.Text="";
            pickingFrame=ids==null?null:new SurfaceFrame(result,ids,camera,framing);
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!ct.IsCancellationRequested){ModelStatus.Text="Could not render this model.";Failure(ex);}}
        finally{
            if(frameToken==request){
                frameToken=null;
                if(orbitPending&&!ct.IsCancellationRequested)RenderObject();
            }
        }
    }
}
