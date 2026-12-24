using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Atelier;

// Each editor keeps one immutable first-seen copy per touched pack and one
// undo point across all world textures. Clothing has its own separate history.
internal static class WorldInstall {
    private sealed record Entry(string Original,string Current,int[] Changed);
    // Older histories contain just one step. A batch keeps its prior packs
    // in commit order, so Undo can resume after an interrupted file swap.
    private sealed record Step(string Key,int Id,Entry Before,string? Backup,int Count=1,Step[]? Earlier=null);
    private sealed record Swap(string Key,Entry After,Step? Undo);
    private sealed record State(Dictionary<string,Entry> Files,Step? Last=null,Swap? Pending=null);

    private static string Root=>Path.GetDirectoryName(Packs.Live)!;
    private static string Home=>Path.Combine(Packs.Editor,"WorldHistory",
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())))[..24]);
    private static string Index=>Path.Combine(Home,"state.json");
    private static string Stock(string key)=>Path.Combine(Home,key.Replace('/','-'));
    private static string Backup(Step step)=>step.Backup==null?Stock(step.Key):Path.Combine(Home,"undo-"+step.Backup+".ttpf");
    private static readonly object sync=new();
    private static readonly Dictionary<string,(long Length,long Modified,long Created,string Hash)> checkedFiles=new();

    private static void Validate([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)]bool ok){
        if(!ok)throw new InvalidDataException("Invalid world texture history or pack. Check the game folder and keep the backups in "+Home);
    }
    private static void Normal(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Linked paths are unsupported. "+path);
    }
    private static void CheckPath(string path){
        for(string? dir=path;dir!=null;dir=Path.GetDirectoryName(dir))Normal(dir);
    }
    // State contains only pack keys and opaque undo IDs, never live paths.
    private static string Live(string key){
        var pair=key.Split('/');
        Validate(pair.Length==2);
        return WorldPack.Resolve(pair[0],pair[1]);
    }
    private static string Key(WorldPack p){
        string key=p.Group+"/"+p.Name;
        Validate(string.Equals(Live(key),p.Path,StringComparison.OrdinalIgnoreCase));
        return key;
    }
    private static void CheckEntry(Entry e){
        Validate(e!=null&&e.Original is {Length:64}&&e.Current is {Length:64}&&
            e.Changed!=null&&e.Changed.All(i=>i>=0)&&e.Changed.Distinct().Count()==e.Changed.Length);
    }
    private static void CheckStep(Step? s,Dictionary<string,Entry> files){
        if(s==null)return;
        if(s.Earlier is {Length:>0} earlier){
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase){s.Key};
            foreach(var step in earlier){
                Validate(step!=null&&step.Earlier==null&&keys.Add(step.Key));
                CheckStep(step,files);
            }
        }
        CheckEntry(s.Before);
        Validate(s.Id>=0&&s.Count>=1&&s.Key!=null&&files.TryGetValue(s.Key,out var entry)&&entry.Original==s.Before.Original&&
            (s.Backup==null?s.Before.Current==s.Before.Original:s.Backup.Length==32&&Guid.TryParseExact(s.Backup,"N",out _)));
    }
    // Only previews reuse a hash for an unchanged file. An install always
    // hashes the input again before replacing it.
    private static string Hash(string path,bool preview=false){
        CheckPath(path);
        var file=new FileInfo(path);
        var stamp=(file.Length,file.LastWriteTimeUtc.Ticks,file.CreationTimeUtc.Ticks);
        if(preview)lock(checkedFiles){
            if(checkedFiles.TryGetValue(path,out var saved)&&(saved.Length,saved.Modified,saved.Created)==stamp)return saved.Hash;
        }
        using var stream=File.OpenRead(path);
        using var sha=SHA256.Create();
        string hash=Convert.ToHexString(sha.ComputeHash(stream));
        if(preview)lock(checkedFiles)checkedFiles[path]=(stamp.Item1,stamp.Item2,stamp.Item3,hash);
        return hash;
    }
    private static void Require(string path,string expected,bool preview=false){
        if(Hash(path,preview)!=expected)throw new IOException("This pack changed outside ViceLine Studio. Check the file and backups before continuing.\n"+path);
    }
    private static State Finish(State before,Swap swap){
        var files=new Dictionary<string,Entry>(before.Files){[swap.Key]=swap.After};
        return new State(files,swap.Undo);
    }
    private static State Read(bool preview=true){
        lock(sync){
            if(!File.Exists(Index))return new State(new());
            CheckPath(Index);
            Validate(new FileInfo(Index).Length<=16_777_216);
            State state;
            try{state=JsonSerializer.Deserialize<State>(File.ReadAllBytes(Index))??throw new InvalidDataException("Empty world texture history.");}
            catch(JsonException ex){throw new InvalidDataException("Unreadable world texture history.",ex);}
            if(state.Files==null)throw new InvalidDataException("Missing world texture history.");
            foreach(var (key,value) in state.Files){Live(key);CheckEntry(value);}
            CheckStep(state.Last,state.Files);
            // After an interruption, the installed hash decides which side of
            // the atomic swap survived. Never guess if a third party changed it.
            if(state.Pending is Swap pending){
                CheckEntry(pending.After);CheckStep(pending.Undo,state.Files);
                Validate(pending.Key!=null&&state.Files.ContainsKey(pending.Key));
                var before=state.Files[pending.Key];
                Validate(before.Original==pending.After.Original);
                string actual=Hash(Live(pending.Key),preview);
                if(actual==pending.After.Current)return Finish(state,pending);
                Validate(actual==before.Current);
                return state with {Pending=null};
            }
            return state;
        }
    }
    private static void Save(State state){
        CheckPath(Home);
        if(File.Exists(Index))Normal(Index);
        string temp=Index+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(f,state);
                f.Flush(true);
            }
            File.Move(temp,Index,true);
        }finally{Remove(temp);}
    }
    private static void Remove(string path){
        try{if(File.Exists(path)){CheckPath(path);File.Delete(path);}}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){Trace.WriteLine(ex.Message);}
    }
    internal static string Source(WorldPack pack){
        var key=Key(pack);
        if(!Read().Files.TryGetValue(key,out var file)){CheckPath(pack.Path);return pack.Path;}
        string original=Stock(key);
        Require(original,file.Original,true);
        return original;
    }
    internal static IReadOnlyCollection<int> Changed(WorldPack pack)=>
        Read().Files.TryGetValue(Key(pack),out var e)?e.Changed:Array.Empty<int>();
    // Business exports may include only a subset of the changes in a pack.
    // Check the installed file itself, without recovering or rewriting the index.
    internal static void VerifyExport(WorldPack pack,int[] ids){
        var key=Key(pack);
        var entry=Read(false).Files.GetValueOrDefault(key);
        if(ids.Length>0&&(entry==null||ids.Except(entry.Changed).Any()))
            throw new IOException("The installed edits have changed. Refresh the business and retry the export.\n"+key);
        if(entry!=null)Require(pack.Path,entry.Current);
        else CheckPath(pack.Path);
    }
    private static IEnumerable<Step> Steps(Step last)=>(last.Earlier??Array.Empty<Step>()).Append(last with {Earlier=null});
    internal static string? UndoLabel(){
        if(Read().Last is not Step step)return null;
        if(step.Earlier is {Length:>0} others)return $"{Steps(step).Sum(s=>s.Count)} textures across {others.Length+1} packs";
        return Path.GetFileName(step.Key)+"  ·  "+(step.Count>1?step.Count+" textures":"#"+step.Id);
    }

    private static void Closed(){
        foreach(string name in new[]{"vodka","game_scarlett_master"}){
            var running=Process.GetProcessesByName(name);
            foreach(var process in running)process.Dispose();
            if(running.Length!=0)throw new IOException("Close VODKA and GTA VI before changing world textures.");
        }
    }
    private static void Space(string file,long bytes){
        var drive=new DriveInfo(Path.GetPathRoot(file)!);
        if(drive.AvailableFreeSpace<bytes+300_000_000)
            throw new IOException($"Free at least {Math.Ceiling((bytes+300_000_000)/1e9)} GB on {drive.Name} to stage and verify this pack.");
    }
    private static void Exclusive(Action<State> run){
        using var gate=new Mutex(false,@"Local\Threadline-WorldInstall");
        try{if(!gate.WaitOne(0))throw new IOException("A world texture install is already running.");}
        catch(AbandonedMutexException){}
        try{
            Closed();CheckPath(Packs.Editor);
            foreach(string dir in new[]{Path.GetDirectoryName(Home)!,Home}){Directory.CreateDirectory(dir);Normal(dir);}
            run(Read(false));
        }finally{gate.ReleaseMutex();}
    }
    internal static void Apply(WorldPack pack,int id,string? inputPng,Action<string> report){
        if(id<0)throw new ArgumentOutOfRangeException(nameof(id));
        if(inputPng!=null){
            ApplyGroup(pack,new Dictionary<int,string>{{id,inputPng}},report);
            return;
        }
        string key=Key(pack);
        Exclusive(state=>Change(state,key,id,null,false,report));
    }
    internal static void ApplyGroup(WorldPack pack,IReadOnlyDictionary<int,string> files,Action<string> report){
        string key=Key(pack);
        var images=new Dictionary<int,string>();
        foreach(var (id,input) in files.OrderBy(x=>x.Key)){
            if(id<0)throw new ArgumentOutOfRangeException(nameof(files));
            var path=Path.GetFullPath(input);
            if(!Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a PNG texture.");
            CheckPath(path);
            images.Add(id,path);
        }
        if(images.Count==0)throw new InvalidDataException("No textures to install.");
        Exclusive(state=>Change(state,key,images.Keys.First(),images.ToDictionary(i=>i.Key,i=>(string?)i.Value),false,report));
    }
    // A null PNG requests an exact, compressed restore of that page. Check
    // every input before changing any pack, then commit once per archive.
    internal static void ApplyBatch(IReadOnlyDictionary<WorldPack,Dictionary<int,string?>> groups,
        Action<string> report,Action<WorldPack> completed,bool allowLocalSheets=false){
        if(groups.Count==0)throw new InvalidDataException("No drafts to apply.");
        Exclusive(state=>{
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var (pack,files) in groups){
                string key=Key(pack);
                Validate(seen.Add(key)&&files.Count>0);
                var existing=state.Files.GetValueOrDefault(key);
                if(existing!=null){Require(pack.Path,existing.Current);Require(Stock(key),existing.Original);}
                else CheckPath(pack.Path);
                foreach(var (id,path) in files){
                    Validate(id>=0);
                    if(path==null){
                        if(existing==null||!existing.Changed.Contains(id))
                            throw new IOException($"The restore for {pack.Name} #{id} is no longer current. Refresh the drafts.");
                    }else{
                        bool sheet=allowLocalSheets&&Path.GetExtension(path)==".sheet";
                        Validate(Path.IsPathFullyQualified(path)&&(sheet||Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase)));
                        CheckPath(path);
                        if(sheet)Require(path,Path.GetFileNameWithoutExtension(path));
                    }
                }
            }
            bool append=false;
            int index=0;
            foreach(var (pack,files) in groups){
                var key=Key(pack);
                report($"Applying {++index} of {groups.Count}  ·  {pack.Name}");
                var before=state.Files.GetValueOrDefault(key)?.Current;
                Change(state,key,files.Keys.First(),files,false,report,append);
                completed(pack);
                var after=Read(false);
                if(after.Files.GetValueOrDefault(key)?.Current!=before)append=true;
                state=after;
            }
        });
    }
    internal static void Undo(IReadOnlyList<WorldPack> packs,Action<string> report){
        Exclusive(state=>{
            var step=state.Last??throw new IOException("There is no world texture edit to undo.");
            foreach(var s in Steps(step)){
                if(!packs.Any(p=>Key(p)==s.Key))throw new IOException("The last edited pack is unavailable.");
                Require(Live(s.Key),state.Files[s.Key].Current);
                Require(Backup(s),s.Before.Current);
            }
            while(state.Last is {} next){
                Change(state,next.Key,next.Id,null,true,report);
                state=Read(false);
            }
        });
    }
    private static void Change(State state,string key,int id,IReadOnlyDictionary<int,string?>? images,bool undo,Action<string> report,bool append=false){
        string live=Live(key),stock=Stock(key),token=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(Path.GetDirectoryName(live)!,".threadline-"+token+".new");
        string intermediate=stage+".work";
        report("Checking the installed world pack…");
        var hash=Hash(live);
        var current=state.Files.GetValueOrDefault(key)??new Entry(hash,hash,Array.Empty<int>());
        if(current.Current!=hash)throw new IOException("This pack changed outside ViceLine Studio. Check your backups before applying another edit.\n"+live);
        if(!undo&&images==null&&!current.Changed.Contains(id))return;
        var last=state.Last;
        var next=undo?null:new Step(key,id,current,current.Current==current.Original?null:token,images?.Count??1,
            append&&last!=null?Steps(last).ToArray():null);
        long bytes=new FileInfo(live).Length;
        bool first=!state.Files.ContainsKey(key);
        bool sameVolume=string.Equals(Path.GetPathRoot(live),Path.GetPathRoot(Home),StringComparison.OrdinalIgnoreCase);
        bool copyOriginal=first&&!File.Exists(stock);
        long copies=copyOriginal||next?.Backup!=null?bytes:0;
        if(!sameVolume)Space(Home,copies);
        // The previous stage is released before any original/undo copy is needed.
        Space(live,bytes+Math.Max(sameVolume?copies:0,images?.Count>1?bytes:0));
        if(!copyOriginal)Require(stock,current.Original);
        state.Files[key]=current;
        bool keepBackup=false;
        try{
            // Returning the last changed texture to stock can also recover the
            // exact original compressed file, including its original padding.
            bool restorePack=!undo&&(images==null?current.Changed.Length==1:
                images.Values.All(p=>p==null)&&current.Changed.Length==images.Count);
            if(undo||restorePack){
                report(undo?"Preparing the previous world pack…":"Restoring the original world pack…");
                string from=undo?Backup(last!):stock;
                if(from!=stock)Require(from,last!.Before.Current);
                File.Copy(from,stage);
            }else if(images==null){
                report("Restoring the original texture…");
                Packs.Run("world-restore",live,stage,id.ToString(),stock);
            }else{
                // Each pass checks the replacement and all unrelated ranges.
                // Alternate scratch files and publish only the final verified result.
                string source=live;
                int pass=0;
                foreach(var (texture,png) in images){
                    pass++;
                    string output=(images.Count-pass)%2==0?stage:intermediate;
                    if(source!=live)Space(live,new FileInfo(source).Length);
                    report(images.Count==1?"Encoding and checking the replacement texture…":
                        $"Encoding {Path.GetFileName(key)}  ·  {pass} of {images.Count}  ·  #{texture}");
                    if(png==null)Packs.Run("world-restore",source,output,texture.ToString(),stock);
                    else if(Path.GetExtension(png)==".sheet")Packs.Run("world-reinstate",source,output,texture.ToString(),png);
                    else Packs.Run("world-build",source,output,texture.ToString(),png);
                    if(source!=live)Remove(source);
                    source=output;
                }
            }
            string afterHash=Hash(stage);
            if(undo)Validate(afterHash==last!.Before.Current);
            if(restorePack)Validate(afterHash==current.Original);
            if(afterHash==hash&&!undo)return;
            int[] edits=images==null?current.Changed.Where(x=>x!=id).ToArray():
                current.Changed.Except(images.Keys).Union(images.Where(p=>p.Value!=null).Select(p=>p.Key)).ToArray();
            var after=undo?last!.Before:new Entry(current.Original,afterHash,afterHash==current.Original?Array.Empty<int>():edits);
            if(copies!=0)Space(Home,copies);
            if(copyOriginal){
                report("Saving the original world pack…");
                string temp=stock+"."+token+".tmp";
                try{File.Copy(live,temp);Require(temp,hash);File.Move(temp,stock);}
                finally{Remove(temp);}
            }
            if(next?.Backup!=null){
                report("Saving the undo copy…");
                File.Copy(live,Backup(next));Require(Backup(next),hash);
            }
            report("Verifying and installing the world pack…");
            Require(live,hash);Closed();
            Step? remaining=null;
            if(undo&&last?.Earlier is {Length:>0} prior)
                remaining=prior[^1] with {Earlier=prior.Length==1?null:prior[..^1]};
            var swap=new Swap(key,after,undo?remaining:next);
            lock(sync){
                Save(state with {Pending=swap});
                keepBackup=true;
                Replace(state,swap,live,stage,hash,undo);
            }
            if(!append&&last!=null){
                if(last.Backup!=null)Remove(Backup(last));
                if(!undo&&last.Earlier!=null)
                    foreach(var previous in last.Earlier)if(previous.Backup!=null)Remove(Backup(previous));
            }
        }finally{
            Remove(stage);
            Remove(intermediate);
            if(!keepBackup&&next?.Backup!=null)Remove(Backup(next));
        }
    }
    private static void Replace(State state,Swap swap,string live,string stage,string previous,bool undo){
        string rollback=stage+".old";
        bool switched=false;
        try{
            File.Replace(stage,live,rollback);
            switched=true;
            Require(rollback,previous);Require(live,swap.After.Current);
            Save(Finish(state,swap));
        }catch(Exception error){
            try{
                if(switched){
                    // A failed read-back can mean another program changed the
                    // newly installed file. Recover the verified prior version
                    // without discarding those unexpected bytes.
                    string? rejected=null;
                    if(Hash(live)!=swap.After.Current){
                        Require(rollback,previous);
                        rejected=stage+".rejected";
                    }
                    Normal(rollback);Closed();
                    File.Replace(rollback,live,rejected);
                }else if(!File.Exists(live)&&File.Exists(rollback)){
                    // ReplaceFile may have moved the old file before failing
                    // to move the new one into position.
                    Require(rollback,previous);Closed();
                    File.Move(rollback,live);
                }
                Require(live,previous);
                Save(state);
                if(!undo&&swap.Undo?.Backup!=null)Remove(Backup(swap.Undo));
            }catch(Exception recovery){
                throw new IOException("Recovery needs attention. Keep the history and rollback files.\n"+Home+"\n"+rollback+"\n"+recovery.Message,error);
            }
            throw;
        }
        Remove(rollback);
    }
}
