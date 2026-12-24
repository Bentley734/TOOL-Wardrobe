using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Atelier;

internal sealed class RpfSlot {
    internal readonly string Line,Kind,Archive,Resource,Name,Key,Extra,Status;
    internal readonly long Position;
    internal readonly (long Position,int Size,int Inflated)[] Pages;
    internal readonly int Size,Inflated,Start,Length,Width,Height,Depth,Format;
    internal readonly string[] Args;
    static readonly Dictionary<(string,long),string> buildings=ModelCatalog.All.SelectMany(m=>m.Regions.Select(p=>(m.Archive,p.Offset,m.Business)))
        .GroupBy(x=>(x.Archive,x.Offset)).ToDictionary(x=>x.Key,x=>x.First().Business);
    internal readonly string? Building;
    // Keep the v1.12 wire identifier so existing records and backups still match.
    internal bool Garment=>Kind=="shirt";
    internal string Category {get;}="";
    internal bool Headwear=>Category is "Caps" or "Other hats";
    internal bool Shop=>Resource=="packs.rpf@11ccb2000";
    internal string[] Inherited {get;}=Array.Empty<string>();
    internal string EditKey=>Garment?Resource+"/"+Key+"/"+Position+"/"+Start:Line;
    internal static string HistoryKey(string row){
        if(!row.StartsWith("shirt\t",StringComparison.Ordinal))return row;
        var a=row.Split('\t');
        return a.Length<10?row:a[2]+"/"+a[4]+"/"+a[6]+"/"+a[9];
    }
    public string Swatch {get;}="Transparent";
    public System.Windows.Visibility ColorVisible=>Garment?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
    internal bool Palette=>Kind=="palette";
    internal string Identity=>Archive+"-"+Position+"-"+Size+(Pages.Length>1?"-pair":"");
    internal string FileName=>Archive+".rpf";
    public string Title {get;}
    public string Detail {get;}
    internal string Find {get;}
    internal RpfSlot(string line,Dictionary<string,string>? brands=null,Dictionary<string,string>? colors=null,Dictionary<string,string[]>? shared=null){
        Line=line;
        var a=line.Split('\t');
        Kind=a[0];Archive=a[1];Resource=a[2];Name=a[3];Key=a[4];Status=a[19];Extra=a.Length>20?a[20]:"";
        if(Archive is not ("levels" or "packs" or "textures" or "data" or "common")||
            Kind is not ("shirt" or "txd" or "palette")||!Resource.StartsWith(FileName+"@",StringComparison.Ordinal))
            throw new InvalidDataException("Unknown archive or resource. Rebuild the embedded index.");
        int N(int i)=>int.Parse(a[i]);
        Position=long.Parse(a[6]);Start=N(9);Length=N(10);
        Pages=new[]{(Position,N(7),N(8))};
        if(a.Length==22){
            var p=a[21].Split(',');
            if(Garment||p.Length!=3)throw new InvalidDataException("Invalid second stream.");
            Pages=Pages.Append((long.Parse(p[0]),int.Parse(p[1]),int.Parse(p[2]))).ToArray();
            if(Pages[1].Position!=checked((Position+N(7)+15)/16*16)||Start>=N(8)||Length<=N(8)-Start)
                throw new InvalidDataException("Invalid cross-stream allocation.");
        }
        if(Pages.Any(p=>p.Size<=0||p.Inflated<=0))throw new InvalidDataException("Invalid page.");
        Size=Pages.Sum(p=>p.Size);Inflated=Pages.Sum(p=>p.Inflated);
        Width=N(11);Height=N(12);Depth=N(13);Format=N(16);
        Args=new[]{11,12,13,14,16,15,17}.Select(i=>a[i]).ToArray();
        if(Status=="ok"&&(Position<=0||Size is <7 or >67108864||Inflated is <=0 or >67108864||
            Length<=0||Start<0||Length>Inflated-Start||Garment&&Length!=4))throw new InvalidDataException("Invalid archive range.");
        Building=Pages.Select(p=>buildings.GetValueOrDefault((FileName,p.Position))).FirstOrDefault(b=>b!=null);
        if(Garment){
            var shape=Catalog.ShapeKey(Name);
            Category=Catalog.GarmentType(shape);
            Inherited=shared?.GetValueOrDefault(Resource+"/"+Key)??Array.Empty<string>();
            var brand=brands?.GetValueOrDefault(Key)??Inherited.Select(id=>brands?.GetValueOrDefault(id)).FirstOrDefault(b=>b!=null);
            string fit=Name.Contains("_fr")?"Women’s ":Name.Contains("_mr")?"Men’s ":"";
            string cut=Catalog.ShapeName(shape)+(Name.Contains("_ws01_")&&Headwear?" (backwards)":"");
            Title=(brand==null?"":brand+"  ·  ")+fit+cut;
            if(fit==""&&brand==null&&Title.Length>0)Title=char.ToUpperInvariant(Title[0])+Title.Substring(1);
            Swatch=colors?.GetValueOrDefault(Extra)??"Transparent";
            Detail=Key+"  ·  "+(Shop?"Shop":"Outfit")+"  ·  "+(Swatch=="Transparent"?Extra:Swatch)+(Inherited.Length>0?"  ·  Shared":"");
            Find=string.Join(" ",Title,Detail,Category,Name,Resource,Extra,string.Join(" ",Inherited),
                Headwear?"hat hats headwear":"",Category=="T-shirts"?"tee tshirt":"",
                fit=="Women’s "?"female women":fit=="Men’s "?"male men":"",
                Swatch=="#212121"?"black":Swatch=="#BC1E2D"?"red":"",
                brand=="Taco Bomb"?"Taco Bell TacoBell TacoBomb staff uniform":"");
        }else{
            string name=Name is "" or "-"?Resource:Name;
            Title=Palette?name:Extra.Length>0?Extra:name;
            Detail=Palette?Width+" colors   ·   "+Resource:Width+" × "+Height+(Depth>1?" × "+Depth:"")+"   ·   "+FileName;
            Find=string.Join(' ',Title,Detail,Name,Resource,Key,Extra,Building,Building=="Taco Bomb"?"Taco Bell TacoBell TacoBomb":"");
        }
    }
}

