using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Atelier;

public partial class WorldBrowser {
    internal void CloseBuildingPreview(){
        if(Open3D)BackToLibrary(this,new RoutedEventArgs());
    }
}
public partial class Studio {
    private static ModelStore Buildings=>new(WorldCatalog.Game,Packs.Editor);
    private readonly Dictionary<string,PackImage> buildingDrafts=new();
    private Dictionary<string,ModelState> buildingStates=new();
    private Task<Dictionary<string,ModelState>>? buildingScan;
    private static IEnumerable<ModelSet> BuildingsFor(string company)=>ModelCatalog.All.Where(s=>s.Business==company);
    private readonly Dictionary<string,ImageSource> buildingImages=new();
    private ImageSource? BuildingImage(ModelSet set){
        if(buildingImages.TryGetValue(set.Key,out var image))return image;
        try{
            var bytes=Buildings.Reference(set);
            return buildingImages[set.Key]=PackImage.ReadImage(bytes,set.Width,set.Height,set.Title);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException){
            // Existing manual installs may lack their original reference render.
            return null;
        }
    }
    private bool InstalledModel(ModelSet s)=>buildingStates.GetValueOrDefault(s.Key)==ModelState.Installed;
    private static Dictionary<string,ModelState> ReadBuildings(){
        var source=Buildings;
        return ModelCatalog.All.ToDictionary(s=>s.Key,s=>source.Inspect(s));
    }
    private async void ScanBuildings(){
        if(buildingScan!=null)return;
        buildingScan=Task.Run(ReadBuildings);
        try{buildingStates=await buildingScan;}
        catch{buildingStates.Clear();}
        finally{
            buildingScan=null;
            if(!busy&&BusinessTab.IsChecked==true&&BrandList.SelectedItem is Company c&&BuildingsFor(c.Name).Any())
                ShowCompany(c);
        }
    }
    private static string Breakdown(IEnumerable<PackImage> images){
        int models=images.Count(i=>i.Slot.Model!=null),textures=images.Count()-models;
        return string.Join(" and ",new[]{textures==0?null:textures==1?"1 texture":textures+" textures",
            models==0?null:models==1?"1 model group":models+" model groups"}.Where(x=>x!=null));
    }
    private void BuildingCards(Company c,ModelSet[] sets,Func<string,string,WrapPanel> section){
        if(sets.Length==0)return;
        var panel=section("3D models and materials","Open a pack to review model or color changes. For buildings, also check the distant textures.");
        foreach(var set in sets){
            var card=new StackPanel{Width=232};
            var frame=new Border{Child=card,Background=Paint("#25272D"),CornerRadius=new CornerRadius(7),
                Padding=new Thickness(13,11,13,12),Margin=new Thickness(0,0,10,6),ToolTip=set.Description};
            panel.Children.Add(frame);
            card.Children.Add(BizText(set.Title,14,true));
            var state=buildingStates.GetValueOrDefault(set.Key,ModelState.Unavailable);
            var status=state switch{
                ModelState.Original=>"Original",
                ModelState.Installed=>"Installed",
                ModelState.Mixed=>"Partially installed",
                ModelState.Conflict=>"Different build or another edit",
                _=>"Archive unavailable"
            };
            var draft=buildingDrafts.GetValueOrDefault(set.Key);
            bool pending=buildingScan!=null;
            if(draft!=null)status="Draft   ·   "+status;
            var label=BizText(pending?"Checking archive…":status,12,true,
                draft!=null||state==ModelState.Installed?"#C7FA75":"#BDC1CB");
            label.Margin=new Thickness(0,4,0,4);card.Children.Add(label);
            var commands=new WrapPanel();
            void Add(string name,string hint,Action action){
                var button=new Button{Content=name,ToolTip=hint,Padding=new Thickness(9,6,9,6),Margin=new Thickness(0,5,6,0),
                    IsEnabled=!pending&&worldReady&&World.PackReady};
                button.Click+=(_,_)=>action();commands.Children.Add(button);
            }
            var source=draft?.Decode()??(state==ModelState.Installed?BuildingImage(set):null);
            if(source!=null)card.Children.Add(new Image{Source=source,Height=104,Stretch=Stretch.Uniform,
                ToolTip="Reference render   ·   "+set.Description,Margin=new Thickness(0,5,0,6)});
            if(draft!=null){
                Add("Apply model…","Install this model group with verified backups",()=>ChangeBuilding(set,draft));
                Add("Discard","Remove this draft",()=>{buildingDrafts.Remove(set.Key);ShowCompany(c);});
            }else if(state==ModelState.Installed||state==ModelState.Mixed){
                Add("Restore original…","Restore only these model regions from their backup",()=>ChangeBuilding(set,null));
            }else if(state==ModelState.Conflict||state==ModelState.Unavailable){
                Add("Check again","Close the game and check the archive again",()=>{ScanBuildings();ShowCompany(c);});
            }
            card.Children.Add(commands);
        }
    }
    private async void ChangeBuilding(ModelSet set,PackImage? draft){
        await RunPack(async ()=>{
            string action=draft==null?"Restore the original data for":"Install the changes for";
            if(MessageBox.Show(this,action+" "+set.Title+"?\n\n"+(draft==null?"This restores only the selected group.":set.Description)+
                "\n\nClose GTA VI and VODKA first. This changes the corresponding regions of "+set.Archive+". Separate prints and world textures stay as they are.",
                "Models and materials",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            World.CloseBuildingPreview();
            PackStatus("Verifying models and materials…");
            try{
                await Task.Run(()=>{
                    if(draft==null)Buildings.Restore(new[]{set});
                    else Buildings.Apply(new[]{draft.ModelChange()});
                });
                buildingDrafts.Remove(set.Key);
                TellPack((draft==null?"Restored original models. ":"Installed models and colors. ")+set.Title);
            }finally{buildingStates=await Task.Run(ReadBuildings);}
        });
    }
}
