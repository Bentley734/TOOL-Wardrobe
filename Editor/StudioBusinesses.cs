using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Atelier;

public partial class Studio {
    // A business link is to a texture record AND a specific outfit. A store
    // garment or another employer can use the same record on a different mesh.
    private sealed record Uniform(Print Print,string Role,string[] Items,string Terms) {
        public bool Employee=>Items.Length>0;
        public Look? Model=>Employee?Print.Looks.FirstOrDefault(l=>Items.Contains(l.item)):
            Print.Looks.OrderBy(l=>l.source!="shop").FirstOrDefault();
        public int Rank=>Role.Contains("cap",StringComparison.OrdinalIgnoreCase)?0:
            Role.Contains("front")?1:Role.Contains("back")?2:Role=="Name tag"?4:Role=="Shoes"?5:3;
    }
    private sealed record Cloth(WorldTexture Texture,string Role,string Terms);
    private sealed class Company {
        public string Name {get;}
        public List<Uniform> Garments=new();
        public List<WorldTexture> Maps=new();
        public List<Cloth> Fabrics=new();
        public BusinessAsset[] Assets=Array.Empty<BusinessAsset>(),Matches=Array.Empty<BusinessAsset>();
        public Company(string name){Name=name;}
        public int Staff=>Garments.Count(u=>u.Employee);
        public string Summary=>Matches.Length<Assets.Length
            ?Matches.Length+" of "+Assets.Length+" assets"
            :FullSummary;
        public string FullSummary=>Assets.Length+(Assets.Length==1?" asset":" assets")+
                (Staff>0?"  ·  "+Staff+" staff":Fabrics.Count>0?"  ·  "+Fabrics.Count+" fabric":"")+
                (Maps.Count>0?"  ·  "+Maps.Count+" world":"");
    }
    private readonly Dictionary<string,Company> companies=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string[]> employers=new();
    private readonly Dictionary<(string,string),string> staffNames=new();
    private bool browsingBusinesses,worldReady;
    private string activeCompany="Taco Bomb";
    private Company CompanyFor(string name){
        name=WorldBusiness.Match(name)??name;
        if(!companies.TryGetValue(name,out var company))companies[name]=company=new Company(name);
        return company;
    }
    private static IEnumerable<string[]> BusinessRows(string resource){
        using var r=new StreamReader(typeof(Studio).Assembly.GetManifestResourceStream("Atelier."+resource)!);
        while(r.ReadLine() is string line)if(line.Length!=0)yield return line.Split('\t');
    }
    private void IndexUniforms(){
        companies.Clear();employers.Clear();staffNames.Clear();
        var prints=rows.ToDictionary(p=>p.Key);
        foreach(var a in BusinessRows("Businesses.tsv")){
            if(!prints.TryGetValue(a[1],out var print))continue;
            var c=CompanyFor(a[0]);
            var u=new Uniform(print,a[2],a[3].Split(',',StringSplitOptions.RemoveEmptyEntries),a[4]);
            c.Garments.Add(u);
            print.Tags+=" "+c.Name+" "+a[0]+" "+u.Role+" "+u.Terms+" "+a[3].Replace(',',' ');
        }
        var records=companies.Values.SelectMany(c=>c.Garments.Select(u=>(c.Name,u))).ToArray();
        foreach(var g in records.GroupBy(x=>x.u.Print.Key)){
            var first=g.First();
            var p=first.u.Print;
            var names=g.Where(x=>x.u.Employee).Select(x=>x.Name).Distinct().ToArray();
            if(names.Length==0)names=g.Select(x=>x.Name).Distinct().ToArray();
            employers[p.Key]=names;
            if(names.Length>1){
                if(p.Label.StartsWith("Outfit ")||p.Label.StartsWith("Print "))p.Label="Shared · "+first.u.Role;
            }else if(first.u.Employee||first.u.Role.StartsWith("Shop cap")||p.Label.StartsWith("Outfit ")||p.Label.StartsWith("Print ")){
                p.Label=first.Name+" · "+first.u.Role;
            }
            foreach(var link in g)foreach(var id in link.u.Items){
                var pair=(p.Key,id);
                if(staffNames.TryGetValue(pair,out var name)&&name!=link.Name)staffNames[pair]="Shared";
                else staffNames[pair]=link.Name;
            }
        }
        foreach(var p in rows.Where(p=>p.Label.StartsWith("Outfit ")||p.Label.StartsWith("Print "))){
            if(p.Looks.FirstOrDefault() is Look g)p.Label=g.Shape+" · "+p.Key;
        }
        if(worldReady)IndexCompanyTextures();
        else IndexBusinessAssets();
    }
    private string? EmployeeFit(Look garment)=>staffNames.TryGetValue((garment.Key,garment.item),out var name)
        ?name+"   ·   Staff":null;
    private void IndexCompanyTextures(){
        foreach(var c in companies.Values){c.Maps.Clear();c.Fabrics.Clear();}
        foreach(var texture in World.BusinessTextures)foreach(var name in texture.BusinessNames)CompanyFor(name).Maps.Add(texture);
        var valid=World.EmployeeFabrics.ToDictionary(t=>(t.Pack.Name,t.Id,t.W,t.H));
        foreach(var a in BusinessRows("Fabrics.tsv")){
            if(valid.TryGetValue((a[1],int.Parse(a[2]),int.Parse(a[3]),int.Parse(a[4])),out var t))
                CompanyFor(a[0]).Fabrics.Add(new Cloth(t,a[5],a[6]));
        }
        foreach(var g in companies.Values.SelectMany(c=>c.Fabrics.Select(f=>(c.Name,f))).GroupBy(z=>z.f.Texture)){
            var names=g.Select(x=>x.Name).Distinct().ToArray();
            var t=g.Key;
            t.ObjectTitle=(names.Length==1?names[0]:"Shared uniform")+" · "+g.First().f.Role;
            if(t.Words?.Contains("uniform fabric ",StringComparison.OrdinalIgnoreCase)!=true)
                t.Words+=" uniform fabric "+string.Join(" ",names);
        }
        IndexBusinessAssets();
    }
    private void BusinessWorldReady(){
        worldReady=true;
        IndexCompanyTextures();
        if(BusinessTab.IsChecked==true)ShowDirectory();
    }
    private void BrandShortcut(KeyEventArgs e){
        if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){
            BrandQuery.Focus();BrandQuery.SelectAll();e.Handled=true;
        }else if(e.Key==Key.Escape){
            if(assetGroup!=AllGroups&&BrandList.SelectedItem is Company c)ChooseAssetGroup(c,AllGroups);
            else if(BrandQuery.Text.Length>0)BrandQuery.Clear();
            else if(AnyBrand.IsChecked!=true)AnyBrand.IsChecked=true;
            else WardrobeTab.IsChecked=true;
            e.Handled=true;
        }
    }
    private void ClearBrands(object s,RoutedEventArgs e){BrandQuery.Clear();BrandQuery.Focus();}
    private void BrandFilter(object s,RoutedEventArgs e){
        if(!ready)return;
        assetGroup=AllGroups;
        ShowDirectory();
        BrandScroll.ScrollToHome();
    }
    private void BrandSelected(object s,SelectionChangedEventArgs e){
        if(!ready||browsingBusinesses)return;
        assetGroup=AllGroups;
        ShowCompany(BrandList.SelectedItem as Company);
    }
    private void ShowDirectory(){
        string query=BrandQuery.Text.Trim();
        BrandHint.Visibility=query.Length==0?Visibility.Visible:Visibility.Collapsed;
        BrandClear.Visibility=query.Length==0?Visibility.Collapsed:Visibility.Visible;
        var exact=FilterBusinessAssets(query)??query;
        var found=companies.Values.Where(c=>c.Matches.Length>0)
            .OrderByDescending(c=>c.Name.Equals(exact,StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c=>c.Name.StartsWith(query,StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c=>c.Name=="Taco Bomb").ThenBy(c=>c.Name).ToArray();
        CompanyCount.Text=found.Length.ToString();
        var chosen=found.FirstOrDefault(c=>c.Name.Equals(exact,StringComparison.OrdinalIgnoreCase))??
            found.FirstOrDefault(c=>c.Name==activeCompany)??found.FirstOrDefault();
        if(chosen?.Name!=activeCompany)assetGroup=AllGroups;
        browsingBusinesses=true;
        BrandList.ItemsSource=found;BrandList.SelectedItem=chosen;
        if(chosen!=null)BrandList.ScrollIntoView(chosen);
        browsingBusinesses=false;
        ShowCompany(chosen);
    }
    // An exact business query should favor that staff's logo over
    // a slogan on an unrelated shop garment, even after a shop edit.
    private void PrioritizeStaff(List<Print> results){
        var query=Search.Text.Trim();
        if(query.Length<2||results.Count<2)return;
        int id=results.FindIndex(p=>p.Key==query);
        if(id>=0){var p=results[id];results.RemoveAt(id);results.Insert(0,p);return;}
        var name=WorldBusiness.ParseQuery(query).Name??query;
        if(!companies.TryGetValue(name,out var company))return;
        var matches=company.Garments.Where(u=>u.Employee&&results.Contains(u.Print))
            .OrderBy(u=>employers[u.Print.Key].Length>1).ThenBy(u=>u.Rank)
            .Select(u=>u.Print).Distinct().ToList();
        if(matches.Count==0)return;
        results.RemoveAll(matches.Contains);results.InsertRange(0,matches);
    }
    private void OpenUniform(Uniform u){
        Flush();
        if(trial!=null)CancelTrial();
        var p=u.Print;
        var selected=u.Model;
        WardrobeTab.IsChecked=true;
        block=true;
        GarmentType.SelectedIndex=0;All.IsChecked=true;
        Search.Text=p.Key;
        Before.IsChecked=p.Pending==null;
        After.IsChecked=p.Pending!=null;
        block=false;
        jumpFit=selected?.item;jumpMesh=selected?.drawable;
        Populate(p);
        jumpFit=jumpMesh=null;
        if(selected!=null)Fits.SelectedItem=selected;
        if(selected==null)SetView("Print");
        else FindInk(this,new RoutedEventArgs());
        RefreshLayers();Draw();
        Status.Text=activeCompany+"   /   "+u.Role+"   ·   "+(p.Key=="0-1461"?
            "One texture covers both staff caps. A new front print replaces the rear lettering too.":
            employers[p.Key].Length>1?"Shared across "+employers[p.Key].Length+" businesses.":
            selected==null?"Editable texture. No confirmed 3D placement for this outfit.":"Changes affect all garments using this ID.");
    }
    private static TextBlock BizText(string value,double size,bool bold=false,string color="#F4F5F6")=>
        new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            Foreground=Paint(color),TextWrapping=TextWrapping.Wrap};
    private static Button AssetButton(string name,string caption,Action open){
        var label=new StackPanel{Width=170};
        var title=BizText(name,14,true);title.TextTrimming=TextTrimming.CharacterEllipsis;
        title.MaxHeight=39;title.VerticalAlignment=VerticalAlignment.Center;
        var note=BizText(caption,11,false,"#BDC1CB");note.Margin=new Thickness(0,4,0,0);
        label.Children.Add(title);label.Children.Add(note);
        var btn=new Button{Content=label,Background=Paint("#25272D"),BorderBrush=Paint("#383A42"),
            Padding=new Thickness(12,10,12,11),Margin=new Thickness(0,0,10,10)};
        AutomationProperties.SetName(btn,name+" "+caption);
        btn.Click+=(_,_)=>open();
        return btn;
    }
    private Button UniformButton(Uniform u){
        var p=u.Print;
        var who=employers[p.Key];
        var model=u.Model;
        var note=p.Key+"   ·   "+(model==null?"Flat":model.layers.Any(l=>l.Estimated)?"3D estimate":
            u.Items.Length>1?"3D · "+u.Items.Length+" fits":u.Employee&&u.Terms.Contains("female ")?"3D · Women":u.Employee&&u.Terms.Contains("male ")?"3D · Men":"3D");
        if(p.Pending!=null)note+="   ·   Queued";
        else if(InstalledPrint(p))note+="   ·   Edited";
        if(who.Length>1)note+="   ·   Shared";
        string title=u.Role=="Name tag"?p.Key switch{"2-1720"=>"Staff name tag","3-516" or "1-1636"=>"Manager name tag",_=>u.Role}:u.Role;
        var btn=AssetButton(title,note,()=>OpenUniform(u));
        var panel=(StackPanel)btn.Content;
        var preview=new Border{Height=72,Margin=new Thickness(0,0,0,8),Padding=new Thickness(5),
            CornerRadius=new CornerRadius(5),Background=Paint("#454850"),
            Child=new Image{Source=p.Key=="0-1461"?new System.Windows.Media.Imaging.CroppedBitmap(p.Original,new Int32Rect(0,0,p.Original.PixelWidth,(int)Math.Ceiling(p.Original.PixelHeight*.35))):p.Original,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center}};
        panel.Children.Insert(0,preview);
        btn.ToolTip=(who.Length==1?p.Label:"Shared by "+string.Join(", ",who))+"   ·   "+p.Key+"\n"+
            (u.Model==null?"Edit the flat texture. No verified 3D view for this fit.":u.Model.Title);
        return btn;
    }
    private CancellationTokenSource? businessThumbs;
    private readonly Dictionary<string,Image> businessPictures=new();
    private void BusinessMapCards(Company c,WorldTexture[] maps,Func<string,string,WrapPanel> section){
        if(maps.Length==0)return;
        // The overview stays short even for large businesses. Choosing a group
        // or searching for an item exposes its exact pack and record.
        bool overview=assetGroup==AllGroups&&maps.Length>10&&c.Matches.Length==c.Assets.Length;
        Button Link(string name,string kind,int count){
            var button=AssetButton(name,count+(count==1?" texture":" textures")+"    ↗",()=>{
                WorldTab.IsChecked=true;World.OpenBusiness(c.Name,kind);
            });
            if(kind.Length==0)button.Background=Paint("#33402D");
            return button;
        }
        if(overview){
            var panel=section("World textures","Choose a category above to see individual assets, or open a collection in World textures.");
            panel.Children.Add(Link("All world textures","",maps.Length));
            int screens=maps.Count(t=>t.CounterScreen);
            if(screens>0)panel.Children.Add(Link("Counter screens","Menus counter screens",screens));
            foreach(var group in maps.GroupBy(t=>t.BusinessKind??"").OrderBy(g=>g.Key))
                panel.Children.Add(Link(group.Key,group.Key,group.Count()));
            return;
        }
        foreach(var group in maps.GroupBy(t=>t.CounterScreen?"Counter screens":t.BusinessKind??"World textures")
            .OrderBy(g=>g.Key=="Counter screens"?0:g.Key=="Menus"?1:2).ThenBy(g=>g.Key)){
            var panel=section(group.Key,group.Key=="Counter screens"?"Numbers follow the menu screens from left to right.":"");
            foreach(var t in group.OrderBy(t=>t.BusinessTitle).ThenBy(t=>t.Pack.Name).ThenBy(t=>t.Id)){
                string title=t.BusinessTitle??t.Name;
                string status=World.Edit(t)!=null?"Draft":World.Installed(t)?"Edited":t.HasModel?"3D":"Flat";
                string detail="#"+t.Id+"   ·   "+status+(t.SharedAsset?"   ·   Shared":"")+"    ↗";
                var btn=AssetButton(title.Split(" · Shared with ")[0],detail,()=>{
                    WorldTab.IsChecked=true;
                    World.OpenBusiness(c.Name,$"{t.BusinessKind} {t.Pack.Name} #{t.Id}");
                });
                var used=t.SharedBusiness==null?title:title.Split(" · Shared with ")[0]+"   ·   "+string.Join(" and ",t.BusinessNames);
                btn.ToolTip=used+"\n"+t.Key+"   ·   "+t.Size+"   ·   "+t.Format;
                var picture=new Image{Stretch=Stretch.Uniform,ToolTip="Original texture"};
                businessPictures[t.Key]=picture;
                ((StackPanel)btn.Content).Children.Insert(0,new Border{
                    Height=84,Margin=new Thickness(0,0,0,8),CornerRadius=new CornerRadius(5),
                    Background=Paint("#363940"),Child=picture});
                panel.Children.Add(btn);
            }
        }
        LoadBusinessPictures(maps);
    }
    private async void LoadBusinessPictures(WorldTexture[] maps){
        var request=businessThumbs=new CancellationTokenSource();
        var token=request.Token;
        try{
            await Task.Delay(140,token);
            await World.LoadBusinessCards(maps,token,(key,pixels)=>{
                if(!token.IsCancellationRequested&&businessPictures.TryGetValue(key,out var image))image.Source=pixels;
            });
        }catch(OperationCanceledException){}
        catch(Exception ex){
            if(!token.IsCancellationRequested)foreach(var image in businessPictures.Values.Where(im=>im.Source==null))
                image.ToolTip="Preview unavailable. "+ex.GetBaseException().Message;
        }finally{
            if(businessThumbs==request)businessThumbs=null;
            request.Dispose();
        }
    }
    private void ShowCompany(Company? c){
        businessThumbs?.Cancel();businessPictures.Clear();
        RefreshPackButtons(c);
        var content=BrandDetail.Children;
        content.Clear();
        double offset=c?.Name==activeCompany?BrandScroll.VerticalOffset:0;
        BrandScroll.ScrollToVerticalOffset(offset);
        if(c==null){
            content.Add(BizText(!worldReady?"Reading world textures and fabrics…":"No matches",23,true));
            content.Add(BizText("Try a business name, employee cap, menu board or #9423.",14,false,"#AFB3BD"));
            if(AnyBrand.IsChecked!=true||BrandQuery.Text.Length>0){
                var reset=new Button{Content=AnyBrand.IsChecked!=true?"Search all categories":"Clear search",
                    Margin=new Thickness(0,14,0,0),HorizontalAlignment=HorizontalAlignment.Left};
                reset.Click+=(_,_)=>{if(AnyBrand.IsChecked!=true)AnyBrand.IsChecked=true;else BrandQuery.Clear();BrandQuery.Focus();};
                content.Add(reset);
            }
            return;
        }
        activeCompany=c.Name;
        var heading=new DockPanel();
        if(c.Matches.Length<c.Assets.Length){
            var clear=new Button{Content="Show all "+c.Assets.Length+" assets",VerticalAlignment=VerticalAlignment.Center,
                Padding=new Thickness(10,6,10,6),ToolTip="Keep this business and clear the search and filters"};
            clear.Click+=(_,_)=>{AnyBrand.IsChecked=true;BrandQuery.Clear();BrandList.SelectedItem=c;BrandList.ScrollIntoView(c);};
            DockPanel.SetDock(clear,Dock.Right);heading.Children.Add(clear);
        }
        heading.Children.Add(BizText(c.Name,25,true));content.Add(heading);
        var assets=BusinessGroupSelector(c);
        if(c.Matches.Length<c.Assets.Length||assetGroup!=AllGroups){
            var subtitle=BizText(assets.Length+" of "+c.Assets.Length+" assets   ·   Export pack reviews edits across this business.",12,false,"#B7BAC3");
            subtitle.Margin=new Thickness(0,7,0,0);content.Add(subtitle);
        }
        WrapPanel Section(string title,string help=""){
            var header=BizText(title,17,true);header.Margin=new Thickness(0,14,0,help==""?10:4);content.Add(header);
            if(help!=""){
                var info=BizText(help,12,false,"#B7BAC3");info.Margin=new Thickness(0,0,0,10);content.Add(info);
            }
            var section=new WrapPanel();content.Add(section);return section;
        }
        void Cards(string title,IEnumerable<Uniform> data,string help=""){
            var group=data.OrderBy(u=>u.Rank).ThenBy(u=>u.Role).ThenBy(u=>u.Print.Key).ToArray();
            if(group.Length==0)return;
            var panel=Section(title,help);
            foreach(var u in group)panel.Children.Add(UniformButton(u));
        }
        var garments=assets.OfType<Uniform>().ToArray();
        var uniforms=garments.Where(u=>u.Employee);
        bool Generic(Uniform u)=>u.Role is "Shoes" or "Name tag"||employers[u.Print.Key].Length>1;
        Cards("Employee uniforms",uniforms.Where(u=>!Generic(u)),c.Name=="Taco Bomb"?
            "Both employees use the same cap print. The front and back of the polo are separate.":
            "Shared prints change on every garment that uses the same ID.");
        BusinessMapCards(c,assets.OfType<WorldTexture>().ToArray(),Section);
        BuildingCards(c,assets.OfType<ModelSet>().ToArray(),Section);
        Cards("Shared uniform pieces",uniforms.Where(Generic),"Check the original and the print ID before applying a change.");
        var fabrics=assets.OfType<Cloth>().ToArray();
        if(fabrics.Length>0){
            var panel=Section("Base fabrics","The cloth underneath a logo may be shared by other businesses and outfits. Choose a separate print when available to change only its graphic.");
            foreach(var f in fabrics.OrderBy(f=>f.Role).ThenBy(f=>f.Texture.Id)){
                var t=f.Texture;
                var gender=f.Terms.Contains("female ")&&f.Terms.Contains(" male ")?"":f.Terms.StartsWith("female ")?" · Women":f.Terms.StartsWith("male ")?" · Men":"";
                var status=World.Edit(t)!=null?"Draft":World.Installed(t)?"Edited":t.W+" × "+t.H;
                var btn=AssetButton(f.Role+gender,"#"+t.Id+"   ·   "+status+"    ↗",()=>{WorldTab.IsChecked=true;World.OpenFabric(t);});
                var usedBy=companies.Values.Where(x=>x.Fabrics.Any(z=>z.Texture==t)).Select(x=>x.Name).ToArray();
                btn.ToolTip=t.Key+"\nUsed by "+string.Join(", ",usedBy.Take(8))+(usedBy.Length>8?" and "+(usedBy.Length-8)+" more":"");
                panel.Children.Add(btn);
            }
        }
        Cards("Shop and other prints",garments.Where(u=>!u.Employee),"These designs appear on merchandise or other outfits. Check the print ID before replacing one.");
        if(!worldReady)content.Add(BizText("Reading world textures and base fabrics…",12,false,"#B7BAC3"));
    }
}
