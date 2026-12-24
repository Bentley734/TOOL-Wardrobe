using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Atelier;

internal sealed record ModelRegion(string File,long Offset,int Length,string Original,string Installed);
internal sealed record ModelSet(string Key,string Business,string Folder,string Title,string Description,
    string DeltaHash,string PreviewHash,int Width,int Height,ModelRegion[] Regions){
    internal string Archive=>Key=="taco-uniform-v1"?"packs.rpf":"levels.rpf";
    internal long ArchiveLength=>Archive=="packs.rpf"?BundleUniform.PacksLength:ModelCatalog.Length;
    internal (long Offset,int Length,string Hash)? Guard {get;init;}
    internal int Size=>Regions.Sum(x=>x.Length);
    internal string[] DistantKeys=>Key switch {
        "taco-exterior-v1"=>Sheets((0,11358),(0,4106),(2,17639),(3,11399),(1,11095),(3,16225),(5,12626),(6,373)),
        "taco-interior-v1"=>Sheets((1,5543),(1,8944),(5,16233),(6,2427)),
        _=>Array.Empty<string>()
    };
    private static string[] Sheets(params (int Pack,int Id)[] pages)=>
        pages.Select(p=>$"ttdb_maps_{p.Pack}_7.ttpf#{p.Id}").ToArray();
    internal string PatchFile=>"Models/"+Key+".tldelta";
    internal string ImageFile=>"Models/"+Key+".png";
}
internal sealed record ModelData(ModelSet Set,byte[] Delta,byte[] Preview){
    internal void Verify(){
        if(!ModelCatalog.All.Any(m=>ReferenceEquals(m,Set))||Delta.Length!=Set.Size||
            ModelStore.Hash(Delta)!=Set.DeltaHash||Preview.Length>8*1024*1024||ModelStore.Hash(Preview)!=Set.PreviewHash)
            throw new InvalidDataException("The model or its reference preview does not match the verified set. "+Set.Title);
    }
}

internal enum ModelState { Original,Installed,Mixed,Conflict,Unavailable }

