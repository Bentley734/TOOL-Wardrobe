using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace Atelier;

// The print catalog contains only models with mapped artwork. Plain garments
// can also have a material preset, so request their geometry on first use.
internal static class GarmentMesh {
    static readonly Lazy<Dictionary<string,string[]>> Sources=new(Index);
    static Dictionary<string,string[]> Index(){
        using var file=File.OpenRead(Path.Combine(Catalog.Dir,"cache","index","packs.json"));
        using var table=JsonDocument.Parse(file);
        var records=new List<(string Name,string Id)>();
        foreach(var e in table.RootElement.GetProperty("entries").EnumerateArray()){
            if(!e.TryGetProperty("rtype",out var type)||type.GetString()!="dr"||
               !e.TryGetProperty("name",out var name)||name.GetString() is not string drawable||
               !e.TryGetProperty("id",out var id)||id.GetString() is not string resource||
               !Regex.IsMatch(resource,@"\Apacks\.rpf@[a-f0-9]{1,14}\z"))continue;
            records.Add((drawable,resource));
        }
        return records.GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.Select(x=>x.Id).Distinct().ToArray(),StringComparer.OrdinalIgnoreCase);
    }
    static string? Extract(string drawable){
        if(!File.Exists(WorldCatalog.Six)||!Regex.IsMatch(drawable,@"\A[a-zA-Z0-9_]{1,160}\z")||
            !Sources.Value.TryGetValue(drawable,out var ids)||ids.Length>32)return null;
        string cache=Path.Combine(EmbeddedStore.Index,"Meshes",ids[0].Split('@')[1]);
        string? Existing(){
            var models=Path.Combine(cache,"models","packs");
            if(!Directory.Exists(models))return null;
            return Directory.EnumerateDirectories(models)
                .Where(path=>Regex.IsMatch(Path.GetFileName(path),"^"+drawable+"_[a-f0-9]+$",RegexOptions.IgnoreCase))
                .Select(path=>Path.Combine(path,"model.glb")).Where(File.Exists)
                .OrderByDescending(path=>new FileInfo(path).Length).FirstOrDefault();
        }
        var prior=Existing();
        if(prior!=null)return prior;
        using var temp=new WorldLibrary.Temp();
        var input=temp.File("ids.txt");
        File.WriteAllLines(input,ids);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        WorldGeometry.Command(WorldCatalog.Six,new[]{"--game",Path.Combine(Catalog.Dir,"input"),
            "--work",Path.Combine(Catalog.Dir,"cache"),"--quiet","extract","packs","--id-file",input,
            "--lod","0","--out",cache},limit.Token).GetAwaiter().GetResult();
        return Existing();
    }
    internal static ModelView? Load(RpfSlot slot){
        try{
            var file=Catalog.MeshPath(slot.Name)??Extract(slot.Name);
            if(file==null)return null;
            var fit=new Look{BaseFile=file,drawable=slot.Name,item=slot.Key};
            return new ModelView(fit,Array.Empty<Print>(),new object(),default,true);
        }catch(Exception ex)when(ex is IOException or InvalidOperationException or ArgumentException or NotSupportedException
                or OperationCanceledException or UnauthorizedAccessException or JsonException or System.ComponentModel.Win32Exception){
            return null;
        }
    }
}
