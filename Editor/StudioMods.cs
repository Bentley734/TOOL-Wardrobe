using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Atelier;

public partial class Studio {
    private async void OpenMods(){
        if(!FinderAllowed)return;
        if(World.Indexing){TellPack("Wait for the world model index to finish, then open Mods again.");return;}
        BusinessTab.IsChecked=true;
        if(!worldReady||!World.PackReady){
            if(openingManager)return;
            openingManager=true;
            ModsButton.IsEnabled=false;
            ModsLabel.Text="Loading…";
            try{
                var end=DateTime.UtcNow.AddMinutes(2);
                while((!worldReady||!World.PackReady)&&DateTime.UtcNow<end&&IsVisible&&BusinessTab.IsChecked==true)
                    await Task.Delay(150);
                if(!IsVisible||BusinessTab.IsChecked!=true)return;
                if(!worldReady||!World.PackReady){TellPack("Refresh World textures and wait for the catalog to finish.");return;}
            }finally{openingManager=false;ModsLabel.Text="Mods";ModsButton.IsEnabled=true;}
        }
        await RunPack(()=>{
            var manager=new ModWindow(this,new ModLibrary());
            manager.ShowDialog();
            return Task.CompletedTask;
        });
    }
    private bool openingManager;

    internal Task<(string Label,PackImage[] Images,string Hash)> ReadMod(string file,ModEntry? existing=null){
        return WorkSTA(()=>{
            if(new FileInfo(file).Length>600L*1024*1024)throw new InvalidDataException("This ZIP is too large.");
            string hash=ModLibrary.Hash(file);
            if(existing!=null&&hash!=existing.Digest)throw new InvalidDataException("The managed ZIP has changed. Keep the original ZIP and the mod history.");
            var (company,items)=BusinessArchive.Open(file,PackCatalog,rows);
            if(existing!=null){
                var keys=existing.Targets.Select(t=>t.Key).ToHashSet();
                items=items.Where(i=>keys.Contains(i.Slot.Key)).ToArray();
                if(items.Length!=keys.Count)throw new InvalidDataException("The selected assets changed since import.");
            }
            return (items.Select(i=>i.Slot.Collection).FirstOrDefault(s=>s!=null)??company,items,hash);
        });
    }
    internal bool ModInstalled(PackImage image)=>IsInstalled(image);
    private static string PrintStamp(Print print)=>print.Installed;
    private static bool PlainMode(string value)=>value is "HIDE" or "STOCK" or "TOOL";
    private static string PreviousPrint(Print p,ModReceipt r){
        if(PlainMode(r.Before))return r.Before;
        var canvas=SavedCanvas(p,r.Before);
        if(!PrintFits(p,canvas.PixelWidth,canvas.PixelHeight,r.Expanded))throw new IOException("Incompatible print backup for "+p.Key);
        return Packs.Saved(r.Before,p.Key);
    }

