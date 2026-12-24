using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IOPath=System.IO.Path;

namespace Atelier;

internal sealed record WorldPack(string Group,string Name,string Path){
    internal static readonly Dictionary<string,string> Categories=new(){
        ["props"]="Props",["maps"]="Maps",["interiors"]="Interiors",["ui"]="Interface",
        ["graphics"]="Graphics",["vehicles"]="Vehicles",["peds"]="Characters",
        ["terrain"]="Terrain",["vfx"]="Effects",["lighting"]="Lighting",
        ["weapons"]="Equipment graphics"
    };
    // One exact allowlist for discovery and installs. Keep the original IDs for
    // base stores. Several expansions reuse those filenames and texture IDs.
    private static readonly Dictionary<(string Group,string Name),string> Stores=StorePaths();
    private static Dictionary<(string,string),string> StorePaths(){
        var paths=new Dictionary<(string,string),string>();
        void Add(string group,string stem,string? scope=null){
            string file=stem+".ttpf";
            string name=scope==null?file:scope+"__"+file;
            string root=scope==null?"":IOPath.Combine("pack",scope);
            string folder=stem=="textures_loose"?"":group;
            paths.Add((group,name),IOPath.Combine(root,"data","ttdb",folder,file));
        }
        void Series(string group,string stem,int last){
            for(int i=0;i<=last;i++)Add(group,$"{stem}_{i}_{last}");
        }
        Add("props","octa_imposters");Series("props","ttdb_props",3);
        Series("maps","ttdb_maps",7);Series("interiors","ttdb_interiors",3);
        Add("ui","platform");Add("ui","ttdb_ui");Add("graphics","ttdb_graphics");
        Add("vehicles","ttdb_vehicles");Series("vehicles","ttdb_vehicles_loose",1);
        Add("peds","peds_loose");Series("peds","ttdb_peds",3);
        Series("terrain","ttdb_terrain",7);Series("terrain","ttdb_terrain_image_based",1);
        Add("vfx","ttdb_vfx");Add("lighting","lighting");
        Add("weapons","ttdb_weapons");Add("weapons","weapon_liveries");
        Add("graphics","textures_loose","core_restofworld");
        foreach(var group in new[]{"peds","props","ui","vfx"})Add(group,"ttdb_"+group,"core_restofworld");
        Add("ui","ttdb_ui","core_restofworld001");
        foreach(var scope in new[]{"shared_minigame000","story000"}){
            Add("maps","ttdb_maps",scope);
            Add("terrain","ttdb_terrain_image_based",scope);
        }
        Add("vfx","ttdb_vfx","story000");
        return paths;
    }
    internal static string Resolve(string group,string name){
        if(!Stores.TryGetValue((group,name),out var relative))
            throw new InvalidDataException("Unrecognized world texture pack.");
        return IOPath.GetFullPath(IOPath.Combine(Packs.Live,"..","..","..",relative));
    }
    internal static List<WorldPack> Discover(){
        // A link anywhere under pack/<scope>/data/ttdb could redirect a
        // trusted filename outside the selected installation.
        static bool Regular(DirectoryInfo? dir)=>dir==null||
            Regular(dir.Parent)&&dir.Exists&&!dir.Attributes.HasFlag(FileAttributes.ReparsePoint);
        var result=new List<WorldPack>();
        foreach(var (group,name) in Stores.Keys){
            var file=new FileInfo(Resolve(group,name));
            if(Regular(file.Directory)&&file.Exists&&!file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                result.Add(new WorldPack(group,name,file.FullName));
        }
        return result;
    }
    internal string Short=>Name.Replace("ttdb_","").Replace(".ttpf","").Replace("__"," · ").Replace('_',' ');
}

internal sealed partial record WorldTexture(WorldPack Pack,int Id,int W,int H,int Dx,int Mips,string Sheet="") {
    internal string Key {get;}=Pack.Name+"#"+Id;
    internal string Code=>Pack.Short+"  ·  #"+Id;
    internal string? Tag {get;}=Sheet.Length==0?WorldLabels.Find(Pack.Name,Id,W,H)??WorldPlates.Find(Pack.Name,Id,W,H):null;
    internal int Top=>Tag==null?0:WorldLabels.TopInset(Pack.Name,Id,W,H);
    internal string Name=>Business!=null?$"{Business} · {BusinessTitle}":Tag??ObjectTitle??CategoriesLabel+" #"+Id;
    internal string CategoriesLabel=>WorldPack.Categories[Pack.Group];
    internal string Format=>Sheet.Length==0?EncodingName:EncodingName+" · "+Sheet;
    internal string EncodingName=>Dx switch{
        10=>"RGBA16F",11=>"RGBA16",28=>"RGBA8",29=>"RGBA8 sRGB",54=>"R16F · Height",
        61=>"R8",65=>"A8",71 or 72=>"BC1",74=>"BC2",77 or 78=>"BC3",80=>"BC4",83=>"BC5",
        87 or 91=>"BGRA8",95=>"BC6H · HDR",96=>"BC6H · Signed HDR",98 or 99=>"BC7",_=>"DX"+Dx
    };
    internal string Size=>$"{W} × {H}";
    internal string File=>Path.GetFileNameWithoutExtension(Pack.Name)+"-"+Id;
    internal string Search=>$"{BusinessSearch} {FoodTerms} {Tag} {Id} {Pack.Name} {Code} {File} {W}x{H} {Format} {CategoriesLabel} {(IsPlate?"licence license plates plate tags registration number plates vehicle car numberplate":Ad?"ads advert":"")}";
}

internal sealed class WorldDraft {
    internal BitmapSource? Source;
    internal string File="";
    internal int Mode;
    internal bool KeepTop;
    internal double Scale=100,X,Y;
    internal bool Restore=>Source==null;
}

internal sealed class WorldLibrary {
    internal readonly List<WorldPack> PacksFound=new();
    internal readonly List<WorldTexture> Textures=new();
    internal readonly List<string> Skipped=new();
    internal readonly Dictionary<WorldPack,(int Listed,int Total)> Coverage=new();
    internal readonly HashSet<string> Changed=new();
    internal string? Last;
    private readonly Dictionary<string,BitmapSource> thumbs=new();
    private readonly Queue<string> recent=new();

