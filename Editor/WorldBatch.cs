using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Atelier;

public partial class WorldBrowser {
    internal bool CanApplyAll=>Drafts>1&&PackReady&&!searching;

    // Render the complete queue from the same inputs used by Compose. The
    // active preview and the filtered page may describe only one of them.
    internal PackImage[] GatherDrafts(Action<string>? report=null){
        var targets=lib.Textures.Where(t=>drafts.ContainsKey(t.Key)).ToDictionary(t=>t.Key);
        if(targets.Count!=drafts.Count)
            throw new IOException("Some draft targets are unavailable. Rescan the world textures before applying.");
        var results=new List<PackImage>();
        foreach(var group in targets.Values.GroupBy(t=>t.Pack)){
            WorldInstall.VerifyExport(group.Key,group.Where(t=>drafts[t.Key].Restore).Select(t=>t.Id).ToArray());
            foreach(var t in group){
                report?.Invoke($"Preparing draft {results.Count+1} of {targets.Count}  ·  {t.Name}");
                var d=drafts[t.Key];
                var source=WorldLibrary.Read(t,d.Restore);
                var pixels=d.Restore?source:WorldLibrary.Layout(t,d,source);
                var names=t.BusinessNames.ToArray();
                var slot=new PackSlot(t.Key,t.CategoriesLabel,t.Name,names,t.SharedAsset||names.Length>1,World:t);
                results.Add(new PackImage(slot,t.W,t.H,d.Restore?"RESTORE":"IMAGE",false,PackImage.Encode(pixels),true));
            }
        }
        return results.ToArray();
    }

    internal async void ReviewDrafts(Studio owner){
        if(!CanApplyAll)return;
        CloseImage(this,new RoutedEventArgs());
        if(render.IsEnabled)Compose();
        Working=true;Body.IsEnabled=false;Sync();
        var completed=new List<string>();
        bool startedInstall=false;
        void Progress(string text)=>Dispatcher.Invoke(()=>Report(text));
        try{
            var batch=await Studio.WorkSTA(()=>GatherDrafts(Progress));
            var review=new BusinessReview(owner,"World texture drafts",batch,true,i=>Installed(i.Slot.World!),true);
            if(review.ShowDialog()!=true){Report("Drafts kept for later.");return;}
            var chosen=review.Selection;
            if(chosen.Length==0)return;
            int restores=chosen.Count(i=>i.Mode=="RESTORE");
            int packs=chosen.Select(i=>i.Slot.World!.Pack).Distinct().Count();
            string message=$"Apply {chosen.Length} selected {(chosen.Length==1?"draft":"drafts")} across {packs} game {(packs==1?"pack":"packs")}?\n\n"+
                $"Replacements   {chosen.Length-restores}\nRestore original   {restores}\nKeep for later   {Drafts-chosen.Length}\n\n"+
                "ViceLine Studio saves backups. Undo install reverses this batch. "+
                (packs>1?"If a pack fails, earlier packs stay installed and can be undone. Remaining drafts stay in the editor. ":"")+
                "Close VODKA and GTA VI first.";
            if(MessageBox.Show(owner,message,"ViceLine Studio   ·   World textures",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){Report("Drafts kept for later.");return;}
            PauseReads();startedInstall=true;
            await Task.Run(()=>{
                using var temporary=new WorldLibrary.Temp();
                var groups=new Dictionary<WorldPack,Dictionary<int,string?>>();
                int index=0;
                foreach(var i in chosen){
                    var t=i.Slot.World!;
                    if(!groups.TryGetValue(t.Pack,out var files))groups.Add(t.Pack,files=new());
                    string? path=null;
                    if(i.Mode!="RESTORE"){
                        path=temporary.File((++index)+".png");
                        File.WriteAllBytes(path,i.Bytes);
                    }
                    files.Add(t.Id,path);
                }
                WorldInstall.ApplyBatch(groups,Progress,pack=>
                    completed.AddRange(chosen.Where(i=>i.Slot.World!.Pack==pack).Select(i=>i.Slot.Key)));
            });
            Report($"Applied {completed.Count} world texture {(completed.Count==1?"draft":"drafts")}.");
        }catch(Exception ex){
            Failure(ex);
            MessageBox.Show(owner,ex.Message+"\n\n"+(completed.Count==0?"All drafts were kept.":
                $"{completed.Count} drafts finished. Undo install reverses the completed changes. Remaining drafts were kept."),
                "ViceLine Studio   ·   World textures",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{
            foreach(var key in completed)drafts.Remove(key);
            Working=false;Body.IsEnabled=true;
            if(startedInstall){
                try{RefreshPackViews(true);}
                catch(Exception ex){Failure(ex);}
            }
            Sync();
        }
    }
}