    // Read every affected target before starting a write. Receipts protect
    // independent edits made after enabling a mod, including edits to just
    // one texture in an archive shared with another enabled mod.
    internal async Task<bool> ToggleMod(ModWindow window,ModLibrary library,ModEntry mod,bool enable){
        if(enable==mod.Enabled)throw new InvalidOperationException("Refresh the mod list.");
        if(enable&&mod.Conflicts(library.Read()).Any())throw new IOException("Disable overlapping packs first.");
        window.Report("Checking textures and model regions…");
        var (_,all,_)=await ReadMod(library.Zip(mod.Id),mod);
        var items=all.Where(i=>enable||mod.Active.ContainsKey(i.Slot.Key)).ToArray();
        if(items.Any(InProgress))throw new IOException("These assets have unfinished drafts. Save your project and open a clean session first.");
        if(items.Any(i=>i.Slot.Print!=null)&&(scanning||!verified||rows.Any(p=>p.Pending!=null)))
            throw new IOException("Wait for wardrobe verification and finish or set aside queued prints first.");
        var previous=new Dictionary<string,ModReceipt>();
        var protect=new HashSet<string>();
        var skip=new HashSet<string>();
        await WorkSTA(()=>{
            if(items.Any(i=>i.Slot.Print!=null))Packs.Verify(state);
            foreach(var pack in items.Where(i=>i.Slot.World!=null).Select(i=>i.Slot.World!.Pack).Distinct())
                WorldInstall.VerifyExport(pack,Array.Empty<int>());
            foreach(var image in items){
                string key=image.Slot.Key;
                string current;bool expanded=false;
                if(image.Slot.Print is Print p){
                    current=PrintStamp(p);
                    if(enable&&!PlainMode(current))expanded=p.FullCanvas(SavedCanvas(p,current));
                }else if(image.Slot.Model is ModelSet set){
                    var status=Buildings.Inspect(set);
                    if(status is not (ModelState.Original or ModelState.Installed))
                        throw new IOException("Conflicting or unavailable model data for "+set.Title+". Select compatible items when adding the ZIP.");
                    current=status.ToString();
                    if(status==ModelState.Installed&&enable)skip.Add(key);
                }else{
                    var t=image.Slot.World!;
                    current=WorldInstall.Changed(t.Pack).Contains(t.Id)?library.Capture(mod.Id,t,enable):"STOCK";
                }
                if(enable)previous.Add(key,new ModReceipt(current,"",expanded));
                else{
                    var receipt=mod.Active[key];
                    if(current==receipt.Before||receipt.Before==receipt.After)skip.Add(key);
                    else if(current!=receipt.After||receipt.After=="")protect.Add(key);
                    else if(image.Slot.World!=null&&receipt.Before!="STOCK"){
                        if(ModLibrary.Hash(library.Sheet(mod.Id,receipt.Before))!=receipt.Before)throw new IOException("Missing or changed backup for "+key);
                    }else if(image.Slot.Print!=null)PreviousPrint(image.Slot.Print,receipt);
                }
            }
            return true;
        });
        var apply=items.Where(i=>!skip.Contains(i.Slot.Key)&&!protect.Contains(i.Slot.Key)).ToArray();
        var verb=enable?"Enable":"Disable";
        var changed=items.Where(i=>protect.Contains(i.Slot.Key)).Select(i=>i.Slot.Title+"  ·  "+i.Slot.Key).ToArray();
        int edited=apply.Count(IsInstalled);
        string detail=apply.Length==0?"No game files need changing.":(enable?"Install ":"Restore ")+Breakdown(apply)+".";
        if(enable&&edited>0)detail+=$" Your {edited} existing edits will be backed up and restored on disable.";
        if(skip.Count!=0)detail+=$"\n\n{skip.Count} already present or unchanged. They will stay as they are.";
        if(changed.Length!=0)detail+=$"\n\nKeep {changed.Length} later or unverified edits and stop managing those assets?\n"+string.Join("\n",changed.Take(6));
        detail+="\n\nShared textures change everywhere they appear. Close VODKA and GTA VI first. If an install stops partway, use Disable to restore completed changes.";
        if(MessageBox.Show(window,verb+" "+mod.Title+"?\n\n"+detail,"Mod manager",MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        foreach(var k in skip.Concat(protect)){
            if(enable)mod.Active[k]=previous[k] with {After=previous[k].Before};
            else mod.Active.Remove(k);
        }
        library.Save(mod);
        if(apply.Length==0)return true;
        World.CloseBuildingPreview();World.PauseReads();
        var prints=apply.Where(i=>i.Slot.Print!=null).ToArray();
        if(prints.Length>0){serial++;meshLoad?.Cancel();painting?.Cancel();}
        try{
            await WorkSTA(()=>{
                void Begin(IEnumerable<PackImage> group){
                    if(!enable)return;
                    foreach(var i in group)mod.Active[i.Slot.Key]=previous[i.Slot.Key];
                    library.Save(mod);
                }
                void Finish(IEnumerable<PackImage> group,Func<PackImage,string> stamp){
                    foreach(var i in group){
                        string key=i.Slot.Key;
                        if(enable)mod.Active[key]=previous[key] with {After=stamp(i)};
                        else mod.Active.Remove(key);
                    }
                    library.Save(mod);
                }
                using var temp=new WorldLibrary.Temp();
                var models=apply.Where(i=>i.Slot.Model!=null).ToArray();
                var groups=apply.Where(i=>i.Slot.World!=null).GroupBy(i=>i.Slot.World!.Pack).ToDictionary(g=>g.Key,g=>g.ToArray());
                var paths=new Dictionary<string,string>();
                foreach(var i in apply.Where(i=>i.Slot.Model==null)){
                    string key=i.Slot.Key;
                    if(!enable){
                        var r=mod.Active[key];
                        if(i.Slot.Print!=null)paths[key]=PreviousPrint(i.Slot.Print,r);
                        else if(r.Before!="STOCK")paths[key]=library.Sheet(mod.Id,r.Before);
                    }else if(i.Mode=="HIDE")paths[key]="HIDE";
                    else{
                        var file=temp.File(paths.Count+".png");
                        File.WriteAllBytes(file,i.Bytes);
                        paths[key]=file;
                    }
                }
                if(groups.Count>0){
                    var commands=groups.ToDictionary(g=>g.Key,g=>g.Value.ToDictionary(i=>i.Slot.World!.Id,i=>paths.GetValueOrDefault(i.Slot.Key)));
                    Begin(groups.Values.SelectMany(g=>g));
                    WorldInstall.ApplyBatch(commands,window.Report,pack=>{
                        var ids=WorldInstall.Changed(pack);
                        Finish(groups[pack],i=>ids.Contains(i.Slot.World!.Id)?library.Capture(mod.Id,i.Slot.World!,false):"STOCK");
                    },!enable);
                }
                if(models.Length!=0){
                    window.Report("Checking models and materials…");
                    Begin(models);
                    if(enable)Buildings.Apply(models.Select(i=>i.ModelChange()).ToArray());
                    else Buildings.Restore(models.Select(i=>i.Slot.Model!).ToArray());
                    Finish(models,_=>ModelState.Installed.ToString());
                }
                if(prints.Length!=0){
                    var changes=prints.ToDictionary(i=>i.Slot.Key,i=>paths[i.Slot.Key]);
                    var extended=prints.Where(i=>enable?i.Expanded:mod.Active[i.Slot.Key].Expanded).Select(i=>i.Slot.Key).ToHashSet();
                    Begin(prints);
                    var next=Packs.Commit(state,changes,false,false,window.Report,extended);
                    Finish(prints,i=>next.Changes[i.Slot.Key]);
                }
                return true;
            });
        }finally{
            if(prints.Length>0){
                state=Packs.Current();model=null;fit=null;past.Clear();future.Clear();hidden.Clear();
                rows=Print.Read(state);IndexUniforms();item=null;Populate();
            }
            buildingStates=await Task.Run(ReadBuildings);
            World.RefreshPackViews(true);
        }
        return true;
    }
}
