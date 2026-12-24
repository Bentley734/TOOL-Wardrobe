using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class WorldBrowser {
    internal IEnumerable<ProjectItem> ProjectTextures(){
        foreach(var (key,d) in drafts)
            yield return new ProjectItem("World",key,d.Restore?"RESTORE":"IMAGE",d.File,
                d.Scale,d.X,d.Y,d.Mode,d.KeepTop){Source=d.Source};
    }
    internal async Task<Dictionary<string,WorldDraft>> PrepareTextures(ProjectItem[] items){
        var wanted=items.Where(i=>i.Kind=="World").ToDictionary(i=>i.Key);
        var output=new Dictionary<string,WorldDraft>();
        if(wanted.Count==0)return output;
        Start();
        while(loading)await Task.Delay(70);
        foreach(var t in lib.Textures){
            if(wanted.Count==0)break;
            if(!wanted.Remove(t.Key,out var i))continue;
            if(i.Mode is not ("IMAGE" or "RESTORE")||i.Option is <0 or >3||i.Size<5||
                i.Flag&&t.Top<=0||i.Mode=="IMAGE"&&i.Source==null)
                throw new InvalidDataException("Unsupported placement for "+t.Key);
            if(i.Mode=="RESTORE"&&!Installed(t))continue; // already original
            output.Add(t.Key,new WorldDraft{Source=i.Source,File=i.Label,Scale=i.Size,X=i.X,
                Y=i.Y,Mode=i.Option,KeepTop=i.Flag});
        }
        if(wanted.Count!=0)
            throw new IOException("World texture unavailable. Refresh the library and retry.\n"+wanted.Keys.First());
        return output;
    }
    internal void SetProjectTextures(Dictionary<string,WorldDraft> changes){
        if(drafts.Count==0&&changes.Count==0)return;
        PauseReads();CloseImage(this,new RoutedEventArgs());CloseBuildingPreview();
        drafts.Clear();
        foreach(var (key,d) in changes)drafts.Add(key,d);
        RefreshPackViews(false);
        if(changes.Count!=0)ShowPackDrafts();
    }
}

internal sealed record ProjectArchiveEdit(RpfSlot Slot,byte[] Data,BitmapSource? Image,string Before);
public partial class ArchiveBrowser {
    private RpfState? projectState;
    private string? projectBase;
    private static string RecordDigest(RpfState state)=>Convert.ToHexString(
        SHA256.HashData(state.Raw.AsSpan(state.Slot.Start,state.Slot.Length)));
    internal ProjectItem? CaptureArchive(){
        if(draft==null||loaded==null){projectState=null;return null;}
        if(projectState!=loaded){
            projectState=loaded;
            projectBase=RecordDigest(loaded);
        }
        var r=loaded.Slot;
        return new ProjectItem("Archive",r.EditKey,r.Kind,r.Title,Base:projectBase){Data=draft};
    }
    internal async Task<ProjectArchiveEdit?> PrepareArchive(ProjectItem? item){
        if(item==null)return null;
        bool shirt=item.Mode=="shirt";
        var list=shirt?garments:graphics;
        return await Task.Run(()=>{
            // Resolve the record exclusively through the local catalog. Never
            // trust offsets from the project or overwrite an intervening edit.
            var r=(list??EmbeddedStore.Load(shirt)).SingleOrDefault(s=>s.Kind==item.Mode&&s.EditKey==item.Key);
            if(r==null||r.Status!="ok"||item.Data==null||item.Data.Length!=r.Length)
                throw new IOException("The archive edit no longer matches this game's catalog.");
            var state=EmbeddedStore.Read(r);
            if(state.Bytes().SequenceEqual(item.Data))return null;
            if(RecordDigest(state)!=item.Base)
                throw new IOException("This archive record has changed since the project was saved. Restore its previous version before reopening the project.");
            if(shirt&&!File.ReadLines(EmbeddedStore.FileIndex(true)+".colors")
                .Any(s=>s.StartsWith(Preset(item.Data)+"\t",StringComparison.Ordinal)))
                throw new InvalidDataException("The saved garment color is unavailable.");
            var image=shirt||r.Palette?null:EmbeddedStore.Decode(r,item.Data);
            return new ProjectArchiveEdit(r,item.Data,image,item.Base!);
        });
    }
    internal async Task SetProjectArchive(ProjectArchiveEdit? edit,Action activate){
        if(draft!=null)DiscardClick(this,new RoutedEventArgs());
        if(edit==null)return;
        if(!OpenFound(edit.Slot))throw new IOException("Could not select the saved archive edit.");
        activate();
        while(Working)await Task.Delay(50);
        if(loaded?.Slot.EditKey!=edit.Slot.EditKey||RecordDigest(loaded!)!=edit.Before)
            throw new IOException("The saved archive record could not be loaded. Check its availability in Archives.");
        Draft(edit.Data,edit.Image);
    }
}

