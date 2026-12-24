using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Atelier;

public partial class ArchiveBrowser {
    // Staff is a subset of outfit records. The same item ID can exist in the
    // store, so an ID match alone must not classify a shop cap as a uniform.
    static readonly Lazy<HashSet<string>> StaffIds=new(()=>{
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var input=new StreamReader(typeof(ArchiveBrowser).Assembly.GetManifestResourceStream("Atelier.Businesses.tsv")!);
        while(input.ReadLine() is string row){
            var fields=row.Split('\t');
            if(fields.Length>3)ids.UnionWith(fields[3].Split(',',StringSplitOptions.RemoveEmptyEntries));
        }
        return ids;
    });
    static bool Staff(RpfSlot r)=>r.Garment&&!r.Shop&&
        (StaffIds.Value.Contains(r.Key)||r.Inherited.Any(StaffIds.Value.Contains));

    // Embedded texture dictionaries often have an unrelated first entry as
    // the resource name. Categorize the texture itself, not its siblings.
    static bool MapIcon(RpfSlot r)=>r.Kind=="txd"&&r.Title.StartsWith("blip_",StringComparison.OrdinalIgnoreCase);
    static Func<RpfSlot,bool> Group(string kind,bool prefix,params string[] parts)=>r=>{
        if(r.Kind!=kind)return false;
        foreach(var part in parts)
            if(prefix?r.Title.StartsWith(part,StringComparison.OrdinalIgnoreCase):r.Title.Contains(part,StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    };
    static readonly Func<RpfSlot,bool> Vehicle=Group("txd",true,"vit_","cmn_lights_","truckbed","vehicle","brakedisc","caliper","drumbrake");
    static readonly Func<RpfSlot,bool> Menu=Group("txd",true,"loading","settings","menu","controller","hud","photomode","prompt","overlay","credits","phone");
    static readonly Func<RpfSlot,bool> Water=Group("txd",true,"water","shore");
    static readonly Func<RpfSlot,bool> Sign=Group("palette",false,"_sign","billboard","branding","_advert","_banner","_menu");
    static readonly Func<RpfSlot,bool> Prop=Group("palette",true,"prop_","prefab_");
    static readonly Func<RpfSlot,bool> Interior=Group("palette",true,"int_","mint_");
    static readonly Func<RpfSlot,bool> Distant=Group("palette",false,"_lod","_slod","_vlod","batchlod");
    static bool AllRecords(RpfSlot _)=>true;
    Func<RpfSlot,bool> ActiveGroup=>QuickFilters.Children.OfType<RadioButton>()
        .FirstOrDefault(b=>b.IsChecked==true)?.Tag as Func<RpfSlot,bool>??AllRecords;
    void ChooseGroup(string label){
        var button=QuickFilters.Children.OfType<RadioButton>().FirstOrDefault(b=>Equals(label,b.Content));
        if(button!=null)button.IsChecked=true;
    }
    void LoadGroups(){
        QuickFilters.Children.Clear();
        void Add(string label,string help,Func<RpfSlot,bool> test){
            var b=new RadioButton{Content=label,ToolTip=help,Tag=test,Padding=new Thickness(1,6,1,6),FontSize=12};
            b.Checked+=FilterChanged;
            QuickFilters.Children.Add(b);
        }
        Add("All","Show all groups in this tab",AllRecords);
        if(mode=="shirt"){
            Add("Shop","Retail garments",r=>r.Shop);
            Add("Outfits","Character outfits, including uniforms",r=>!r.Shop);
            Add("Staff","Outfit IDs linked to staff clothing. Some IDs are used by several characters.",Staff);
            Search.ToolTip="Try a shop, street, employee cap, polo, color or garment ID. Ctrl+F";
        }else if(mode=="txd"){
            Add("Icons","Map markers and blips",MapIcon);
            Add("Vehicles","Vehicle gauges, lights, truck beds and brake components",Vehicle);
            Add("UI","Menus, settings, HUD, overlays and loading screens",Menu);
            Add("Water","Water and shoreline maps",Water);
            Search.ToolTip="Try Taco Bell map icons, 64x64, textures.rpf or a texture ID. Ctrl+F";
        }else{
            Add("Signs","Signs, billboards, branding, banners and menus",Sign);
            Add("Props","Prop and prefab models",Prop);
            Add("Indoor","Models with interior name prefixes",Interior);
            Add("Distant","Models named for distant levels of detail",Distant);
            Search.ToolTip="Try Taco Bomb, billboards, interior or a model name. Ctrl+F";
        }
    }
    void ClearFilters(){
        Edited.IsChecked=false;
        ChooseGroup("All");
        if(CategoryFilter.Items.Count!=0)CategoryFilter.SelectedIndex=0;
        Search.Clear();
    }
    void ResetArchiveFilters(object sender,RoutedEventArgs e){
        if(Working)return;
        ignore=true;ClearFilters();ignore=false;
        Filter();Search.Focus();
    }

    // Compile once per query. The asset finder can use the same aliases before
    // Archives is opened. Never change the resource identifiers used for editing.
    internal static Func<RpfSlot,bool> SearchTest(string query){
        var words=query.ToLowerInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(words.Length==0)return AllRecords;
        var tests=new List<Func<RpfSlot,bool>>();
        for(int i=0;i<words.Length;i++){
            var term=words[i];
            if(term=="map"&&i+1<words.Length&&words[i+1] is "icon" or "icons" or "markers" or "marker"){
                tests.Add(MapIcon);i++;continue;
            }
            // Accept the familiar name as well as the compact label in model
            // names (for example, Taco Bell -> Taco Bomb -> tacobomb).
            string? brand=null;
            int n=Math.Min(8,words.Length-i);
            for(;n>0;n--){
                brand=WorldBusiness.Match(string.Join(" ",words,i,n));
                if(brand!=null)break;
            }
            if(brand!=null){
                var entered=string.Join(" ",words,i,n);
                var compact=new string(brand.Where(char.IsLetterOrDigit).ToArray());
                tests.Add(r=>Has(r,entered)||Has(r,brand)||Has(r,compact));
                i+=n-1;continue;
            }
            var dimensions=term.Split('x','×');
            if(dimensions.Length==2&&int.TryParse(dimensions[0],out var w)&&int.TryParse(dimensions[1],out var h)){
                tests.Add(r=>r.Width==w&&r.Height==h);continue;
            }
            Func<RpfSlot,bool> test=term switch{
                "staff" or "uniform" or "uniforms" or "employee" or "employees" or "worker"=>r=>r.Garment?Staff(r):Has(r,term),
                "shop"=>r=>r.Garment?r.Shop:Has(r,term),
                "outfit" or "outfits"=>r=>r.Garment?!r.Shop:Has(r,term),
                "mens" or "men's" or "men’s" or "men" or "male"=>r=>r.Garment?Has(r," male men"):Has(r,term),
                "womens" or "women's" or "women’s" or "women" or "female"=>r=>r.Garment?Has(r," female women"):Has(r,term),
                "icon" or "icons" or "blips"=>r=>MapIcon(r)||Has(r,term),
                "vehicles"=>r=>Vehicle(r)||Has(r,term),
                "ui"=>r=>Menu(r)||Has(r,"ui_"),
                "signs"=>r=>Sign(r)||Has(r,"signs"),
                "billboards"=>r=>Has(r,"billboard"),
                "props"=>r=>Prop(r)||Has(r,"props"),
                "indoor" or "interior" or "interiors"=>r=>Interior(r)||Has(r,term),
                "distant"=>r=>Distant(r)||Has(r,term),
                _=>r=>Has(r,term)
            };
            tests.Add(test);
        }
        if(tests.Count==1)return tests[0];
        return r=>{
            foreach(var test in tests)if(!test(r))return false;
            return true;
        };
    }
    static bool Has(RpfSlot r,string term){
        if(r.Garment&&r.Shop&&(Stores.Tags(r.Key).Contains(term,StringComparison.OrdinalIgnoreCase)||
            r.Inherited.Any(id=>Stores.Tags(id).Contains(term,StringComparison.OrdinalIgnoreCase))))return true;
        if(r.Kind!="txd"||r.Extra.Length==0)return r.Find.Contains(term,StringComparison.OrdinalIgnoreCase);
        // The dictionary name is often just the first texture's name. Searching
        // that name must not match every map icon or every UI sprite in it.
        const StringComparison match=StringComparison.OrdinalIgnoreCase;
        return r.Title.Contains(term,match)||r.Detail.Contains(term,match)||r.Key.Contains(term,match)||
            r.Resource.Contains(term,match)||r.Building?.Contains(term,match)==true;
    }
}
