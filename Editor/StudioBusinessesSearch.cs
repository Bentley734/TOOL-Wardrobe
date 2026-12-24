using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Atelier;

public partial class Studio {
    private const string AllGroups="All assets", FarGroup="Distant", EditedGroup="Edited";
    private string assetGroup=AllGroups;

    // Keep search results separate from the complete lists used by pack import
    // and export. Terms in one query must all describe the SAME asset.
    private sealed record BusinessAsset(object Source,string Group,string Words,string Id,bool Staff,bool World,bool Distant=false){
        public bool InGroup(string group)=>group==AllGroups||group==Group||group==FarGroup&&Distant;
        public bool Matches(string word){
            if(word.StartsWith('#'))return Id==word.Substring(1);
            if(word.Length>2&&word[1]=='-'&&char.IsDigit(word[0])&&word.Skip(2).All(char.IsDigit))return Id==word;
            if(word is "male" or "female" or "men" or "women")return Words.Contains(" "+word+" ");
            return Words.Contains(word,StringComparison.Ordinal);
        }
    }
    private static string BusinessText(string s)=>s.ToLowerInvariant().Replace("’","").Replace("'","");
    private static string MapGroup(WorldTexture t)=>t.BusinessKind switch{
        "Signs" or "Storefronts"=>"Signs & storefronts",
        "Posters" or "Billboards"=>"Ads & posters",
        "Products" or "Props"=>"Products & props",
        _=>t.BusinessKind??"Other textures"
    };
    private void IndexBusinessAssets(){
        foreach(var c in companies.Values){
            var assets=new List<BusinessAsset>();
            void Add(object source,string group,string words,string id,bool staff,bool world,bool distant=false){
                // Group labels such as "Signs & storefronts" are navigation,
                // not synonyms. A search for signs should not return every wall.
                var text=BusinessText($" {c.Name} {(source is WorldTexture?"":group)} {id} {words} ");
                assets.Add(new(source,group,text,id,staff,world,distant));
            }
            foreach(var u in c.Garments){
                var role=u.Employee?"staff employee uniform worker":"merchandise";
                Add(u,u.Employee?"Staff prints":"Shop & other",$"{role} {u.Role} {u.Terms} {string.Join(" ",u.Items)}",
                    u.Print.Key,u.Employee,false);
            }
            foreach(var f in c.Fabrics)
                Add(f,"Fabrics",$"employee base fabric {f.Role} {f.Terms} {f.Texture.Search}",f.Texture.Id.ToString(),true,false);
            foreach(var t in c.Maps){
                bool far=t.BusinessTitle?.Contains("(distant)",StringComparison.OrdinalIgnoreCase)==true;
                var aliases=t.BusinessTitle?.StartsWith("Fountain ",StringComparison.Ordinal)==true?"pepsi fountain soda machine":"";
                Add(t,MapGroup(t),$"{t.Search} {aliases}",t.Id.ToString(),false,true,far);
            }
            foreach(var model in BuildingsFor(c.Name)){
                bool staff=model==BundleUniform.Staff;
                var aliases=staff?"employee uniform shirt shirts workers":
                    model==BundleUniform.Fountain?"shared 24/7 pepsi soda dispenser distant far tint":"building";
                Add(model,"3D models",$"materials colors {model.Title} {aliases}",model.Key,staff,!staff);
            }
            c.Assets=assets.ToArray();
        }
    }
    private string? FilterBusinessAssets(string query){
        var (name,kind,words)=WorldBusiness.ParseQuery(query);
        if(kind!=null)words=words.Prepend(kind).ToArray();
        var tokens=words.Select(BusinessText).Where(w=>w.Length>0).ToArray();
        bool staff=StaffOnly.IsChecked==true,world=SitesOnly.IsChecked==true;
        foreach(var c in companies.Values){
            if(name!=null&&c.Name!=name){c.Matches=Array.Empty<BusinessAsset>();continue;}
            c.Matches=!staff&&!world&&tokens.Length==0?c.Assets:c.Assets.Where(a=>
                (!staff||a.Staff)&&(!world||a.World)&&tokens.All(a.Matches)).ToArray();
        }
        return name;
    }
    private void ChooseAssetGroup(Company c,string group){
        if(group==assetGroup)return;
        assetGroup=group;
        ShowCompany(c);
        BrandScroll.ScrollToHome();
    }
    private bool EditedAsset(BusinessAsset a)=>a.Source switch{
        Uniform u=>u.Print.Pending!=null||InstalledPrint(u.Print),
        Cloth f=>World.Edit(f.Texture)!=null||World.Installed(f.Texture),
        WorldTexture t=>World.Edit(t)!=null||World.Installed(t),
        ModelSet m=>buildingDrafts.ContainsKey(m.Key)||InstalledModel(m),
        _=>false
    };
    private object[] BusinessGroupSelector(Company c){
        var counts=c.Matches.GroupBy(x=>x.Group).ToDictionary(g=>g.Key,g=>g.Count());
        var distant=c.Matches.Count(x=>x.Distant);
        if(distant>0&&distant<c.Matches.Length)counts[FarGroup]=distant;
        var edited=c.Matches.Count(EditedAsset);
        if(edited>0&&edited<c.Matches.Length)counts[EditedGroup]=edited;
        if(!counts.ContainsKey(assetGroup)||counts.Count<=1)assetGroup=AllGroups;
        if(counts.Count>1){
            var groups=new WrapPanel{Margin=new Thickness(0,11,0,-3)};
            void Choice(string name,int n){
                var chip=new RadioButton{GroupName="BusinessAssetGroups",IsChecked=assetGroup==name,
                    Margin=new Thickness(0,0,5,5),Padding=new Thickness(10,6,10,6),FontSize=12,
                    Background=Paint("#292B31"),Content=name+"   "+n};
                AutomationProperties.SetName(chip,name+" ("+n+")");
                if(name==FarGroup)chip.ToolTip="Only the textures used at a distance, across all categories";
                if(name==EditedGroup)chip.ToolTip="Installed edits and unsaved drafts for this business";
                chip.Click+=(_,_)=>ChooseAssetGroup(c,name);
                groups.Children.Add(chip);
            }
            Choice(AllGroups,c.Matches.Length);
            foreach(var (key,n) in counts)Choice(key,n);
            BrandDetail.Children.Add(groups);
        }
        return c.Matches.Where(x=>assetGroup==EditedGroup?EditedAsset(x):x.InGroup(assetGroup)).Select(x=>x.Source).ToArray();
    }

