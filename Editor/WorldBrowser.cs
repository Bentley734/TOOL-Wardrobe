using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

public partial class WorldBrowser : UserControl {
    private sealed record Category(string Key,string Name,string Count,string? Hint=null);
    // Use the same predicates for the sidebar totals and the results. These
    // independent groups overlap and don't require a name or a model link.
    private static readonly (string Key,string Name,string Hint,Func<WorldTexture,bool> Test)[] TextureFilters=new (string Key,string Name,string Hint,Func<WorldTexture,bool> Test)[]{
        ("sheets","Layered textures","Cube faces, arrays and volume slices on a single sheet",t=>t.Sheet.Length!=0),
        ("mapsData","Normals & masks","Single-channel images and two-channel normal maps",t=>t.Dx is 61 or 65 or 80 or 83),
        ("hdr","HDR & 16-bit","Lighting, floating-point and high precision maps",t=>t.Dx is 10 or 11 or 54 or 95 or 96),
        ("small","Small textures","256 pixels or less on the longest edge",t=>Math.Max(t.W,t.H)<=256),
        ("irregular","Odd sizes","Width or height is not a power of two",t=>(t.W&(t.W-1))!=0||(t.H&(t.H-1))!=0),
        ("unnamed","Unnamed","No label, business or object name. Search by pack, #ID, size or format.",
            t=>t.Tag==null&&t.Business==null&&string.IsNullOrWhiteSpace(t.ObjectTitle))
    }.Concat(FoodIndex.Rules.Select((r,i)=>("eat"+i,r.Name,r.Terms,(Func<WorldTexture,bool>)(t=>(t.FoodBits&(1<<i))!=0)))).Append(("eatAll","All food & drink","Products, menus and packaging",t=>t.FoodBits!=0)).Append(("eatDrinks","All drinks","Search by original or replacement brand",t=>(t.FoodBits&2048)!=0)).ToArray();
    private sealed class Card : INotifyPropertyChanged {
        internal WorldTexture Item {get;}
        public string Name {get;}
        public Visibility Badge=>Item.HasModel?Visibility.Visible:Visibility.Collapsed;
        public string Sub {get;}
        public string Detail=>Item.Name+"\n"+Item.Key+"  ·  "+Item.Size+(Item.BrandHint==null?"":"\nBrand alias · "+Item.BrandHint);
        public string Mark {get; private set;}="";
        public BitmapSource? Thumb {get; private set;}
        public event PropertyChangedEventHandler? PropertyChanged;
        internal int Preferred {get;}
        internal string? MatchedName {get;}
        internal Card(WorldTexture t,string mark,string[] terms,bool showBusiness){
            Item=t;Mark=mark;
            // One texture can be used by many props. Show the matching
            // object first without changing the catalog or the other links.
            if(t.Tag==null&&terms.Length>0&&t.Links is {Count:>0} links){
                int best=0;
                for(int i=0;i<links.Count;i++){
                    var model=links[i].Model;
                    int score=terms.Count(term=>model.Contains(term,StringComparison.OrdinalIgnoreCase));
                    if(score<=best)continue;
                    best=score;Preferred=i;MatchedName=WorldCatalog.Clean(model);
                }
            }
            if(showBusiness&&t.Business!=null&&t.BusinessTitle!=null){
                Name=t.BusinessTitle;
                Sub=t.Business+"  ·  #"+t.Id;
            }else{
                Name=t.Tag?.Split(" · ").LastOrDefault()??(t.Business!=null?t.Name:MatchedName??t.ObjectTitle??t.Pack.Short);
                Sub=(t.BrandHint==null?t.Size:"Alias · "+t.BrandHint)+"  ·  #"+t.Id;
            }
            if(t.IsPlate)Name=Name.Replace("Leonida — ","");
        }
        internal void Label(string text){Mark=text;PropertyChanged?.Invoke(this,new(nameof(Mark)));}
        internal void Load(BitmapSource image){Thumb=image;PropertyChanged?.Invoke(this,new(nameof(Thumb)));}
    }
    public event Action? IndexComplete;
    internal IEnumerable<WorldTexture> BusinessTextures {get;private set;}=Array.Empty<WorldTexture>();
    internal IEnumerable<WorldTexture> EmployeeFabrics {get;private set;}=Array.Empty<WorldTexture>();
    private (string Scope,string Query,string? Keep)? pendingFilter;
    internal Action Sync=()=>{};
    internal bool Working {get;private set;}
    internal int Drafts=>drafts.Count;
    internal bool Restoring=>Draft?.Restore==true;
    internal string? Last=>lib.Last;
    internal bool CanUndo=>setup==null&&!Working&&!loading&&!searching&&Last!=null;
    internal bool CanApply=>setup==null&&!Working&&!loading&&!searching&&Draft!=null&&preview!=null&&current!=null&&Preview.IsChecked==true;
    private const int PerPage=12;
    private readonly Dictionary<string,WorldDraft> drafts=new();
    private WorldLibrary lib=new();
    private bool started,loading,locked,searching;
    private List<Category> categories=new();
    private WorldTexture[] filtered=Array.Empty<WorldTexture>();
    private int page;
    private int PageCount=>Math.Max(1,(filtered.Length+PerPage-1)/PerPage);
    private WorldTexture? selected;
    private WorldDraft? Draft=>selected==null?null:drafts.GetValueOrDefault(selected.Key);
    private BitmapSource? original,current,preview;
    private readonly CancellationTokenSource lifetime=new();
    private CancellationTokenSource? selection,tilesLoad,filter;
    private readonly SemaphoreSlim thumbnails=new(1);
    private readonly DispatcherTimer render=new(){Interval=TimeSpan.FromMilliseconds(50)};
    private string Scope=string.Empty;
    private string Mark(WorldTexture t)=>drafts.ContainsKey(t.Key)?"Draft":lib.Changed.Contains(t.Key)?"Edited":"";
    public WorldBrowser(){
        InitializeComponent();
        render.Tick+=(_,_)=>Compose();
    }
    internal void Start(){
        Sync();
        if(started)return;
        started=true;
        if(Window.GetWindow(this) is Window host)host.Closed+=(_,_)=>{lifetime.Cancel();tilesLoad?.Cancel();selection?.Cancel();filter?.Cancel();render.Stop();StopObject();};
        Scan();
    }
    private void Report(string text){Status.Text=text;Status.ToolTip=text;}
    private void Failure(Exception ex){
        string text=ex.Message.Split('\n')[0].Trim();
        Report(text);
        Status.ToolTip=ex.Message;
    }
    private void Reload(object sender,RoutedEventArgs e)=>Scan();
    private async void Scan(){
        if(loading||Working)return;
        BackToLibrary(this,new RoutedEventArgs());
        loading=true;searching=false;
        filter?.Cancel();tilesLoad?.Cancel();selection?.Cancel();
        Nav.IsEnabled=Rescan.IsEnabled=false;
        filtered=Array.Empty<WorldTexture>();ShowPage(0);
        var scan=new WorldLibrary();
        Empty.Text="Reading game texture lists…";PackCount.Text="";
        try{
            await Task.Run(()=>scan.Index(s=>Dispatcher.BeginInvoke(new Action(()=>{if(loading)Report(s);})),lifetime.Token));
            lib=scan;
            BusinessTextures=lib.Textures.Where(t=>t.Business!=null).ToArray();
            // WorldPack.Discover has already validated the regular peds pack names.
            // Exclude the separate peds_loose archive from the employee fabric join.
            EmployeeFabrics=lib.Textures.Where(t=>t.Pack.Group=="peds"&&
                t.Pack.Name.StartsWith("ttdb_peds_",StringComparison.Ordinal)).ToArray();
            var group=Scope;
            if(group==""||group=="ads"&&!lib.Textures.Any(t=>t.Ad))
                group=lib.Textures.Any(t=>t.Ad)?"ads":"all";
            counts=new();
            void Count(string key)=>counts[key]=counts.GetValueOrDefault(key)+1;
            foreach(var t in lib.Textures){
                Count(t.Pack.Group);
                if(t.Topic!=null&&t.Topic!=t.Pack.Group)Count(t.Topic);
                if(t.Ad)Count("ads");
                if(t.IsPlate)Count("plates");
                if(t.HasModel)Count("linked");
                foreach(var groupFilter in TextureFilters)if(groupFilter.Test(t))Count(groupFilter.Key);
            }
            counts["businesses"]=BusinessTextures.Count();
            IndexModels.Visibility=SetupAvailable?Visibility.Visible:Visibility.Collapsed;
            RebuildMenu(group);
            int records=lib.Coverage.Values.Sum(c=>c.Total);
            PackCount.Text=$"{lib.Textures.Count:N0} of {records:N0} world textures   ·   {lib.Coverage.Count} packs";
            if(lib.Skipped.Count>0)PackCount.Text+="   ·   "+lib.Skipped.Count+" skipped";
            PackCount.ToolTip=string.Join("\n",new[]{"Indexed TTPF records in readable world packs.",
                "Find decoration textures in Wardrobe. Embedded RPF textures are separate."}
                .Concat(lib.Skipped.Select(x=>x+"   ·   could not read pack"))
                .Concat(lib.Coverage.Where(x=>x.Value.Total!=x.Value.Listed)
                    .Select(x=>$"{x.Key.Short}   ·   {x.Value.Total-x.Value.Listed:N0} unsupported")));
        }catch(OperationCanceledException){return;}
        catch(Exception e){Failure(e);Empty.Text="Unable to index textures. Check the status below and refresh.";return;}
        finally{loading=false;Rescan.IsEnabled=Nav.IsEnabled=true;Sync();}
        Report("Select a texture to compare or replace it.");
        if(pendingFilter is { } pending){
            pendingFilter=null;
            OpenFilter(pending.Scope,pending.Query,pending.Keep);
        }else SearchNow();
        IndexComplete?.Invoke();
    }
    private Dictionary<string,int> counts=new();
    private void RebuildMenu(string scope){
        categories=new();
        void Add(string key,string name,int count,string? hint=null)=>categories.Add(new Category(key,name,count.ToString("N0"),hint));
        void Section(string name)=>categories.Add(new Category("",name,""));
        void Topic(string key,string name){if(counts.GetValueOrDefault(key)>0)Add(key,name,counts[key]);}
        Add("all","All textures",lib.Textures.Count);
        Add("drafts","Drafts",Drafts);
        Add("edited","Edited",lib.Changed.Count);
        Section("FOOD & DRINK"); Topic("eatAll","All food & drink");Topic("eatDrinks","All drinks");for(int i=0;i<FoodIndex.Rules.Length;i++)Topic("eat"+i,FoodIndex.Rules[i].Name);Section("COLLECTIONS");
        Topic("businesses","Businesses");
        Topic("ads","Billboards & ads");
        Topic("plates","License plates");
        foreach(var g in WorldCatalog.Groups)if(g.Key!="food")Topic(g.Key,g.Name);
        if(TextureFilters.Any(f=>counts.ContainsKey(f.Key))){
            Section("TEXTURE DETAILS");
            foreach(var f in TextureFilters)if(!f.Key.StartsWith("eat")&&counts.TryGetValue(f.Key,out var count))Add(f.Key,f.Name,count,f.Hint);
        }
        Section("GAME FILES");
        foreach(var pair in WorldPack.Categories)Topic(pair.Key,pair.Value);
        locked=true;Nav.ItemsSource=categories;Nav.SelectedItem=categories.FirstOrDefault(c=>c.Key==scope)??categories[0];
        Scope=((Category)Nav.SelectedItem).Key;locked=false;
    }
    private void CategoryChanged(object sender,SelectionChangedEventArgs e){
        if(locked||loading||Nav.SelectedItem is not Category cat||cat.Key=="")return;
        BackToLibrary(this,e);
        if(!keepQuery){
            locked=true;Query.Clear();AnyShape.IsChecked=true;Has3D.IsChecked=Large.IsChecked=false;locked=false;
        }
        Scope=cat.Key;SearchNow();
    }
    // Put the whole filter in the search field. Editing or clearing it, switching
    // collections, or returning from a scan must never leave a hidden constraint.
    public void OpenBusiness(string business,string? kind=null)=>
        OpenFilter("businesses",((WorldBusiness.Match(business)??business)+" "+kind).Trim());