internal sealed record RpfState(RpfSlot Slot,byte[] Packed,byte[] Raw,byte[] First,byte[] FirstRaw){
    internal byte[] Bytes(bool original=false)=>(original?FirstRaw:Raw).AsSpan(Slot.Start,Slot.Length).ToArray();
    internal bool Changed=>!Raw.AsSpan(Slot.Start,Slot.Length).SequenceEqual(FirstRaw.AsSpan(Slot.Start,Slot.Length));
}
internal sealed record RpfPlan(RpfState State,byte[] Packed,byte[] Target);

internal static class EmbeddedStore {
    internal static readonly string Work=Path.Combine(Packs.Root,"work");
    internal static readonly string Index=Path.Combine(Work,"Embedded");
    internal static readonly string History=Path.Combine(Packs.Editor,"Archive backups");
    static string Tool(string name)=>Path.Combine(Packs.Root,"tools","catalog",name+".cjs");
    static string Node {
        get {
            var exe=Path.Combine(Packs.Root,"tools","node","node.exe");
            if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
            if(!File.Exists(exe))throw new IOException("Complete 3D setup first. Node.js is required for archive checks.");
            return exe;
        }
    }
    static void Script(string name,params string[] args){
        var p=new ProcessStartInfo(Node){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Packs.Root};
        p.ArgumentList.Add(Tool(name));
        foreach(string arg in args)p.ArgumentList.Add(arg);
        using var process=Process.Start(p)??throw new IOException("Cannot start the archive reader.");
        var error=process.StandardError.ReadToEndAsync();var output=process.StandardOutput.ReadToEndAsync();
        process.WaitForExit();Task.WaitAll(error,output);
        if(process.ExitCode!=0){
            var lines=error.Result.Split('\n',StringSplitOptions.RemoveEmptyEntries);
            var message=lines.FirstOrDefault(x=>x.StartsWith("Error: "))??lines.FirstOrDefault()??"Check your model index.";
            throw new IOException(message.Trim()+(name=="exact"?" Try a simpler image or a similar preset. The archive was left unchanged.":""));
        }
    }
    internal static string FileIndex(bool garments)=>Path.Combine(Index,garments?"garments.tsv":"embedded.tsv");
    internal static void BuildIndex(bool garments){
        Directory.CreateDirectory(Index);
        string target=FileIndex(garments);
        string temp=target+Guid.NewGuid().ToString("N")+".tsv";
        if(garments){
            if(!Directory.Exists(Path.Combine(Work,"lookup","variations")))throw new IOException("Run wardrobe 3D setup to load garment variations.");
            Script("shirts",WorldCatalog.Game,Work,temp);
        }else{
            if(!File.Exists(Path.Combine(WorldCatalog.Cache,"index","levels.json")))throw new IOException("Run 3D setup in World textures first.");
            Script("embedded",WorldCatalog.Game,WorldCatalog.Cache,temp);
        }
        if(!File.Exists(temp)||new FileInfo(temp).Length<24)throw new IOException("No matching assets were found.");
        if(garments){
            File.Move(temp+".colors",target+".colors",true);
            File.Move(temp+".shared",target+".shared",true);
        }
        File.Move(temp,target,true);
    }
    internal static List<RpfSlot> Load(bool garments,bool rebuild=false){
        var path=FileIndex(garments);
        if(rebuild||!File.Exists(path)||garments&&(!File.Exists(path+".shared")||!File.Exists(path+".colors")))BuildIndex(garments);
        var names=new Dictionary<string,string>();
        if(garments){
            using var stream=typeof(EmbeddedStore).Assembly.GetManifestResourceStream("Atelier.Businesses.tsv")!;
            using var reader=new StreamReader(stream);
            while(reader.ReadLine() is string line){
                var a=line.Split('\t');if(a.Length>3)foreach(var id in a[3].Split(','))names.TryAdd(id,a[0]);
            }
        }
        var colors=garments?File.ReadLines(path+".colors").Select(l=>l.Split('\t')).ToDictionary(a=>a[0],a=>"#"+a[1].ToUpperInvariant()):null;
        var shared=garments?File.ReadLines(path+".shared").Where(l=>l.Length>0).Select(l=>l.Split('\t'))
            .ToDictionary(a=>a[0]+"/"+a[1],a=>a[2].Split(',',StringSplitOptions.RemoveEmptyEntries)):null;
        return File.ReadLines(path).Where(s=>s.Length>0).Select(s=>new RpfSlot(s,names,colors,shared)).ToList();
    }
    internal static void Validate(RpfSlot r){
        using var temp=new WorldLibrary.Temp();
        var file=temp.File("record.tsv");File.WriteAllText(file,r.Line+"\n");
        Script(r.Garment?"shirts":"embedded",WorldCatalog.Game,r.Garment?Work:WorldCatalog.Cache,"--check",file);

    }
    static void Regular(string f){
        if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked archive or backup paths are unsupported.");
    }
    static string Hash(byte[] b)=>Convert.ToHexString(SHA256.HashData(b));
    static byte[] Region(FileStream stream,RpfSlot r){
        var bytes=new byte[r.Size];int n=0;
        foreach(var page in r.Pages){
            if(page.Position>stream.Length-page.Size)throw new IOException("The archive is too short.");
            stream.Position=page.Position;
            int end=n+page.Size;
            while(n<end){
                int read=stream.Read(bytes,n,end-n);
                if(read==0)throw new EndOfStreamException();
                n+=read;
            }
        }
        return bytes;
    }
    internal static byte[] Unpack(byte[] src,RpfSlot r){
        if(src.Length!=r.Size)throw new IOException("Unexpected archive stream length.");
        if(r.Pages.Length==1)return Inflate(src,r.Inflated);
        var result=new byte[r.Inflated];int from=0,to=0;
        foreach(var page in r.Pages){
            Inflate(src.AsSpan(from,page.Size).ToArray(),page.Inflated).CopyTo(result,to);
            from+=page.Size;to+=page.Inflated;
        }
        return result;
    }
    static byte[] Inflate(byte[] src,int length){
        using var z=new ZLibStream(new MemoryStream(src),CompressionMode.Decompress);
        var raw=new byte[length];int n=0;
        while(n<raw.Length){
            int read=z.Read(raw,n,raw.Length-n);
            if(read==0)throw new IOException("Truncated archive stream.");
            n+=read;
        }
        if(z.ReadByte()!=-1)throw new IOException("Unexpected decoded stream size.");
        // ZLibStream can accept truncated trailers. Check the stored Adler-32 explicitly.
        uint a=1,b=0;
        foreach(var x in raw){a=(a+x)%65521;b=(b+a)%65521;}
        if((b<<16|a)!=System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(src.AsSpan(src.Length-4)))
            throw new IOException("Archive checksum mismatch.");
        return raw;
    }
    internal static RpfState Read(RpfSlot r,string? game=null,string? history=null){
        if(r.Status!="ok")throw new IOException("Read only   ·   "+r.Status);
        string folder=Path.Combine(history??History,r.Identity),file=Path.Combine(game??WorldCatalog.Game,r.FileName);
        Regular(file);
        using var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        var packed=Region(stream,r);var raw=Unpack(packed,r);
        var first=packed;var firstRaw=raw;
        // Building packages can legitimately exchange a known page for a different
        // version. Keep each pack state on its own restore chain.
        var manifest=Path.Combine(folder,r.Building==null?"baseline":Hash(packed)+".base");
        if(File.Exists(manifest)){
            Regular(folder);Regular(manifest);
            var hash=File.ReadAllText(manifest);
            if(hash.Length!=64||!hash.All(Uri.IsHexDigit))throw new IOException("Invalid archive backup name.");
            var path=Path.Combine(folder,hash+".zlib");
            Regular(path);first=File.ReadAllBytes(path);
            if(Hash(first)!=hash)throw new IOException("The original archive backup changed.");
            firstRaw=Unpack(first,r);
        }
        return new RpfState(r,packed,raw,first,firstRaw);
    }
    internal static BitmapSource Decode(RpfSlot r,byte[] bytes){
        using var temp=new WorldLibrary.Temp();var bin=temp.File("source.bin");var png=temp.File("view.png");
        File.WriteAllBytes(bin,bytes);
        Packs.Run(new[]{"embedded-read",bin,png}.Concat(r.Args).ToArray());
        return Pixels.Load(png,16384);
    }
    internal static void SaveOriginal(RpfState s,string path){
        if(!Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a PNG destination.");
        using var temp=new WorldLibrary.Temp();var bin=temp.File("source.bin");var png=temp.File("original.png");
        File.WriteAllBytes(bin,s.Bytes(true));
        Packs.Run(new[]{"embedded-read",bin,png}.Concat(s.Slot.Args).ToArray());
        File.Copy(png,path,true);
    }
    internal static byte[] Encode(RpfState s,string path){
        using var temp=new WorldLibrary.Temp();var bin=temp.File("source.bin");var dest=temp.File("edited.bin");
        File.WriteAllBytes(bin,s.Bytes());
        if(!Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase)){
            var bmp=Path.GetExtension(path).Equals(".svg",StringComparison.OrdinalIgnoreCase)?SvgArtwork.Load(path,4096):Pixels.Load(path);
            path=temp.File("import.png");Pixels.Save(bmp,path);
        }
        using(var stream=File.OpenRead(path)){
            var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
            var original=Decode(s.Slot,s.Bytes());
            if(frame.PixelWidth!=original.PixelWidth||frame.PixelHeight!=original.PixelHeight)
                throw new IOException($"Choose an image exactly {original.PixelWidth} × {original.PixelHeight} px. Save the original PNG as a template.");
        }
        Packs.Run(new[]{"embedded-build",bin,dest}.Concat(s.Slot.Args).Append(path).ToArray());
        return File.ReadAllBytes(dest);
    }
    internal static RpfPlan Prepare(RpfState s,byte[] bytes){
        var r=s.Slot;
        if(bytes.Length!=r.Length)throw new IOException("Unexpected texture size.");
        if(s.Bytes().SequenceEqual(bytes))throw new IOException("This matches the installed data.");
        var raw=(byte[])s.Raw.Clone();
        bytes.CopyTo(raw,r.Start);
        var result=new byte[r.Size];
        int from=0,to=0;
        foreach(var page in r.Pages){
            var slice=raw.AsSpan(from,page.Inflated);
            if(slice.SequenceEqual(s.Raw.AsSpan(from,page.Inflated)))s.Packed.AsSpan(to,page.Size).CopyTo(result.AsSpan(to));
            else if(slice.SequenceEqual(s.FirstRaw.AsSpan(from,page.Inflated)))s.First.AsSpan(to,page.Size).CopyTo(result.AsSpan(to));
            else{
                using var temp=new WorldLibrary.Temp();var source=temp.File("stream.raw");var dest=temp.File("stream.z");
                File.WriteAllBytes(source,slice.ToArray());
                if(page.Inflated<=65536){
                    var template=temp.File("template.z");File.WriteAllBytes(template,s.First.AsSpan(to,page.Size).ToArray());
                    Script("exact",source,dest,page.Size.ToString(),template);
                }else Script("exact",source,dest,page.Size.ToString());
                var packed=File.ReadAllBytes(dest);
                if(packed.Length!=page.Size)throw new IOException("Replacement has the wrong stream length.");
                packed.CopyTo(result,to);
            }
            from+=page.Inflated;to+=page.Size;
        }
        if(!Unpack(result,r).AsSpan().SequenceEqual(raw))throw new IOException("Compressed data did not verify.");
        return new RpfPlan(s,result,bytes);
    }
    static void Save(string path,byte[] data){
        if(!File.Exists(path)){
            using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            output.Write(data);output.Flush(true);
        }
        Regular(path);
        if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(data))throw new IOException("Backup verification failed.");
    }
    internal static void Apply(RpfPlan plan){
        foreach(var name in new[]{"vodka","larp","Americas","game_scarlett_master"})
            if(Process.GetProcessesByName(name).Length!=0)throw new IOException("Close the game before applying an archive edit.");
        Validate(plan.State.Slot);
        Commit(plan,WorldCatalog.Game,History);
    }
    // One or two separately verified fixed-size streams. Exclude alignment gaps even on rollback.
    internal static void Commit(RpfPlan plan,string game,string history){
        var s=plan.State;var r=s.Slot;
        var expected=(byte[])s.Raw.Clone();
        if(plan.Target.Length!=r.Length)throw new IOException("Invalid edit size.");
        plan.Target.CopyTo(expected,r.Start);
        if(!Unpack(plan.Packed,r).AsSpan().SequenceEqual(expected))throw new IOException("Edit changed neighboring bytes.");
        var path=Path.Combine(game,r.FileName);
        Regular(game);Regular(path);
        using var f=File.Open(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        var before=Region(f,r);
        if(!before.AsSpan().SequenceEqual(s.Packed))throw new IOException("This archive has changed. Reselect the item to read it again.");
        Directory.CreateDirectory(history);Regular(history);
        var dir=Directory.CreateDirectory(Path.Combine(history,r.Identity)).FullName;Regular(dir);
        string id=Hash(before);
        Save(Path.Combine(dir,id+".zlib"),before);
        var baseline=Path.Combine(dir,r.Building==null?"baseline":Hash(plan.Packed)+".base");
        if(r.Building==null||!plan.Packed.AsSpan().SequenceEqual(s.First))
            Save(baseline,System.Text.Encoding.ASCII.GetBytes(Hash(s.First)));
        Save(Path.Combine(dir,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".txt"),
            System.Text.Encoding.UTF8.GetBytes(id+"\n"+Hash(plan.Packed)+"\n"+r.Line+"\n"));
        void Put(byte[] bytes){
            int index=0;
            foreach(var page in r.Pages){
                f.Position=page.Position;f.Write(bytes,index,page.Size);index+=page.Size;
            }
            f.Flush(true);
            if(!Region(f,r).AsSpan().SequenceEqual(bytes))throw new IOException("Archive read-back failed.");
        }
        try{Put(plan.Packed);}
        catch{
            try{Put(before);}catch{throw new IOException("Restore failed. Keep the game closed. Backup folder: "+dir);}
            throw;
        }
    }
}
