using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;

namespace Atelier;

internal sealed record ModTarget(string Key,string Title,string Section);
internal sealed record ModReceipt(string Before,string After,bool Expanded=false);
internal sealed record ModEntry(string Id,string Title,string Label,string Digest,ModTarget[] Targets,Dictionary<string,ModReceipt> Active){
    internal bool Enabled=>Active.Count!=0;
    public string State=>!Enabled?"Disabled":Active.Count==Targets.Length&&Active.Values.All(v=>v.After!="")?"Enabled":"Partial";
    public string AssetCount=>Targets.Length==1?"1 asset":$"{Targets.Length:N0} assets";
    internal IEnumerable<string> Conflicts(IEnumerable<ModEntry> mods){
        var keys=Targets.ToDictionary(t=>t.Key);
        foreach(var other in mods.Where(m=>m.Id!=Id&&m.Enabled))
            foreach(string key in other.Active.Keys)
                if(keys.TryGetValue(key,out var hit))yield return other.Title+"   ·   "+hit.Title+"   /   "+key;
    }
}

// The archive is always revalidated through BusinessArchive against the local
// catalog. No ZIP path, target path or executable is taken from an import.
internal sealed class ModLibrary {
    internal readonly string Home;
    internal ModLibrary(string? scratch=null){
        var game=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(WorldCatalog.Game.ToUpperInvariant())))[..24];
        Home=scratch??Path.Combine(Packs.Editor,"Mods",game);
        SafeDirectory(Home);
    }
    private static void SafeDirectory(string folder){
        Directory.CreateDirectory(folder);
        for(string? dir=folder;dir!=null;dir=Path.GetDirectoryName(dir))Normal(dir);
    }
    private static void Normal(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked mod paths are unsupported.");
    }
    internal static string Hash(string path){
        Normal(path);
        using var f=File.OpenRead(path);
        using var sha=SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(f));
    }
    private string Folder(string id){
        if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("Invalid mod ID.");
        var dir=Path.Combine(Home,id);
        SafeDirectory(dir);return dir;
    }
    internal string Zip(string id)=>Path.Combine(Folder(id),"package.zip");
    internal string Sheet(string id,string hash){
        if(hash.Length!=64||!hash.All(Uri.IsHexDigit))throw new InvalidDataException("Invalid page backup ID.");
        return Path.Combine(Folder(id),hash+".sheet");
    }
    internal ModEntry[] Read(){
        var list=new List<ModEntry>();
        foreach(string dir in Directory.EnumerateDirectories(Home)){
            string id=Path.GetFileName(dir);
            if(!Guid.TryParseExact(id,"N",out _))continue;
            string record=Path.Combine(Folder(id),"mod.json");
            if(!File.Exists(record))continue;
            Normal(record);
            if(new FileInfo(record).Length>8_388_608)throw new InvalidDataException("Unexpected mod history size.");
            var m=JsonSerializer.Deserialize<ModEntry>(File.ReadAllBytes(record));
            if(m==null||m.Id!=id||m.Targets==null||m.Targets.Length is 0 or >4096||
                m.Targets.Select(t=>t.Key).Distinct().Count()!=m.Targets.Length||
                m.Active==null||m.Active.Keys.Except(m.Targets.Select(t=>t.Key)).Any())
                throw new InvalidDataException("Invalid mod history. Keep the backups in "+dir);
            list.Add(m);
        }
        return list.OrderBy(m=>m.Title,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal void Save(ModEntry mod){
        var file=Path.Combine(Folder(mod.Id),"mod.json");
        if(File.Exists(file))Normal(file);
        string tmp=file+"."+Guid.NewGuid().ToString("N");
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                JsonSerializer.Serialize(f,mod);f.Flush(true);
            }
            File.Move(tmp,file,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal ModEntry Add(string source,string label,string digest,PackImage[] selected){
        if(selected.Length==0)throw new InvalidDataException("Select at least one asset.");
        var targets=selected.Select(x=>new ModTarget(x.Slot.Key,x.Slot.Title,x.Slot.Section)).ToArray();
        if(Read().Any(m=>m.Digest==digest&&m.Targets.Select(t=>t.Key).ToHashSet().SetEquals(targets.Select(t=>t.Key))))
            throw new IOException("This exact selection is already in your library.");
        var id=Guid.NewGuid().ToString("N");
        var m=new ModEntry(id,Path.GetFileNameWithoutExtension(source),label,digest,targets,new());
        var zip=Zip(id);
        File.Copy(source,zip);
        try{
            if(Hash(zip)!=digest)throw new IOException("The ZIP changed during review. Add it again.");
            Save(m);return m;
        }catch{File.Delete(zip);throw;}
    }
    internal void Uninstall(ModEntry m){
        if(m.Enabled)throw new InvalidOperationException("Disable this pack before removing it.");
        var dir=Folder(m.Id);
        File.Move(Path.Combine(dir,"mod.json"),Path.Combine(dir,"removed.json"));
        // Retain local restore history. Never remove the user's source ZIP.
        var local=Zip(m.Id);
        if(File.Exists(local)){Normal(local);File.Delete(local);}
    }
    internal string Capture(string id,WorldTexture texture,bool save){
        using var scratch=new WorldLibrary.Temp();
        var temp=scratch.File("capture.sheet");
        Packs.Run("world-snapshot",texture.Pack.Path,temp,texture.Id.ToString());
        string hash=Hash(temp);
        if(save){
            var backup=Sheet(id,hash);
            if(!File.Exists(backup))File.Move(temp,backup);
            if(Hash(backup)!=hash)throw new IOException("Unable to verify backup for "+texture.Key);
        }
        return hash;
    }
}
