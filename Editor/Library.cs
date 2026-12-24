using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Atelier;

internal sealed class Snapshot {
    public string[] Hashes {get;set;} = Array.Empty<string>();
    public Dictionary<string,string> Changes {get;set;} = new();
    public string Last {get;set;} = "";
}

internal static class Packs {
    public static readonly string Editor = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,".."));
    public static readonly string Root=Path.GetFullPath(Path.Combine(Editor,".."));
    public static readonly string Live=Path.GetFullPath(Path.Combine(Root,"..","data","ttdb","peds"));
    public static string Tool(string file)=>Path.Combine(Root,"Two-Marks",file);
    public static string Name(int n)=>$"decorations_{n}_3.ttpf";
    static string Active=>Path.Combine(Editor,"installed.json");
    static string History(string id){
        if(!Regex.IsMatch(id,@"\A[a-f0-9]{32}\z"))throw new InvalidDataException("Invalid backup ID.");
        return Path.Combine(Editor,"History",id);
    }
    public static string Saved(string id,string key) {
        if(!Regex.IsMatch(key,@"\A[0-3]-[0-9]+\z")) throw new InvalidDataException("Invalid record.");
        return Path.Combine(History(id),key+".png");
    }
    public static string Thumb(string key,bool stock)=>Path.Combine(Editor,"Atlas",stock?"stock":"current",key+".png");
    public static string[] Manifest(string path){
        var pairs=File.ReadLines(path).Skip(1).Select(x=>x.Replace("\"","").Split(',')).ToDictionary(x=>x[0],x=>x[2]);
        return Enumerable.Range(0,4).Select(n=>pairs[Name(n)]).ToArray();
    }
    static string[] Baseline=>Manifest(Tool("hashes.csv"));
    static Snapshot Read(string path)=>JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path))??throw new InvalidDataException("Invalid installation record.");
    public static Snapshot Current()=>File.Exists(Active)?Read(Active):new Snapshot{Hashes=Baseline};
    static void Normal(string file) {
        if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked paths are unsupported. "+file);
    }
    static string Hash(string file){
        Normal(file);
        using var data=File.OpenRead(file);
        using var sha=SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(data));
    }
    static void Require(string path,string hash) {
        if(Hash(path)!=hash) throw new InvalidDataException("Unexpected file version. Check the installation and backups before continuing.\n"+path);
    }
    static void Closed(){
        foreach(var name in new[]{"vodka","game_scarlett_master"})
            if(Process.GetProcessesByName(name).Length>0)throw new IOException("Close VODKA and GTA VI before installing changes. You can keep previewing your edits.");
    }
    public static void Verify(Snapshot state){
        foreach(string p in new[]{Editor,Root,Live,Path.GetDirectoryName(Live)!,Path.GetDirectoryName(Path.GetDirectoryName(Live)!)!})Normal(p);
        for(int n=0;n<4;n++) Require(Path.Combine(Live,Name(n)),state.Hashes[n]);
    }
    public static void Run(params string[] args) {
        var local=Path.Combine(AppContext.BaseDirectory,"wardrobe.exe");
        var info=new ProcessStartInfo(File.Exists(local)?local:Path.Combine(Editor,"wardrobe.exe")) {
            WorkingDirectory=Root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true
        };
        foreach(var a in args)info.ArgumentList.Add(a);
        using var process=Process.Start(info)??throw new IOException("The texture reader could not start.");
        var err=process.StandardError.ReadToEndAsync();
        var output=process.StandardOutput.ReadToEndAsync();
        process.WaitForExit();
        if(process.ExitCode!=0)throw new InvalidDataException(("Texture verification failed.\n"+err.Result+"\n"+output.Result).Trim());
    }

    // Keep an immutable copy of the last transaction's inputs. Output packs
    // become the live ones only after the encoder has reopened and read them.
    public static Snapshot Commit(Snapshot old,Dictionary<string,string> edits,bool undo,bool reset,Action<string> report,IReadOnlySet<string>? expanded=null){
        using var gate=new Mutex(false,@"Local\TOOL-Wardrobe-Collection");
        try{if(!gate.WaitOne(0))throw new IOException("A wardrobe switch is already running.");}
        catch(AbandonedMutexException){}
        try{
            Closed();
            var current=Current();
            if(!old.Hashes.SequenceEqual(current.Hashes)||current.Last!=old.Last)throw new IOException("Reopen ViceLine Studio to read the new installation.");
            report("Checking all four game packs…");
            Verify(old);
            string id=Guid.NewGuid().ToString("N"),dir=History(id);
            string stage=Path.Combine(dir,"replacement"),backup=Path.Combine(dir,"backup");
            Directory.CreateDirectory(stage);Directory.CreateDirectory(backup);
            Normal(Path.GetDirectoryName(dir)!);Normal(dir);
            var basis=Baseline;
            var stock=Manifest(Path.Combine(Root,"Collection","baseline.csv"));
            var next=undo?Read(Path.Combine(History(old.Last),"before.json")):
                new Snapshot{Hashes=(string[])old.Hashes.Clone(),Last=id,Changes=reset?new():new(old.Changes)};
            var touched=undo?Enumerable.Range(0,4).Where(n=>next.Hashes[n]!=old.Hashes[n]).ToArray():
                reset?Enumerable.Range(0,4).Where(n=>basis[n]!=old.Hashes[n]||old.Changes.Keys.Any(k=>k.StartsWith(n+"-"))).ToArray():
                edits.Keys.Select(k=>int.Parse(k.Split('-')[0])).Distinct().OrderBy(n=>n).ToArray();
            if(touched.Length==0){
                if(!undo&&!reset)throw new InvalidOperationException("No changed packs.");
                var markerOnly=Path.Combine(dir,"state.json");
                File.WriteAllText(markerOnly,JsonSerializer.Serialize(next));
                File.Move(markerOnly,Active,true);
                return next;
            }
            long bytes=touched.Sum(n=>new FileInfo(Path.Combine(Live,Name(n))).Length);
            if(new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace<bytes+300_000_000)throw new IOException("Free up space on the game drive for a verified replacement.");
            File.WriteAllText(Path.Combine(dir,"before.json"),JsonSerializer.Serialize(old));
            foreach(var n in touched){
                string name=Name(n),dest=Path.Combine(stage,name);
                if(undo||reset){
                    var from=undo?Path.Combine(History(old.Last),"backup",name):Path.Combine(Editor,"baseline",name);
                    if(reset)next.Hashes[n]=basis[n];
                    Require(from,next.Hashes[n]);File.Copy(from,dest);
                }else{
                    Require(Path.Combine(Editor,"baseline",name),basis[n]);
                    Require(Path.Combine(Root,n<2?"Collection/original":"original",name),stock[n]);
                }
            }
            if(!undo&&!reset){
                report("Building and decoding replacement prints…");
                var lines=new List<string>();
                foreach(var (key,value) in edits){
                    string action=value;
                    if(value=="TOOL")next.Changes.Remove(key);
                    else if(value is "STOCK" or "HIDE")next.Changes[key]=value;
                    else{
                        File.Copy(value,Saved(id,key));
                        action=(expanded?.Contains(key)==true?"FULL ":"")+key+".png";
                        next.Changes[key]=id;
                    }
                    lines.Add(key.Replace('-',' ')+" "+action);
                }
                File.WriteAllLines(Path.Combine(dir,"edits.txt"),lines);
                Run("editor-build",dir);
                foreach(int n in touched)next.Hashes[n]=Hash(Path.Combine(stage,Name(n)));
            }
            foreach(int n in touched)Require(Path.Combine(stage,Name(n)),next.Hashes[n]);
            File.WriteAllText(Path.Combine(dir,"after.json"),JsonSerializer.Serialize(next));
            var marker=Path.Combine(dir,"install.json");
            File.Copy(Path.Combine(dir,"after.json"),marker);
            var done=new Stack<int>();
            report("Backing up and verifying the installed packs…");
            try{
                foreach(int n in touched){
                    string name=Name(n),live=Path.Combine(Live,name),save=Path.Combine(backup,name);
                    Require(live,old.Hashes[n]); Closed();
                    File.Replace(Path.Combine(stage,name),live,save);
                    done.Push(n);
                    Require(save,old.Hashes[n]);Require(live,next.Hashes[n]);
                }
                File.Move(marker,Active,true);
            }catch(Exception error){
                var issues=new List<string>();
                foreach(int n in done){
                    try{
                        string name=Name(n),live=Path.Combine(Live,name),save=Path.Combine(backup,name);
                        Require(save,old.Hashes[n]);Require(live,next.Hashes[n]);Closed();
                        File.Replace(save,live,Path.Combine(stage,name));
                        Require(live,old.Hashes[n]);
                    }catch(Exception ex){issues.Add(ex.Message);}
                }
                if(issues.Count!=0)throw new IOException("Restore needs attention. Keep these backups:\n"+dir+"\n"+string.Join("\n",issues),error);
                throw;
            }
            return next;
        }finally{gate.ReleaseMutex();}
    }
}

