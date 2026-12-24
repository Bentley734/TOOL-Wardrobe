using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Atelier;

// Only the local catalog provides targets. No archive path is ever extracted.
internal sealed record PackSlot(string Key,string Section,string Title,string[] Businesses,
    bool Shared,Print? Print=null,WorldTexture? World=null,ModelSet? Model=null,string? Collection=null){
    internal string File=>Model!=null?Model.ImageFile:World is {} t?"World/"+t.File+".png":"Wardrobe/"+Key+".png";
}
internal sealed record PackImage(PackSlot Slot,int Width,int Height,string Mode,bool Expanded,byte[] Bytes,bool Draft=false,byte[]? Delta=null){
    internal ModelData ModelChange(){
        if(Slot.Model is not {} m||Delta==null||Mode!="MODEL"||Expanded||Slot.Key!=m.Key||Width!=m.Width||Height!=m.Height)
            throw new InvalidDataException("Invalid model entry.");
        var data=new ModelData(m,Delta,Bytes);data.Verify();return data;
    }
    internal static PackImage Building(PackSlot slot,ModelData data,bool draft=false)=>
        new(slot,data.Set.Width,data.Set.Height,"MODEL",false,data.Preview,draft,data.Delta);
    internal BitmapSource Decode()=>ReadImage(Bytes,Width,Height,Slot.File);
    internal static BitmapSource ReadImage(byte[] bytes,int width,int height,string label){
        using var stream=new MemoryStream(bytes,false);
        var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
        var frame=decoder.Frames.Single();
        if(frame.PixelWidth!=width||frame.PixelHeight!=height)
            throw new InvalidDataException("Unexpected dimensions in "+label);
        frame.Freeze();
        return frame;
    }
    internal static byte[] Encode(BitmapSource source){
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source,null,null,null));
        using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();
    }
}
internal static class BusinessArchive {
    private const int Limit=512,CollectionLimit=2048,MaxFile=128*1024*1024,MaxBytes=512*1024*1024;
    private const long MaxPixels=180_000_000;
    private sealed record Entry(string Key,string File,int Width,int Height,string Mode,bool Expanded,
        string Section,string Label,string[] Businesses,bool Shared);
    private sealed record Manifest(int Version,string Business,Entry[] Textures,string? Collection=null);
    private static bool NameOk(string? label)=>label is {Length:>0 and <=100}&&!string.IsNullOrWhiteSpace(label)&&
        !label.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);
    private static bool Combined(string? title)=>title!=null&&NameOk(title);
    private static void Check(bool valid,string message){
        if(!valid)throw new InvalidDataException(message);
    }
    private static byte[] Read(ZipArchiveEntry entry,int limit){
        Check(entry.Length>0&&entry.Length<=limit,"Empty or oversized pack entry.");
        using var reader=entry.Open();
        var data=new byte[(int)entry.Length];
        int offset=0;
        while(offset<data.Length){
            int got=reader.Read(data,offset,data.Length-offset);
            if(got==0)throw new InvalidDataException("Incomplete ZIP entry.");
            offset+=got;
        }
        Check(reader.ReadByte()==-1,"Incorrect ZIP entry size.");
        return data;
    }
    private static void Limits(int count,long bytes,long pixels,bool collection){
        Check(count>0,"Select at least one edit.");
        // Collections validate PNGs one at a time. The draft path keeps its
        // smaller limit because it retains all decoded images simultaneously.
        if(collection){
            Check(count<=CollectionLimit&&bytes<=MaxBytes&&pixels<=1_100_000_000,"The collection is too large to install.");
            return;
        }
        Check(count<=Limit&&bytes<=MaxBytes&&pixels<=MaxPixels,
            "Split this selection into smaller packs. Each pack can contain up to 512 entries, 512 MB of data and 180 megapixels.");
    }
    internal static void Write(string path,string name,IReadOnlyList<PackImage> images){
        Check(Path.GetExtension(path).Equals(".zip",StringComparison.OrdinalIgnoreCase),"Choose a .zip file.");
        var title=images.Select(i=>i.Slot.Collection).FirstOrDefault(t=>t!=null);
        Check(title==null||Combined(title),"Invalid collection name.");
        Limits(images.Count,images.Sum(x=>(long)x.Bytes.Length+(x.Delta?.Length??0)),images.Sum(x=>(long)x.Width*x.Height),title!=null);
        Check(images.All(i=>i.Bytes.Length<=MaxFile)&&images.Select(i=>i.Slot.File).Distinct(StringComparer.OrdinalIgnoreCase).Count()==images.Count,
            "Each image must have a different ID and be under 128 MB.");
        var models=images.Where(i=>i.Slot.Model!=null).ToArray();
        foreach(var image in models){
            if(image.ModelChange().Set.Business!=name)throw new InvalidDataException("Model belongs to a different business.");
        }
        var records=images.Select(x=>new Entry(x.Slot.Key,x.Slot.File,x.Width,x.Height,x.Mode,x.Expanded,
            x.Slot.Section,x.Slot.Title,x.Slot.Businesses,x.Slot.Shared)).ToArray();
        var metadata=JsonSerializer.SerializeToUtf8Bytes(new Manifest(title!=null?3:models.Length==0?1:2,name,records,title),new JsonSerializerOptions{WriteIndented=true});
        Check(metadata.Length<=1048576,"Pack index too large.");
        string temp=Path.Combine(Path.GetDirectoryName(path)!,".threadline-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create)){
                void Add(string file,byte[] bytes){
                    using var stream=zip.CreateEntry(file,CompressionLevel.NoCompression).Open();
                    stream.Write(bytes);
                }
                Add("threadline.json",metadata);
                foreach(var x in images)Add(x.Slot.File,x.Bytes);
                foreach(var x in models)Add(x.Slot.Model!.PatchFile,x.Delta!);
            }
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static (string Business,PackImage[] Items) Open(string path,Func<string,Dictionary<string,PackSlot>> catalog,IEnumerable<Print>? wardrobe=null){
        using var source=File.OpenRead(path);
        Check(source.Length<=MaxBytes+2_097_152,"This ZIP exceeds the business pack size limit.");
        using var zip=new ZipArchive(source,ZipArchiveMode.Read);
        Check(zip.Entries.Count<=CollectionLimit+ModelCatalog.All.Length+4,"Too many ZIP entries.");
        var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
        foreach(var e in zip.Entries){
            if((e.FullName is "World/" or "Wardrobe/" or "Models/")&&e.Length==0)continue;
            Check(files.TryAdd(e.FullName,e),"Duplicate file in this pack.");
        }
        if(!files.Remove("threadline.json",out var index))throw new InvalidDataException("Choose a ViceLine Studio business ZIP with threadline.json at the top level.");
        var manifest=JsonSerializer.Deserialize<Manifest>(Read(index,1048576),new JsonSerializerOptions{MaxDepth=8});
        if(manifest is not {Version:1 or 2 or 3,Business.Length:>0 and <=160,Textures:{ } records}||records.Length>files.Count||
            (manifest.Version==3?!Combined(manifest.Collection)||wardrobe==null:manifest.Collection!=null))
            throw new InvalidDataException("Unsupported or incomplete ViceLine Studio business pack. Keep the manifest and its original file names.");
        bool collection=manifest.Version==3;
        var slots=catalog(manifest.Business);
        var prints=collection?wardrobe!.ToDictionary(p=>p.Key):null;
        var seen=new HashSet<string>();var images=new List<PackImage>();
        long bytes=0,pixels=0;
        Limits(records.Length,0,0,collection);
        foreach(var row in records){
            if(row==null||row.Key==null||!seen.Add(row.Key))throw new InvalidDataException("Missing or duplicate pack key.");
            PackSlot? slot;
            if(collection&&row.Section=="Wardrobe collection"){
                if(!prints!.TryGetValue(row.Key,out var print)||!NameOk(row.Label)||row.Mode!="IMAGE"||
                    (print.RawPage&&!(print.Key=="2-301"&&print.Dx==99&&print.W==1024&&print.H==1024)))
                    throw new InvalidDataException("Invalid wardrobe collection print "+row.Key);
                slot=new PackSlot(print.Key,"Wardrobe collection",row.Label,Array.Empty<string>(),true,print,Collection:manifest.Collection);
            }else slots.TryGetValue(row.Key,out slot);
            if(slot==null||
                row.File!=slot.File||!files.Remove(slot.File,out var e))
                throw new InvalidDataException("Missing, duplicate or unrelated business texture. Check your game version and the ZIP contents.");
            if(slot.Model is {} model){
                if(manifest.Version<2||model.Business!=manifest.Business||row.Mode!="MODEL"||row.Expanded||
                    row.Width!=model.Width||row.Height!=model.Height||!files.Remove(model.PatchFile,out var patch)||patch.Length!=model.Size)
                    throw new InvalidDataException("Missing or incompatible model data. "+model.Title);
                bytes+=e.Length+patch.Length;pixels+=(long)model.Width*model.Height;
                Limits(records.Length,bytes,pixels,collection);
                var data=new ModelData(model,Read(patch,model.Size),Read(e,8388608));
                data.Verify();
                images.Add(PackImage.Building(slot,data));
                continue;
            }
            // The personal catalog knows the inner rectangle of 2-301. A
            // clean installation exposes the same BC7 page as a full texture.
            bool pad=slot.Collection!=null&&slot.Print?.RawPage==true;
            if(pad)Check(row.Width==801&&row.Height==1020&&!row.Expanded,"Unexpected canvas for 2-301.");
            else if(slot.World is {} t)
                Check(row.Mode=="IMAGE"&&!row.Expanded&&t.W==row.Width&&t.H==row.Height,"Incompatible world texture "+slot.Key);
            else
                Check(row.Mode is "IMAGE" or "HIDE"&&(row.Mode!="HIDE"||!row.Expanded)&&
                    Studio.PrintFits(slot.Print!,row.Width,row.Height,row.Expanded),"Incompatible clothing print "+slot.Key);
            bytes+=e.Length; pixels+=(long)row.Width*row.Height;
            Limits(records.Length,bytes,pixels,collection);
            byte[] png=Read(e,MaxFile);
            Check(png.Length>=33&&BinaryPrimitives.ReadUInt64BigEndian(png)==0x89504E470D0A1A0AUL&&
                BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(8))==13&&BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(12))==0x49484452&&
                BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16))==row.Width&&BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20))==row.Height,
                "Keep the original PNG dimensions for "+slot.File);
            var image=new PackImage(slot,row.Width,row.Height,row.Mode,row.Expanded,png);
            var decoded=image.Decode();
            if(slot.Print!=null){
                var converted=new System.Windows.Media.Imaging.FormatConvertedBitmap(decoded,System.Windows.Media.PixelFormats.Bgra32,null,0);
                Check(Pixels.Visible(converted)==(row.Mode=="IMAGE"),"Blank print and image mode disagree for "+slot.File);
                if(pad){
                    var page=new byte[1024*1024*4];
                    converted.CopyPixels(page,4096,(2*1024+117)*4);
                    var padded=BitmapSource.Create(1024,1024,96,96,System.Windows.Media.PixelFormats.Bgra32,null,page,4096);
                    image=image with{Width=1024,Height=1024,Bytes=PackImage.Encode(padded)};
                }
            }
            images.Add(image);
        }
        Check(files.Count==0,"Unexpected files in this business pack.");
        Check(!collection||images.Any(i=>i.Slot.Collection!=null),"Missing collection prints.");
        return (manifest.Business,images.ToArray());
    }
}
