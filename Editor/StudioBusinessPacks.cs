using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Atelier;

public partial class WorldBrowser {
    internal bool PackReady=>!loading&&!Working&&!Indexing;
    internal int SkippedPacks=>lib.Skipped.Count;
    internal bool Installed(WorldTexture t)=>lib.Changed.Contains(t.Key);
    internal WorldDraft? Edit(WorldTexture t)=>drafts.GetValueOrDefault(t.Key);
    internal void QueueImages(Dictionary<string,WorldDraft> changes){
        foreach(var (key,d) in changes)drafts.Add(key,d);
        if(changes.Count!=0)RefreshPackViews(false);
    }
    internal void RefreshPackViews(bool installed){
        if(installed)lib.RefreshHistory();
        RebuildMenu(Scope);
        SearchNow(false,selected?.Key);
        Sync();
    }
    internal void ShowPackDrafts()=>OpenFilter("drafts","");
    internal void PauseReads(){
        selection?.Cancel();filter?.Cancel();tilesLoad?.Cancel();render.Stop();searching=false;
    }
}
public partial class Studio {
    private static IEnumerable<WorldTexture> CompanyPages(Company c)=>
        c.Maps.Concat(c.Fabrics.Select(f=>f.Texture)).DistinctBy(t=>t.Key);
    private void RefreshPackButtons(Company? c){
        if(busy)return;
        bool indexed=worldReady&&World.PackReady;
        OpenPack.IsEnabled=indexed;
        int edits=0;
        if(c!=null){
            edits=c.Garments.Select(u=>u.Print).Distinct().Count(p=>InstalledPrint(p)||p.Pending?.Mode is "IMAGE" or "HIDE")+
                CompanyPages(c).Count(t=>World.Installed(t)||World.Edit(t)?.Source!=null)+
                BuildingsFor(c.Name).Count(m=>InstalledModel(m)||buildingDrafts.ContainsKey(m.Key));
        }
        ExportPack.IsEnabled=indexed&&edits>0;
        PackCount.Text=!indexed?"Indexing…":edits==0?"No custom edits":edits==1?"1 custom edit":edits+" custom edits";
        PackCount.ToolTip=PackCount.Text;
        ExportPack.ToolTip=edits>0?"Choose edits to share in an editable ZIP":"Edit a texture or install a supported model for this business first.";
    }
    private Dictionary<string,PackSlot> PackCatalog(string name){
        if(!companies.TryGetValue(name,out var c)||c.Name!=name)
            throw new InvalidDataException("This business is missing from your catalog. Check the game folder and your version of ViceLine Studio.");
        var slots=new Dictionary<string,PackSlot>();
        foreach(var links in c.Garments.GroupBy(u=>u.Print.Key)){
            var p=links.First().Print;
            var names=companies.Values.Where(x=>x.Garments.Any(u=>u.Print==p)).Select(x=>x.Name).OrderBy(x=>x).ToArray();
            slots.Add(p.Key,new PackSlot(p.Key,links.Any(u=>u.Employee)?"Employee prints":"Other prints",
                string.Join(" / ",links.Select(u=>u.Role).Distinct()),names,names.Length>1,p));
        }
        foreach(var t in CompanyPages(c)){
            var fabric=c.Fabrics.FirstOrDefault(f=>f.Texture.Key==t.Key);
            var names=fabric!=null?companies.Values.Where(x=>x.Fabrics.Any(f=>f.Texture.Key==t.Key)).Select(x=>x.Name).OrderBy(x=>x).ToArray():
                t.BusinessNames.ToArray();
            slots.Add(t.Key,new PackSlot(t.Key,fabric!=null?"Base fabrics":t.BusinessKind??"World",
                fabric?.Role??t.BusinessTitle??t.Name,names,t.SharedAsset||names.Length>1,World:t));
        }
        foreach(var m in BuildingsFor(c.Name))
            slots.Add(m.Key,new PackSlot(m.Key,"3D models and materials",m.Title,new[]{c.Name},m==BundleUniform.Fountain,Model:m));
        return slots;
    }

