using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Atelier;

public partial class Studio : Window {
    [STAThread] public static int Main(string[] args) {
        var application=new Application();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(application.Dispatcher));
        bool check=args.Contains("--check");
        StudioTheme.Load(ThemeFile).Show();
        using var mutex=new Mutex(false,@"Local\Threadline-Wardrobe-Editor");
        try{
            try{if(!mutex.WaitOne(0))throw new IOException("ViceLine Studio is already open.");}catch(AbandonedMutexException){}
            var window=new Studio();
            if(check&&args.Contains("--stores")){window.CheckStores();return 0;}
            if(check&&args.Contains("--drafts")){window.CheckWorld();return 0;}
            if(check&&args.Contains("--atlas")){window.CheckAtlas();return 0;}
            if(check&&args.Contains("--links")){window.CheckLinks();return 0;}
            if(check&&args.Contains("--projects")){window.CheckProjects();return 0;}
            if(check&&args.Contains("--mods")){window.CheckMods();return 0;}
            if(check){
                if(args.Contains("--finder")){window.CheckFinder();return 0;}
                if(args.Contains("--archives")){window.Archives.Check();window.CheckArchiveNavigation();return 0;}
                window.Test();if(args.Contains("--world"))window.CheckWorld();return 0;
            }
            return application.Run(window);
        }catch(Exception e){
            if(check)File.WriteAllText(Path.Combine(Packs.Editor,"check-error.txt"),e.ToString());
            else MessageBox.Show(e.Message,"ViceLine Studio",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }

    private readonly string[] kinds={"Front","Back","Left","Right","Top","Bottom","Print"};
    private bool ready,block,busy,verified,scanning;
    private int serial;
    private string view="Front";
    private Print? item;
    private BitmapSource? installed,original;
    private Draft? installedLayout;
    private bool detailReady,firstAdjustment;
    private (double Size,double X,double Y,int Ink,bool Expanded) proposed;
    private List<Print> rows=new();
    private Snapshot state=Packs.Current();
    private static readonly object reader=new();
    private static string Scratch=>Path.Combine(Packs.Editor,"Preview");
    private readonly DispatcherTimer delay=new(){Interval=TimeSpan.FromMilliseconds(50)};
    public Studio(){
        InitializeComponent();
        PreviewMouseLeftButtonDown+=(_,_)=>gesture=null;
        PreviewMouseLeftButtonUp+=(_,_)=>gesture=null;
        var work=SystemParameters.WorkArea;
        Width=Math.Min(Width,work.Width);Height=Math.Min(Height,work.Height);
        rows=Print.Read(state);IndexUniforms();
        Directory.CreateDirectory(Scratch);
        foreach(string kind in kinds){
            var choice=new RadioButton{Content=kind,GroupName="Garment",IsChecked=kind=="Front",Padding=new Thickness(11,8,11,8)};
            choice.Checked+=(_,_)=>{view=kind;ResetCamera();Draw();};
            choice.Click+=(_,_)=>{if(choice.IsChecked==true&&(camera.Scale!=1||camera.PanX!=0||camera.PanY!=0||moved)){ResetCamera();DrawSurface();}};
            Views.Children.Add(choice);
        }
        delay.Tick+=(_,_)=>{delay.Stop();if(!block&&item!=null&&item.Pending?.Mode=="IMAGE")RenderEdit();};
        InitGarments();InitArtwork();ready=true;
        World.IndexComplete+=BusinessWorldReady;
        InitFinder();
        InitThemes();
        Populate();
        if(Models.IsEnabled)_=InitStores();
        InitProjects();
        Loaded+=async (_,_)=>await VerifyLive();
    }
    private async Task VerifyLive(){
        if(scanning)return;
        scanning=true;
        try{
            Status.Text="Verifying installed packs…";Buttons();
            await Task.Run(()=>Packs.Verify(state));verified=true;
            Status.Text="Packs verified   ·   Drop an image to queue a replacement";
        }catch(Exception ex){verified=false;Status.Text="Preview only   ·   "+ex.Message.Split('\n')[0];}
        finally{scanning=false;Buttons();}
    }
    private void Buttons(){
        if(!ready)return;
        int count=rows.Count(p=>p.Pending!=null);
        Queued.Text=count+" queued";
        Apply.IsEnabled=trial==null&&count>0&&verified&&!busy&&!scanning;
        Undo.IsEnabled=trial==null&&state.Last!=""&&verified&&!busy&&!scanning&&count==0;
        ResetAll.Visibility=state.Last==""||state.Changes.Count==0&&state.Hashes.SequenceEqual(baselineHashes)?Visibility.Collapsed:Visibility.Visible;
        ResetAll.IsEnabled=Undo.IsEnabled;
        Discard.IsEnabled=trial==null&&item?.Pending!=null;
        Workspace.IsEnabled=!busy;
        Sections.IsEnabled=!busy&&!World.Working&&!Archives.Working;
        HistoryButtons();
    }
    private readonly string[] baselineHashes=Packs.Manifest(Packs.Tool("hashes.csv"));
    private bool PairsOnly=>false;
    private void Populate(Print? prefer=null,bool matchFit=false){
        var previous=item;
        var tokens=Search.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        Hint.Visibility=tokens.Length==0?Visibility.Visible:Visibility.Hidden;
        Clear.Visibility=tokens.Length>0?Visibility.Visible:Visibility.Collapsed;
        string type=SelectedType;
        bool pairs=PairsOnly;
        foreach(var row in rows)row.FilterLooks(type,pairs);
        var result=rows.Where(r=>(type==""||r.VisibleLooks.Length!=0)
            &&(RawPages.IsChecked==true?r.RawPage:Models.IsChecked==true?r.VisibleLooks.Length!=0:Queue.IsChecked==true?r.Pending!=null:Art.IsChecked==true?r.Art>=100:Logos.IsChecked==true?!r.RawPage&&r.Art<100:true)
            &&tokens.All(t=>r.SearchTags.Contains(t,StringComparison.OrdinalIgnoreCase)||(t=="custom"&&r.Installed is not ("TOOL" or "STOCK" or "HIDE"))||(t=="blank"&&r.Installed=="HIDE"))).ToList();
        PrioritizeStaff(result);
        Count.Text=result.Count.ToString("N0");
        Empty.Text=result.Count==0?(Queue.IsChecked==true?"No queued prints match this filter.":type!=""?"No matches in "+type+". Try All garments or clear your search.":"No matching prints. Try another name or print ID."):"";
        block=true;
        Library.ItemsSource=result;
        Library.SelectedItem=prefer!=null&&result.Contains(prefer)?prefer:previous!=null&&result.Contains(previous)?previous:result.FirstOrDefault();
        block=false;
        if(Library.SelectedItem!=null)Library.ScrollIntoView(Library.SelectedItem);
        if(previous!=Library.SelectedItem||previous==null)LoadSlot();
        else UpdateFits(previous,matchFit);
        Buttons();
    }
    private void Filter(object s,RoutedEventArgs e){
        if(!ready||block)return;
        if(s==RawPages){
            block=true;GarmentType.SelectedIndex=0;block=false;
        }
        Populate(matchFit:s==Search);
    }
    private void ClearClick(object s,RoutedEventArgs e){Search.Clear();Search.Focus();}
    private void Selected(object s,SelectionChangedEventArgs e){if(ready&&!block)LoadSlot();}
    private void SetView(string kind){
        foreach(RadioButton button in Views.Children)if(button.Content.ToString()==kind)button.IsChecked=true;
    }
    private static (BitmapSource,BitmapSource) ReadDetail(Print r){
        lock(reader){
            Packs.Run("editor-preview",Scratch,r.N.ToString(),r.K.ToString());
            return (Pixels.Load(Path.Combine(Scratch,"stock.png")),Pixels.Load(Path.Combine(Scratch,"current.png")));
        }
    }
    private async void LoadSlot(){
        Flush();
        if(trial!=null)CancelTrial();
        int id=++serial;
        var r=item=Library.SelectedItem as Print;
        installed=original=null;installedLayout=null;detailReady=false;
        Controls.IsEnabled=r!=null;UpdateStrip();
        SelectGarment(r);
        if(r==null){PageHint.Visibility=Visibility.Collapsed;Design.Text="Select a print";Record.Text=SizeLabel.Text=FileLabel.Text=StageTitle.Text="";Draw();Buttons();return;}
        block=true;
        original=r.Original;
        if(r.Installed=="HIDE")installed=Pixels.Blank(r.BW,r.BH);
        else if(r.Installed is "TOOL" or "STOCK")installed=r.Thumbnail;
        else{
            installed=Pixels.Load(Packs.Saved(r.Installed,r.Key));
            installedLayout=r.RawPage?new Draft{Source=installed,Preview=installed,File="Installed texture"}:Pixels.FromCanvas(installed);
            installedLayout.Expanded=r.FullCanvas(installed);
        }
        Record.Text="ID  "+r.Key;
        block=false;SyncEdit();Buttons();
        try{
            await Task.Delay(100);
            if(id!=serial)return;
            var detail=await Task.Run(()=>ReadDetail(r));
            if(id!=serial)return;
            original=detail.Item1;detailReady=true;
            if(r.Installed=="TOOL"||r.Installed=="STOCK")installed=detail.Item2;
            if(r.Pending?.Mode=="STOCK")r.Pending.Preview=original;
            Draw();
        }catch(Exception ex){if(id==serial)Status.Text="Using thumbnail   ·   "+ex.Message.Split('\n')[0];}
    }
    private void SyncEdit(){
        if(item==null)return;
        block=true;
        var d=trial??item.Pending??installedLayout;
        if(d?.Mode=="STOCK"&&original!=null)d.Preview=original;
        WhiteInk.IsChecked=d?.Ink==1;BlackInk.IsChecked=d?.Ink==2;ColorInk.IsChecked=(d?.Ink??0)==0;
        Extend.IsChecked=d?.Expanded==true;
        Scale.Value=d?.Size??100;PanX.Value=d?.X??0;PanY.Value=d?.Y??0;
        block=false;Draw();Buttons();
    }
    private BitmapSource? VisiblePrint()=>Before.IsChecked==true?original:trial?.Preview??item?.Pending?.Preview??installed;
    private void Draw(){
        if(!ready||block)return;
        var r=item;var d=trial??r?.Pending;
        DrawSurface();
        if(r==null)return;
        bool old=Before.IsChecked==true;
        PackChoice.Visibility=r.Art!=0||r.Key=="0-1461"&&ShopCapFile()!=null?Visibility.Visible:Visibility.Collapsed;
        PackChoice.Content=r.Art==0?"Shop logo":"TOOL pack";
        PackChoice.ToolTip=r.Art==0?"Queue your edited shop cap logo on the front of both employee caps. This also clears the small rear lettering.":"Queue this slot’s included TOOL design";
        string mode=d?.Mode??r.Installed;
        bool queued=d!=null||(view!="Print"&&fit?.Partner is string other&&rows.Any(p=>p.Key==other&&p.Pending!=null));
        Design.Text=old||mode=="STOCK"?r.Label:mode=="HIDE"?"Blank print":mode=="TOOL"?r.Design.Replace(" T-shirt","").Replace(" T-Shirt",""):d?.File??"Custom print";
        StageTitle.Text=(view!="Print"&&fit!=null?fit.Title:r.Label)+"    /    "+(old?"Original":trial!=null?"Trying artwork":queued?"Queued preview":"Installed");
        FileLabel.Text=trial!=null?"Use image to adjust size, position and ink":d!=null?"Queued   ·   "+d.File:mode=="HIDE"?"Installed blank print":"Editing the installed print";
        Blank.IsEnabled=mode!="HIDE"&&r.Dx!=83;
        Blank.Visibility=r.Dx==83?Visibility.Collapsed:Visibility.Visible;
        PageHint.Visibility=r.RawPage?Visibility.Visible:Visibility.Collapsed;
        Adjustments.Visibility=Recenter.Visibility=r.RawPage?Visibility.Collapsed:Visibility.Visible;
        if(r.RawPage){
            FileLabel.Text=trial!=null?"Use image to queue this texture":d!=null?"Queued   ·   "+d.File:"Full texture";
            PageHint.Text="Images fill the entire texture. Use Save original as a template to preserve placement."+
                (r.Dx==83?" BC5 stores red and green. Blue is reconstructed for preview.":
                 r.Dx==98?" The game may use these channels as material masks.":"");
        }
        // Never turn an atlas thumbnail into the source of an edit.
        Adjustments.IsEnabled=!r.RawPage&&trial==null&&mode!="HIDE"&&!busy&&(detailReady||d?.Mode is "IMAGE" or "TOOL"||installedLayout!=null&&d==null);
        bool canMeasure=fit==null||model!=null;
        Recenter.IsEnabled=Adjustments.IsEnabled&&(d?.Mode=="IMAGE"||d==null&&installedLayout!=null)
            &&(Extend.IsChecked!=true||canMeasure);
        Recenter.ToolTip=Extend.IsChecked==true&&fit!=null?
            "Fit the whole image inside the selected garment’s mapped fabric. Other fits can differ.":
            "Center the artwork at 100% of the print canvas.";
        FileLabel.ToolTip=FileLabel.Text;
        Extend.IsEnabled=r.CanExtend&&(canMeasure||Extend.IsChecked==true);
        Extend.Content=r.CanExtend?"Extend UV area":"Full UV area in use";
        Extend.ToolTip=!r.CanExtend?"This print already uses the whole texture.":!canMeasure?"Waiting for the garment model.":
            "Use spare texture space. Center & fit measures the selected garment when a model is available.";
        var box=r.Area(!old&&(d??installedLayout)?.Expanded==true);
        SizeLabel.Text=r.RawPage?$"{r.W} × {r.H} px   ·   {r.Format}   ·   DX{r.Dx}":$"{r.W} × {r.H} px   ·   Print area {box.Width} × {box.Height}";
        ScaleText.Text=Math.Round(Scale.Value)+"%";
        Scale.ToolTip=ScaleText.ToolTip=Extend.IsChecked==true&&fit!=null?
            "100% fills the texture. Use Center & fit to avoid clipped edges on this garment.":
            "100% fits the image. Higher values zoom in and crop the edges.";
        var layout=d??installedLayout;
        bool fitted=layout?.Expanded==true&&model!=null&&model.TryFit(r,layout.Source,out var target)
            &&(layout.Size,layout.X,layout.Y)==target;
        CropHint.Text=Scale.Value>100?"Edges cropped  ·  Move the image to adjust.":Extend.IsChecked==true?
            (fit==null?"Garment coverage is unverified.":old?"Switch to Preview to see the extended area.":
             fitted?"Fitted to the selected garment.":"Use Center & fit for the selected garment."):"";
        CropHint.Foreground=fitted&&!old?(Brush)FindResource("Lime"):Paint("#FFD699");
        CropHint.Visibility=CropHint.Text==""?Visibility.Collapsed:Visibility.Visible;
        PanX.ToolTip=Math.Round(PanX.Value)+"% of available side space";
        PanY.ToolTip=Math.Round(PanY.Value)+"% of available vertical space";
    }
    private void ChangeView(object s,RoutedEventArgs e){
        if(!ready||block)return;
        if(s!=Guides){RefreshLayers();UpdateStrip();}
        Draw();
    }
    private void Flush(){if(delay.IsEnabled){delay.Stop();RenderEdit();}}
    private void RefreshList(){
        item?.Refresh();RefreshLayers();
        Buttons();
        if(verified&&!busy)Status.Text=rows.Any(p=>p.Pending!=null)
            ?"Changes queued   ·   Review them in Queue or keep editing."
            :"Packs verified   ·   Drop an image to queue a replacement";
    }
    private void Adjust(object s,RoutedEventArgs e){
        if(!ready||busy||block||item==null||installed==null||!Adjustments.IsEnabled)return;
        var slider=s as Slider;
        // A new control starts its own step, even if the prior frame was still pending.
        if(gesture==null||slider!=gesture)Flush();
        var d=item.Pending;
        bool extending=item.CanExtend&&Extend.IsChecked==true;
        var position=(size:Scale.Value,x:PanX.Value,y:PanY.Value);
        if(s==Extend){
            var source=d?.Mode=="IMAGE"?d.Source:d?.Preview??installedLayout?.Source??installed;
            if(!Placement(item,source,extending,out position)){
                block=true;Extend.IsChecked=false;block=false;return;
            }
        }
        Remember(slider!=null?"placement":s==Extend?"UV area":"ink",slider);
        RevealActive();
        firstAdjustment=d?.Mode!="IMAGE";
        if(d==null||d.Mode!="IMAGE"){
            // Edit the selected source even if the comparison tab was open.
            var source=d?.Preview??installed;
            item.Pending=d==null&&installedLayout!=null?installedLayout.Copy():
                new Draft{Source=source,Preview=source,File=d?.File??"Installed print"};
        }
        After.IsChecked=true;ScaleText.Text=Math.Round(Scale.Value)+"%";
        proposed=(position.size,position.x,position.y,WhiteInk.IsChecked==true?1:BlackInk.IsChecked==true?2:0,extending);
        delay.Stop();
        if(s==Extend){RenderEdit();SyncEdit();}
        else delay.Start();
    }
    private void RenderEdit(){
        if(item?.Pending is not Draft d||d.Mode!="IMAGE")return;
        bool first=firstAdjustment;firstAdjustment=false;
        var previous=(d.Size,d.X,d.Y,d.Ink,d.Expanded);
        (d.Size,d.X,d.Y,d.Ink,d.Expanded)=proposed;
        var candidate=Pixels.Fit(item,d);
        if(!Pixels.Visible(candidate)){
            (d.Size,d.X,d.Y,d.Ink,d.Expanded)=previous;
            // A first zoom can land inside a transparent hole. Never queue the
            // unplaced stock swatch that was used as its input.
            if(first&&past.Count>0&&past[^1].Target==item&&past[^1].Draft?.Mode!="IMAGE"){
                item.Pending=past[^1].Draft?.Copy();
                past.RemoveAt(past.Count-1);gesture=null;
            }
            Status.Text="No ink in view. Try a different position or size.";
            SyncEdit();return;
        }
        d.Preview=candidate;
        Draw();RefreshList();
    }
    private bool Placement(Print p,BitmapSource art,bool expanded,out (double size,double x,double y) position){
        position=(100,0,0);
        if(!expanded||fit==null)return true;
        if(model!=null&&model.TryFit(p,art,out position))return true;
        Status.Text=model==null?"Wait for the garment model before fitting the print.":
            "No continuous area large enough for this print. Try another garment or disable Extend UV area.";
        return false;
    }
    private void FitClick(object s,RoutedEventArgs e){
        if(item==null||!Recenter.IsEnabled)return;
        Flush();
        var d=item.Pending??installedLayout;
        if(d?.Mode!="IMAGE"||!Placement(item,d.Source,d.Expanded,out var position))return;
        if((d.Size,d.X,d.Y)==position){After.IsChecked=true;return;}
        Remember("center and fit");RevealActive();
        item.Pending??=d.Copy();
        block=true;After.IsChecked=true;block=false;
        proposed=(position.size,position.x,position.y,d.Ink,d.Expanded);
        RenderEdit();SyncEdit();
    }
    private void ImportFile(string file){
        if(item==null||busy)return;
        try{
            var d=LoadDraft(file);
            CancelTrial();QueueArtwork(d);
        }catch(Exception ex){Error(ex);}
    }
    private void Browse(object sender,RoutedEventArgs e){
        var pick=new OpenFileDialog{Title="Choose a print",Filter="Images|*.svg;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff|SVG artwork|*.svg",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)ImportFile(pick.FileName);
    }
    private void DragFile(object sender,DragEventArgs e){
        if(FinderVisible||ThemeVisible){e.Effects=DragDropEffects.None;e.Handled=true;return;}
        if(BusinessTab.IsChecked==true){
            e.Effects=OpenPack.IsEnabled&&DroppedPack(e)!=null?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;return;
        }
        if(ArchiveTab.IsChecked==true){e.Handled=true;e.Effects=Archives.CanImport?DragDropEffects.Copy:DragDropEffects.None;return;}
        if(WorldTab.IsChecked==true){World.DragArtwork(e);return;}
        e.Effects=(!busy&&item!=null&&e.Data.GetDataPresent(DataFormats.FileDrop))?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
    }
    private void DropFile(object sender,DragEventArgs e){
        if(FinderVisible||ThemeVisible){e.Handled=true;return;}
        if(BusinessTab.IsChecked==true){
            e.Handled=true;
            if(OpenPack.IsEnabled&&DroppedPack(e) is string zip)ReviewBusinessFile(zip);
            return;
        }
        if(ArchiveTab.IsChecked==true){e.Handled=true;Archives.DropArtwork(e);return;}
        if(WorldTab.IsChecked==true){World.DropArtwork(e);return;}
        if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&Directory.Exists(paths[0]))SetFolder(paths[0],true);
        else if(e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1&&File.Exists(files[0]))ImportFile(files[0]);
        else Status.Text="Drop a single image file onto the selected print.";
    }
    private void RestoreOne(string mode){
        if(item==null)return;
        Flush();
        CancelTrial();
        if((item.Pending?.Mode??item.Installed)==mode){After.IsChecked=true;return;}
        var preview=mode=="TOOL"?Pixels.Load(Packs.Tool("Decoded/"+item.Art+".png")):original!;
        Remember(mode=="TOOL"?"restore TOOL print":"restore original");RevealActive();After.IsChecked=true;
        item.Pending=mode==item.Installed?null:new Draft{Mode=mode,File=mode=="STOCK"?"Original":"TOOL pack",Source=preview,Preview=preview};
        SyncEdit();if(Queue.IsChecked==true)Populate();RefreshList();
    }
    private void StockClick(object sender,RoutedEventArgs e)=>RestoreOne("STOCK");
    private string? ShopCapFile(){
        if(!state.Changes.TryGetValue("1-272",out var id)||id.Length!=32)return null;
        var path=Packs.Saved(id,"1-272");
        return File.Exists(path)?path:null;
    }
    private void ToolClick(object sender,RoutedEventArgs e){
        if(item?.Art!=0){RestoreOne("TOOL");return;}
        if(item.Key=="0-1461"&&ShopCapFile() is string path){
            try{
                var d=LoadDraft(path);d.File="Shop cap front · 1-272";
                CancelTrial();QueueArtwork(d);
            }catch(Exception ex){Error(ex);return;}
            if(item.Pending!=null)Status.Text="Staff cap queued   ·   The front logo replaces the original print, including the rear lettering.";
        }
    }
    private void DiscardClick(object sender,RoutedEventArgs e){
        if(item?.Pending==null)return;
        Flush();Remember("discard edit");item.Pending=null;After.IsChecked=true;SyncEdit();
        if(Queue.IsChecked==true)Populate();RefreshList();
    }
    private void Export(object sender,RoutedEventArgs e){
        if(item==null)return;
        Flush();
        var pick=new SaveFileDialog{Title="Save print artwork",FileName="print-"+item.Key+".png",Filter="PNG image|*.png",AddExtension=true};
        if(pick.ShowDialog(this)==true)try{
            if(Path.GetExtension(pick.FileName).ToLowerInvariant()!=".png")throw new IOException("Choose a .png file.");
            var image=VisiblePrint()!;
            if(Before.IsChecked==true||trial==null&&item.Pending?.Mode=="STOCK"||trial==null&&item.Pending==null&&item.Installed is "TOOL" or "STOCK"){
                var detail=ReadDetail(item);image=Before.IsChecked==true||item.Pending?.Mode=="STOCK"?detail.Item1:detail.Item2;
            }
            Pixels.Save(image,pick.FileName);Status.Text="Exported "+pick.FileName;
        }catch(Exception ex){Error(ex);}
    }