    // Called by the directory smoke test after the game index is available.
    private void CheckBusinessNavigation(){
        var c=companies["Taco Bomb"];
        void Verify(bool match,string message){
            if(!match)throw new InvalidOperationException("Business directory · "+message+" ("+BrandQuery.Text+")");
        }
        string[] Cards()=>BrandDetail.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>())
            .Select(b=>AutomationProperties.GetName(b)).ToArray();
        BrandQuery.Text="Taco Bell employee cap";
        Verify(BrandList.SelectedItem==c&&Cards().Any(x=>x.Contains("0-1461"))&&
            !Cards().Any(x=>x.Contains("Shop cap")),"Staff cap is separate from retail caps");
        BrandQuery.Text="Taco Bomb shop hat";
        Verify(Cards().Length==2&&Cards().All(x=>x.Contains("Shop cap")),"Both shop prints");
        BrandQuery.Text="Taco Bell counter screens";
        Verify(Cards().Length==6&&Cards()[0].StartsWith("01 ")&&Cards()[5].StartsWith("06 "),"Ordered counter screens");
        BrandQuery.Text="Taco Bomb #9423";
        Verify(Cards().Length==1&&Cards()[0].Contains("#9423"),"Exact texture ID");
        StaffOnly.IsChecked=true;
        Verify(BrandList.Items.Count==0,"World texture hidden by uniforms filter");
        BrandQuery.Text="Taco Bomb";
        Verify(c.Matches.All(x=>x.Staff)&&c.Matches.Any(x=>ReferenceEquals(x.Source,BundleUniform.Staff)),"Uniform model group");
        SitesOnly.IsChecked=true;
        Verify(c.Matches.All(x=>x.World)&&!c.Matches.Any(x=>x.Staff),"World scope");
        AnyBrand.IsChecked=true;
        ChooseAssetGroup(c,"Menus");
        Verify(Cards().Length==c.Maps.Count(t=>t.BusinessKind=="Menus"),"Menu filter");
        ChooseAssetGroup(c,FarGroup);
        Verify(Cards().Length>1&&Cards().All(x=>x.Contains("(distant)")),"Distant filter");
        if(c.Matches.Any(EditedAsset)&&!c.Matches.All(EditedAsset)){
            ChooseAssetGroup(c,EditedGroup);
            Verify(assetGroup==EditedGroup,"Edited assets scope");
        }
        BrandQuery.Text="employee cap";
        Verify(BrandList.Items.Count>1&&assetGroup==AllGroups,"Search all businesses");
        BrandQuery.Clear();
        Verify(BrandList.SelectedItem==c&&c.Matches.Length==c.Garments.Count+c.Fabrics.Count+c.Maps.Count+BuildingsFor(c.Name).Count(),
            "Clear filters restores the complete business");
    }
}