    // Resolve the texture against the active index, even when the link was
    // opened before a rescan finished. IDs are only unique inside one pack.
    internal void OpenFabric(WorldTexture t)=>
        OpenFilter(t.Pack.Group,$"{t.Pack.Name} #{t.Id} {t.W}x{t.H}");

    private void OpenFilter(string scope,string query,string? keep=null,bool stayOnModel=false){ if(scope=="food")scope="eatAll";
        if(Working)return;
        if(!started||loading||categories.Count==0){
            pendingFilter=(scope,query,keep);
            if(!started)Start();
            else if(!loading)Scan();
            return;
        }
        CloseImage(this,new RoutedEventArgs());
        if(!stayOnModel)BackToLibrary(this,new RoutedEventArgs());
        var category=categories.FirstOrDefault(c=>c.Key==scope)??categories.First(c=>c.Key=="all");
        locked=true;
        try{
            Scope=category.Key;
            Nav.SelectedItem=category;
            Nav.ScrollIntoView(category);
            Has3D.IsChecked=Large.IsChecked=false;
            AnyShape.IsChecked=true;
            if(!stayOnModel)Preview.IsChecked=true;
            Query.Text=query;
            Query.CaretIndex=Query.Text.Length;
        }finally{locked=false;}
        SearchNow(keep:keep);
    }

