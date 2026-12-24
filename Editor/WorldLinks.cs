using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

// The catalog uses pack-local ordinals. Compare the actual resource keys
// across banks, never a bare ID, resolution or shader name.
internal static class TextureRelations {
    internal enum Kind { Resource,Distance,Design,Display,Plate,Collection,Building,Model,ModelLevel }
    internal sealed record Match(WorldTexture Target,Kind Link,string Reason,string Explanation);
    private static readonly Regex Lod=new(@"_(?:(?:[vhsml]?lod|distant|proxy|far|low|hi)\d*)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static string Family(string name)=>Lod.Replace(name,"");
    private static bool Distant(WorldTexture t)=>t.BusinessTitle?.Contains("(distant)")==true;
    private static string? Print(WorldTexture t)=>t.BusinessTitle?.Replace(" (distant)","");
    private static IEnumerable<string> Names(WorldTexture t)=>
        (t.Words??"").Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(w=>w.Length>=7&&w.Contains('_'));
    private static ulong[] Table(WorldPack pack){
        using var stream=File.OpenRead(pack.Path);
        using var r=new BinaryReader(stream);
        if(stream.Length<32||r.ReadUInt32()!=0x35534452)return Array.Empty<ulong>(); // RDS5
        stream.Position=16;
        long pos=(r.ReadUInt32()&0x3ffffffL)*256;
        if(pos+16>stream.Length)return Array.Empty<ulong>();
        stream.Position=pos;
        if(r.ReadUInt32()!=0x46505445)return Array.Empty<ulong>(); // ETPF
        stream.Position=pos+8;
        int n=r.ReadInt32();
        if(n<1||n>1_000_000||pos+16+24L*n>stream.Length)return Array.Empty<ulong>();
        stream.Position=pos+16+16L*n;
        var keys=new ulong[n];
        for(int i=0;i<n;i++)keys[i]=r.ReadUInt64();
        return keys;
    }
    private static HashSet<string> SameKey(WorldLibrary library,WorldTexture source,CancellationToken token){
        var result=new HashSet<string>();
        var key=Table(source.Pack).ElementAtOrDefault(source.Id);
        if(key==0)return result;
        foreach(var pack in library.PacksFound){
            token.ThrowIfCancellationRequested();
            if(pack==source.Pack)continue;
            int id=Array.BinarySearch(Table(pack),key);
            if(id>=0)result.Add(pack.Name+"#"+id);
        }
        return result;
    }
    internal static Match[] Find(WorldLibrary library,WorldTexture source,CancellationToken token){
        if(source.Sheet!="")return Array.Empty<Match>();
        var hashes=SameKey(library,source,token);
        var objects=source.Links?.Where(l=>l.Hash!="").ToDictionary(l=>l.Asset);
        var families=Names(source).GroupBy(Family,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
        var business=source.BusinessNames.ToHashSet();
        var buildings=ModelCatalog.All.Where(m=>business.Contains(m.Business)&&m.DistantKeys.Length!=0)
            .Select(m=>m.DistantKeys.ToHashSet()).ToArray();
        var result=new List<Match>();
        foreach(var t in library.Textures){
            token.ThrowIfCancellationRequested();
            if(t.Key==source.Key||t.Sheet!="")continue;
            void Add(Kind link,string reason,string note)=>result.Add(new(t,link,reason,note));
            if(hashes.Contains(t.Key)){
                Add(Kind.Resource,"Same texture key","The game references the same texture key in two different packs.");
                continue;
            }
            if(source.IsPlate&&t.IsPlate){
                Add(Kind.Plate,"Plate background","Different designs share the vehicle plate slot. The game adds registration numbers separately.");
                continue;
            }
            bool merchant=t.Business!=null&&t.BusinessNames.Any(business.Contains);
            if(merchant&&source.BusinessKind==t.BusinessKind&&source.Business==t.Business&&Print(t)==Print(source)){
                bool far=Distant(source)!=Distant(t);
                Add(far?Kind.Distance:Kind.Design,far?(Distant(t)?"Distant version":"Close-up version"):
                    source.W!=t.W?"Alternate size":"Same catalog design",
                    "The reviewed business, category and artwork label match.");
                continue;
            }
            if(source.Tag!=null&&source.Tag==t.Tag){
                Add(Kind.Design,"Same artwork label","The original graphics have the same reviewed label.");
                continue;
            }
            if(merchant&&source.CounterScreen&&t.CounterScreen){
                Add(Kind.Display,"Matching display format","This is another screen in the same menu set. Its content is different.");
                continue;
            }
            if(merchant&&source.BusinessKind==t.BusinessKind){
                Add(Kind.Collection,"Same business collection","These are both in "+t.BusinessKind+" for "+t.BusinessNames.First(business.Contains)+".");
                continue;
            }
            static bool Building(WorldTexture x)=>x.BusinessKind is "Storefronts" or "Signs" or "Interiors";
            if(merchant&&Building(t)&&Building(source)&&buildings.Any(set=>set.Contains(source.Key)||set.Contains(t.Key))){
                Add(Kind.Building,"Building detail set","The same business uses these assets. Distant sheets may contain several buildings.");
                continue;
            }
            if(objects!=null&&t.Links?.FirstOrDefault(l=>objects.ContainsKey(l.Asset)) is {} other){
                var here=objects[other.Asset];
                Add(Kind.Model,"Same 3D model",here.Caption+"   ·   "+here.Slot+" → "+other.Slot);
                continue;
            }
            if(families.Count>0&&t.Words!=null&&t.Pack.Group==source.Pack.Group){
                var variant=Names(t).FirstOrDefault(name=>families.TryGetValue(Family(name),out var near)&&
                    near.Any(n=>!string.Equals(n,name,StringComparison.OrdinalIgnoreCase)));
                if(variant!=null){
                    Add(Kind.ModelLevel,"Model detail level","Related model names   ·   "+families[Family(variant)][0]+" / "+variant);
                    continue;
                }
            }
        }
        return result.OrderBy(m=>m.Link).ThenBy(m=>m.Target.Name).ThenBy(m=>m.Target.Key).ToArray();
    }
    // Compare premultiplied original thumbnails, including alpha. Only call
    // this after an independent link has been established. A flat color or
    // two transparent canvases are insufficient evidence of matching art.
    internal static byte[] Sample(BitmapSource image){
        const int size=40;
        var pixels=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
        var small=new TransformedBitmap(pixels,new ScaleTransform(size/(double)image.PixelWidth,size/(double)image.PixelHeight));
        var sample=new byte[size*size*4];
        small.CopyPixels(new Int32Rect(0,0,size,size),sample,size*4,0);
        return sample;
    }
    internal static bool Similar(byte[] a,byte[] b){
        int total=0,unequal=0,detail=0;
        for(int i=0;i<a.Length;i++){
            int d=Math.Abs(a[i]-b[i]);
            total+=d;
            if(d>32)unequal++;
            if(i>=4)detail+=Math.Abs(a[i]-a[i-4]);
        }
        return total<a.Length*6&&unequal<a.Length/35&&detail>a.Length*2;
    }
    internal static bool Compatible(WorldTexture a,WorldTexture b){
        static int Channels(int dx)=>dx switch{
            28 or 29 or 71 or 72 or 74 or 77 or 78 or 87 or 91 or 98 or 99=>1,
            95=>2,96=>3,_=>0
        };
        return a.Sheet==""&&b.Sheet==""&&Channels(a.Dx)>0&&Channels(a.Dx)==Channels(b.Dx)
            &&(long)a.W*b.H==(long)b.W*a.H&&(long)a.Top*b.H==(long)b.Top*a.H;
    }
    internal static WorldDraft Copy(WorldDraft source)=>new(){
        File=source.File,Source=source.Source,KeepTop=source.KeepTop,Mode=source.Mode,
        Scale=source.Scale,X=source.X,Y=source.Y
    };
}

public partial class WorldBrowser {
    private WorldLinks RelatedDialog(Studio owner){
        var texture=selected!;
        bool installed=lib.Changed.Contains(texture.Key);
        var source=Draft??(installed?new WorldDraft{Source=current,File="Installed · "+texture.Code}:null);
        return new WorldLinks(owner,lib,texture,preview!,source,new Dictionary<string,WorldDraft>(drafts));
    }
    private void BrowseLinked(object sender,RoutedEventArgs e){
        if(!PackReady||searching||selected==null||current==null)return;
        if(render.IsEnabled)Compose();
        if(preview==null)return;
        try{
            var source=selected;
            var dialog=RelatedDialog((Studio)Window.GetWindow(this));
            if(dialog.ShowDialog()!=true||!PackReady||source!=selected)return;
            if(dialog.Navigate is {} target){OpenFabric(target);return;}
            QueueLinked(dialog.Copies());
        }catch(Exception error){Failure(error);}
    }
    private void QueueLinked(Dictionary<string,WorldDraft> copies){
        if(copies.Count==0)return;
        if(copies.Keys.Any(key=>drafts.ContainsKey(key)||selected?.Key==key))
            throw new InvalidOperationException("A target is already queued. Reopen Linked textures to review.");
        QueueImages(copies);
        Report($"Queued {copies.Count} linked {(copies.Count==1?"texture":"textures")}. Review in Drafts before applying.");
    }
}

public partial class WorldLinks : Window {
    private sealed class Choice : INotifyPropertyChanged {
        internal readonly TextureRelations.Match Link;
        internal readonly bool Protected,Edited,Compatible;
        internal bool Similar;
        internal WorldTexture Texture=>Link.Target;
        public string Title=>Texture.Name;
        public string Explanation=>Link.Explanation;
        public string Reason=>Link.Reason+(Similar?"   ·   Similar art":"");
        public string Meta=>Texture.Size+"  ·  #"+Texture.Id+(Protected?"  ·  Draft":Edited?"  ·  Edited":Texture.SharedAsset?"  ·  Shared":"");
        public BitmapSource? Thumb {get;private set;}
        public bool CanCopy {get;private set;}
        public string Status {get;private set;}="Checking artwork…";
        private bool chosen;
        internal Action Changed=()=>{};
        public bool Chosen {
            get=>chosen;
            set{
                if(chosen==value||value&&!CanCopy)return;
                chosen=value;
                PropertyChanged?.Invoke(this,new(nameof(Chosen)));Changed();
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
        internal Choice(TextureRelations.Match link,bool busy,bool edited,bool compatible){
            Link=link;Protected=busy;Edited=edited;Compatible=compatible;
        }
        internal void Check(BitmapSource? image,bool similar,bool hasSource){
            Thumb=image;Similar=similar&&Compatible;
            bool variant=Link.Link is TextureRelations.Kind.Display or TextureRelations.Kind.Plate;
            CanCopy=hasSource&&image!=null&&!Protected&&Compatible&&(Similar||variant);
            Status=Protected?"Already has a draft. Open the texture to edit it separately.":
                image==null?"The original could not be compared. Open this texture to inspect it.":
                !Compatible?"Different layout or channel format. Edit this texture separately.":
                !Similar&&!variant?"Different artwork. Open this texture to edit it separately.":
                !hasSource?"Add a replacement image to the source texture first.":
                Texture.SharedAsset?"Shared texture. The change will affect every use of this image.":
                Edited?"This texture already has an installed edit. Check its preview before replacing.":
                !Similar?"Different design in the same slot. Check the preview before including.":
                "Original artwork and layout match closely. Check the preview before including.";
            PropertyChanged?.Invoke(this,new(null));
        }
        internal void Disable(string reason){
            CanCopy=false;Chosen=false;Status=reason;
            PropertyChanged?.Invoke(this,new(null));Changed();
        }
    }
    private readonly WorldLibrary library;
    private readonly WorldTexture source;
    private readonly WorldDraft? draft;
    private readonly IReadOnlyDictionary<string,WorldDraft> protectedKeys;
    private readonly CancellationTokenSource cancel=new();
    private readonly SemaphoreSlim previewGate=new(1);
    private Choice[] choices=Array.Empty<Choice>();
    private bool hasImage=>draft?.Source!=null;
    private bool selecting,complete;
    internal WorldTexture? Navigate {get;private set;}
    internal WorldLinks(Studio owner,WorldLibrary lib,WorldTexture source,BitmapSource preview,WorldDraft? draft,IReadOnlyDictionary<string,WorldDraft> locked){
        InitializeComponent();
        if(owner.IsVisible)Owner=owner;
        Resources[typeof(Button)]=owner.FindResource(typeof(Button));
        Resources[typeof(ScrollBar)]=owner.FindResource(typeof(ScrollBar));
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        library=lib;this.source=source;this.draft=draft;protectedKeys=locked;
        SourceImage.Source=preview;
        SourceLabel.Text=source.Name+"   ·   "+source.Size+"   ·   "+source.Key;
        SourceHint.Text=hasImage?"Copy this "+(locked.ContainsKey(source.Key)?"draft":"installed image")+" to compatible targets. Each copy can be adjusted separately.":
            "Browse related textures, or drop a replacement on the source first to copy it to matching versions.";
        Loaded+=async (_,_)=>await Discover();
        Closed+=(_,_)=>cancel.Cancel();
    }
    private async Task Discover(){
        var token=cancel.Token;
        try{
            var matches=await Task.Run(()=>TextureRelations.Find(library,source,token),token);
            token.ThrowIfCancellationRequested();
            choices=matches.Select(m=>new Choice(m,protectedKeys.ContainsKey(m.Target.Key),library.Changed.Contains(m.Target.Key),
                TextureRelations.Compatible(source,m.Target)){Changed=Update}).ToArray();
            Total.Text=choices.Length+" linked";
            if(choices.Length==0){
                Empty.Text=source.Sheet!=""?"Layered sheets have no single 2D surface to link.":
                    "No related textures were found in the current catalog. The 3D model index can provide additional links.";
                return;
            }
            Empty.Visibility=Visibility.Collapsed;
            Results.ItemsSource=choices;
            Results.SelectedIndex=0;
            var byKey=choices.ToDictionary(c=>c.Texture.Key);
            // Separate thumbnail cache from the browser's active page.
            await Task.Run(()=>{
                var reader=new WorldLibrary();
                byte[]? original=null;
                foreach(var group in choices.Select(c=>c.Texture).Prepend(source).GroupBy(t=>t.Pack)){
                    token.ThrowIfCancellationRequested();
                    try{
                        reader.Thumbnails(group.ToArray(),token,(t,image)=>{
                            token.ThrowIfCancellationRequested();
                            var sample=TextureRelations.Sample(image);
                            if(t.Key==source.Key){original=sample;return;}
                            var result=original!=null&&TextureRelations.Similar(original,sample);
                            Dispatcher.Invoke(()=>{
                                if(token.IsCancellationRequested)return;
                                var row=byKey[t.Key];row.Check(image,result,hasImage);
                                if(Results.SelectedItem==row)ShowChoice(row);
                                Update();
                            });
                        });
                    }catch(Exception ex)when(ex is IOException or InvalidOperationException or InvalidDataException){
                        System.Diagnostics.Trace.WriteLine(ex.Message);
                    }
                }
            },token);
            token.ThrowIfCancellationRequested();
            foreach(var c in choices.Where(x=>x.Thumb==null))c.Check(null,false,hasImage);
            if(Results.SelectedItem is Choice missing&&missing.Thumb==null)ShowChoice(missing);
            complete=true;
            Update();
        }catch(OperationCanceledException)when(token.IsCancellationRequested){}
        catch(Exception ex){Empty.Text=Summary.Text=ex.Message.Split('\n')[0];}
    }
    private int selectedRevision;
    private void InspectRow(object sender,SelectionChangedEventArgs e){
        if(Results.SelectedItem is Choice choice)ShowChoice(choice);
    }
    private async void ShowChoice(Choice choice){
        int revision=++selectedRevision;
        var target=choice.Texture;
        Detail.Visibility=Visibility.Visible;
        TargetLabel.Text=target.Name;
        TargetCode.Text=target.Key+"   ·   "+target.Size+"   ·   "+target.Format;
        Evidence.Text=choice.Explanation;
        TargetHint.Text=choice.Status;
        BeforeLabel.Text="Original";
        Before.Source=choice.Thumb;
        After.Source=null;
        AfterLabel.Text=choice.CanCopy?"Preparing linked preview…":"Current texture";
        if(choice.Thumb==null)return;
        try{
            // Rapid keyboard navigation must not launch a full decoder per row.
            await Task.Delay(80,cancel.Token);
            await previewGate.WaitAsync(cancel.Token);
            try{
                if(revision!=selectedRevision)return;
                var show=choice.CanCopy?draft:protectedKeys.GetValueOrDefault(target.Key);
                var views=await Studio.WorkSTA(()=>{
                    var plain=WorldLibrary.Read(target,true);
                    var current=choice.Edited?WorldLibrary.Read(target,false):plain;
                    var proposed=show==null?current:show.Restore?plain:WorldLibrary.Layout(target,show,current);
                    return (Before:show!=null?current:plain,After:proposed);
                });
                if(revision!=selectedRevision||cancel.IsCancellationRequested)return;
                BeforeLabel.Text=show!=null&&choice.Edited?"Installed":"Original";
                Before.Source=views.Before;
                AfterLabel.Text=choice.CanCopy?"Linked preview":show==null?"Installed":show.Restore?"Queued restore":"Existing draft";
                After.Source=views.After;
            }finally{previewGate.Release();}
        }catch(Exception e){
            if(revision!=selectedRevision||cancel.IsCancellationRequested)return;
            TargetHint.Text=e.Message.Split('\n')[0];AfterLabel.Text="Preview unavailable";choice.Disable(TargetHint.Text);
        }
    }
    private static bool Auto(Choice c)=>c.Similar&&c.CanCopy&&!c.Edited&&!c.Texture.SharedAsset;
    private void Update(){
        if(selecting)return;
        int count=choices.Count(c=>c.Chosen);
        Queue.IsEnabled=ClearPicks.IsEnabled=count>0;
        PickMatches.IsEnabled=complete&&choices.Any(c=>Auto(c)&&!c.Chosen);
        Queue.Content=count==0?"Queue drafts":$"Queue {count} {(count==1?"draft":"drafts")}";
        Summary.Text=count>0?$"{count} selected   ·   Changes stay in Drafts until you apply them.":
            !complete?$"Comparing original artwork   ·   {choices.Count(c=>c.Thumb!=null)} of {choices.Length}":
            !hasImage?"Browse links or open a texture to edit it.":
            $"{choices.Count(c=>c.CanCopy)} available to copy   ·   Existing drafts are protected.";
    }
    private void SelectMatches(object sender,RoutedEventArgs e){
        selecting=true;
        foreach(var c in choices.Where(Auto))c.Chosen=true;
        selecting=false;Update();
    }
    private void ClearChosen(object sender,RoutedEventArgs e){
        selecting=true;
        foreach(var c in choices)c.Chosen=false;
        selecting=false;Update();
    }
    internal Dictionary<string,WorldDraft> Copies()=>choices.Where(c=>c.Chosen&&c.CanCopy)
        .ToDictionary(c=>c.Texture.Key,_=>TextureRelations.Copy(draft!));
    private void JumpTo(object sender,RoutedEventArgs e){
        if(Results.SelectedItem is not Choice c)return;
        if(choices.Any(x=>x.Chosen)&&MessageBox.Show(this,"Open this texture without queueing your selections?",
            "Linked textures",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        Navigate=c.Texture;DialogResult=true;
    }
    private void QueueCopies(object sender,RoutedEventArgs e){
        if(choices.Any(c=>c.Chosen&&c.CanCopy))DialogResult=true;
    }
}
