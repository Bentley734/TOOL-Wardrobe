using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

// Local working documents store the actual source and the placed canvas. A
// project never references the user's artwork folder, game paths or offsets.
internal sealed record ProjectItem(string Kind,string Key,string Mode,string Label,
    double Size=100,double X=0,double Y=0,int Option=0,bool Flag=false,string? Base=null){
    [JsonIgnore] internal BitmapSource? Source {get;set;}
    [JsonIgnore] internal BitmapSource? Canvas {get;set;}
    [JsonIgnore] internal byte[]? Data {get;set;}
    [JsonIgnore] internal byte[]? Reference {get;set;}
}
internal sealed record ProjectDoc(int Version,string Name,DateTime SavedUtc,bool Recovery,ProjectItem[] Items){
    internal static string Summary(ProjectItem[] items)=>items.Length==0?"No unfinished edits":
        string.Join("    ·    ",items.GroupBy(i=>i.Kind).Select(g=>{
            var unit=g.Key switch{"Wardrobe"=>"print","World"=>"world texture","Models"=>"model group",_=>"archive edit"};
            return g.Count()+" "+unit+(g.Count()==1?"":"s");
        }));
}
internal sealed record ProjectFile(string Path,ProjectDoc Doc);

internal sealed class ProjectDisk {
    internal readonly string Folder;
    internal string Recovery=>Path.Combine(Folder,"session.vlproject");
    internal ProjectDisk(string folder)=>Folder=folder;
    internal string NewPath()=>Path.Combine(Folder,Guid.NewGuid().ToString("N")+".vlproject");
    internal static bool ValidName(string? s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=72&&!s.Any(char.IsControl);
    private static void Require(bool ok){
        if(!ok)throw new InvalidDataException("This project is incomplete or incompatible with this version of ViceLine Studio.");
    }
    private void CheckPath(string path){
        Require(Path.GetDirectoryName(path)==Folder&&Path.GetExtension(path)==".vlproject");
        if(Directory.Exists(Folder))Require(!File.GetAttributes(Folder).HasFlag(FileAttributes.ReparsePoint));
        if(File.Exists(path))Require(!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint));
    }
    internal void Park(){
        CheckPath(Recovery);
        if(File.Exists(Recovery))File.Move(Recovery,NewPath());
    }
    internal void ClearSession(){
        CheckPath(Recovery);
        if(File.Exists(Recovery))File.Delete(Recovery);
    }
    internal IEnumerable<ProjectFile> Files(){
        if(!Directory.Exists(Folder))yield break;
        foreach(var path in Directory.EnumerateFiles(Folder,"*.vlproject")){
            if(path==Recovery)continue;
            ProjectDoc? doc;
            try{doc=Read(path,false);}
            catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException){continue;}
            yield return new ProjectFile(path,doc);
        }
    }
    // Fixed, numbered archive entries. Never extract a file or use paths from
    // the manifest. Each payload has a digest for detecting damaged projects.
    private static void Put(ZipArchive zip,string name,byte[] data){
        using var stream=zip.CreateEntry(name,CompressionLevel.Fastest).Open();
        stream.Write(SHA256.HashData(data));stream.Write(data);
    }
    private static byte[] Get(ZipArchive zip,string name,long limit){
        var entry=zip.GetEntry(name)??throw new InvalidDataException("Project data is missing.");
        Require(entry.Length>=32&&entry.Length-32<=limit);
        using var reader=new BinaryReader(entry.Open());
        var digest=reader.ReadBytes(32);
        var data=reader.ReadBytes((int)entry.Length-32);
        Require(data.Length==entry.Length-32&&SHA256.HashData(data).SequenceEqual(digest));
        return data;
    }
    // Preserve straight alpha (including colors under a zero-alpha mask) and
    // premultiplied canvases without another round of PNG conversions.
    private static void Image(ZipArchive zip,string name,BitmapSource bitmap){
        bool premultiplied=bitmap.Format==PixelFormats.Pbgra32;
        if(!premultiplied&&bitmap.Format!=PixelFormats.Bgra32)
            bitmap=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int w=bitmap.PixelWidth,h=bitmap.PixelHeight;
        int bytes=checked(w*h*4);
        var data=new byte[bytes+9];
        BitConverter.TryWriteBytes(data.AsSpan(0,4),w);
        BitConverter.TryWriteBytes(data.AsSpan(4,4),h);
        data[8]=(byte)(premultiplied?1:0);
        bitmap.CopyPixels(data,w*4,9);
        Put(zip,name,data);
    }
    private static BitmapSource ReadImage(ZipArchive zip,string name,ref long remaining){
        var data=Get(zip,name,Math.Min(272_000_009,remaining));
        remaining-=data.Length;
        Require(data.Length>=9);
        int w=BitConverter.ToInt32(data,0),h=BitConverter.ToInt32(data,4);
        Require(w is >0 and <=16384&&h is >0 and <=16384&&data[8]<=1&&4L*w*h==data.Length-9);
        var format=data[8]==1?PixelFormats.Pbgra32:PixelFormats.Bgra32;
        Buffer.BlockCopy(data,9,data,0,data.Length-9);
        var image=BitmapSource.Create(w,h,96,96,format,null,data,w*4);
        image.Freeze();return image;
    }
    internal ProjectDoc Read(string path,bool full=true){
        CheckPath(path);
        using var archive=ZipFile.OpenRead(path);
        var doc=JsonSerializer.Deserialize<ProjectDoc>(Get(archive,"project.json",8_388_608))
            ??throw new InvalidDataException("Empty project.");
        Require(doc.Version==1&&ValidName(doc.Name)&&doc.Items is {Length:>0 and <=8192});
        long remaining=2_147_483_648L;
        var used=new HashSet<(string,string)>();
        for(int n=0;n<doc.Items.Length;n++){
            var i=doc.Items[n]??throw new InvalidDataException("Missing project edit.");
            Require(i.Kind is "Wardrobe" or "World" or "Models" or "Archive"&&
                i.Key is {Length:>0 and <=8192}&&i.Mode is {Length:>0 and <=16}&&i.Label is {Length:<=2048}&&
                used.Add((i.Kind,i.Key))&&i.Size is >0 and <=300&&i.X is >=-100.01 and <=100.01&&i.Y is >=-100.01 and <=100.01);
            if(!full)continue;
            string prefix="edits/"+n+"/";
            switch(i.Kind){
                case "Wardrobe":
                    if(i.Mode is not ("STOCK" or "HIDE")){
                        i.Source=ReadImage(archive,prefix+"source",ref remaining);
                        i.Canvas=i.Mode=="IMAGE"?ReadImage(archive,prefix+"canvas",ref remaining):i.Source;
                    }
                    break;
                case "World":
                    if(i.Mode=="IMAGE")i.Source=ReadImage(archive,prefix+"source",ref remaining);
                    break;
                case "Models":
                    i.Reference=Get(archive,prefix+"reference",8*1024*1024);
                    i.Data=Get(archive,prefix+"delta",Math.Min(remaining,128*1024*1024));
                    remaining-=i.Reference.Length+i.Data.Length;break;
                case "Archive":
                    i.Data=Get(archive,prefix+"record",Math.Min(remaining,64*1024*1024));
                    remaining-=i.Data.Length;break;
            }
        }
        return doc;
    }
    internal void Write(string path,string name,bool recovery,ProjectItem[] items){
        CheckPath(path);
        Require(ValidName(name)&&items.Length is >0 and <=8192);
        var doc=new ProjectDoc(1,name,DateTime.UtcNow,recovery,items);
        var metadata=JsonSerializer.SerializeToUtf8Bytes(doc);
        Require(metadata.Length<=8_388_608);
        Directory.CreateDirectory(Folder);
        string temp=NewPath()+".part";
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true)){
                    long size=0;
                    for(int n=0;n<items.Length;n++){
                        var i=items[n];string prefix="edits/"+n+"/";
                        if(i.Source!=null){
                            Image(zip,prefix+"source",i.Source);
                            size+=9+4L*i.Source.PixelWidth*i.Source.PixelHeight;
                        }
                        if(i.Kind=="Wardrobe"&&i.Mode=="IMAGE"){
                            Image(zip,prefix+"canvas",i.Canvas!);
                            size+=9+4L*i.Canvas!.PixelWidth*i.Canvas.PixelHeight;
                        }
                        if(i.Data!=null){
                            Put(zip,prefix+(i.Kind=="Models"?"delta":"record"),i.Data);
                            size+=i.Data.Length;
                        }
                        if(i.Reference!=null){Put(zip,prefix+"reference",i.Reference);size+=i.Reference.Length;}
                        if(size>2_147_483_648L)throw new IOException("The project exceeds 2 GB of uncompressed artwork. Save fewer drafts together.");
                    }
                    Put(zip,"project.json",metadata);
                }
                output.Flush(true);
            }
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

public partial class Studio {
    private static readonly string[] AllowedProjectModes={"IMAGE","STOCK","HIDE","TOOL"};
}