    // WPF's drawing visual for a world draft must be rendered on an STA.
    internal static Task<T> WorkSTA<T>(Func<T> create){
        var done=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try{done.SetResult(create());}
            catch(Exception e){done.SetException(e);}
            finally{System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task;
    }
    private PackImage[] GatherPack(Company c,bool useDrafts,Action<string> report,List<string>? omitted=null){
        var targets=PackCatalog(c.Name);
        if(c.Garments.Any(u=>InstalledPrint(u.Print)&&(!useDrafts||u.Print.Pending==null))){
            report("Checking clothing files…");Packs.Verify(state);
        }
        var output=new List<PackImage>();
        foreach(var m in BuildingsFor(c.Name)){
            if(useDrafts&&buildingDrafts.TryGetValue(m.Key,out var draft)){output.Add(draft);continue;}
            report("Checking "+m.Title);
            var status=Buildings.Inspect(m);
            if(status==ModelState.Installed){
                try{output.Add(PackImage.Building(targets[m.Key],Buildings.Export(m)));}
                catch(Exception ex) when(omitted!=null&&(ex is IOException or InvalidDataException or UnauthorizedAccessException)){
                    omitted.Add(m.Title+" · "+ex.Message);
                }
            }else if(status!=ModelState.Original)omitted?.Add(m.Title+" · "+status);
        }
        report("Reading prints…");
        foreach(var p in PackPrints(c,useDrafts)){
            var slot=targets[p.Key];
            output.Add(new PackImage(slot,p.Width,p.Height,p.Mode,p.Expanded,p.Png,useDrafts&&slot.Print!.Pending!=null));
        }
        var edits=CompanyPages(c).Select(t=>(t,d:useDrafts?World.Edit(t):null))
            .Where(e=>e.d!=null?!e.d.Restore:World.Installed(e.t)).ToArray();
        int n=0;
        foreach(var group in edits.GroupBy(e=>e.t.Pack)){
            report("Verifying "+group.Key.Name);
            WorldInstall.VerifyExport(group.Key,group.Where(e=>World.Installed(e.t)).Select(e=>e.t.Id).ToArray());
            foreach(var (t,d) in group){
                report($"Reading texture {++n} of {edits.Length}");
                byte[] png;
                if(d!=null)png=PackImage.Encode(WorldLibrary.Layout(t,d,WorldLibrary.Read(t,false)));
                else{
                    using var tmp=new WorldLibrary.Temp();
                    string path=tmp.File("page.png");
                    Packs.Run("world-read",t.Pack.Path,path,t.Id.ToString());
                    png=File.ReadAllBytes(path);
                }
                var image=new PackImage(targets[t.Key],t.W,t.H,"IMAGE",false,png,d!=null);
                image.Decode();
                output.Add(image);
            }
        }
        return output.ToArray();
    }
    private bool IsInstalled(PackImage i)=>i.Slot.Model is {} m?InstalledModel(m):i.Slot.World is {} t?World.Installed(t):InstalledPrint(i.Slot.Print!);
    private bool InProgress(PackImage i)=>i.Slot.Model is {} m?buildingDrafts.ContainsKey(m.Key):i.Slot.World is {} t?World.Edit(t)!=null:i.Slot.Print!.Pending!=null;
    private void PackStatus(string message){
        if(!Dispatcher.CheckAccess()){Dispatcher.Invoke(()=>PackStatus(message));return;}
        PackProgress.Visibility=Visibility.Visible;
        PackCount.Text="Working…";PackMessage.Text=message;PackCount.ToolTip=message;
    }
    private void TellPack(string message,MessageBoxImage icon=MessageBoxImage.Information){
        PackProgress.Visibility=Visibility.Collapsed;
        MessageBox.Show(this,message,"ViceLine Studio   ·   Business pack",MessageBoxButton.OK,icon);
    }
    private async Task RunPack(Func<Task> job){
        if(busy||!worldReady||!World.PackReady)return;
        Flush();
        if(trial!=null)CancelTrial();
        busy=true;Businesses.IsEnabled=false;OpenPack.IsEnabled=ExportPack.IsEnabled=false;Buttons();
        try{
            if(buildingScan!=null)buildingStates=await buildingScan;
            await job();
        }
        catch(Exception ex){TellPack(ex.Message,MessageBoxImage.Warning);}
        finally{
            PackProgress.Visibility=Visibility.Collapsed;busy=false;Businesses.IsEnabled=true;Buttons();
            if(BusinessTab.IsChecked==true)ShowDirectory();
        }
    }
    private async void ExportBusinessPack(object sender,RoutedEventArgs e){
        if(BrandList.SelectedItem is not Company c)return;
        await RunPack(async ()=>{
            if(World.SkippedPacks>0&&MessageBox.Show(this,$"ViceLine Studio could not read {World.SkippedPacks} world packs. Export only the available edits?",
                "Incomplete catalog",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            bool pending=BuildingsFor(c.Name).Any(m=>buildingDrafts.ContainsKey(m.Key))||c.Garments.Any(g=>g.Print.Pending!=null)||CompanyPages(c).Any(t=>World.Edit(t)!=null);
            bool useDrafts=false;
            if(pending){
                var choice=MessageBox.Show(this,"Include model and texture drafts and queued prints for "+c.Name+"?\n\nYes uses the latest previews and leaves out pending restores. No exports installed edits only.",
                    "Export business pack",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Yes);
                if(choice==MessageBoxResult.Cancel)return;
                useDrafts=choice==MessageBoxResult.Yes;
            }
            var omitted=new List<string>();
            var images=await WorkSTA(()=>GatherPack(c,useDrafts,PackStatus,omitted));
            if(omitted.Count!=0){
                PackProgress.Visibility=Visibility.Collapsed;
                string issue="Could not include these models\n\n"+string.Join("\n",omitted);
                if(images.Length==0){TellPack(issue);return;}
                if(MessageBox.Show(this,issue+"\n\nContinue with available edits?","Incomplete pack",
                    MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            if(images.Length==0){TellPack("There are no custom edits in this selection. Restores and original artwork are excluded.");return;}
            PackProgress.Visibility=Visibility.Collapsed;
            var dialog=new BusinessReview(this,c.Name,images,false,IsInstalled);
            if(dialog.ShowDialog()!=true)return;
            var selected=dialog.Selection;
            var name=new string(c.Name.Select(ch=>Path.GetInvalidFileNameChars().Contains(ch)?'-':ch).ToArray());
            var pick=new SaveFileDialog{Title="Export "+c.Name,FileName=name+" - ViceLine Studio.zip",DefaultExt=".zip",AddExtension=true,
                Filter="ViceLine Studio business pack|*.zip",OverwritePrompt=true};
            if(pick.ShowDialog(this)!=true)return;
            string dest=pick.FileName;PackStatus("Saving ZIP…");
            await Task.Run(()=>BusinessArchive.Write(dest,c.Name,selected));
            TellPack($"Saved {Breakdown(selected)} for {c.Name}.\n\n{dest}\n\nOpen this ZIP in Businesses on another installation to review it.");
        });
    }
    private void LoadPackDrafts(PackImage[] chosen){
        if(chosen.Any(InProgress))throw new InvalidOperationException("A selected texture already has a draft. Deselect it or finish the current edit.");
        var images=chosen.Where(x=>x.Slot.World!=null).ToDictionary(x=>x.Slot.Key,
            x=>new WorldDraft{Source=x.Decode(),File="Business pack · "+Path.GetFileName(x.Slot.File)});
        var prints=chosen.Where(i=>i.Slot.Print!=null).Select(i=>new PackPrint(i.Slot.Key,new[]{i.Slot.Title},i.Slot.Businesses,
            i.Slot.Section=="Employee prints",i.Mode,i.Width,i.Height,i.Expanded,i.Bytes)).ToArray();
        var models=chosen.Where(i=>i.Slot.Model!=null).ToDictionary(i=>i.Slot.Key,i=>i with{Draft=true});
        foreach(var model in models.Values)model.ModelChange();
        QueuePackPrints(prints);World.QueueImages(images);
        foreach(var (key,image) in models)buildingDrafts.Add(key,image);
    }
    private void OpenBusinessPack(object sender,RoutedEventArgs e){
        var pick=new OpenFileDialog{Title="Review a ViceLine Studio business pack",Filter="ViceLine Studio business pack|*.zip",CheckFileExists=true};
        if(pick.ShowDialog(this)!=true)return;
        ReviewBusinessFile(pick.FileName);
    }
    private static string? DroppedPack(DragEventArgs e)=>
        e.Data.GetData(DataFormats.FileDrop) is string[] files&&files.Length==1&&
        string.Equals(Path.GetExtension(files[0]),".zip",StringComparison.OrdinalIgnoreCase)?files[0]:null;
    private async void ReviewBusinessFile(string file){
        await RunPack(async ()=>{
            PackStatus("Checking ZIP…");
            var (name,items)=await WorkSTA(()=>BusinessArchive.Open(file,PackCatalog,rows));
            PackProgress.Visibility=Visibility.Collapsed;
            var packName=items.Select(i=>i.Slot.Collection).FirstOrDefault(s=>s!=null)??name;
            var dialog=new BusinessReview(this,packName,items,true,IsInstalled);
            if(dialog.ShowDialog()!=true)return;
            var chosen=dialog.Selection;
            int printed=chosen.Count(i=>i.Slot.Print!=null);
            int world=chosen.Count(i=>i.Slot.World!=null);
            int models=chosen.Length-printed-world;
            if(chosen.Any(InProgress))throw new InvalidOperationException("These edits already have drafts. Deselect them or finish the drafts first.\n\n"+
                string.Join("\n",chosen.Where(InProgress).Select(i=>i.Slot.Title+"   ·   "+i.Slot.Key).Take(10)));
            if(dialog.AsDrafts){
                LoadPackDrafts(chosen);
                if(models>0){AnyBrand.IsChecked=true;BrandQuery.Text=name;BrandScroll.ScrollToHome();}
                TellPack("Loaded without changing game files.\n\n"+
                    (models>0?$"Businesses → {name} → 3D models and materials   ·   {models}\n":"")+
                    (world>0?$"World textures → Drafts   ·   {world}\n":"")+
                    (printed>0?$"Wardrobe → Queue   ·   {printed}\n":"")+
                    "\nReview each draft before applying it.");
                if(models>0)return;
                if(world>0){WorldTab.IsChecked=true;World.ShowPackDrafts();}
                else{WardrobeTab.IsChecked=true;GarmentType.SelectedIndex=0;Search.Clear();Queue.IsChecked=true;Populate();}
                return;
            }
            if(printed>0&&(scanning||!verified||rows.Any(p=>p.Pending!=null)))
                throw new InvalidOperationException("Finish wardrobe verification and any queued prints before installing clothing, or load the pack as drafts.");
            int groups=chosen.Where(i=>i.Slot.World!=null).Select(i=>i.Slot.World!.Pack).Distinct().Count();
            var archives=string.Join(" and ",chosen.Where(i=>i.Slot.Model!=null).Select(i=>i.Slot.Model!.Archive).Distinct());
            string question=$"Apply {Breakdown(chosen)} for {packName}?\n\n{chosen.Count(IsInstalled)} already have edits. Shared textures ({chosen.Count(i=>i.Slot.Shared)}) change everywhere they appear.\n\n"+
                (models>0?$"Models and uniforms update verified regions of {archives}. Backups are saved in Editor/ModelHistory. Use Businesses to restore each group.\n\n":"")+
                (groups>0?$"World textures update {groups} game file(s) one at a time. Undo covers the most recent file. Earlier files stay installed if a later step fails. Original backups are kept.\n\n":"")+
                (printed>0?$"{printed} clothing prints will install as a separate group with their own undo point.\n\n":"")+
                "Close GTA VI and VODKA first. Allow room for backups and temporary files.";
            if(MessageBox.Show(this,question,"Install business pack",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            PackStatus("Preparing the selected edits…");
            await ApplyBusinessPack(chosen);
            AnyBrand.IsChecked=true;BrandQuery.Text=name;
            TellPack($"Applied {Breakdown(chosen)} for {packName}.");
        });
    }
    private async Task ApplyBusinessPack(PackImage[] chosen){
        var printed=chosen.Where(i=>i.Slot.Print!=null).ToArray();
        var models=chosen.Where(i=>i.Slot.Model!=null).Select(i=>i.ModelChange()).ToArray();
        if(models.Length>0)World.CloseBuildingPreview();
        var groups=chosen.Where(i=>i.Slot.World!=null).GroupBy(i=>i.Slot.World!.Pack).ToArray();
        var completed=new List<string>();
        World.PauseReads();
        if(printed.Length!=0){serial++;meshLoad?.Cancel();painting?.Cancel();}
        try{
            var next=await Task.Run(()=>{
                using var tmp=new WorldLibrary.Temp();
                var paths=new Dictionary<string,string>();
                if(printed.Length>0)Packs.Verify(state);
                foreach(var i in chosen.Where(i=>i.Slot.Model==null)){
                    // Use generated local file names. A pack cannot supply commands or paths.
                    if(i.Mode=="HIDE"){paths.Add(i.Slot.Key,"HIDE");continue;}
                    var path=tmp.File(paths.Count+".png");
                    if(i.Slot.Collection!=null)File.WriteAllBytes(path,i.Bytes);
                    else Pixels.Save(i.Decode(),path);
                    paths.Add(i.Slot.Key,path);
                }
                if(models.Length>0)PackStatus("Verifying and backing up models and materials…");
                using var buildings=models.Length>0?Buildings.Prepare(models):null;
                foreach(var group in groups){
                    PackStatus("Verifying "+group.Key.Name);
                    WorldInstall.VerifyExport(group.Key,Array.Empty<int>());
                }
                foreach(var group in groups){
                    WorldInstall.ApplyGroup(group.Key,group.ToDictionary(i=>i.Slot.World!.Id,i=>paths[i.Slot.Key]),
                        s=>PackStatus($"{completed.Count+1}/{groups.Length}  ·  "+s));
                    completed.Add(group.Key.Name);
                }
                if(buildings!=null){
                    PackStatus("Applying and verifying 3D models and materials…");
                    buildings.Commit();completed.Add("3D models and materials");
                }
                if(printed.Length==0)return null;
                var updated=Packs.Commit(state,printed.ToDictionary(i=>i.Slot.Key,i=>paths[i.Slot.Key]),false,false,PackStatus,
                    printed.Where(i=>i.Expanded).Select(i=>i.Slot.Key).ToHashSet());
                completed.Add("Wardrobe");
                return updated;
            });
            if(next!=null){
                state=next;model=null;fit=null;past.Clear();future.Clear();hidden.Clear();
                rows=Print.Read(state);IndexUniforms();
                item=null;Populate();
            }
        }catch(Exception ex){
            if(printed.Length!=0&&item!=null)LoadSlot();
            if(completed.Count==0)throw;
            throw new IOException(ex.Message+"\n\nAlready processed and left in place\n"+string.Join("\n",completed),ex);
        }finally{
            if(models.Length>0)buildingStates=await Task.Run(ReadBuildings);
            World.RefreshPackViews(true);
        }
    }
}