    private bool keepQuery;
    private void ShowAllTextures(object sender,RoutedEventArgs args)=>OpenFilter("all","");
    private void WidenSearch(object sender,RoutedEventArgs args)=>OpenFilter("all",Query.Text);
    private void QueryChanged(object sender,TextChangedEventArgs e){
        if(!started)return;
        Hint.Visibility=Query.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        ClearSearch.Visibility=Query.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        if(locked)return;
        // An explicit All textures or game file search should stay in scope,
        // even if an asset name happens to include a business or "plate".
        if((Scope is "ads" or "plates")&&counts.GetValueOrDefault("businesses")>0&&
            !Query.Text.Contains('#')&&WorldBusiness.ParseQuery(Query.Text).Name!=null){
            keepQuery=true;
            try{Nav.SelectedItem=categories.First(c=>c.Key=="businesses");Nav.ScrollIntoView(Nav.SelectedItem);}
            finally{keepQuery=false;}
            return;
        }
        if(Scope=="ads"&&counts.ContainsKey("plates")&&
            System.Text.RegularExpressions.Regex.IsMatch(Query.Text,@"\b(?:licen[cs]e|number ?plate|plates?)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
            keepQuery=true;
            try{Nav.SelectedItem=categories.First(c=>c.Key=="plates");Nav.ScrollIntoView(Nav.SelectedItem);}
            finally{keepQuery=false;}
            return;
        }
        SearchNow(true);
    }
    private void ShapeChanged(object sender,RoutedEventArgs e){if(started&&!locked)SearchNow();}
    private void ClearFilter(object sender,RoutedEventArgs e){Query.Clear();Query.Focus();}
    private async void SearchNow(bool typing=false,string? keep=null){
        if(loading||Working)return;
        filter?.Cancel();
        var token=(filter=new CancellationTokenSource()).Token;
        searching=true;Sync();
        var scope=Scope;
        var detailTest=TextureFilters.FirstOrDefault(f=>f.Key==scope).Test;
        var all=scope=="businesses"?BusinessTextures:lib.Textures;
        var keys=scope=="drafts"?drafts.Keys.ToHashSet():scope=="edited"?lib.Changed.ToHashSet():null;
        var query=System.Text.RegularExpressions.Regex.Replace(Query.Text,@"(?<=\d)\s*[xX×]\s*(?=\d)","x");
        var (business,kind,words)=WorldBusiness.ParseQuery(query,scope=="businesses");
        int shape=Wide.IsChecked==true?1:Tall.IsChecked==true?-1:Square.IsChecked==true?0:2;
        bool hd=Large.IsChecked==true;
        bool require3D=Has3D.IsChecked==true;
        try{
            if(typing)await Task.Delay(175,token);
            var matches=await Task.Run(()=>{
                var result=new List<WorldTexture>();
                foreach(var t in all){
                    token.ThrowIfCancellationRequested();
                    if(detailTest!=null){
                        if(!detailTest(t))continue;
                    }else if(scope=="businesses"){
                        if((business!=null&&!t.BelongsTo(business))||(kind!=null&&kind!=t.BusinessKind))continue;
                    }else if(scope=="ads"?!t.Ad:scope=="plates"?!t.IsPlate:keys!=null?!keys.Contains(t.Key):scope!="all"&&t.Pack.Group!=scope&&t.Topic!=scope)continue;
                    if(require3D&&!t.HasModel)continue;
                    if(hd&&Math.Max(t.W,t.H)<1024||shape!=2&&t.W.CompareTo(t.H)!=shape)continue;
                    if(!t.Matches(words))continue;
                    result.Add(t);
                }
                if(scope=="businesses")return result.OrderBy(t=>t.Business).ThenBy(t=>t.BusinessKind)
                    .ThenBy(t=>t.BusinessTitle).ThenByDescending(t=>t.W*t.H).ToArray();
                if(scope.StartsWith("eat"))return result.OrderBy(t=>t.BrandHint??t.Business??"~").ThenBy(t=>t.ObjectTitle).ToArray();if(scope=="ads")return result.OrderBy(t=>t.Pack.Name=="ttdb_maps_7_7.ttpf"&&t.Id==8256?0:
                    t.Tag!.StartsWith("Billboard")?(t.Top==0?1:2):3).ThenBy(t=>t.Tag).ToArray();
                if(scope=="plates")return result.OrderBy(t=>t.Tag).ToArray();
                if(words.Length!=0||WorldCatalog.Groups.Any(g=>g.Key==scope))
                    return result.OrderBy(t=>t.Tag!=null?0:t.HasModel?1:2).ThenBy(t=>t.ObjectTitle).ToArray();
                return result.ToArray();
            },token);
            if(token.IsCancellationRequested||Working)return;
            filtered=matches;
            int index=keep==null?-1:Array.FindIndex(matches,t=>t.Key==keep);
            ShowPage(index<0?0:index/PerPage,index<0?0:index%PerPage);
        }catch(OperationCanceledException){}
        catch(Exception ex){Failure(ex);}
        finally{if(!token.IsCancellationRequested){searching=false;Sync();}}
    }
    private void ShowPage(int target,int position=0){
        tilesLoad?.Cancel();
        page=Math.Clamp(target,0,PageCount-1);
        Prev.IsEnabled=page>0;Next.IsEnabled=page+1<PageCount;
        PageNumber.Text=(page+1).ToString();Pages.Text=$"of {PageCount:N0}";
        Hits.Text=filtered.Length==1?"1 result":filtered.Length.ToString("N0")+" results";
        var terms=Query.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var cards=filtered.Skip(page*PerPage).Take(PerPage).Select(t=>new Card(t,Mark(t),terms,Scope=="businesses")).ToArray();
        locked=true;Tiles.ItemsSource=cards;Tiles.SelectedIndex=cards.Length==0?-1:Math.Min(position,cards.Length-1);locked=false;
        Empty.Text=cards.Length>0?"":lib.Textures.Count==0?"No supported texture packs found in data\\ttdb.":
            Scope=="drafts"&&Drafts==0?"Drop an image on a texture to create a draft.":
            Scope=="edited"&&lib.Changed.Count==0?"Installed world edits appear here.":"No textures match. Choose Show all to clear the search and filters.";
        bool restricted=Scope!="all"||Has3D.IsChecked==true||Large.IsChecked==true||AnyShape.IsChecked!=true;
        Widen.Visibility=!loading&&cards.Length==0&&restricted&&!string.IsNullOrWhiteSpace(Query.Text)?Visibility.Visible:Visibility.Collapsed;
        ReadSelection();
        if(cards.Length>0)LoadThumbs(cards);
    }
    private async void LoadThumbs(Card[] cards){
        var token=(tilesLoad=new CancellationTokenSource()).Token;
        var catalog=lib;
        try{
            await thumbnails.WaitAsync(token);
            try{
                await Task.Run(()=>catalog.Thumbnails(cards.Select(c=>c.Item).ToArray(),token,(t,img)=>
                    Dispatcher.BeginInvoke(new Action(()=>{if(!token.IsCancellationRequested)cards.First(c=>c.Item==t).Load(img);}))),token);
            }finally{thumbnails.Release();}
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!token.IsCancellationRequested)Failure(ex);}
    }
    private void Turn(object sender,RoutedEventArgs e)=>ShowPage(page+(sender==Prev?-1:1));
    private void Jump(object sender,KeyEventArgs e){
        if(e.Key!=Key.Enter)return;
        e.Handled=true;
        if(int.TryParse(PageNumber.Text,out var value)&&value>0)ShowPage(value-1);
        else PageNumber.Text=(page+1).ToString();
    }
    private void Wheel(object sender,MouseWheelEventArgs e){
        if(e.Delta>0&&Prev.IsEnabled||e.Delta<0&&Next.IsEnabled)ShowPage(page-Math.Sign(e.Delta));
        e.Handled=true;
    }
    private void PickTile(object sender,SelectionChangedEventArgs e){if(!locked)ReadSelection();}
    private async void ReadSelection(){
        selection?.Cancel();render.Stop();
        var t=selected=(Tiles.SelectedItem as Card)?.Item;
        ChangeObject(t);
        original=current=preview=null;
        Texture.Source=null;Inspector.IsEnabled=false;
        Record.Text=t==null?"":$"ID  #{t.Id}";
        Title.Text=t?.Business!=null?t.Name:(Tiles.SelectedItem as Card)?.MatchedName??t?.Name??"Select a texture";
        Title.ToolTip=Title.Text;
        Subtitle.Text=t==null?"":t.Pack.Name+"   ·   "+t.Mips+" mip levels";
        Format.Text=t==null?"":t.Size+"   ·   "+t.EncodingName;
        FormatNote.Text=t?.Dx switch{
            61 or 65 or 80=>"Grayscale uses the red channel of your image.",
            54=>"Grayscale maps to the original height range.",
            83=>"The game texture stores red and green. Blue is reconstructed for preview.",
            96=>"Signed HDR uses gray 128 for zero. PNG edits have limited precision.",
            95 or 10 or 11=>"PNG edits have lower precision than the original texture.",
            _=>""
        };
        if(t!=null&&t.Sheet!="")FormatNote.Text=t.Sheet+"\nRead across, then down. Keep the exported PNG grid and dimensions. "+FormatNote.Text;
        FormatNote.Visibility=FormatNote.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        Format.ToolTip=FormatNote.Text.Length>0?FormatNote.Text:null;
        FileTitle.Text=t==null?"":"Loading full resolution…";
        Placement.Visibility=Visibility.Collapsed;
        Sync();
        if(t==null)return;
        var token=(selection=new CancellationTokenSource()).Token;
        bool edited=lib.Changed.Contains(t.Key);
        try{
            await Task.Delay(55,token);
            var images=await Task.Run(()=>{
                var stock=WorldLibrary.Read(t,true);
                token.ThrowIfCancellationRequested();
                return (stock,installed:edited?WorldLibrary.Read(t,false):stock);
            },token);
            if(token.IsCancellationRequested)return;
            (original,current)=images;
            Inspector.IsEnabled=true;
            BindDraft(false);
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!token.IsCancellationRequested){FileTitle.Text="Cannot read this texture";Failure(ex);}}
    }
}