    // Each invocation owns its temporary files. Nothing decoded is written beside game data.
    internal sealed class Temp : IDisposable {
        internal readonly string Dir=Directory.CreateDirectory(Path.Combine(Packs.Editor,"Preview","World",Guid.NewGuid().ToString("N"))).FullName;
        internal string File(string name)=>Path.Combine(Dir,name);
        public void Dispose(){
            try{
                foreach(var path in Directory.EnumerateFiles(Dir))System.IO.File.Delete(path);
                Directory.Delete(Dir);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    internal void Index(Action<string> progress,CancellationToken stop){
        PacksFound.AddRange(WorldPack.Discover());
        using var tmp=new Temp();
        int seq=0;
        foreach(var pack in PacksFound){
            stop.ThrowIfCancellationRequested();
            progress($"Reading texture lists   ·   {++seq} of {PacksFound.Count}");
            try{
                var list=tmp.File(seq+".tsv");
                Packs.Run("world-list",pack.Path,list,"--totals");
                using var lines=System.IO.File.OpenText(list);
                var header=lines.ReadLine()?.Split('\t');
                if(header==null||header.Length!=2||header[0]!="records"||!int.TryParse(header[1],out var total)||total<0)
                    throw new InvalidDataException("Invalid texture count");
                var set=new List<WorldTexture>();
                while(lines.ReadLine() is string line){
                    var f=line.Split('\t');
                    if(f.Length is not (5 or 6))throw new InvalidDataException("Invalid texture list");
                    set.Add(new WorldTexture(pack,int.Parse(f[0]),int.Parse(f[1]),int.Parse(f[2]),int.Parse(f[3]),int.Parse(f[4]),
                        f.Length==6?f[5]:""));
                }
                if(set.Count>total||set.Any(t=>t.Id<0||t.Id>=total)||set.Select(t=>t.Id).Distinct().Count()!=set.Count)
                    throw new InvalidDataException("Invalid or duplicate texture record");
                Coverage.Add(pack,(set.Count,total));
                Textures.AddRange(set);
            }catch(Exception e)when(e is IOException or InvalidDataException or FormatException or OverflowException){
                Skipped.Add(pack.Name);
            }
        }
        progress("Matching texture names and models…");
        WorldCatalog.Link(Textures,stop);
        WorldBusiness.Index(Textures,stop); foreach(var item in Textures){stop.ThrowIfCancellationRequested();FoodIndex.Label(item);}
        RefreshHistory();
    }
    internal void RefreshHistory(){
        Changed.Clear();
        foreach(var pack in PacksFound)
            foreach(var id in WorldInstall.Changed(pack))Changed.Add(pack.Name+"#"+id);
        Last=WorldInstall.UndoLabel();
    }
    internal void Thumbnails(WorldTexture[] items,CancellationToken stop,Action<WorldTexture,BitmapSource> show){
        // One reader per visible page. Keep a small in-memory cache of original thumbnails.
        using var tmp=new Temp();
        foreach(var group in items.GroupBy(t=>t.Pack)){
            stop.ThrowIfCancellationRequested();
            var wanted=new List<WorldTexture>();
            foreach(var t in group){
                if(thumbs.TryGetValue(t.Key,out var im))show(t,im);
                else wanted.Add(t);
            }
            if(wanted.Count==0)continue;
            string folder=tmp.File(group.Key.Name);
            Directory.CreateDirectory(folder);
            try{
                Packs.Run("world-thumbs",WorldInstall.Source(group.Key),folder,string.Join(",",wanted.Select(t=>t.Id)));
                foreach(var t in wanted){
                    stop.ThrowIfCancellationRequested();
                    var file=Path.Combine(folder,t.Id+".png");
                    if(!System.IO.File.Exists(file))continue;
                    var im=Pixels.Load(file,180);
                    if(thumbs.TryAdd(t.Key,im))recent.Enqueue(t.Key);
                    while(recent.Count>320)thumbs.Remove(recent.Dequeue());
                    show(t,im);
                }
            }finally{
                foreach(string file in Directory.EnumerateFiles(folder))System.IO.File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
    internal static BitmapSource Read(WorldTexture t,bool original){
        using var tmp=new Temp();
        var path=tmp.File("texture.png");
        Packs.Run("world-read",original?WorldInstall.Source(t.Pack):t.Pack.Path,path,t.Id.ToString());
        var result=Pixels.Load(path);
        if(result.PixelWidth!=t.W||result.PixelHeight!=t.H)throw new InvalidDataException("The texture dimensions changed. Reopen ViceLine Studio.");
        return result;
    }
    internal static BitmapSource Layout(WorldTexture t,WorldDraft draft,BitmapSource installed){
        var source=draft.Source!;
        int top=draft.KeepTop?t.Top:0;
        bool opaque=t.Dx is 95 or 96;
        if(!opaque&&top==0&&draft.Mode!=3&&source.PixelWidth==t.W&&source.PixelHeight==t.H&&draft.Scale==100)
            return source;
        double w=t.W,h=t.H-top;
        double ratioX=w/source.PixelWidth,ratioY=h/source.PixelHeight;
        double scale=draft.Mode==0?Math.Max(ratioX,ratioY):Math.Min(ratioX,ratioY);
        double dw=(draft.Mode==2?w:source.PixelWidth*scale)*draft.Scale/100;
        double dh=(draft.Mode==2?h:source.PixelHeight*scale)*draft.Scale/100;
        static double Offset(double available,double pan)=>Math.Round((available+Math.Abs(available)*pan/100)/2);
        var visual=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
        using(var dc=visual.RenderOpen()){
            if(draft.Mode==3)dc.DrawImage(installed,new Rect(0,0,w,t.H));
            else if(opaque)dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,w,t.H));
            else if(top>0)dc.DrawImage(new CroppedBitmap(installed,new Int32Rect(0,0,t.W,top)),new Rect(0,0,w,top));
            dc.PushClip(new RectangleGeometry(new Rect(0,top,w,h)));
            dc.DrawImage(source,new Rect(Offset(w-dw,draft.X),top+Offset(h-dh,draft.Y),Math.Max(1,Math.Round(dw)),Math.Max(1,Math.Round(dh))));
            dc.Pop();
        }
        var result=new RenderTargetBitmap(t.W,t.H,96,96,PixelFormats.Pbgra32);
        result.Render(visual);result.Freeze();return result;
    }
}