internal sealed class Print : System.ComponentModel.INotifyPropertyChanged {
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public void Refresh(){
        foreach(var field in new[]{nameof(Info),nameof(Matte),nameof(Line),nameof(Thumbnail)})
            PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs(field));
    }
    public int N,K,W,H,BW,BH,Art,X,Y,Dx;
    // Supplemental entries are complete game pages, including any mask
    // channels and padding. They never use a print rectangle or 3D placement.
    public bool RawPage {get;private set;}
    public string Format=>Dx switch{71 or 72=>"BC1",77 or 78=>"BC3",83=>"BC5",98 or 99=>"BC7",_=>"DX"+Dx};
    internal static string Supplement=>Path.Combine(Packs.Editor,"Atlas","decorations-v1.txt");
    private static IEnumerable<Print> ReadSupplement(Snapshot state){
        if(!File.Exists(Supplement))yield break;
        foreach(string line in File.ReadLines(Supplement)){
            int[] p=line.Split(' ').Select(int.Parse).ToArray();
            if(p.Length!=10||p[0] is <0 or >3||p[1]<0||p[2] is not (71 or 72 or 77 or 78 or 83 or 98 or 99)
                ||p[3] is <1 or >4096||p[4] is <1 or >4096||p[5]!=0||p[6]!=0||p[7]!=p[3]||p[8]!=p[4]||p[9]!=65535)
                throw new InvalidDataException("Invalid decoration index. Rebuild the print library.");
            var r=new Print{N=p[0],K=p[1],Dx=p[2],W=p[3],H=p[4],BW=p[3],BH=p[4],RawPage=true};
            string kind=r.Dx switch{83=>"Normal map",98=>"Linear texture",_=>"Decoration"};
            r.Label=kind+" · "+r.Key;
            r.Tags=$"raw {kind} {r.Key} {r.N}/{r.K} #{r.K} {Packs.Name(r.N)} {r.W}x{r.H} {r.Format} DX{r.Dx}";
            r.Installed=state.Changes.GetValueOrDefault(r.Key,"STOCK");
            yield return r;
        }
    }
    // Only curated prints use a two-pixel transparent border.
    public bool CanExtend=>BW<W-4||BH<H-4;
    public System.Windows.Int32Rect Area(bool extend)=>extend&&CanExtend
        ?new(2,2,W-4,H-4):new(X,Y,BW,BH);
    public bool FullCanvas(BitmapSource image)=>CanExtend&&image.PixelWidth==W-4&&image.PixelHeight==H-4;
    public Look[] Looks=>RawPage?Array.Empty<Look>():Catalog.Get(Key);
    public Look[] VisibleLooks {get; private set;}=Array.Empty<Look>();
    private string? category;
    private bool paired,withStores;
    public string SearchTags {get; private set;}="";
    public void FilterLooks(string type,bool pairsOnly){
        if(category==type&&paired==pairsOnly&&withStores==Stores.Ready)return;
        withStores=Stores.Ready;
        category=type;paired=pairsOnly;
        VisibleLooks=type==""&&!paired?Looks:Looks.Where(l=>
            (type==""||l.Category==type)&&(!paired||l.Partner!=null)).ToArray();
        SearchTags=Tags+" "+string.Join(" ",VisibleLooks.Select(l=>l.Tags));
        PropertyChanged?.Invoke(this,new System.ComponentModel.PropertyChangedEventArgs(nameof(Info)));
    }
    public string Key=>N+"-"+K;
    public string Label {get;set;}="";
    public string Design="",Tags="",Installed="TOOL";
    public string Info=>RawPage&&Pending==null&&Installed=="STOCK"?$"{Format}   ·   {W} × {H}":Pending?.Mode=="HIDE"?"Blank queued   ·   "+Key:Pending==null&&Installed=="HIDE"?"Blank   ·   "+Key:Pending!=null?"Queued   ·   "+Key:Installed=="STOCK"?"Original   ·   "+Key:Installed!="TOOL"?"Custom   ·   "+Key:"ID  "+Key+"   ·   "+(VisibleLooks.Length==0?"Flat":VisibleLooks.Length+" fit"+(VisibleLooks.Length==1?"":"s"));
    public BitmapSource Original=>Pixels.Load(Packs.Thumb(Key,true));
    public string Matte=>Pending!=null?"#66676D":Art==16||Art==17?"#B1B3B6":"#373941";
    public System.Windows.Media.Brush Line=>Pending!=null?StudioTheme.Paint("#C7FA75"):System.Windows.Media.Brushes.Transparent;
    public BitmapSource Thumbnail=>Pending?.Preview??(Installed=="HIDE"?Pixels.Blank(64,64):Pixels.Load(Installed=="TOOL"||Installed=="STOCK"?Packs.Thumb(Key,Installed=="STOCK"):Packs.Saved(Installed,Key),158));
    public Draft? Pending;
    public static List<Print> Read(Snapshot state){
        var titles=JsonDocument.Parse(File.ReadAllText(Packs.Tool("sources.json"))).RootElement;
        var tags=new Dictionary<string,string>();
        foreach(string filename in new[]{"color.tsv","mask.tsv","names.tsv"}){
            string p=Path.Combine(Packs.Editor,filename);
            if(File.Exists(p))foreach(var line in File.ReadLines(p)){
                var split=line.Split('\t'); if(split.Length==2)tags[split[0]]=split[1].Trim();
            }
        }
        tags["2-88"]="Vice City · Stacked";tags["3-854"]="Vice City · Cap";tags["3-1080"]="Vice City · Leonida";tags["2-54"]="Vice City sunset";tags["2-982"]="Vice City sunset II";
        tags["0-290"]="Leonida State College · Lettering";tags["3-1376"]="Leonida State College · Crest";
        return File.ReadLines(Packs.Tool("mix.txt")).Concat(File.ReadLines(Path.Combine(Packs.Editor,"Outfits.txt"))).Select(line=>{
            var p=line.Split(' ').Select(int.Parse).ToArray();
            var art=p[9]==0?default:titles.GetProperty(p[9].ToString());
            var r=new Print{N=p[0],K=p[1],Dx=p[2],W=p[3],H=p[4],BW=p[7]-p[5]-4,BH=p[8]-p[6]-4,Art=p[9],Design=p[9]==0?"Original":art.GetProperty("title").GetString()!};
            r.X=p[5]+2;r.Y=p[6]+2;
            r.Label=tags.GetValueOrDefault(r.Key,(r.Art==0?"Outfit ":"Print ")+r.Key);
            r.Installed=state.Changes.GetValueOrDefault(r.Key,r.Art==0?"STOCK":"TOOL");
            r.Tags=r.Key+" "+r.Key.Replace('-','/')+" "+r.Label+" "+r.Design+" "+(r.Art!=0&&art.TryGetProperty("file",out var product)?product.GetString():"")
                +" "+Catalog.Kind(r.Key);
            return r;
        }).OrderBy(r=>Array.IndexOf(new[]{"3-1080","3-854","2-54","2-88","2-157","2-982"},r.Key) is int i&&i>=0?i: r.Art==0?9:r.Installed!="TOOL"?6:r.Art>100&&r.Art<200?7:r.Label.StartsWith("Print ")?9:8).ThenBy(r=>r.N).ThenBy(r=>r.K).Concat(ReadSupplement(state)).ToList();
    }
}

