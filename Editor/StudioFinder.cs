using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Atelier;

public partial class Studio {
    private sealed record Hit(string Id,string Group,string Title,string Note,object Target){
        public string Star {get;set;}="";
        public override string ToString()=>Title+", "+Group;
    }
    private sealed record StaffTarget(string Employer,Uniform Uniform);
    private sealed record Collection(string Key,string Name,string Hint);
    private static readonly Collection[] Collections=new[]{
        new Collection("plates","License plates","Browse by state, design or year"),
        new Collection("ads","Billboards & ads","Outdoor advertising, posters and signs"),
        new Collection("food","Food & drink","Restaurants, packaging and drink dispensers"),
        new Collection("eatDrinks","All drinks","Beverages, soda, coffee and beer"),
        new Collection("eat0",FoodIndex.Rules[0].Name,FoodIndex.Rules[0].Terms),
        new Collection("eat1",FoodIndex.Rules[1].Name,FoodIndex.Rules[1].Terms),
        new Collection("eat2",FoodIndex.Rules[2].Name,FoodIndex.Rules[2].Terms),
        new Collection("eat3",FoodIndex.Rules[3].Name,FoodIndex.Rules[3].Terms),
        new Collection("eat4",FoodIndex.Rules[4].Name,FoodIndex.Rules[4].Terms),
        new Collection("eat5",FoodIndex.Rules[5].Name,FoodIndex.Rules[5].Terms),
        new Collection("eat6",FoodIndex.Rules[6].Name,FoodIndex.Rules[6].Terms),
        new Collection("eat7",FoodIndex.Rules[7].Name,FoodIndex.Rules[7].Terms),
        new Collection("eat8",FoodIndex.Rules[8].Name,FoodIndex.Rules[8].Terms),
        new Collection("eat9",FoodIndex.Rules[9].Name,FoodIndex.Rules[9].Terms),
        new Collection("road","Road signs","Traffic, street and highway signs"),
        new Collection("cars","Car graphics","Liveries, sponsors and decals"),
        new Collection("screens","Screens & TVs","Displays, phones and monitors")
    };
    private static Hit CollectionHit(Collection c)=>new("c/"+c.Key,"Collection",c.Name,c.Hint,c);
    private static Hit WorldHit(WorldTexture t)=>new("w/"+t.Key,"World",t.Name,t.Code+"   ·   "+t.Size+(t.HasModel?"   ·   3D":""),t);
    private static Hit CompanyHit(Company c)=>new("b/"+c.Name,"Business",c.Name,c.FullSummary,c);
    private static Hit PrintHit(Print p)=>new("p/"+p.Key,"Wardrobe",p.Label,p.Key+"   ·   "+(p.RawPage?"Raw texture":p.Looks.Length>0?p.Looks.Length+" placements":"Flat print"),p);
    private static string RecordId(RpfSlot r)=>$"a/{r.Kind}/{r.Resource}/{r.Key}/{r.Position}/{r.Start}";
    private static Hit RecordHit(RpfSlot r)=>new(RecordId(r),r.Garment?"Fabric":r.Palette?"Palette":"Embedded",r.Title,
        r.Detail+(r.Garment?"":"   ·   "+r.Key)+(r.Status=="ok"?"":"   ·   Read only"),r);
    private static Hit UniformHit(string company,Uniform u)=>new("u/"+company+"/"+u.Print.Key+"/"+u.Role,
        u.Employee?"Staff print":"Shop & other",company+"  ·  "+u.Role,u.Print.Key+"   ·   "+(u.Employee?"Employee uniform":"Other clothing")+(u.Model!=null?"   ·   3D":""),new StaffTarget(company,u));
    private static Hit ModelHit(ModelSet s)=>new("m/"+s.Key,"3D models",s.Title,s.Business+"   ·   Model and material changes",s);

