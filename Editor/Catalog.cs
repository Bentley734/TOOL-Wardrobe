using System;
using System.IO;
using System.Text.Json;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Diagnostics;

namespace Atelier;

internal sealed class Companion {
    public string png {get;set;}="";
    public float[][] uv {get;set;}=null!;
    public bool wrap_u {get;set;}
    public bool wrap_v {get;set;}
    public bool inverted {get;set;}
    public float opacity {get;set;}
    private static readonly Dictionary<string,Raster> loaded=new();
    private Raster? alpha;
    public void Read(){
        if(alpha!=null)return;
        if(!Regex.IsMatch(png,"^masks/[0-9a-f]{16}_m0\\.png$"))throw new InvalidDataException("Unknown garment mask.");
        lock(loaded){
            if(!loaded.TryGetValue(png,out alpha)){
                alpha=new Raster(Pixels.Load(Path.Combine(Packs.Root,"work","lookup",png)));
                loaded.Add(png,alpha);
            }
        }
    }
    public float Weight(float u,float v){
        var (x,y)=Decal.Map(uv,u,v);
        if(!float.IsFinite(x)||!float.IsFinite(y))return 1;
        if(wrap_u)x-=MathF.Floor(x);
        if(wrap_v)y-=MathF.Floor(y);
        float a=x<0||y<0||x>1||y>1?0:alpha!.Sample(x*alpha.W,y*alpha.H).W/255;
        return 1-(inverted?a:1-a)*opacity;
    }
}
internal sealed class Decal {
    public Companion? Mask;
    public int layer {get;set;}
    public string decoration {get;set;}="";
    public int record_uv {get;set;}
    public float[][] uv {get;set;}=null!;
    public float[][] zone {get;set;}=null!;
    public float[][] clip {get;set;}=null!;
    public string projection {get;set;}="0000000000000000";
    public float opacity {get;set;}=1;
    public int flags {get;set;}
    public uint[] colours {get;set;}=Array.Empty<uint>();
    public string Key="";
    public bool Direct=>record_uv is 0 or 1; // garment layers use their mesh UVs, even with a projection ID
    internal static (float,float) Map(float[][] a,float x,float y){
            float d=x*a[0][2]+y*a[1][2]+a[2][2];
            return ((x*a[0][0]+y*a[1][0]+a[2][0])/d,(x*a[0][1]+y*a[1][1]+a[2][1])/d);
        }
    // These employee polo layers share a zone with artwork on another
    // panel. Their own transformed rectangle lies outside that zone but
    // projects onto a single visible patch of the corresponding mesh.
    // Keep the final texture, clipping, mask and opacity tests intact.
    public bool Estimated;
    internal static readonly HashSet<(string,string,string)> PoloLayers=new(){
        ("0-1551","a05cfa66","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Back
        ("1-616","e612b296","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Front
        ("1-1732","557786b3","tshirtpolo_mr1_003_regular_oc_tu_short_full"), // Front
        ("2-942","a35e5278","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Back
        ("2-942","a35e5278","tshirtpolo_mr1_005_regular_oc_un_short_full"), // Back
        ("2-1078","220e7a43","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Front
        ("2-1078","326b9e85","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Front
        ("2-1078","b0c697b5","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Front
        ("2-1078","c9844cb4","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Front
        ("3-378","761ba5e4","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Back
        ("3-378","942f5d4f","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Back
        ("3-378","156038a7","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Back
        ("3-378","d175a07c","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Back
        ("3-729","20ecfaa5","tshirtpolo_fr1_001_slim_oc_un_short_full"), // Back
        ("3-966","3cadb309","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Front
        ("3-966","9ab87b2a","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Front
        ("3-966","35fba0e9","tshirtpolo_mr1_005_regular_oc_tu_short_full"), // Front
        ("3-966","dca375f6","tshirtpolo_fr1_006_slim_oc_tu_short_full"), // Front
    };
    public bool Project(float u,float v,out float x,out float y,out float scale) {
        x=y=scale=0;
        if(!Direct||(flags&4096)!=0)return false;
        (u,v)=Map(zone,u,v);
        if(!Estimated&&!(u>=0&&u<=1&&v>=0&&v<=1))return false;
        foreach(var e in clip){
            if(e[1]>1e34f)continue;
            if((u-e[0])*(e[3]-e[1])<(v-e[1])*(e[2]-e[0]))return false;
        }
        float mu=u,mv=v;
        if((flags&1024)!=0)u=Math.Min(u,1-u);
        if((flags&2048)!=0)v=Math.Min(v,1-v);
        (x,y)=Map(uv,u,v);
        if((flags&16)!=0)y-=MathF.Floor(y);
        if(!(x>=0&&y>=0&&x<=1&&y<=1))return false;
        scale=opacity*(Mask?.Weight(mu,mv)??1);
        return scale>0;
    }
}
internal sealed class StyleData{
    public string[] decorations {get;set;}=Array.Empty<string>();
    public string? colour_tag {get;set;}
    public int[][]? preset_colours {get;set;}
}
internal sealed class Look {
    public string source {get;set;}="shop";
    public string? resource {get;set;}
    public string item {get;set;}="";
    public string slot {get;set;}="";
    public string drawable {get;set;}="";
    public string label {get;set;}="";
    public string fit {get;set;}="";
    public StyleData styling {get;set;}=new();
    public Decal[] layers {get;set;}=Array.Empty<Decal>();
    public string Key="";
    public string Shape="",Category="";
    public string BaseFile="";
    public Decal[] All=Array.Empty<Decal>();
    public bool Ready=>layers.All(l=>l.Direct)&&BaseFile!="";
    public string? Partner=>All.Select(d=>d.Key).FirstOrDefault(k=>k!=Key);
    public string Colour=>styling.colour_tag??(styling.preset_colours is {Length:>0} colors&&colors[0].Length>=3?$"#{colors[0][0]:X2}{colors[0][1]:X2}{colors[0][2]:X2}":"default");
    public string Swatch=>styling.preset_colours is {Length:>0} c&&c[0].Length>=3?$"#{c[0][0]:X2}{c[0][1]:X2}{c[0][2]:X2}":"#999999";
    public string Title=>$"{(fit=="male"?"Men’s":fit=="female"?"Women’s":"Unisex")} {Shape}  ·  {Colour}";
    public string SubTitle=>$"{(source=="shop"?"Shop":"Outfit")}  ·  {item}  ·  {string.Join(" ",drawable.Split('_').Where(s=>s is "slim" or "regular" or "loose" or "short" or "long" or "tu" or "un").Select(s=>s=="tu"?"tucked":s=="un"?"untucked":s))}".TrimEnd(' ','·');
    public string Choice=>$"{Title}    /    {item}";
    public string Tags=>$"{label} {drawable} {slot} {fit} {SubTitle} {Colour} {Shape} {item} {Title} {(source=="shop"?"shop":"outfit")}"+(drawable.Contains("tshirt")?" t-shirt tshirt tee ":"")+(slot=="Hats"?" hat ":"")+(source=="shop"?" "+Stores.Tags(item):"");
}
internal static class AuditMode{internal static bool Unfiltered {get;set;}}
internal static class Catalog{
    public static readonly string Dir=Path.Combine(Packs.Root,"work","Models");
    public static readonly HashSet<string> Unclear=new();
    private static readonly (string Prefix,string Name)[] Categories={
        ("tshirt","T-shirts"),("hatcap","Caps"),("hat","Other hats"),("helmet","Helmets"),
        ("shirt","Shirts"),("tanktop","Tank tops"),("hoodie","Hoodies"),("sweatshirt","Sweatshirts"),
        ("jacket","Jackets & coats"),("coat","Jackets & coats"),("gilet","Vests & pads"),("armor","Vests & pads"),
        ("pants","Pants"),("shorts","Shorts"),("dress","Dresses"),("shoes","Footwear"),("boots","Footwear"),
        ("socks","Socks"),("base","Base layers"),("undies","Base layers"),("bodice","Base layers"),
        ("fullbody","One-pieces"),("bodysuit","One-pieces"),("swimsuit","One-pieces"),("costume","One-pieces"),
        ("gloves","Gloves"),("bandana","Bandanas"),("skirt","Skirts"),("apron","Aprons"),
        ("vest","Vests & pads"),("schelmet","Helmets"),("lingerie","Base layers"),
        ("belt","Belts & bags"),("bag","Belts & bags"),("masks","Face coverings"),("wrap","Face coverings"),
        ("goggles","Eyewear"),("specs","Eyewear"),("shades","Eyewear"),("necklace","Jewelry"),
        ("bracelet","Jewelry"),("piercing","Jewelry"),("rings","Jewelry")
    };
    static Dictionary<string,string> meshes=new();
    static readonly Dictionary<string,Look[]> Entries=Load();
    internal static string? MeshPath(string drawable)=>meshes.GetValueOrDefault(drawable);
    public static Look[] Get(string key)=>Entries.TryGetValue(key,out var list)?list:Array.Empty<Look>();
    public static string Kind(string key)=>Groups.GetValueOrDefault(key,"unlinked");
    private static readonly Dictionary<string,string> Groups=LoadGroups();
    static Dictionary<string,string> LoadGroups(){
        string file=Path.Combine(Packs.Root,"work","lookup","placement.json");
        if(!File.Exists(file))return new();
        using var doc=JsonDocument.Parse(File.ReadAllText(file));
        return doc.RootElement.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetProperty("group").GetString()??"unlinked");
    }
    // Classify the mesh, not the print name. A single graphic can be used
    // by a cap, a tee and several other cuts.
    internal static string ShapeKey(string drawable)=>Regex.Replace(drawable,@"^(?:player_story\d+_\d+_|cs_dj_tipdollaz_|cs_[^_]+_|u_m_m_farm_monster_man_)","").Split('_')[0].ToLowerInvariant();
    internal static string GarmentType(string shape) {
        if(shape=="wrapbandana")return "Bandanas";
        if(shape=="tshirtpolo")return "Polos";
        if(shape is "brabikini" or "brasports" or "brastrapless")return "Base layers";
        foreach(var (prefix,title) in Categories)
            if(shape.StartsWith(prefix,StringComparison.Ordinal))return title;
        return "Other accessories";
    }
    internal static string ShapeName(string raw) {
        string s=raw.Split(' ')[0].ToLowerInvariant();
        return s switch{
            "apronbib"=>"bib apron",
            "armorlegfootball"=>"football pads",
            "armortorsolaw"=>"uniform vest",
            "armortorsomotorcross"=>"motocross vest",
            "armortorsoswat"=>"tactical vest",
            "basebottomssports"=>"base shorts",
            "basetopscrew"=>"crew base layer",
            "basetopssports"=>"athletic base layer",
            "beltattachmentfannypack"=>"belt bag",
            "bodicecorset"=>"corset",
            "bodysuitsport"=>"athletic bodysuit",
            "bootslogger"=>"work boots",
            "brabikini"=>"bikini top",
            "braceletdisposable"=>"wristband",
            "brasports"=>"sports bra",
            "brastrapless"=>"strapless top",
            "coatrain"=>"raincoat",
            "costumebondage"=>"costume",
            "dressmini"=>"mini dress",
            "dresstunic"=>"tunic dress",
            "fullbodybodysuit"=>"bodysuit",
            "fullbodyboilersuit"=>"boilersuit",
            "fullbodyoveralls"=>"overalls",
            "fullbodyromper"=>"romper",
            "fullbodyscuba"=>"wetsuit",
            "giletbiker"=>"biker vest",
            "giletcasual"=>"vest",
            "gilethivis"=>"safety vest",
            "glovessports"=>"sports gloves",
            "gloveswork"=>"work gloves",
            "hatcaparmy"=>"military cap",
            "hatboater"=>"boater hat",
            "hatcampaign"=>"campaign hat",
            "hatcowboy"=>"cowboy hat",
            "hatfedora"=>"fedora",
            "hatflatcap"=>"flat cap",
            "hatsun"=>"sun hat",
            "hattophat"=>"top hat",
            "bandanaheadband"=>"bandana headband",
            "bandanapirate"=>"bandana",
            "apronwaist"=>"waist apron",
            "hatbeanie"=>"beanie",
            "hatbucket"=>"bucket hat",
            "hatcapcasual"=>"baseball cap",
            "hatuniform"=>"uniform hat",
            "hatvisor"=>"visor",
            "helmetcycle"=>"cycling helmet",
            "helmetfootball"=>"football helmet",
            "helmetmotor"=>"motorcycle helmet",
            "hoodiepullover"=>"hoodie",
            "hoodiezip"=>"zip hoodie",
            "jacketbaseball"=>"baseball jacket",
            "jacketbiker"=>"biker jacket",
            "jacketbomber"=>"bomber jacket",
            "jacketchore"=>"chore jacket",
            "jacketcoaching"=>"coach jacket",
            "jacketdenim"=>"denim jacket",
            "jacketfield"=>"field jacket",
            "jacketrobe"=>"robe",
            "jackettrack"=>"track jacket",
            "pantsjeans"=>"jeans",
            "pantsleggings"=>"leggings",
            "pantstactical"=>"tactical pants",
            "pantstrack"=>"track pants",
            "pantswork"=>"work pants",
            "patchswatgeneric"=>"uniform patch",
            "shadessquare"=>"square shades",
            "shirtcasual"=>"shirt",
            "shirtcrop"=>"crop shirt",
            "shirtcuban"=>"Cuban shirt",
            "shirtdress"=>"dress shirt",
            "shirtduty"=>"uniform shirt",
            "shirttactical"=>"tactical shirt",
            "shoescanvas"=>"canvas shoes",
            "shoesclogs"=>"clogs",
            "shoescourts"=>"court shoes",
            "shoesflipflops"=>"slides",
            "shoesloafers"=>"loafers",
            "shoessandals"=>"sandals",
            "shoesslippers"=>"slippers",
            "shoessneakers"=>"sneakers",
            "shortsboard"=>"board shorts",
            "shortscargo"=>"cargo shorts",
            "shortshotpants"=>"short shorts",
            "shortsjeans"=>"denim shorts",
            "shortssports"=>"sports shorts",
            "shortsswim"=>"swim shorts",
            "shortstrack"=>"track shorts",
            "sockssports"=>"sports socks",
            "sweatshirtcrewneck"=>"sweatshirt",
            "sweatshirtzipneck"=>"zip sweatshirt",
            "swimsuitsport"=>"swimsuit",
            "tagname"=>"name tag",
            "tanktopcasual"=>"tank",
            "tanktopcropped"=>"crop tank",
            "tanktopsports"=>"sports tank",
            "towelneck"=>"neck towel",
            "tshirtcrewneck"=>"crew tee",
            "tshirtcrop"=>"crop tee",
            "tshirtoffshoulder"=>"off-shoulder tee",
            "tshirtpolo"=>"polo shirt",
            "tshirtraglan"=>"raglan tee",
            "tshirtscoop"=>"scoop tee",
            "tshirtsports"=>"sports tee",
            "tshirtvneck"=>"V-neck tee",
            "undiesboxers"=>"boxers",
            "undiesbriefs"=>"briefs",
            "undiesswimming"=>"swim briefs",
            "wrapbandana"=>"bandana",
            _=>ReadableShape(s)
        };
    }
    private static string ReadableShape(string raw){
        foreach(var (prefix,category) in Categories){
            if(!raw.StartsWith(prefix,StringComparison.Ordinal)||prefix.Length==raw.Length)continue;
            string style=raw.Substring(prefix.Length);
            return prefix switch{
                "boots" or "shoes" or "socks" or "pants" or "shorts" or "gloves"=>style+" "+prefix,
                "shades"=>style+" sunglasses","specs"=>style+" glasses","masks"=>style+" mask",
                "hatcap"=>style+" cap","fullbody"=>style,"base"=>style+" base layer",
                "rings"=>style+" ring","bag"=>style.Replace("strap","")+" bag",_=>style+" "+prefix
            };
        }
        return raw;
    }
    static Dictionary<string,Look[]> Load(){
        string file=Path.Combine(Dir,"catalog.json");
        var export=Path.Combine(Dir,"geometries","models","packs");
        if(!File.Exists(file)||!Directory.Exists(export))return new();
        var all=JsonSerializer.Deserialize<Dictionary<string,Look[]>>(File.ReadAllText(file))!;
        foreach(var json in new[]{"all-ped-links","staff-looks"}){
            string links=Path.Combine(Packs.Root,"work","lookup",json+".json");
            if(!File.Exists(links))continue;
            foreach(var entry in JsonSerializer.Deserialize<Dictionary<string,Look[]>>(File.ReadAllText(links))!){
                if(!all.ContainsKey(entry.Key))all[entry.Key]=Array.Empty<Look>();
                all[entry.Key]=all[entry.Key].Concat(entry.Value).DistinctBy(q=>(q.item,q.drawable)).ToArray();
            }
        }
        meshes=Directory.EnumerateDirectories(export).Where(d=>File.Exists(Path.Combine(d,"model.glb")))
            .GroupBy(d=>Regex.Replace(Path.GetFileName(d),"_[0-9a-fA-F]{8,16}$",""))
            .ToDictionary(g=>g.Key,g=>g.Select(s=>Path.Combine(s,"model.glb")).OrderByDescending(p=>new FileInfo(p).Length).ThenBy(s=>s).First());
        var maskPath=Path.Combine(Packs.Root,"work","lookup","masks.json");
        var masks=JsonSerializer.Deserialize<Dictionary<string,Companion>>(File.ReadAllText(maskPath))!;
        foreach(var pair in all)foreach(var l in pair.Value){
            l.Key=pair.Key;
            var meshType=ShapeKey(l.drawable);
            l.Category=GarmentType(meshType);
            l.Shape=ShapeName(meshType)+(l.drawable.Contains("_ws01_")?" (backwards)":"");
            l.BaseFile=meshes.GetValueOrDefault(l.drawable,"");
            foreach(var layer in l.layers){
                layer.Key=l.Key;
                layer.Mask=masks.GetValueOrDefault(layer.decoration+":"+layer.layer);
                layer.Estimated=layer.record_uv==1&&layer.Mask==null&&Decal.PoloLayers.Contains((l.Key,layer.decoration,l.drawable));
            }
        }
        if(!AuditMode.Unfiltered){
            var verified=File.ReadLines(Path.Combine(Packs.Root,"work","lookup","placement-audit.tsv"))
                .Select(s=>s.Split('\t')).Where(a=>a.Length==5&&int.Parse(a[3])>0)
                .Select(a=>(a[0],a[1],a[2])).ToHashSet();
            foreach(var k in all.Keys.ToArray()){
                var known=all[k];
                all[k]=known.Where(l=>verified.Contains((k,l.item,l.drawable))).ToArray();
                if(known.Length>0&&all[k].Length==0)Unclear.Add(k);
            }
        }
        foreach(var group in all.Values.SelectMany(arr=>arr).GroupBy(l=>(l.item,l.drawable))){
            var order=group.First().styling.decorations;
            var sorted=group.SelectMany(q=>q.layers).OrderBy(d=>Array.IndexOf(order,d.decoration)).ThenBy(d=>d.layer).ToArray();
            foreach(var l in group)l.All=sorted;
        }
        var pins=new[]{"0a6cb888","6e1c4d17","afb23555","9475d550"};
        return all.ToDictionary(p=>p.Key,p=>p.Value.Where(l=>l.Ready)
            .OrderBy(l=>pins.Contains(l.item)?0:1).ThenBy(l=>l.source!="shop").ThenBy(l=>l.fit!="male").ThenBy(l=>l.slot!="Tops")
            .ThenBy(l=>l.Title).ThenBy(l=>l.item).ToArray());
    }
    public static string? Styled(Look look) {
        if(!Regex.IsMatch(look.item,"^[a-f0-9]{8}$"))return null;
        string folder=Path.Combine(Dir,look.item,"models","packs");
        return Directory.Exists(folder)?Directory.EnumerateDirectories(folder)
            .Where(f=>Path.GetFileName(f).StartsWith(look.drawable+"_")).Select(f=>Path.Combine(f,"model.glb"))
            .Where(File.Exists).OrderByDescending(p=>new FileInfo(p).Length).FirstOrDefault():null;
    }
    public static async Task LoadFabric(Look look){
        if(!Regex.IsMatch(look.item,"^[a-f0-9]{8}$"))throw new InvalidDataException("Invalid garment ID.");
        if(look.source!="shop")throw new InvalidDataException("Shop fabric unavailable for character outfits.");
        if(Styled(look)!=null)return;
        var output=Path.Combine(Dir,"pending-"+Guid.NewGuid().ToString("N"));
        var info=new ProcessStartInfo(Path.Combine(Packs.Root,"tools","sixng","sixng.exe")){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Dir
        };
        foreach(var arg in new[]{"extract","packs","--game",Path.Combine(Dir,"input"),"--work",Path.Combine(Dir,"cache"),"--shop-item",look.item,"--out",output,"--quiet","--lod","0"})info.ArgumentList.Add(arg);
        info.Environment["RAYON_NUM_THREADS"]="6";
        using var process=Process.Start(info)??throw new IOException("Could not start the garment reader.");
        var err=process.StandardError.ReadToEndAsync();var result=process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();await Task.WhenAll(err,result);
        if(process.ExitCode!=0||!Directory.Exists(Path.Combine(output,"models","packs")))throw new IOException("Fabric unavailable. The fitted mesh will remain visible.");
        Directory.Move(output,Path.Combine(Dir,look.item));
    }
}