    private void Error(Exception e){
        if(!IsLoaded)throw new InvalidOperationException(e.Message,e);
        Status.Text="Could not complete that action.";
        MessageBox.Show(this,e.Message,"ViceLine Studio",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    private void Shortcuts(object sender,KeyEventArgs e){
        if(ThemeKeys(e)||FinderKeys(e))return;
        if(BusinessTab.IsChecked==true){BrandShortcut(e);return;}
        if(ArchiveTab.IsChecked==true){Archives.Shortcut(e);return;}
        if(WorldTab.IsChecked==true){World.Shortcut(e);return;}
        if(busy)return;
        if(e.Key==Key.Escape&&trial!=null){CancelTrial();e.Handled=true;return;}
        if(Keyboard.Modifiers==ModifierKeys.None&&Keyboard.FocusedElement is not TextBox&&
            (e.Key==Key.OemOpenBrackets||e.Key==Key.OemCloseBrackets)&&artwork.Length>0){
            CycleArtwork(e.Key==Key.OemOpenBrackets?-1:1);e.Handled=true;return;
        }
        if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return;
        switch(e.Key){
            case Key.S when Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift):
                if(SaveOriginal.IsEnabled)SaveOriginalClick(this,e);
                break;
            case Key.Z:
            case Key.Y:
                if(Keyboard.FocusedElement is TextBox)return;
                Travel(e.Key==Key.Y||Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));break;
            case Key.F:Search.Focus();Search.SelectAll();break;
            case Key.O:
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))ChooseArtClick(this,e);
                else if(item!=null)Browse(this,e);
                break;
            case Key.Enter:if(Apply.IsEnabled)ApplyClick(this,e);break;
            default:return;
        }
        e.Handled=true;
    }
    private void CloseCheck(object? sender,CancelEventArgs e){
        if(World.Working||Archives.Working){e.Cancel=true;return;}
        if(savingOriginal){e.Cancel=true;Status.Text="Wait for the original PNG to finish saving.";return;}
        if(busy){e.Cancel=true;Status.Text="Wait for pack verification to finish.";return;}
        if(!CloseProjects())e.Cancel=true;
    }
    private void ApplyClick(object sender,RoutedEventArgs e)=>Install(false,false);
    private void UndoClick(object sender,RoutedEventArgs e)=>Install(true,false);
    private void ResetClick(object sender,RoutedEventArgs e)=>Install(false,true);
    private async void Install(bool undo,bool reset){
        if(!verified||busy||scanning||trial!=null)return;
        Flush();
        var pending=rows.Where(p=>p.Pending!=null).ToArray();
        var title=undo?"Undo the last installation?":reset?"Restore all included TOOL prints?":$"Apply {pending.Length} queued print(s)?";
        if(!undo&&!reset){
            if(pending.Length==0)return;
            var blanks=pending.Where(p=>p.Pending!.Mode=="HIDE").Select(p=>p.Key).ToArray();
            if(blanks.Length>0)title+="\n\nBlank prints will be removed from all matching garments.\n"+string.Join(", ",blanks.Take(12))+(blanks.Length>12?" …":"");
            if(pending.Any(p=>p.Key=="0-1461"&&p.Pending?.Mode=="IMAGE"&&!p.Pending.Expanded))
                title+="\n\nBoth Taco Bomb staff caps use this front logo. The small rear lettering on the same texture will be cleared.";
            int outside=pending.Count(p=>!Library.Items.Contains(p));
            if(outside>0)title+=$"\n\n{outside} queued print(s) are outside the current filters. These will also be installed.";
            if(pending.Any(p=>p.Pending is {Mode:"IMAGE",Expanded:true}))
                title+="\n\nExtended ink can be clipped by garment masks. Check each fit before applying.";
            if(hidden.Count>0)title+="\n\nEye buttons affect only the preview. Hidden edits will still install.";
        }
        if(MessageBox.Show(this,title+"\n\nAll garments sharing a print will change. Close VODKA and GTA VI first. ViceLine Studio will save the current packs in Editor\\History before switching.","ViceLine Studio",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        serial++;busy=true;meshLoad?.Cancel();painting?.Cancel();Buttons();
        try{
            var staged=new Dictionary<string,string>();
            foreach(var p in pending){
                var d=p.Pending!;
                if(d.Mode=="IMAGE"){
                    var path=Path.Combine(Scratch,p.Key+".png");
                    Pixels.Save(d.Preview,path);staged[p.Key]=path;
                }else staged[p.Key]=d.Mode;
            }
            var selected=item?.Key;
            var expanded=pending.Where(p=>p.Pending is {Mode:"IMAGE",Expanded:true}).Select(p=>p.Key).ToHashSet();
            state=await Task.Run(()=>Packs.Commit(state,staged,undo,reset,s=>Dispatcher.Invoke(()=>Status.Text=s),expanded));
            model=null;fit=null;past.Clear();future.Clear();hidden.Clear();
            rows=Print.Read(state);IndexUniforms();block=true;Models.IsChecked=true;Search.Clear();block=false;
            item=null;Populate();
            if(rows.Find(p=>p.Key==selected) is Print pick){if(pick.Looks.Length==0)All.IsChecked=true;Library.SelectedItem=pick;Library.ScrollIntoView(pick);}
            Status.Text=undo?"Previous packs restored and verified.":reset?"TOOL collection restored and verified.":"Installation verified. Launch VODKA to see your changes.";
        }catch(Exception ex){Error(ex);}
        finally{busy=false;Buttons();Draw();}
    }
}
