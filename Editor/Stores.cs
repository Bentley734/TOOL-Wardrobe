using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

internal sealed record Branch(string Name,string Near,string Coordinates);
internal sealed record Offer(string Item,string Name,int? Price,Branch[] Locations,bool SharedEyewear){
    internal string Search {get;}=Name+" "+string.Join(" ",Locations.Select(b=>b.Name+" "+b.Near).Distinct());
}

// Inventory array positions are local to one SixNG export. Resolve them through
// the store hash before joining to the branch directory. Never join by print.
internal static class Stores {
    private static volatile Dictionary<string,Offer>? listings;
    private static Task? loading;
    internal static bool Ready=>listings!=null;
    internal static string? Error {get;private set;}
    internal static Offer? Find(string id)=>listings?.GetValueOrDefault(id);
    internal static string Tags(string id)=>Find(id)?.Search??"";

    private static Dictionary<string,Branch[]> DirectoryByHash(){
        using var reader=new StreamReader(typeof(Stores).Assembly.GetManifestResourceStream("Atelier.Stores.tsv")!);
        var rows=new List<(string Hash,Branch Location)>();
        while(reader.ReadLine() is string line){
            if(line.StartsWith('#')||line.Length==0)continue;
            var fields=line.Split('\t');
            if(fields.Length!=4)throw new InvalidDataException("Invalid shop directory.");
            rows.Add((fields[0],new Branch(fields[1],fields[2],fields[3])));
        }
        return rows.GroupBy(x=>x.Hash).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Location).Distinct().ToArray());
    }

    // Some preview-only colourways are also sold under another item ID.
    // Require identical model, fit and *all* styling data apart from the
    // descriptive colour name. Show the retail ID separately in that case.
    private static string? StyleKey(JsonElement item){
        if(!item.TryGetProperty("asset_guid",out var asset)||!item.TryGetProperty("drawable",out var drawable)||
           !item.TryGetProperty("styling",out var style)||!style.TryGetProperty("preset",out _))return null;
        var fields=style.EnumerateObject().Where(p=>p.Name!="colour_tag").OrderBy(p=>p.Name,StringComparer.Ordinal)
            .Select(p=>p.Name+"="+p.Value.GetRawText());
        return string.Join("|",asset.GetString(),drawable.GetString(),item.GetProperty("fit").GetString(),
            item.GetProperty("slot").GetString(),string.Join(";",fields));
    }

    internal static Dictionary<string,Offer> Read(string file){
        using var input=File.OpenRead(file);
        using var doc=JsonDocument.Parse(input);
        var root=doc.RootElement;
        if(!root.GetProperty("has_stores").GetBoolean())
            throw new InvalidDataException("The story archive has no readable shop inventory.");
        var directory=DirectoryByHash();
        var stores=root.GetProperty("stores").EnumerateArray().Select(x=>x.GetProperty("hash_hex").GetString()!).ToArray();
        var sale=new Dictionary<string,Offer>();
        var styles=new Dictionary<string,Offer?>();
        var other=new Dictionary<string,string>();
        foreach(var row in root.GetProperty("items").EnumerateArray()){
            if(row.GetProperty("kind").GetString()!="clothing")continue;
            string id=row.GetProperty("id").GetString()!;
            string? style=StyleKey(row);
            if(!row.TryGetProperty("stores",out var refs)||refs.GetArrayLength()==0){
                if(style!=null)other.Add(id,style);
                continue;
            }
            var keys=refs.EnumerateArray().Select(n=>stores[n.GetInt32()]).ToArray();
            // Optional eyewear displays are linked from hundreds of unrelated
            // shops. Only list the actual branch inventories as sellers.
            bool eyewear=keys.Any(k=>k is "ea939636" or "4e9b7cd3");
            var locations=keys.SelectMany(k=>directory.GetValueOrDefault(k)??Array.Empty<Branch>()).Distinct()
                .OrderBy(b=>b.Name,StringComparer.OrdinalIgnoreCase).ThenBy(b=>b.Near,StringComparer.OrdinalIgnoreCase).ToArray();
            if(locations.Length==0)continue;
            int? price=row.TryGetProperty("price",out var p)&&p.TryGetInt32(out int cost)?cost:null;
            var offer=new Offer(id,row.GetProperty("label").GetString()!,price,locations,eyewear);
            sale.Add(id,offer);
            if(style!=null&&!styles.TryAdd(style,offer))styles[style]=null;
        }
        if(sale.Count==0)throw new InvalidDataException("No clothing inventories matched this shop directory.");
        foreach(var (id,style) in other)
            if(styles.TryGetValue(style,out var hit)&&hit!=null)sale.Add(id,hit);
        return sale;
    }

    // Call from the UI thread. A single background pass serves both inspectors.
    internal static Task EnsureAsync(CancellationToken token){
        if(Ready)return Task.CompletedTask;
        if(loading is {IsCompleted:false})return loading;
        Error=null;
        return loading=Task.Run(async ()=>{
            try{listings=await Load(token);}
            catch(OperationCanceledException)when(token.IsCancellationRequested){}
            catch(Exception e){Error=e.Message.Split('\n')[0];}
        });
    }
    private static async Task<Dictionary<string,Offer>> Load(CancellationToken token){
        var story=new FileInfo(Path.Combine(WorldCatalog.Game,"pack","story000","story000.rpf"));
        if(!story.Exists)throw new FileNotFoundException("The game folder is missing pack/story000/story000.rpf.");
        var home=Path.Combine(Packs.Root,"work","Stores");
        Directory.CreateDirectory(home);
        var cache=Path.Combine(home,$"shops-{story.Length}-{story.LastWriteTimeUtc.Ticks}.json");
        if(File.Exists(cache)){
            try{return Read(cache);}
            catch(Exception e)when(e is JsonException or InvalidDataException or InvalidOperationException
                or KeyNotFoundException or ArgumentException or IndexOutOfRangeException){Trace.WriteLine(e.Message);}
        }
        string source=Path.Combine(Packs.Root,"work","Models","cache","index");
        if(!File.Exists(WorldCatalog.Six)||!File.Exists(Path.Combine(source,"packs.json")))
            throw new IOException("Complete wardrobe 3D setup to read shop inventories.");
        // The staged model inputs omit story000.rpf. Use the actual install
        // read-only and seed a scratch index so the 3D cache stays untouched.
        var work=Path.Combine(home,"scan-"+Guid.NewGuid().ToString("N"));
        var index=Path.Combine(work,"index");
        Directory.CreateDirectory(index);
        try{
            foreach(string part in new[]{"data","common","packs","material_presets","ped_decorations"}){
                token.ThrowIfCancellationRequested();
                File.Copy(Path.Combine(source,part+".json"),Path.Combine(index,part+".json"));
            }
            var start=new ProcessStartInfo(WorldCatalog.Six){
                WorkingDirectory=Packs.Root,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true
            };
            foreach(var a in new[]{"--game",WorldCatalog.Game,"--work",work,"--quiet","shops","--build","--kind","clothing","--limit","1"})
                start.ArgumentList.Add(a);
            start.Environment["RAYON_NUM_THREADS"]="4";
            using var process=Process.Start(start)??throw new IOException("Unable to start the shop reader.");
            using var cancel=token.Register(()=>{
                try{if(!process.HasExited)process.Kill(true);}
                catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){Trace.WriteLine(e.Message);}
            });
            var output=process.StandardOutput.ReadToEndAsync();
            var errors=process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            await Task.WhenAll(output,errors);
            token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0)throw new IOException("Could not read story inventory. "+(await errors).Trim());
            var file=Path.Combine(index,"shops_v1.json");
            var result=Read(file);
            File.Move(file,cache,true);
            return result;
        }finally{
            try{Directory.Delete(work,true);}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){Trace.WriteLine(e.Message);}
        }
    }
}
