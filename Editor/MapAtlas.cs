using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

internal sealed record MapListing(Offer Offer,Print? Print=null,Look? Garment=null,RpfSlot? Fabric=null){
    internal string Detail=>Fabric!=null?"Color   ·   "+Fabric.Title+"   ·   "+Fabric.Swatch:
        "Print "+Print!.Key+"   ·   "+Garment!.Title;
    internal string Terms=>Offer.Name+" "+Offer.Item+" "+Detail+" "+(Fabric?.Find??Garment!.item);
}

public partial class Studio {
    private MapPlace[] MapDirectory(){
        static Point Position(string value){
            var words=value.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            return new Point(double.Parse(words[1],CultureInfo.InvariantCulture),double.Parse(words[3],CultureInfo.InvariantCulture));
        }
        string? CompanyName(string shop){
            string label=shop switch{
                "247" or "247 Gas Station" or "Xero Gas + 247"=>"24/7","Xero Gas Station"=>"Xero",
                "Alpha Gas Station"=>"Alpha Gasoline","Gifts A GoGo"=>"Gifts GoGo","A Better You"=>"A Better You Salon",
                _=>shop
            };
            return WorldBusiness.Match(label)??(companies.TryGetValue(label,out var c)?c.Name:null);
        }
        var sellers=BusinessRows("Stores.tsv").Where(a=>!a[0].StartsWith('#'))
            .Select(a=>new Branch(a[1],a[2],a[3])).Distinct()
            .Select(b=>new MapPlace(b,Position(b.Coordinates),CompanyName(b.Name),true));
        var interiors=BusinessRows("MapPlaces.tsv").Where(a=>!a[0].StartsWith('#')).Select(a=>
            new MapPlace(new Branch(a[0],a[1],a[2]),Position(a[2]),WorldBusiness.Match(a[3])??a[3],false));
        return sellers.Concat(interiors).OrderBy(p=>p.Name).ThenBy(p=>p.Branch.Near).ToArray();
    }
    private IEnumerable<MapListing> MapGarments(){
        foreach(var p in rows)foreach(var look in p.Looks){
            if(look.source=="shop"&&Stores.Find(look.item) is {} offer)
                yield return new MapListing(offer,p,look);
        }
    }
    private AtlasWindow NewAtlas(){
        var focus=ArchiveTab.IsChecked==true?Archives.ActiveRecord is {Garment:true,Shop:true} r?r.Key:null:
            WardrobeTab.IsChecked==true&&fit?.source=="shop"?fit.item:null;
        return new AtlasWindow(this,MapDirectory(),MapGarments,focus,BusinessTab.IsChecked==true?activeCompany:null);
    }
    internal void OpenAtlas(){
        if(!FinderAllowed||FinderVisible)return;
        var dialog=NewAtlas();
        if(dialog.ShowDialog()!=true)return;
        if(dialog.PickedItem is {Fabric:{} record}){
            if(Archives.OpenFound(record))ArchiveTab.IsChecked=true;
        }else if(dialog.PickedItem is {Print:{} print,Garment:{} garment}){
            Flush();if(trial!=null)CancelTrial();
            WardrobeTab.IsChecked=true;
            block=true;GarmentType.SelectedIndex=0;All.IsChecked=true;Search.Text=print.Key;block=false;
            jumpFit=garment.item;jumpMesh=garment.drawable;
            Populate(print);jumpFit=jumpMesh=null;
            Fits.SelectedItem=garment;
            FindInk(this,new RoutedEventArgs());
        }else if(dialog.PickedBusiness is {} brand){
            AnyBrand.IsChecked=true;assetGroup=AllGroups;activeCompany=brand;
            BrandQuery.Text=brand;BusinessTab.IsChecked=true;ShowDirectory();BrandScroll.ScrollToHome();
        }
    }
    internal void CheckAtlas(){
        var dialog=NewAtlas();
        try{dialog.Check(Scratch);}finally{dialog.Close();}
    }
}

