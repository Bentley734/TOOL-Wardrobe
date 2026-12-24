using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace Atelier;

internal sealed record WorldLink(string Hash,string Model,string Asset,string Slot,string? Path){
    internal string Caption=>Model.Length>0?Model.Replace('_',' '):Asset;
}
internal sealed partial record WorldTexture {
    internal bool IsPlate=>Tag?.StartsWith("License plate",StringComparison.Ordinal)==true;
    internal bool Ad=>Tag!=null&&!IsPlate;
    internal List<WorldLink>? Links;
    internal string? ObjectTitle;
    internal string? Words;
    internal string? Topic;
    internal bool HasModel=>Links?.Count>0;
    internal bool Matches(string[] words){
        if(words.Length==0)return true;
        string search=Search;
        foreach(var word in words){
            if(word.StartsWith('#')){
                if(!int.TryParse(word.AsSpan(1),out int id)||Id!=id)return false;
            }else if(!search.Contains(word,StringComparison.OrdinalIgnoreCase)
                &&Words?.Contains(word,StringComparison.OrdinalIgnoreCase)!=true)return false;
        }
        return true;
    }
}

internal static class WorldCatalog {
    internal static readonly string Home=Path.Combine(Packs.Root,"work","WorldModels");
    internal static readonly string Game=Path.GetFullPath(Path.Combine(Packs.Live,"..","..",".."));
    internal static readonly string Cache=Path.Combine(Packs.Root,"work","objectindex","cache");
    internal static readonly string Six=Path.Combine(Packs.Root,"tools","sixng","sixng.exe");
    private static readonly Regex Resource=new(@"^(levels|packs)\.rpf@[a-f0-9]{1,14}$",RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly Regex Key=new(@"^[a-f0-9]{16}$",RegexOptions.CultureInvariant|RegexOptions.Compiled);
    private static readonly Regex Prefix=new(@"^(?:(?:[a-z]{1,3}\d{0,2}|prop|main|vfx|v|cs|pr|veh|int|\d+)_)+",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    private static readonly Regex Suffix=new(@"(?:_(?:[lhms]lod|lod\d*|hi|med|low|mesh|full|\d+[a-z]?))+$",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    private static readonly Regex ColorSlot=new(@"^(?:diffusetex[123]?|emissiveanimatedtexture|emissivetex|dirtdiffusetex|albedotex|decaltex|plate|basetex|diffusesampler|colortex)$",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    internal static bool Color(string slot)=>ColorSlot.IsMatch(slot);
    internal static readonly (string Key,string Name,Regex Test)[] Groups={
        ("cars","Car graphics",Match("livery|liveries|racing|raceteam|sponsor|vehicled[e]cal|carsticker|sticker|vinyl")),
        ("road","Road signs",Match("roadsign|streetsign|freeway|highway|traffic|stop_sign|stopsign|sign_road|sign_route|sign_parking|sign_exit|sign_advexit|sign_street|speedlimit|road_sign|street_sign|roadmark|parking_sign")),
        ("signs","Other signs",Match("signs|sign|signage|neon|billboard|banner|placard|poster|mural|advert|advertisement")),
        ("shops","Shops & stores",Match("shopfront|storefront|shop|store|market|pharma|laundr|grocery|supermarket|kiosk|salon|pawn|shopping|clothing|mall")),
        ("food","Food & drink",Match("burger|pizza|soda|cola|beer|liquor|coffee|diner|cafe|drink|food|whiskey|taco|vodka|snack|chicken|donut|bakery|restaurant|sandwich|wine|menu|vending|bottle")),
        ("screens","Screens & TVs",Match("screen|monitor|billboard_digital|television|display|laptop|computer|tv|phone|screenplay|monitorwall")),
        ("transit","Public transit",Match("busstop|bus_stop|metro|train|railway|railcar|tram|transit|bus|airport|subway")),
        ("decor","Furniture",Match("sofa|desk|chair|armchair|couch|bench|table|cabinet|bookcase|stool|cushion|pillow|shelves|dresser|wardrobe|shelf|recliner")),
        ("flora","Plants & trees",Match("plant|palm|flower|bush|tree|grass|pine|oak|fern|shrub|ivy|cactus|mangrove|leaves|hedge"))
    };
    private static Regex Match(string terms)=>new(@"(?:^|[ _])(?:"+terms+@")(?:\d*[a-z]?)(?:[ _]|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);
    internal static string Clean(string name){
        var shortName=Suffix.Replace(Prefix.Replace(name,""),"").Replace('_',' ').Trim();
        if(shortName.Length<4)shortName=name.Replace('_',' ').Trim();
        if(shortName.Length==0)return "";
        return char.ToUpperInvariant(shortName[0])+shortName[1..];
    }
    // Revalidate the per-pack key before accepting a link from a previous index.
    // Never deduce the model from a shared resolution, title or record number.
    private static ulong[] Hashes(WorldPack pack){
        using var stream=File.OpenRead(pack.Path);
        using var reader=new BinaryReader(stream);
        stream.Position=16;
        long offset=(reader.ReadUInt32()&0x3ffffffL)*256;
        if(offset+16>=stream.Length)return Array.Empty<ulong>();
        stream.Position=offset+8;
        int count=reader.ReadInt32();
        if(count<1||count>1000000||offset+16+24L*count>stream.Length)return Array.Empty<ulong>();
        stream.Position=offset+16+16L*count;
        var keys=new ulong[count];
        for(int i=0;i<count;i++)keys[i]=reader.ReadUInt64();
        return keys;
    }
    internal static string Local(string relative){
        var path=Path.GetFullPath(relative,Home);
        if(!path.StartsWith(Home+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||relative.Contains(':')||Path.IsPathRooted(relative))
            throw new InvalidDataException("Invalid model path");
        for(var d=Path.GetDirectoryName(path);d!=null&&d.Length>=Home.Length;d=Path.GetDirectoryName(d)){
            if(Directory.Exists(d)&&File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked model directories are unsupported.");
        }
        if(File.Exists(path)&&File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked models are unsupported.");
        return path;
    }
    internal static void Link(List<WorldTexture> textures,CancellationToken stop){
        if(!File.Exists(Six)||!Directory.Exists(Home))return;
        // A slice sheet has no single 2D surface to bind to a model.
        var lookup=textures.Where(t=>t.Sheet.Length==0).GroupBy(t=>t.Pack)
            .ToDictionary(g=>g.Key.Name,g=>(Textures:g.ToDictionary(t=>t.Id),Keys:Hashes(g.Key)));
        foreach(var file in new[]{"ads.tsv","world.tsv"}){
            string path=Local(file);
            if(!File.Exists(path))continue;
            foreach(var line in File.ReadLines(path)){
                stop.ThrowIfCancellationRequested();
                var f=line.Split('\t');
                if(f.Length<8||!lookup.TryGetValue(f[0],out var pack)||!int.TryParse(f[1],out var id)||!pack.Textures.TryGetValue(id,out var t)||
                   id>=pack.Keys.Length||!Key.IsMatch(f[2])||!Resource.IsMatch(f[4])||pack.Keys[id].ToString("x16")!=f[2])continue;
                var name=f[3].Length is >0 and <145?f[3]:"";
                if(name.StartsWith("unnamed_")||name=="-")name="";
                if(name!=""&&t.Words?.Contains(name,StringComparison.OrdinalIgnoreCase)!=true){
                    t.Words=(t.Words+" "+name).TrimStart();
                    if(t.ObjectTitle==null)t.ObjectTitle=Clean(name);
                }
                if(!Color(f[5])&&f[5]!="")continue;
                if(file=="world.tsv"&&t.Ad&&t.Links?.Any(l=>l.Path!=null)==true)continue;
                if(t.IsPlate)continue;
                if(t.Links?.Count>=8||t.Links?.Any(l=>l.Asset==f[4])==true)continue;
                string? glb=f.Length>8&&f[8]!=""?f[8]:null;
                (t.Links??=new()).Add(new WorldLink(f[2],name,f[4],f[5],glb));
            }
        }
        foreach(var t in textures){
            if(t.IsPlate){
                // Dynamic vehicle materials choose the background at runtime.
                // Use the real standard high-detail mesh, not a static prop.
                var variants=new[]{("11865ef010","Standard",""),("11865f7010","Light","light_"),("11865fc010","Medium","med_"),("11865f2010","Heavy","hvy_")};
                foreach(var (id,display,model) in variants){
                    string file=$"plates/models/levels/veh_plate_1_{model}hi_{id}/model.glb";
                    if(File.Exists(Local(file))||File.Exists(Path.Combine(Cache,"index","levels.json")))
                        (t.Links??=new()).Add(new WorldLink("","Vehicle plate · "+display,"levels.rpf@"+id,"plate",file));
                }
                t.Words=WorldPlates.Preset(t.Pack.Name,t.Id);
                continue;
            }
            if(t.Words==null)continue;
            if(t.Tag==null){
                foreach(var g in Groups)
                    if(g.Test.IsMatch(t.Words)){t.Topic=g.Key;break;}
            }
        }
    }
}