    private FinderHistory? finderHistory;
    private CancellationTokenSource? findRequest;
    private bool findLock,findBusy,readingIndexes;
    private bool FinderVisible=>FinderLayer?.Visibility==Visibility.Visible;
    private bool FinderAllowed=>ready&&!busy&&!World.Working&&!Archives.Working&&PackProgress.Visibility!=Visibility.Visible;
    private string findArchiveNote="";
    private void FitHeader(object sender,SizeChangedEventArgs e){
        PositionThemes();
        double w=e.NewSize.Width;
        Wordmark.Visibility=w<1540?Visibility.Collapsed:Visibility.Visible;
        FindKeys.Visibility=w<1610?Visibility.Collapsed:Visibility.Visible;
        FindLabel.Visibility=w<1390?Visibility.Collapsed:Visibility.Visible;
        ProjectLabel.Visibility=MapLabel.Visibility=ModsLabel.Visibility=w<1310?Visibility.Collapsed:Visibility.Visible;
        Queued.MaxWidth=w<1190?0:90;
    }
    private void WorkspaceClick(object sender,RoutedEventArgs args){
        if(!FinderAllowed||projectBusy||ThemeVisible||FinderVisible)return;
        if(sender==ProjectButton)OpenProjects();
        else if(sender==MapButton)OpenAtlas();
        else if(sender==ModsButton)OpenMods();
    }
    private void InitFinder(){
        World.IndexComplete+=()=>{if(FinderVisible)RefreshFinder();};
        Closed+=(_,_)=>findRequest?.Cancel();
    }
    private Hit? CurrentAsset(){
        if(WorldTab.IsChecked==true)return World.ActiveTexture is WorldTexture t?WorldHit(t):null;
        if(ArchiveTab.IsChecked==true)return Archives.ActiveRecord is RpfSlot r?RecordHit(r):null;
        if(BusinessTab.IsChecked==true)return BrandList.SelectedItem is Company c?CompanyHit(c):null;
        if(item==null)return null;
        if(fit!=null&&staffNames.TryGetValue((item.Key,fit.item),out var employer)&&companies.TryGetValue(employer,out var owner)&&
           owner.Garments.Find(u=>u.Print==item&&u.Items.Contains(fit.item)) is Uniform u)return UniformHit(employer,u);
        return PrintHit(item);
    }
    private async void FindAssets(object sender,RoutedEventArgs args){
        if(!FinderAllowed||FinderVisible)return;
        Flush();
        try{finderHistory??=new FinderHistory(Path.Combine(Packs.Editor,"finder.tsv"));}
        catch(Exception ex){Error(ex);return;}
        findLock=true;
        FinderLayer.Visibility=Visibility.Visible;
        MainShell.IsEnabled=false;
        FindQuery.Clear();FindAny.IsChecked=true;
        FindQuery.Focus();FindQuery.SelectAll();
        World.Start();
        readingIndexes=true;findLock=false;
        RefreshFinder();
        try{
            await Archives.ReadFinderIndexes();
            findArchiveNote=Archives.CachedRecords(true)==null||Archives.CachedRecords(false)==null?"Open Archives to index missing records.":"";
        }catch(Exception ex){
            findArchiveNote="Some archives could not be read. Rebuild their index in Archives.";
            FindStats.ToolTip=ex.GetBaseException().Message;
        }finally{
            readingIndexes=false;
            if(FinderVisible)RefreshFinder();
        }
    }
    private void FinderBackdrop(object sender,MouseButtonEventArgs e){
        if(e.OriginalSource==FinderLayer){CloseFinder(sender,e);e.Handled=true;}
    }
    private void CloseFinder(object sender,RoutedEventArgs e){
        findRequest?.Cancel();findBusy=false;
        FinderLayer.Visibility=Visibility.Collapsed;
        MainShell.IsEnabled=true;
        FindResults.ItemsSource=null;findItems=Array.Empty<object>();
        FindButton.Focus();
    }
    private void ClearFinder(object sender,RoutedEventArgs e){FindQuery.Clear();FindQuery.Focus();}
    private void SearchFinder(object sender,RoutedEventArgs e){
        if(FinderVisible&&!findLock)RefreshFinder(true);
    }
    private bool FinderKeys(KeyEventArgs e){
        bool control=Keyboard.Modifiers==ModifierKeys.Control;
        if(control&&e.Key==Key.K){
            if(!FinderVisible)FindAssets(this,e);else{FindQuery.Focus();FindQuery.SelectAll();}
            e.Handled=true;return true;
        }
        if(!FinderVisible)return false;
        if(e.Key==Key.Escape)CloseFinder(this,e);
        else if(control&&e.Key==Key.D)FavoriteHit(this,e);
        else if(e.Key==Key.Enter&&Keyboard.FocusedElement is not Button)OpenFinderHit(this,e);
        else if((e.Key==Key.Down||e.Key==Key.Up)&&FindResults.Items.Count>0&&Keyboard.FocusedElement==FindQuery){
            FindResults.SelectedIndex=Math.Clamp(FindResults.SelectedIndex+(e.Key==Key.Down?1:-1),0,FindResults.Items.Count-1);
            FindResults.ScrollIntoView(FindResults.SelectedItem);
        }else return true; // Normal typing, Tab and list navigation still reach the focused control.
        e.Handled=true;return true;
    }
    private void FinderSelection(object sender,SelectionChangedEventArgs e){
        var h=FindResults.SelectedItem as Hit;
        FindOpen.IsEnabled=FindFavorite.IsEnabled=h!=null&&!findBusy;
        FindFavorite.Content=h?.Star=="★"?"Remove favorite":"☆  Add favorite";
    }
    private void FavoriteHit(object sender,RoutedEventArgs e){
        if(findBusy||FindResults.SelectedItem is not Hit h||finderHistory==null)return;
        try{finderHistory.Toggle(h.Id);RefreshFinder();}
        catch(Exception ex){FindHelp.Text="Could not save favorites. "+ex.Message;}
    }
    private void FinderDoubleClick(object sender,MouseButtonEventArgs e){
        if(e.OriginalSource is DependencyObject obj&&ItemsControl.ContainerFromElement(FindResults,obj) is ListBoxItem)
            OpenFinderHit(sender,e);
    }
    private void OpenFinderHit(object sender,RoutedEventArgs e){
        if(findBusy||!FinderAllowed||FindResults.SelectedItem is not Hit h)return;
        if(h.Target is RpfSlot record&&!Archives.OpenFound(record))return;
        CloseFinder(this,e);
        switch(h.Target){
            case Company company:
                AnyBrand.IsChecked=true;assetGroup=AllGroups;BrandQuery.Text=company.Name;BusinessTab.IsChecked=true;
                ShowDirectory();BrandList.SelectedItem=company;BrandScroll.ScrollToHome();break;
            case ModelSet m:
                AnyBrand.IsChecked=true;assetGroup=AllGroups;BrandQuery.Text=m.Business+" "+m.Key;BusinessTab.IsChecked=true;
                ShowDirectory();BrandScroll.ScrollToHome();break;
            case StaffTarget staff:
                activeCompany=staff.Employer;OpenUniform(staff.Uniform);break;
            case Print print:
                if(trial!=null)CancelTrial();
                WardrobeTab.IsChecked=true;
                block=true;GarmentType.SelectedIndex=0;All.IsChecked=true;Search.Text=print.Key;block=false;
                Populate(print);break;
            case Collection group:
                WorldTab.IsChecked=true;World.FindCollection(group.Key);break;
            case WorldTexture texture:
                WorldTab.IsChecked=true;World.FindExact(texture);break;
            case RpfSlot:
                ArchiveTab.IsChecked=true;break;
        }
        try{finderHistory!.Visit(h.Id);}
        catch(IOException){FindButton.ToolTip="Recent items could not be saved.";}
        catch(UnauthorizedAccessException){FindButton.ToolTip="Recent items could not be saved.";}
    }
    private object[] findItems=Array.Empty<object>();
    private int findPage;
    private const int FindPageSize=80;
    private void FindTurn(object sender,RoutedEventArgs e)=>ShowFindPage(findPage+(sender==FindNext?1:-1));
    private void ShowFindPage(int page,string? preserve=null){
        findPage=Math.Clamp(page,0,Math.Max(0,(findItems.Length-1)/FindPageSize));
        int start=findPage*FindPageSize;
        // Only create display strings and binding objects for the visible page.
        var hits=findItems.Skip(start).Take(FindPageSize).Select(x=>x switch{
            RpfSlot r=>RecordHit(r),WorldTexture t=>WorldHit(t),_=>(Hit)x
        }).ToArray();
        FindPager.Visibility=findItems.Length>FindPageSize?Visibility.Visible:Visibility.Collapsed;
        FindRange.Text=$"{start+1:N0}–{start+hits.Length:N0}";
        FindBack.IsEnabled=start!=0;FindNext.IsEnabled=start+hits.Length<findItems.Length;
        foreach(var hit in hits)hit.Star=finderHistory!.Stars.Contains(hit.Id)?"★":"";
        FindResults.ItemsSource=hits;
        if(hits.Length!=0){
            FindResults.SelectedItem=hits.FirstOrDefault(r=>r.Id==preserve)??hits[0];
            FindResults.ScrollIntoView(FindResults.SelectedItem);
        }
    }
    private async void RefreshFinder(bool typed=false){
        if(findLock||finderHistory==null||!FinderVisible)return;
        findRequest?.Cancel();
        var request=findRequest=new CancellationTokenSource();
        var token=request.Token;
        string q=FindQuery.Text.Trim();
        FindHint.Visibility=FindQuery.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        FindClear.Visibility=FindQuery.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        var scope=FindCompanies.IsChecked==true?"business":FindWorld.IsChecked==true?"world":
            FindWardrobe.IsChecked==true?"prints":FindRpf.IsChecked==true?"archive":
            FindSaved.IsChecked==true?"saved":FindRecent.IsChecked==true?"recent":"all";
        var preserve=typed?null:(FindResults.SelectedItem as Hit)?.Id;
        findBusy=true;FindResults.ItemsSource=null;FindOpen.IsEnabled=FindFavorite.IsEnabled=false;
        FindPager.Visibility=Visibility.Collapsed;FindStats.Text="Searching…";
        FindHelp.Text="↑ ↓  Select      Enter  Open      Ctrl+D  Favorite";
        try{
            if(typed&&q.Length!=0)await Task.Delay(160,token);
            var current=CurrentAsset();
            var stars=finderHistory.Stars.ToArray();
            var recent=finderHistory.Recent.ToArray();
            var shops=companies.Values.Select(c=>(company:c,assets:c.Assets)).ToArray();
            var prints=rows.ToArray();
            var world=World.FinderTextures;
            var records=new[]{Archives.CachedRecords(true),Archives.CachedRecords(false)}.OfType<IReadOnlyList<RpfSlot>>().ToArray();
            var result=await Task.Run(()=>FindInLibraries(scope,q,current,stars,recent,shops,prints,world,records,token),token);
            if(token.IsCancellationRequested)return;
            findItems=result.List;
            var notes=new List<string>{result.Status};
            if(World.LibraryLoading)notes.Add("Reading world textures…");
            else if(world.Count==0)notes.Add("No world index. Refresh World textures.");
            if(readingIndexes)notes.Add("Reading archives…");
            else if(findArchiveNote!="")notes.Add(findArchiveNote);
            FindStats.Text=string.Join("   ·   ",notes);
            findBusy=false;
            ShowFindPage(typed||preserve==null?0:findPage,preserve);
        }catch(OperationCanceledException){}
        catch(Exception ex){if(!token.IsCancellationRequested)FindStats.Text="Search failed. "+ex.GetBaseException().Message;}
        finally{if(findRequest==request){findRequest=null;findBusy=false;}request.Dispose();}
    }
}