public partial class Studio {
    private ProjectItem[] CaptureProject(){
        var items=new List<ProjectItem>();
        foreach(var p in rows){
            if(p.Pending is not {} d)continue;
            var i=new ProjectItem("Wardrobe",p.Key,d.Mode,d.File,d.Size,d.X,d.Y,d.Ink,d.Expanded);
            if(d.Mode is not ("HIDE" or "STOCK")){i.Source=d.Source;i.Canvas=d.Preview;}
            items.Add(i);
        }
        items.AddRange(World.ProjectTextures());
        foreach(var (key,image) in buildingDrafts)
            items.Add(new ProjectItem("Models",key,"MODEL",image.Slot.Title){Data=image.Delta,Reference=image.Bytes});
        if(Archives.CaptureArchive() is {} edit)items.Add(edit);
        return items.ToArray();
    }

    private Dictionary<Print,Draft> ProjectPrints(ProjectItem[] items){
        var lookup=rows.ToDictionary(p=>p.Key);
        var staged=new Dictionary<Print,Draft>();
        foreach(var i in items.Where(i=>i.Kind=="Wardrobe")){
            if(!lookup.TryGetValue(i.Key,out var p)||!AllowedProjectModes.Contains(i.Mode)||
                i.Option is <0 or >2||i.Flag&&!p.CanExtend||i.Mode=="HIDE"&&p.Dx==83)
                throw new IOException("The print no longer matches the wardrobe catalog. ID "+i.Key);
            var placeholder=i.Mode=="STOCK"?p.Original:i.Mode=="HIDE"?Pixels.Blank(p.BW,p.BH):null;
            var source=placeholder??i.Source;
            var canvas=placeholder??i.Canvas;
            if(source==null||canvas==null||i.Mode=="IMAGE"&&!PrintFits(p,canvas.PixelWidth,canvas.PixelHeight,i.Flag))
                throw new IOException("The saved print dimensions do not fit ID "+i.Key);
            staged.Add(p,new Draft{Mode=i.Mode,File=i.Label,Source=source,Preview=canvas,
                Ink=i.Option,Expanded=i.Flag,Size=i.Size,X=i.X,Y=i.Y});
        }
        return staged;
    }
    private static Dictionary<string,PackImage> ProjectModels(ProjectItem[] items){
        var models=new Dictionary<string,PackImage>();
        foreach(var i in items.Where(i=>i.Kind=="Models")){
            var m=ModelCatalog.All.SingleOrDefault(x=>x.Key==i.Key);
            if(m==null||i.Mode!="MODEL"||i.Data==null||i.Reference==null)
                throw new InvalidDataException("Unknown model edit.");
            var data=new ModelData(m,i.Data,i.Reference);
            data.Verify();
            var slot=new PackSlot(m.Key,"3D",m.Title,new[]{m.Business},m==BundleUniform.Fountain,Model:m);
            models.Add(i.Key,PackImage.Building(slot,data,true));
        }
        return models;
    }
    private async Task SetProjectQueue(ProjectItem[] items){
        // Resolve every record first. A missing pack, changed archive or invalid
        // document must not partially replace the open wardrobe/world queues.
        var prints=ProjectPrints(items);
        var models=ProjectModels(items);
        var textures=await World.PrepareTextures(items);
        var archive=await Archives.PrepareArchive(items.SingleOrDefault(i=>i.Kind=="Archive"));
        await Archives.SetProjectArchive(archive,()=>ArchiveTab.IsChecked=true);
        CancelTrial();gesture=null;past.Clear();future.Clear();hidden.Clear();
        foreach(var p in rows){
            var next=prints.GetValueOrDefault(p);
            if(next==null&&p.Pending==null)continue;
            p.Pending=next;p.Refresh();
        }
        buildingDrafts.Clear();
        foreach(var (key,image) in models)buildingDrafts.Add(key,image);
        World.SetProjectTextures(textures);
        block=true;
        GarmentType.SelectedIndex=0;Search.Clear();
        if(prints.Count>0)Queue.IsChecked=true;
        else if(Models.IsEnabled)Models.IsChecked=true;
        else All.IsChecked=true;
        After.IsChecked=true;
        block=false;
        item=null;Populate();RefreshLayers();
        if(archive!=null)return;
        if(prints.Count!=0||textures.Count+models.Count==0)WardrobeTab.IsChecked=true;
        else if(textures.Count!=0)WorldTab.IsChecked=true;
        else{
            BusinessTab.IsChecked=true;
            AnyBrand.IsChecked=true;
            BrandQuery.Text=models.Values.First().Slot.Model!.Business;
            ShowDirectory();
        }
    }
}