internal sealed class AtlasWindow:Window {
    private readonly Studio host;
    private readonly MapViewport map=new();
    private readonly TextBox query=new(){Padding=new Thickness(7,6,1,6),BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Brushes.White,CaretBrush=Brushes.White};
    private readonly ListBox results=new(){Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
    private readonly TextBlock empty=Text("No locations found",14);
    private readonly TextBlock count=Text("",11,true);
    private readonly TextBlock heading=Text("",19,true);
    private readonly TextBlock address=Text("",13);
    private readonly TextBlock coords=Text("",12);
    private readonly TextBlock status=Text("",12);
    private readonly TextBlock readout=Text("",12);
    private readonly TextBlock hint=Text("Search names, areas and streets",12);
    private readonly Button browse,business,copy,back;
    private readonly CheckBox current=new(){Content="Only this garment",Foreground=Brushes.White,Margin=new Thickness(2,11,0,0)};
    private readonly RadioButton[] scopes;
    private readonly MapPlace[] all;
    private readonly string? initialItem;
    private readonly Func<IEnumerable<MapListing>> getItems;
    private readonly Dictionary<Branch,List<MapListing>> byLocation=new();
    private readonly CancellationTokenSource cancel=new();
    private MapPlace? selected;
    private MapPlace[] shown=Array.Empty<MapPlace>();
    private bool updating,inventory;
    private string previousQuery="";
    private string roadStatus="Reading roads from the local game…";
    internal string? PickedBusiness {get;private set;}
    internal MapListing? PickedItem {get;private set;}
    private static SolidColorBrush Paint(string hex)=>StudioTheme.Paint(hex);
    private static TextBlock Text(string label,double size,bool strong=false)=>new(){
        Text=label,FontSize=size,Foreground=strong?Brushes.White:Paint("#B7BAC3"),
        FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,
        TextTrimming=TextTrimming.CharacterEllipsis
    };
    private Button ButtonFor(string label,Action click,bool primary=false){
        var button=new Button{Content=label,Style=(Style)host.FindResource(typeof(Button)),VerticalAlignment=VerticalAlignment.Center};
        if(primary){button.Background=Paint("#C7FA75");button.Foreground=Paint("#182013");}
        button.Click+=(_,_)=>click();
        AutomationProperties.SetName(button,label);
        return button;
    }
    private static void DockAt(DockPanel body,UIElement element,Dock side){
        DockPanel.SetDock(element,side);body.Children.Add(element);
    }
    internal AtlasWindow(Studio owner,MapPlace[] places,Func<IEnumerable<MapListing>> items,string? focus,string? company){
        host=owner;all=places;getItems=items;initialItem=focus;
        if(owner.IsVisible)Owner=owner;
        Title="ViceLine Studio   ·   Location map";
        WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
        Width=Math.Min(1220,SystemParameters.WorkArea.Width);Height=Math.Min(846,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(910,Width);MinHeight=Math.Min(600,Height);
        FontFamily=owner.FontFamily;FontSize=13;Background=Paint("#18191D");
        Resources[typeof(ScrollBar)]=host.FindResource(typeof(ScrollBar));
        var page=new DockPanel{Background=Background};Content=page;
        var header=new DockPanel{Margin=new Thickness(21,13,18,13)};
        var done=ButtonFor("Close",Close);done.IsCancel=true;DockAt(header,done,Dock.Right);
        var title=Text("Location map",21,true);title.Margin=new Thickness(0,0,21,0);DockAt(header,title,Dock.Left);
        header.Children.Add(Text("Leonida    /    Scroll to zoom   ·   Drag to pan   ·   Select a pin or a group",12));
        DockAt(page,header,Dock.Top);
        var foot=new DockPanel{Margin=new Thickness(18,10,18,10)};
        status.Margin=new Thickness(20,0,0,0);DockAt(foot,status,Dock.Right);foot.Children.Add(readout);
        DockAt(page,foot,Dock.Bottom);
        var frame=new Grid();
        frame.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(324)});
        frame.ColumnDefinitions.Add(new ColumnDefinition());
        page.Children.Add(frame);
        var side=new DockPanel{Margin=new Thickness(15,14,13,10)};
        frame.Children.Add(new Border{Background=(Brush)owner.FindResource("PanelFill"),Child=side});
        back=ButtonFor("‹   Back to locations",()=>Browse(false));back.Visibility=Visibility.Collapsed;
        back.Margin=new Thickness(0,0,0,10);DockAt(side,back,Dock.Top);
        var search=new DockPanel();
        var clear=ButtonFor("×",()=>{query.Clear();query.Focus();});
        clear.Padding=new Thickness(8,4,8,5);clear.Margin=new Thickness(3);clear.Background=Brushes.Transparent;
        AutomationProperties.SetName(clear,"Clear search");
        DockAt(search,clear,Dock.Right);
        var input=new Grid();
        hint.Margin=new Thickness(10,0,0,0);hint.IsHitTestVisible=false;input.Children.Add(hint);input.Children.Add(query);
        AutomationProperties.SetName(query,"Search map");
        search.Children.Add(input);
        DockAt(side,new Border{Background=Paint("#272930"),BorderBrush=Paint("#383A42"),CornerRadius=new CornerRadius(7),
            BorderThickness=new Thickness(1),Child=search},Dock.Top);
        var tabs=new UniformGrid{Rows=1,Margin=new Thickness(0,12,0,0)};
        scopes=new[]{"All","Clothing","Businesses"}.Select(s=>new RadioButton{Content=s,GroupName="Scope",
            Style=(Style)owner.FindResource(typeof(RadioButton)),Padding=new Thickness(4,6,4,6)}).ToArray();
        scopes[0].IsChecked=true;
        foreach(var option in scopes){option.Checked+=(_,_)=>Filter();tabs.Children.Add(option);}
        DockAt(side,tabs,Dock.Top);
        current.Visibility=Visibility.Collapsed;
        current.Checked+=(_,_)=>{if(!updating){scopes[1].IsChecked=true;Filter();}};
        current.Unchecked+=(_,_)=>Filter();DockAt(side,current,Dock.Top);
        scopes[2].Checked+=(_,_)=>current.IsChecked=false;
        count.Margin=new Thickness(3,15,0,9);count.Foreground=Paint("#B7BAC3");DockAt(side,count,Dock.Top);
        var list=new Grid();side.Children.Add(list);list.Children.Add(results);list.Children.Add(empty);
        empty.HorizontalAlignment=HorizontalAlignment.Center;empty.IsHitTestVisible=false;
        ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
        results.SelectionChanged+=(_,_)=>{
            if(!updating&&results.SelectedItem is ListBoxItem {Tag:MapPlace site})Select(site,true);
            if(!updating&&inventory)UpdateCard();
        };
        results.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!inventory&&e.OriginalSource is DependencyObject o&&ItemsControl.ContainerFromElement(results,o) is ListBoxItem {Tag:MapPlace site})
                map.FocusPlace(site,true);
        };
        results.MouseDoubleClick+=(_,e)=>{
            if(e.OriginalSource is DependencyObject o&&ItemsControl.ContainerFromElement(results,o) is ListBoxItem)OpenResult();
        };
        results.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){OpenResult();e.Handled=true;}};
        var right=new DockPanel();Grid.SetColumn(right,1);frame.Children.Add(right);
        var details=new StackPanel{Margin=new Thickness(18,11,16,10)};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,9,0,0)};
        var nameRow=new DockPanel();
        copy=ButtonFor("Copy coordinates",Copy);
        copy.Padding=new Thickness(10,5,10,5);copy.FontSize=12;copy.Margin=new Thickness(5,0,0,0);
        DockAt(nameRow,copy,Dock.Right);nameRow.Children.Add(heading);
        details.Children.Add(nameRow);
        address.Margin=new Thickness(0,4,0,0);details.Children.Add(address);
        coords.FontFamily=new FontFamily("Consolas");coords.Margin=new Thickness(0,3,0,0);details.Children.Add(coords);
        browse=ButtonFor("Browse clothing",()=>{if(inventory)OpenResult();else Browse(true);},true);
        business=ButtonFor("Open business assets",OpenCompany);
        actions.Children.Add(browse);actions.Children.Add(business);details.Children.Add(actions);
        DockAt(right,details,Dock.Bottom);
        var chart=new Grid();right.Children.Add(chart);
        chart.Children.Add(map);
        map.Choose=site=>{if(inventory)Browse(false);Select(site,false);};
        map.Hover=s=>readout.Text=s.Length==0?Legend:s;
        AutomationProperties.SetName(map,"Location map. Use arrow keys to pan, plus and minus to zoom and Home to fit.");
        var controls=new StackPanel{Orientation=Orientation.Vertical,HorizontalAlignment=HorizontalAlignment.Right,
            VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,12,12,0)};
        void Tool(string symbol,string tooltip,Action action){
            var b=ButtonFor(symbol,action);b.Width=38;b.Height=36;b.FontSize=symbol=="Fit"?12:18;b.Padding=new Thickness(0);
            b.Margin=new Thickness(0,0,0,5);b.ToolTip=tooltip;AutomationProperties.SetName(b,tooltip);controls.Children.Add(b);
        }
        Tool("+","Zoom in",()=>map.Zoom(1.6,map.Middle));
        Tool("−","Zoom out",()=>map.Zoom(1/1.6,map.Middle));
        Tool("Fit","Fit all results",map.Fit);
        Tool("◎","Center on selection",()=>{if(selected!=null)map.FocusPlace(selected,true);});
        chart.Children.Add(controls);
        var legend=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(12,12,0,0),
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};
        foreach(var (s,b) in new[]{("Clothing","#C7FA75"),("Business","#83DAF1")}){
            var dot=Text("●",14);dot.Foreground=Paint(b);dot.Margin=new Thickness(9,2,5,3);legend.Children.Add(dot);
            var t=Text(s,11,true);t.Margin=new Thickness(0,0,8,0);legend.Children.Add(t);
        }
        chart.Children.Add(new Border{Background=Paint("#E2101720"),CornerRadius=new CornerRadius(6),
            Margin=legend.Margin,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
            Child=legend,IsHitTestVisible=false});
        legend.Margin=new Thickness(0);
        readout.Text=Legend;status.Text=roadStatus;
        query.TextChanged+=(_,_)=>Filter();
        if(company!=null&&places.Any(p=>p.Company==company))query.Text=company;else Filter();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){query.Focus();query.SelectAll();e.Handled=true;}
            else if(e.Key==Key.Escape&&inventory){Browse(false);e.Handled=true;}
            else if(e.Key==Key.Enter&&query.IsKeyboardFocusWithin&&results.Items.Count>0){
                results.SelectedIndex=0;results.Focus();if(!inventory&&selected!=null)map.FocusPlace(selected,true);e.Handled=true;
            }
        };
        Loaded+=async (_,_)=>{query.Focus();await LoadData();};
        Closed+=(_,_)=>cancel.Cancel();
    }
    private const string Legend="Select a location to see editable clothing or shared business assets.";
    private async Task LoadData(){
        async Task Roads(){
            try{
                var roads=await Task.Run(()=>MapRoads.Load(cancel.Token));
                if(cancel.IsCancellationRequested)return;
                map.Roads=roads;map.InvalidateVisual();roadStatus="Local roads   ·   North up";
            }catch(Exception ex){
                if(cancel.IsCancellationRequested)return;
                roadStatus="Pins only   ·   Road layer unavailable";status.ToolTip=ex.Message;
            }
            status.Text=roadStatus;
        }
        var load=Roads();
        await Stores.EnsureAsync(cancel.Token);
        if(cancel.IsCancellationRequested)return;
        // Plain garments can have an editable color without any printable
        // artwork. Read an existing index only. Never rebuild it on map open.
        var listings=getItems().DistinctBy(x=>(x.Offer.Item,x.Print!.Key)).ToList();
        var seen=listings.Select(x=>x.Offer.Item).ToHashSet();
        try{
            var records=host.Archives.CachedRecords(true);
            var file=EmbeddedStore.FileIndex(true);
            if(records==null&&File.Exists(file)&&File.Exists(file+".colors")&&File.Exists(file+".shared"))
                records=await Task.Run(()=>EmbeddedStore.Load(true));
            if(cancel.IsCancellationRequested)return;
            if(records!=null)foreach(var r in records.Where(r=>r.Shop&&r.Status=="ok"))
                foreach(var id in r.Inherited.Prepend(r.Key))
                    if(Stores.Find(id) is {} offer&&seen.Add(offer.Item))listings.Add(new MapListing(offer,Fabric:r));
        }catch(Exception ex){
            readout.Text="Color index unavailable. Rebuild Garments in Archives.";
            readout.ToolTip=ex.Message;
        }
        foreach(var entry in listings)
            foreach(var b in entry.Offer.Locations){
                if(!byLocation.TryGetValue(b,out var list))byLocation[b]=list=new();
                list.Add(entry);
            }
        if(initialItem!=null&&Stores.Find(initialItem) is {} item){
            current.Visibility=Visibility.Visible;
            var label=Text("Only this garment · "+item.Name,12,true);label.MaxWidth=247;current.Content=label;
            current.ToolTip="Show shops selling "+item.Name;
        }
        UpdateCard();await load;
    }
    private void Copy(){
        if(selected==null)return;
        try{Clipboard.SetText(selected.Branch.Coordinates);copy.Content="Copied";}
        catch(System.Runtime.InteropServices.ExternalException){copy.Content="Copy failed";}
    }
    private void OpenCompany(){
        if(selected?.Company==null)return;
        PickedBusiness=selected.Company;DialogResult=true;
    }
    private void OpenResult(){
        if(results.SelectedItem is ListBoxItem {Tag:MapListing entry}){
            PickedItem=entry;DialogResult=true;
        }else if(!inventory&&selected!=null){
            if(byLocation.ContainsKey(selected.Branch))Browse(true);
            else if(selected.Company!=null)OpenCompany();
        }
    }
    private void Browse(bool open){
        if(inventory==open)return;
        updating=true;inventory=open;
        if(open)previousQuery=query.Text;
        query.Text=open?"":previousQuery;
        hint.Text=open?"Search clothing or print IDs":"Search names, areas and streets";
        back.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        ((FrameworkElement)scopes[0].Parent).Visibility=open?Visibility.Collapsed:Visibility.Visible;
        current.Visibility=!open&&initialItem!=null&&Stores.Find(initialItem)!=null?Visibility.Visible:Visibility.Collapsed;
        updating=false;Filter();query.Focus();
        if(open&&selected!=null)map.FocusPlace(selected,true);
    }
    private void UpdateCard(){
        var site=selected;
        copy.Visibility=site==null?Visibility.Collapsed:Visibility.Visible;copy.Content="Copy coordinates";
        heading.Text=site?.Name??"No matching locations";
        address.Text=site?.Branch.Near??"Clear the search or choose another filter.";
        address.ToolTip=address.Text;
        coords.Text=site?.Branch.Coordinates??"";
        int n=site==null?0:byLocation.GetValueOrDefault(site.Branch)?.Count??0;
        browse.Visibility=site?.Shop==true?Visibility.Visible:Visibility.Collapsed;
        bool color=results.SelectedItem is ListBoxItem{Tag:MapListing{Fabric:not null}};
        browse.Content=inventory?color?"Edit color":"Open print":n>0?$"Browse {n} {(n==1?"item":"items")}":!Stores.Ready&&Stores.Error==null?"Reading shops…":"No linked clothing";
        AutomationProperties.SetName(browse,browse.Content.ToString());
        browse.IsEnabled=inventory?results.SelectedItem!=null:n>0;
        browse.ToolTip=inventory?color?"Open the garment in Archives":"Open the selected print in Wardrobe":n>0?"Show editable clothing at this location":
            Stores.Error??"No matches in the local wardrobe. Index garments in Archives for color links.";
        ToolTipService.SetShowOnDisabled(browse,true);
        business.Visibility=site?.Company==null?Visibility.Collapsed:Visibility.Visible;
        business.Margin=new Thickness(site?.Shop==true?9:0,0,0,0);
        business.ToolTip="Open assets shared by "+site?.Company+" locations";
    }
    private void Select(MapPlace? site,bool recenter){
        selected=site;
        if(site!=null){
            updating=true;results.SelectedIndex=Array.IndexOf(shown,site);
            if(results.SelectedItem!=null)results.ScrollIntoView(results.SelectedItem);
            updating=false;map.FocusPlace(site,recenter);
        }
        UpdateCard();
    }
    private ListBoxItem Row(object tag,string title,string sub,Brush? dot){
        var layout=new DockPanel();
        if(dot!=null){
            var bullet=Text("●",13);bullet.Margin=new Thickness(0,0,8,0);bullet.Foreground=dot;
            DockAt(layout,bullet,Dock.Left);
        }
        var pair=new StackPanel();
        pair.Children.Add(Text(title,13,true));
        var note=Text(sub,11);note.Margin=new Thickness(0,3,0,0);pair.Children.Add(note);layout.Children.Add(pair);
        var row=new ListBoxItem{Tag=tag,Content=layout,Style=(Style)host.FindResource(typeof(ListBoxItem)),ToolTip=title+"\n"+sub};
        AutomationProperties.SetName(row,title+"  ·  "+sub);
        return row;
    }
    private void Filter(){
        if(updating)return;
        updating=true;
        var terms=query.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        bool Match(string label)=>terms.All(t=>label.Contains(t,StringComparison.OrdinalIgnoreCase));
        hint.Visibility=terms.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(inventory&&selected!=null){
            var entries=byLocation[selected.Branch].Where(x=>Match(x.Terms))
                .OrderBy(x=>x.Offer.Item!=(initialItem==null?null:Stores.Find(initialItem)?.Item))
                .ThenBy(x=>x.Fabric!=null).ThenBy(x=>x.Offer.Name).ThenBy(x=>x.Print?.Key).ToArray();
            results.ItemsSource=entries.Select(e=>Row(e,e.Offer.Name+(e.Offer.Price is int cost?"   ·   $"+cost:""),
                e.Detail,null)).ToArray();
            results.SelectedIndex=entries.Length==0?-1:0;
            count.Text=entries.Length==1?"1 MATCHING ITEM":entries.Length+" MATCHING ITEMS";empty.Text="No matching clothing";
            UpdateCard();
        }else{
            var chosen=current.IsChecked==true&&initialItem!=null?Stores.Find(initialItem):null;
            shown=all.Where(s=>(scopes[0].IsChecked==true||scopes[1].IsChecked==true&&s.Shop||
                scopes[2].IsChecked==true&&s.Company!=null)&&(chosen==null||chosen.Locations.Contains(s.Branch))&&Match(s.Terms)).ToArray();
            results.ItemsSource=shown.Select(s=>Row(s,s.Name,s.Branch.Near,s.Shop?Paint("#C7FA75"):Paint("#83DAF1"))).ToArray();
            count.Text=$"{shown.Length} OF {all.Length} LOCATIONS";empty.Text="No matching locations";
            var target=selected!=null&&shown.Contains(selected)?selected:shown.FirstOrDefault();
            map.Bind(shown,target);Select(target,false);
        }
        empty.Visibility=results.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        updating=false;
    }
    internal void Check(string folder){
        static void Require(bool ok,string what){if(!ok)throw new IOException("Map check failed · "+what);}
        var body=(FrameworkElement)Content;
        void Render(string name){
            var size=new Size(1160,740);body.Measure(size);body.Arrange(new Rect(size));body.UpdateLayout();
            var bmp=new RenderTargetBitmap(1160,740,96,96,PixelFormats.Pbgra32);bmp.Render(body);
            Pixels.Save(bmp,Path.Combine(folder,name+".png"));
        }
        var worker=LoadData();var frame=new DispatcherFrame();var end=DateTime.UtcNow.AddMinutes(4);
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
        timer.Tick+=(_,_)=>{if(worker.IsCompleted||DateTime.UtcNow>=end)frame.Continue=false;};
        timer.Start();try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
        Require(worker.IsCompleted,"Timeout");worker.GetAwaiter().GetResult();
        Require(map.Roads.Length>0,status.ToolTip?.ToString()??"No roads");
        query.Clear();Render("Atlas");
        Require(map.MarkerCount==all.Length,"Visible markers");
        if(initialItem!=null&&Stores.Find(initialItem) is {} currentItem){
            current.IsChecked=true;
            Require(shown.Length==currentItem.Locations.Length&&shown.All(s=>currentItem.Locations.Contains(s.Branch)),"Current garment filter");
            current.IsChecked=false;scopes[0].IsChecked=true;
        }
        query.Text="Taco Bell";Render("AtlasRestaurants");
        Require(shown.Length==4&&shown.All(s=>s.Company=="Taco Bomb"),"Taco Bomb locations");
        query.Text="Bargain World";Require(selected!=null&&selected.Shop,"Shop filter");
        var college=shown.Single(s=>byLocation[s.Branch].Any(l=>l.Garment?.item=="1e8b042d"));
        Select(college,true);Render("AtlasDetail");var before=map.Scale;
        map.Zoom(1.25,map.Middle);Require(map.Scale>before,"Zoom");Render("AtlasInspect");
        map.Pick(map.Middle);Require(selected==college,"Pin selection");
        Browse(true);query.Text="0-290";Render("AtlasStock");
        Require(results.SelectedItem is ListBoxItem{Tag:MapListing m}&&m.Garment?.item=="1e8b042d","Wardrobe link");
        Browse(false);Require(query.Text=="Bargain World","Restoring location search");
        File.WriteAllText(Path.Combine(folder,"map-ok.txt"),$"{all.Length} locations, {all.Count(s=>s.Shop)} clothing stores, {all.Count(s=>s.Company!=null)} asset links, {byLocation.Count} clothing inventories, {map.Roads.Length} road tiles.");
    }
}
