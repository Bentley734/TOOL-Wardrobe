using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Atelier;

public partial class ArchiveBrowser:UserControl {
    sealed record Fabric(string Id,string Hex,string[] Colors,int RGB);
    Dictionary<string,Fabric> fabrics=new();
    List<RpfSlot>? garments,graphics;
    string mode="shirt";
    Action<bool>? sync;
    bool ignore;
    RpfState? loaded;
    int swatch;
    byte[]? draft;
    BitmapSource? installed,proposed;
    ModelView? garmentMesh;
    internal bool Working {get;private set;}
    internal bool CanImport=>!Working&&loaded!=null&&!loaded.Slot.Garment;
    public ArchiveBrowser(){InitializeComponent();}
    internal void Start(Action<bool> callback){
        if(sync!=null)return;
        sync=callback;BrowseMode();
    }
    internal bool CanClose()=>draft==null||MessageBox.Show(Window.GetWindow(this),"Discard this uninstalled archive preview?","ViceLine Studio",
        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Interlock(bool active){
        Working=active;
        QuickFilters.IsEnabled=ResetFilters.IsEnabled=Assets.IsEnabled=CategoryFilter.IsEnabled=Modes.IsEnabled=
            Rebuild.IsEnabled=Search.IsEnabled=Edited.IsEnabled=Views.IsEnabled=!active;
        Options.IsEnabled=!active&&loaded!=null;
        Discard.IsEnabled=Install.IsEnabled=!active&&draft!=null;
        Restore.IsEnabled=!active&&loaded?.Changed==true;
        sync?.Invoke(active);
    }
    async Task Run(string label,Func<Task> action){
        if(Working)return;
        Interlock(true);Status.Text=label;
        try{await action();}
        catch(Exception ex){Status.Text=ex.GetBaseException().Message;Status.ToolTip=Status.Text;}
        finally{Interlock(false);}
    }
    (string Key,bool Shop,string? Resource)? pending;
    RpfSlot? found;
    internal bool OpenFound(RpfSlot slot){
        if(Working)return false;
        if(loaded!=null&&slot.Kind==loaded.Slot.Kind&&slot.EditKey==loaded.Slot.EditKey){
            ResetArchiveFilters(this,new RoutedEventArgs());
            return true;
        }
        if(!CanClose())return false;
        found=slot;pending=null;
        ignore=true;
        (slot.Garment?Garments:slot.Palette?Palettes:Textures).IsChecked=true;
        ignore=false;
        if(sync!=null)BrowseMode();
        return true;
    }
    internal void FindGarment(string id,bool shop,string? resource=null){
        pending=(id,shop,resource);found=null;
        Assets.SelectedItem=null;Clear();
        if(sync==null)return;
        if(Garments.IsChecked!=true)Garments.IsChecked=true;
        else Jump();
    }
    void Jump(){
        if(found is RpfSlot hit){
            found=null;
            var exact=Assets.Items.Cast<RpfSlot>().FirstOrDefault(r=>r.Kind==hit.Kind&&r.EditKey==hit.EditKey);
            if(exact!=null){Assets.SelectedItem=exact;Assets.ScrollIntoView(exact);}
            else if(Assets.Items.Count!=0)Status.Text="That record is no longer in the archive index. Search again.";
            return;
        }
        if(pending==null||garments==null)return;
        var (key,shop,resource)=pending.Value;pending=null;
        ignore=true;
        ClearFilters();
        ChooseGroup(shop?"Shop":"Outfits");
        Search.Text=key;
        ignore=false;Filter();
        var hits=Assets.Items.Cast<RpfSlot>().Where(r=>r.Shop==shop&&(r.Key==key||r.Inherited.Contains(key))
            &&(string.IsNullOrEmpty(resource)||resource==r.Resource)).ToArray();
        if(hits.Length==1){
            Assets.SelectedItem=hits[0];Assets.ScrollIntoView(hits[0]);
        }else Status.Text=hits.Length==0?"No verified fabric preset for this garment. Its color may come from a texture or tint.":"Select the outfit resource to change.";
    }
    const string AllHats="Hats & caps";
    void LoadCategories(){
        if(garments==null)return;
        var selected=CategoryFilter.SelectedItem as string;
        var types=garments.Select(g=>g.Category).Distinct().OrderBy(name=>name switch{
            "Caps"=>0,"Other hats"=>1,"T-shirts"=>2,"Polos"=>3,"Bandanas"=>4,_=>5
        }).ThenBy(name=>name,StringComparer.OrdinalIgnoreCase);
        CategoryFilter.ItemsSource=new[]{"All garments",AllHats}.Concat(types).ToArray();
        CategoryFilter.SelectedIndex=selected!=null&&CategoryFilter.Items.Contains(selected)?CategoryFilter.Items.IndexOf(selected):0;
    }
    void LoadFabrics(){
        fabrics=File.ReadLines(EmbeddedStore.FileIndex(true)+".colors").Select(x=>x.Split('\t'))
            .ToDictionary(x=>x[0],x=>new Fabric(x[0],"#"+x[1],x[1..],Convert.ToInt32(x[1],16)));
    }
    async void LoadCatalog(bool rebuild){
        bool clothing=mode=="shirt";
        await Run(clothing?"Reading garment presets…":"Reading embedded assets. The first scan can take several minutes…",async ()=>{
            if(clothing&&(garments==null||rebuild)){
                garments=await Task.Run(()=>EmbeddedStore.Load(true,rebuild));LoadFabrics();LoadCategories();
            }
            if(!clothing&&(graphics==null||rebuild))graphics=await Task.Run(()=>EmbeddedStore.Load(false,rebuild));
            Status.Text="Select a record to read its installed data.";
        });
        Filter();Jump();
    }
    void Rescan(object sender,RoutedEventArgs e){
        if(Working||!CanClose())return;
        Clear();LoadCatalog(true);
    }
    void ModeChanged(object sender,RoutedEventArgs e){
        if(ignore||sync==null||Working)return;
        if(!CanClose()){
            ignore=true;(mode=="shirt"?Garments:mode=="txd"?Textures:Palettes).IsChecked=true;ignore=false;return;
        }
        BrowseMode();
    }
    void BrowseMode(){
        mode=Garments.IsChecked==true?"shirt":Textures.IsChecked==true?"txd":"palette";
        ignore=true;Clear();Assets.ItemsSource=null;LoadGroups();ClearFilters();ignore=false;
        FindHint.Text=mode=="shirt"?"Search business, garment or ID":mode=="txd"?"Search name, size, archive or key":"Search business, model or palette key";
        CategoryFilter.Visibility=GarmentTools.Visibility=mode=="shirt"?Visibility.Visible:Visibility.Collapsed;
        TextureTools.Visibility=mode=="shirt"?Visibility.Collapsed:Visibility.Visible;
        ColorTools.Visibility=mode=="palette"?Visibility.Visible:Visibility.Collapsed;
        LoadCatalog(false);
    }
    void FilterChanged(object sender,RoutedEventArgs e){
        if(sync==null||Working||ignore)return;
        Filter();
    }
    void Filter(){
        var match=SearchTest(Search.Text);
        var from=mode=="shirt"?garments:graphics;
        var changed=new HashSet<string>();
        bool edited=Edited.IsChecked==true;
        if(edited&&Directory.Exists(EmbeddedStore.History)){
            foreach(var file in Directory.EnumerateFiles(EmbeddedStore.History,"*.txt",SearchOption.AllDirectories)){
                var row=File.ReadLines(file).Skip(2).FirstOrDefault();
                if(row!=null)changed.Add(RpfSlot.HistoryKey(row));
            }
        }
        string? category=mode=="shirt"&&CategoryFilter.SelectedIndex>0?(string)CategoryFilter.SelectedItem:null;
        var group=ActiveGroup;
        var list=from?.Where(s=>s.Kind==mode&&group(s)&&(!edited||changed.Contains(s.EditKey))&&
            (category==null||(category==AllHats?s.Headwear:s.Category==category))&&
            match(s)).ToList();
        Count.Text=(list?.Count??0).ToString("N0");
        OutsideFilters.Visibility=Visibility.Collapsed;
        ignore=true;
        Assets.ItemsSource=list;
        if(loaded!=null&&list?.Contains(loaded.Slot)==true){
            Assets.SelectedItem=loaded.Slot;
            Assets.ScrollIntoView(loaded.Slot);
        }else if(draft!=null){
            OutsideFilters.Visibility=Visibility.Visible;
        }else if(loaded!=null||Heading.Text.Length>0){
            Clear();
            Status.Text="Select a record to read its installed data.";
        }
        NoMatches.Visibility=list?.Count==0?Visibility.Visible:Visibility.Collapsed;
        ignore=false;
    }
    void Clear(){
        loaded=null;swatch=0;garmentMesh=null;draft=null;installed=proposed=null;
        OutsideFilters.Visibility=NoMatches.Visibility=Visibility.Collapsed;
        Identifier.Text=Meta.Text=Heading.Text=Impact.Text=Stage.Text=StageHint.Text="";
        Buy.Set(null,false);
        Surface.Source=null;Swatches.Children.Clear();Tiles.Visibility=Visibility.Collapsed;
        Choices.ItemsSource=null;ShadeQuery.Clear();Impact.ToolTip=Heading.ToolTip=null;
        Preview.IsEnabled=false;Current.IsChecked=true;
        Empty.Text="Select an archive item";Empty.Visibility=Visibility.Visible;
        Interlock(Working);
    }
    async void Selected(object sender,SelectionChangedEventArgs e){
        if(ignore||Working||Assets.SelectedItem is not RpfSlot r||loaded?.Slot==r)return;
        if(!CanClose()){ignore=true;Assets.SelectedItem=loaded?.Slot;ignore=false;return;}
        Clear();Tiles.ScrollToTop();Heading.ToolTip=Heading.Text=r.Title;
        Meta.Text=r.Detail+(r.Garment?"\n"+r.Name:"\n"+(r.Palette?"":r.Resource+"   ·   ")+"DXGI "+r.Format);
        Identifier.Text=r.Garment?r.Resource:r.Key;
        if(r.Garment)Buy.Set(r.Key,r.Shop,r.Inherited);
        Empty.Text="Reading…";
        if(r.Status!="ok"){Empty.Text="Read only";Status.Text="This item crosses compressed streams. Editing is disabled.";return;}
        await Run("Reading "+r.FileName+"…",async ()=>{
            var state=await Task.Run(()=>EmbeddedStore.Read(r));
            if(r.Garment&&!fabrics.ContainsKey(Preset(state.Bytes())))throw new IOException("Unrecognized garment material. Rebuild the garment index.");
            var image=r.Garment||r.Palette?null:await Task.Run(()=>EmbeddedStore.Decode(r,state.Bytes()));
            garmentMesh=r.Garment?await Task.Run(()=>GarmentMesh.Load(r)):null;
            loaded=state;installed=image;
            if(r.Garment){
                ShadeQuery.Text="";ShowPresets(this,new RoutedEventArgs());
                Impact.ToolTip=r.Inherited.Length==0?null:"Also used by "+string.Join(", ",r.Inherited);
                Impact.Text=r.Inherited.Length>0?$"Shared preset. This change also affects {r.Inherited.Length} linked item(s). Hover for their IDs.":
                    r.Key is "b781bac5" or "786572f9"?"Red variant. With the black uniform swap installed, choose "+(r.Key=="b781bac5"?"36912ed0":"4f30a9dc")+" to change the active shirt.":
                    "Replaces this item’s fabric preset for every outfit using this record. Prints stay separate.";
            }else{
                ImportHint.Text=r.Palette?"Choose a swatch to edit its RGB while keeping alpha, or import a "+r.Width+" × 1 RGBA PNG.":
                    "Use an image at "+image!.PixelWidth+" × "+image.PixelHeight+" px."+(r.Depth>1?" Keep the slice order of the original sheet.":"")+
                    " Edited pixels use 8-bit input. Unchanged data retains its native precision.";
                Impact.ToolTip=null;
                Impact.Text=r.Palette?"Changes only this embedded model palette. Other models with the same key remain separate.":
                    "Changes this allocation for all uses of the selected resource.";
            }
            if(r.Building!=null)Impact.Text=r.Garment?Impact.Text+" Restore edits before switching the uniform pack.":
                r.Building+" model pack. Restore edits to this page before exporting or switching that pack.";
            Status.Text="Reading from "+r.Resource+"    ·    "+r.Size.ToString("N0")+" compressed bytes    ·    "+(state.Changed?"Original backed up":"No local changes to this slot");
            Display();
        });
        if(loaded==null)Empty.Text="Unable to preview this record";
    }
    void ViewChanged(object sender,RoutedEventArgs e){if(loaded!=null)Display();}
    static string Preset(byte[] bytes)=>BitConverter.ToUInt32(bytes).ToString("x8");
    void Display(){
        if(loaded==null)return;
        var r=loaded.Slot;
        bool preview=Preview.IsChecked==true&&draft!=null,original=Original.IsChecked==true;
        var b=preview?draft!:loaded.Bytes(original);
        Empty.Visibility=Visibility.Collapsed;
        Swatches.Children.Clear();Surface.Source=null;
        Tiles.Visibility=r.Garment||r.Palette?Visibility.Visible:Visibility.Collapsed;
        if(r.Garment){
            var id=Preset(b);
            if(!fabrics.TryGetValue(id,out var f))throw new IOException("Unknown fabric preset "+id);
            if(garmentMesh!=null){
                var rgb=new System.Numerics.Vector3(f.RGB>>16,(f.RGB>>8)&255,f.RGB&255);
                var angle=r.Headwear?new Camera(.32f,.18f,1,0,0):
                    r.Category=="Footwear"?new Camera(.65f,.22f,1,0,0):new Camera(.16f,0,1,0,0);
                var sample=garmentMesh.Draw(angle,Array.Empty<InkLayer>(),false,false,448,default,rgb);
                Swatches.Children.Add(new Border{Background=Brush("#DFDFDF"),CornerRadius=new CornerRadius(10),Height=265,
                    Child=new Image{Source=sample.Image,Stretch=Stretch.Uniform}});
            }
            Text("PRIMARY FABRIC");
            Swatches.Children.Add(new Border{Background=Brush(f.Hex),Height=garmentMesh==null?155:35,CornerRadius=new CornerRadius(7)});
            Text("SUBMATERIALS");
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};
            foreach(var hex in f.Colors){
                var stack=new StackPanel{Margin=new Thickness(3)};
                stack.Children.Add(new Border{Height=42,Background=hex=="-"?Brushes.Transparent:Brush("#"+hex),CornerRadius=new CornerRadius(6)});
                stack.Children.Add(new TextBlock{Text=hex=="-"?"—":"#"+hex.ToUpperInvariant(),FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,5,0,2)});
                grid.Children.Add(stack);
            }
            Swatches.Children.Add(grid);
            Stage.Text=f.Hex.ToUpperInvariant()+"   ·   "+id;
            StageHint.Text=garmentMesh==null?"Game material swatches. Lighting, tints and prints can affect the final shade.":
                "Primary fabric estimate. Prints, trim and secondary tints may look different in game.";
        }else if(r.Palette){
            SelectColor(swatch,b);
            int columns=Math.Min(r.Width<=64?8:16,r.Width),rows=(r.Width+columns-1)/columns;
            int rowHeight=columns<=8?58:27;
            var pixels=new byte[rows*columns*4];
            for(int i=0;i<r.Width;i++){
                int k=i*4;pixels[k]=b[k+2];pixels[k+1]=b[k+1];pixels[k+2]=b[k];pixels[k+3]=255;
            }
            var tile=new Image{Source=BitmapSource.Create(columns,rows,96,96,PixelFormats.Bgra32,null,pixels,columns*4),Stretch=Stretch.Fill,
                Height=rows*rowHeight,Cursor=Cursors.Hand};
            RenderOptions.SetBitmapScalingMode(tile,BitmapScalingMode.NearestNeighbor);
            int At(MouseEventArgs e){
                var p=e.GetPosition(tile);
                return (int)(p.Y/rowHeight)*columns+(int)(p.X*columns/tile.ActualWidth);
            }
            tile.MouseMove+=(_,e)=>{
                int i=At(e);
                if(i>=0&&i<r.Width)Stage.Text=$"Swatch {i+1}    ·    #{Convert.ToHexString(b,i*4,3)}    ·    Alpha {b[i*4+3]}";
            };
            tile.MouseLeftButtonDown+=(_,e)=>{
                int i=At(e);
                if(!Working&&i>=0&&i<r.Width){
                    SelectColor(i,b);
                    if(e.ClickCount==2)Paint(i,b);
                }
            };
            Swatches.Children.Add(tile);
            Stage.Text=r.Width+" color entries";
            StageHint.Text="Select a swatch or double-click to pick a color. Stored alpha is preserved.";
        }else{
            if(original&&loaded.Changed)Surface.Source=EmbeddedStore.Decode(r,b);
            else Surface.Source=preview?proposed:installed;
            Stage.Text=r.Title;
            StageHint.Text=r.Depth>1?r.Depth+" slices   ·   "+r.Args[5]+" mip levels":"Mip levels   ·   "+r.Args[5];
        }
    }
    static SolidColorBrush Brush(string hex)=>new((Color)ColorConverter.ConvertFromString(hex));
    void Text(string label)=>Swatches.Children.Add(new TextBlock{Text=label,FontSize=11,Foreground=Brush("#ADB1B9"),Margin=new Thickness(0,15,0,10)});
    static int Distance(int a,int b){
        int x=(a>>16)-(b>>16),y=((a>>8)&255)-((b>>8)&255),z=(a&255)-(b&255);
        return x*x+y*y+z*z;
    }
    void ShowPresets(object sender,RoutedEventArgs e){
        if(loaded==null||!loaded.Slot.Garment)return;
        var q=ShadeQuery.Text.Trim().TrimStart('#');
        var all=fabrics.Values.AsEnumerable();
        if(q.Length==6&&q.All(Uri.IsHexDigit)){
            var rgb=Convert.ToInt32(q,16);all=all.OrderBy(f=>Distance(f.RGB,rgb)).ThenBy(f=>f.Id=="f878ec80"?0:1);
        }else if(q.Length>0)all=all.Where(f=>f.Id.StartsWith(q,StringComparison.OrdinalIgnoreCase)||f.Hex.AsSpan(1).StartsWith(q,StringComparison.OrdinalIgnoreCase));
        else {
            int rgb=fabrics[Preset(loaded.Bytes())].RGB;
            string active=Preset(loaded.Bytes());
            all=all.OrderBy(f=>Distance(f.RGB,rgb)).ThenBy(f=>f.Id==active?0:1);
        }
        // Put distinct primary colors first. Variants with different trim follow.
        if(q.Length==0||q.Length==6){
            var list=all.ToArray();var seen=new HashSet<int>();
            var primary=list.Where(x=>seen.Add(x.RGB)).ToArray();
            all=primary.Concat(list.Except(primary));
        }
        Choices.ItemsSource=all.ToArray();
        if(Choices.Items.Count>0)Choices.ScrollIntoView(Choices.Items[0]);
    }
    void ChoosePreset(object sender,RoutedEventArgs e){
        if(!Working&&Choices.SelectedItem is Fabric f&&loaded?.Slot.Garment==true)
            Draft(BitConverter.GetBytes(Convert.ToUInt32(f.Id,16)),null);
    }
    void PickGarmentColor(object sender,RoutedEventArgs e){
        if(loaded==null)return;
        using var pick=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.ColorTranslator.FromHtml(fabrics[Preset(draft??loaded.Bytes())].Hex)};
        if(pick.ShowDialog()==System.Windows.Forms.DialogResult.OK){
            ShadeQuery.Text="#"+(pick.Color.ToArgb()&0xffffff).ToString("X6");
            Choices.SelectedIndex=0;
        }
    }
    void SelectColor(int i,byte[] b){
        swatch=i;
        Entry.Text=$"Swatch {i+1}   ·   Alpha {b[i*4+3]}";
        Ink.Text="#"+Convert.ToHexString(b,i*4,3);
        Chip.Background=Brush(Ink.Text);
    }
    void ChooseColor(object sender,RoutedEventArgs e){
        if(loaded?.Slot.Palette!=true||Working)return;
        Paint(swatch,Preview.IsChecked==true&&draft!=null?draft:loaded.Bytes(Original.IsChecked==true));
    }
    void ApplyColor(object sender,RoutedEventArgs e){
        if(loaded?.Slot.Palette!=true||Working)return;
        string rgb=Ink.Text.Trim().TrimStart('#');
        if(rgb.Length!=6||!rgb.All(Uri.IsHexDigit)){Status.Text="Use a six-digit hex color, for example #732C8C.";return;}
        var bytes=(byte[])(draft??loaded.Bytes()).Clone();
        Convert.FromHexString(rgb).CopyTo(bytes,swatch*4);
        Draft(bytes,null);
    }
    void Paint(int i,byte[] shown){
        int k=i*4;
        using var d=new System.Windows.Forms.ColorDialog{FullOpen=true,Color=System.Drawing.Color.FromArgb(shown[k],shown[k+1],shown[k+2])};
        if(d.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
        var bytes=(byte[])(draft??loaded!.Bytes()).Clone();
        bytes[k]=d.Color.R;bytes[k+1]=d.Color.G;bytes[k+2]=d.Color.B;
        Draft(bytes,null);
    }
    void Draft(byte[] bytes,BitmapSource? image){
        if(loaded==null)return;
        bool changed=!loaded.Bytes().AsSpan().SequenceEqual(bytes);
        draft=changed?bytes:null;proposed=image;Preview.IsEnabled=changed;
        if(changed)Preview.IsChecked=true;else Current.IsChecked=true;
        Status.Text=changed?"Preview only    ·    Check fit to verify compression before you confirm installation.":"This matches the installed record.";
        Interlock(Working);Display();
    }
    void DiscardClick(object sender,RoutedEventArgs e){
        if(loaded==null)return;
        Choices.SelectedIndex=-1;Draft(loaded.Bytes(),null);Status.Text="Preview discarded.";
        if(Assets.SelectedItem==null)Filter();
    }
    void RestoreClick(object sender,RoutedEventArgs e){
        if(loaded==null)return;
        var r=loaded.Slot;var b=loaded.Bytes(true);
        Choices.SelectedIndex=-1;
        Draft(b,r.Garment||r.Palette?null:EmbeddedStore.Decode(r,b));
        Status.Text="Original selected. Check fit and apply to restore only this record.";
    }
    internal void DropArtwork(DragEventArgs e){
        if(CanImport&&e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&File.Exists(paths[0]))Import(paths[0]);
    }
    internal void Shortcut(KeyEventArgs e){
        if(Working||Keyboard.Modifiers!=ModifierKeys.Control)return;
        if(e.Key==Key.F){Search.Focus();Search.SelectAll();e.Handled=true;}
        if(e.Key==Key.O&&CanImport){Browse(this,e);e.Handled=true;}
        if(e.Key==Key.Enter&&draft!=null){ApplyClick(this,e);e.Handled=true;}
    }
    void Browse(object sender,RoutedEventArgs e){
        var open=new OpenFileDialog{Filter=loaded?.Slot.Palette==true?"RGBA palette|*.png":"Images|*.png;*.jpg;*.jpeg;*.svg;*.webp;*.bmp;*.tiff;*.tif"};
        if(open.ShowDialog(Window.GetWindow(this))==true)Import(open.FileName);
    }
    async void Import(string path){
        var s=loaded;if(s==null||!CanImport)return;
        await Run("Encoding replacement and reading it back…",async ()=>{
            var bytes=await Task.Run(()=>EmbeddedStore.Encode(s,path));
            var decoded=s.Slot.Palette?null:await Task.Run(()=>EmbeddedStore.Decode(s.Slot,bytes));
            Draft(bytes,decoded);
        });
    }
    async void SaveClick(object sender,RoutedEventArgs e){
        var s=loaded;if(s==null)return;
        var save=new SaveFileDialog{Filter="PNG|*.png",FileName=s.Slot.Archive+"-"+s.Slot.Key+"-original.png"};
        if(save.ShowDialog(Window.GetWindow(this))!=true)return;
        await Run("Saving original…",async ()=>{
            await Task.Run(()=>EmbeddedStore.SaveOriginal(s,save.FileName));Status.Text="Saved "+save.FileName;
        });
    }
    async void ApplyClick(object sender,RoutedEventArgs e){
        var s=loaded;var bytes=draft;if(s==null||bytes==null)return;
        await Run("Verifying exact stream length and neighboring data. Complex textures can take a while…",async ()=>{
            var plan=await Task.Run(()=>EmbeddedStore.Prepare(s,bytes));
            var r=s.Slot;
            var also=r.Inherited.Length>0?"\n\nLinked item IDs: "+string.Join(", ",r.Inherited.Take(12))+(r.Inherited.Length>12?"…":""):"";
            if(MessageBox.Show(Window.GetWindow(this),$"{r.Title}\n{r.Resource}   ·   {r.Key}\n\nVerified an exact fit in {r.Size:N0} bytes. Close the game before continuing.\n\n{Impact.Text}{also}\n\nViceLine Studio will back up the original stream and verify the write.",
                "Apply archive change?",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK){
                Status.Text="Verified fit. Preview retained.";return;
            }
            await Task.Run(()=>EmbeddedStore.Apply(plan));
            loaded=await Task.Run(()=>EmbeddedStore.Read(r));installed=proposed;draft=null;proposed=null;
            Preview.IsEnabled=false;Current.IsChecked=true;Choices.SelectedIndex=-1;Display();
            if(Assets.SelectedItem==null)Filter();
            Status.Text="Applied and verified   ·   "+r.Resource+"   ·   Backup saved in Editor / Archive backups";
        });
    }
}