// Fixed-length differences between the original and edited compressed streams.
// Every offset, length and digest comes from this build's catalog. Never read
// paths, compression settings or archive offsets from a business pack.
internal sealed class ModelStore {
    private readonly string root,editor;
    internal ModelStore(string game,string editor){
        this.root=Path.GetFullPath(game);
        this.editor=Path.GetFullPath(editor);
    }
    internal static string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private string History(ModelSet s)=>Path.Combine(editor,"ModelHistory",s.Key);
    private string Legacy(ModelSet s)=>Path.Combine(Path.GetDirectoryName(editor)!,s.Folder);
    private static void CheckPath(string path){
        for(string? p=path;p!=null;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked files and folders are unsupported for model changes. "+p);
    }
    private static byte[] Source(string path,string digest,int max){
        CheckPath(path);
        var n=new FileInfo(path).Length;
        if(n<=0||n>max)throw new InvalidDataException("Unexpected backup size. "+path);
        var bytes=File.ReadAllBytes(path);
        if(Hash(bytes)!=digest)throw new InvalidDataException("Model backup verification failed. "+path);
        return bytes;
    }
    private byte[] Known(ModelSet s,ModelRegion? r){
        string name=r==null?"Model preview.png":Path.Combine("Original",r.File);
        string file=Path.Combine(History(s),name);
        if(!File.Exists(file))file=Path.Combine(Legacy(s),name);
        if(!File.Exists(file)&&r!=null&&ReferenceEquals(s,BundleUniform.Fountain))
            file=Path.Combine(Legacy(s),r.File);
        if(!File.Exists(file))throw new IOException("Missing backup for "+s.Title+". Keep the editor's ModelHistory folder or reapply a verified pack.");
        return Source(file,r?.Original??s.PreviewHash,r?.Length??8388608);
    }
    internal byte[] Reference(ModelSet s)=>Known(s,null);
    private static void SaveChecked(string path,byte[] data,string digest){
        string dir=Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);CheckPath(dir);
        if(!File.Exists(path)){
            string temp=Path.Combine(dir,"new-"+Guid.NewGuid().ToString("N"));
            try{
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(data);f.Flush(true);
                }
                File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        Source(path,digest,data.Length);
    }
    private static void Closed(){
        foreach(var name in new[]{"vodka","Americas","larp","game_scarlett_master"}){
            var processes=Process.GetProcessesByName(name);
            foreach(var p in processes)p.Dispose();
            if(processes.Length!=0)throw new IOException("Close VODKA and GTA VI before changing models or outfits.");
        }
    }
    private FileStream Open(bool write,params ModelSet[] sets){
        if(write)Closed();
        string archive=Path.Combine(root,sets[0].Archive);
        CheckPath(archive);
        var f=new FileStream(archive,FileMode.Open,write?FileAccess.ReadWrite:FileAccess.Read,
            write?FileShare.None:FileShare.Read,65536,FileOptions.RandomAccess);
        try{
            foreach(var set in sets){
                if(f.Length!=set.ArchiveLength)
                    throw new InvalidDataException("Unexpected size for "+set.Archive+". Deselect the affected model groups to use textures only.");
                if(set.Guard is {} g&&Hash(Read(f,g.Offset,g.Length))!=g.Hash)
                    throw new InvalidDataException("The model descriptor does not match "+set.Title+".");
            }
            return f;
        }catch{f.Dispose();throw;}
    }
    private static byte[] Read(FileStream f,ModelRegion r)=>Read(f,r.Offset,r.Length);
    private static byte[] Read(FileStream f,long offset,int length){
        if(offset<0||length<=0||offset>f.Length-length)throw new InvalidDataException("Model region outside archive.");
        f.Position=offset;
        byte[] data=new byte[length];
        for(int n=0;n<data.Length;){
            int read=f.Read(data,n,data.Length-n);
            if(read==0)throw new EndOfStreamException("Incomplete model region.");
            n+=read;
        }
        return data;
    }
    private static ModelState State(ModelRegion r,byte[] data){
        string sha=Hash(data);
        return sha==r.Installed?ModelState.Installed:sha==r.Original?ModelState.Original:ModelState.Conflict;
    }
    internal ModelState Inspect(ModelSet set){
        try{
            using var f=Open(false,set);
            var states=set.Regions.Select(r=>State(r,Read(f,r))).Distinct().ToArray();
            if(states.Contains(ModelState.Conflict))return ModelState.Conflict;
            return states.Length==1?states.Single():ModelState.Mixed;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException){
            return ModelState.Unavailable;
        }
    }
    internal ModelData Export(ModelSet set){
        using var f=Open(false,set);
        byte[] delta=new byte[set.Size];int cursor=0;
        foreach(var r in set.Regions){
            var live=Read(f,r);
            if(State(r,live)!=ModelState.Installed)throw new InvalidDataException("The installed model changed. "+set.Title);
            var original=Known(set,r);
            for(int i=0;i<r.Length;i++)delta[cursor++]=(byte)(live[i]^original[i]);
        }
        var data=new ModelData(set,delta,Known(set,null));data.Verify();return data;
    }

    // Hold every requested archive exclusively from preflight through read-back.
    // No stream is written until all model groups and their backups verify.
    internal sealed class Transaction:IDisposable {
        private readonly Dictionary<string,FileStream> files=new();
        private readonly List<(FileStream File,ModelRegion Region,byte[] Before,byte[] After)> changes=new();
        private bool committed;
        internal Transaction(ModelStore owner,ModelSet[] sets,ModelData[]? edits){
            if(sets.Length==0||sets.Any(s=>!ModelCatalog.All.Any(m=>ReferenceEquals(m,s)))||
                sets.Distinct().Count()!=sets.Length)throw new InvalidDataException("Unknown or repeated model group.");
            foreach(var edit in edits??Array.Empty<ModelData>())edit.Verify();
            try{
                foreach(var group in sets.GroupBy(s=>s.Archive).OrderBy(g=>g.Key,StringComparer.Ordinal)){
                    long end=0,limit=group.First().ArchiveLength;
                    foreach(var r in group.SelectMany(s=>s.Regions).OrderBy(r=>r.Offset)){
                        if(r.Offset<end||r.Length<=0||r.Offset>limit-r.Length)
                            throw new InvalidDataException("Invalid model catalog.");
                        end=r.Offset+r.Length;
                    }
                    files.Add(group.Key,owner.Open(true,group.ToArray()));
                }
                var backups=new List<(string Path,byte[] Bytes,string Hash)>();
                for(int k=0;k<sets.Length;k++){
                    var s=sets[k];var edit=edits?[k];int cursor=0;
                    var file=files[s.Archive];
                    foreach(var r in s.Regions){
                        var before=Read(file,r);
                        var state=State(r,before);
                        if(state==ModelState.Conflict)throw new IOException("Different game version or another edit in "+s.Title+". No models changed. Exclude models to use only textures.");
                        byte[] after;
                        if(edit==null){
                            if(state==ModelState.Original)continue;
                            after=owner.Known(s,r);
                        }else{
                            // The same delta reconstructs a missing original on a
                            // matching installed system. Verify both directions.
                            var other=new byte[r.Length];
                            for(int i=0;i<r.Length;i++)other[i]=(byte)(before[i]^edit.Delta[cursor++]);
                            var original=state==ModelState.Original?before:other;
                            after=state==ModelState.Original?other:before;
                            if(Hash(original)!=r.Original||Hash(after)!=r.Installed)
                                throw new InvalidDataException("This model change does not match the archive.");
                            backups.Add((Path.Combine(owner.History(s),"Original",r.File),original,r.Original));
                            if(state==ModelState.Installed)continue;
                        }
                        changes.Add((file,r,before,after));
                    }
                    if(edit!=null)backups.Add((Path.Combine(owner.History(s),"Model preview.png"),edit.Preview,s.PreviewHash));
                }
                foreach(var b in backups)SaveChecked(b.Path,b.Bytes,b.Hash);
            }catch{Dispose();throw;}
        }
        internal void Commit(){
            if(committed)throw new InvalidOperationException("Model transaction already completed.");
            committed=true;
            Closed();
            if(changes.Count==0)return;
            int started=0;
            try{
                foreach(var (file,r,_,after) in changes){
                    file.Position=r.Offset;started++;file.Write(after);
                }
                foreach(var file in files.Values)file.Flush(true);
                foreach(var (file,r,_,after) in changes)
                    if(!Read(file,r).AsSpan().SequenceEqual(after))throw new IOException("Model read-back failed.");
            }catch(Exception cause){
                // Try every archive even if another one cannot be restored.
                var failed=new List<string>();
                foreach(var (file,r,before,_) in changes.Take(started).Reverse()){
                    try{
                        file.Position=r.Offset;file.Write(before);file.Flush(true);
                        if(!Read(file,r).AsSpan().SequenceEqual(before))failed.Add(r.File);
                    }catch(Exception){failed.Add(r.File);}
                }
                if(failed.Count!=0){
                    throw new IOException("Could not restore "+string.Join(", ",failed)+". Keep the ModelHistory backups and leave the game closed.",cause);
                }
                throw new IOException("Model changes rolled back. "+cause.Message,cause);
            }
        }
        public void Dispose(){foreach(var file in files.Values)file.Dispose();}
    }
    internal Transaction Prepare(ModelData[] edits)=>new(this,edits.Select(e=>e.Set).ToArray(),edits);
    internal void Apply(ModelData[] edits){using var step=Prepare(edits);step.Commit();}
    internal void Restore(ModelSet[] sets){using var step=new Transaction(this,sets,null);step.Commit();}
}
