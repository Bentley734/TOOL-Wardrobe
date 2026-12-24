using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

public partial class Studio {
    private sealed record PackPrint(string Key,string[] Roles,string[] Businesses,bool Employee,
        string Mode,int Width,int Height,bool Expanded,byte[] Png);

    // Only explicit installations are custom. Neither a library thumbnail nor a
    // preview-only eye toggle is evidence that the player changed a print.
    private bool InstalledPrint(Print p)=>state.Changes.TryGetValue(p.Key,out var value)&&value!="STOCK";

    internal static bool PrintFits(Print p,int width,int height,bool expanded){
        var area=p.Area(expanded);
        return (!expanded||p.CanExtend)&&width==area.Width&&height==area.Height;
    }

    // Resolve the bounds against this game's record before decoding. Copy just
    // the pixels so no source metadata or private file paths travel with art.
    private static BitmapSource PrintCanvas(Print p,byte[] png){
        if(png.Length<33||png.Length>32_000_000||
            BinaryPrimitives.ReadUInt64BigEndian(png)!=0x89504E470D0A1A0AUL||
            BinaryPrimitives.ReadUInt64BigEndian(png.AsSpan(8))!=0x0000000D49484452UL)
            throw new InvalidDataException("Invalid print PNG for "+p.Key);
        int w=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)),h=BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        if(!PrintFits(p,w,h,false)&&!PrintFits(p,w,h,true))
            throw new InvalidDataException("The print canvas does not fit "+p.Key);
        using var stream=new MemoryStream(png,false);
        var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
        if(decoder.Frames.Count!=1||decoder.Frames[0].PixelWidth!=w||decoder.Frames[0].PixelHeight!=h)
            throw new InvalidDataException("Unexpected print dimensions for "+p.Key);
        var src=new FormatConvertedBitmap(decoder.Frames[0],PixelFormats.Bgra32,null,0);
        var pixels=new byte[checked(w*h*4)];
        src.CopyPixels(pixels,w*4,0);
        var canvas=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
        canvas.Freeze();
        return canvas;
    }

    private static BitmapSource SavedCanvas(Print p,string id){
        string path=Packs.Saved(id,p.Key);
        for(string? part=path;part!=null;part=Path.GetDirectoryName(part)){
            if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked history paths are unsupported for "+p.Key);
            if(part==Packs.Editor)break;
        }
        if(new FileInfo(path).Length>32_000_000)throw new InvalidDataException("Print too large for "+p.Key);
        return PrintCanvas(p,File.ReadAllBytes(path));
    }

    private PackPrint[] PackPrints(Company company,bool includeQueued=false){
        var active=Packs.Current();
        if(active.Last!=state.Last||!active.Hashes.SequenceEqual(state.Hashes))
            throw new IOException("The installed prints changed. Reopen ViceLine Studio before exporting.");
        var results=new List<PackPrint>();
        foreach(var linked in company.Garments.GroupBy(u=>u.Print.Key).OrderBy(g=>g.Key,StringComparer.Ordinal)){
            var p=linked.First().Print;
            var draft=includeQueued?p.Pending:null;
            if(draft==null?!InstalledPrint(p):draft.Mode is not ("IMAGE" or "HIDE"))continue;
            bool blank=(draft?.Mode??p.Installed)=="HIDE";
            var canvas=blank?Pixels.Blank(p.BW,p.BH):draft?.Preview??SavedCanvas(p,p.Installed);
            bool expanded=p.FullCanvas(canvas);
            int w=canvas.PixelWidth,h=canvas.PixelHeight;
            if(!PrintFits(p,w,h,expanded)||(!blank&&!Pixels.Visible(canvas)))
                throw new InvalidDataException("Invalid or empty print for "+p.Key);
            using var stream=new MemoryStream();
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(canvas));
            encoder.Save(stream);
            var businesses=companies.Values.Where(c=>c.Garments.Any(u=>u.Print.Key==p.Key))
                .Select(c=>c.Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
            results.Add(new PackPrint(p.Key,linked.Select(u=>u.Role).Distinct().ToArray(),businesses,
                linked.Any(u=>u.Employee),blank?"HIDE":"IMAGE",w,h,expanded,stream.ToArray()));
        }
        return results.ToArray();
    }

    // A saved canvas includes placement and transparent padding. Use it as
    // the preview and installation image, retaining crop controls for edits.
    private void QueuePackPrints(PackPrint[] prints){
        if(prints.Length==0)return;
        var library=rows.ToDictionary(p=>p.Key);
        var staged=new List<(Print Target,Draft Draft)>();
        foreach(var entry in prints){
            if(!library.Remove(entry.Key,out var p)||entry.Mode is not ("IMAGE" or "HIDE")||
                !PrintFits(p,entry.Width,entry.Height,entry.Expanded)||entry.Mode=="HIDE"&&entry.Expanded)
                throw new InvalidDataException("Duplicate or incompatible print "+entry.Key);
            if(p.Pending!=null)throw new InvalidOperationException("Print "+p.Key+" already has a queued edit.");
            var canvas=PrintCanvas(p,entry.Png);
            if(canvas.PixelWidth!=entry.Width||canvas.PixelHeight!=entry.Height||
                (entry.Mode=="HIDE"&&Pixels.Visible(canvas)))
                throw new InvalidDataException("Print data does not match its description for "+p.Key);
            var d=entry.Mode=="HIDE"?new Draft{Mode="HIDE",Source=canvas,Preview=canvas}:Pixels.FromCanvas(canvas);
            d.Expanded=entry.Expanded;
            d.File=entry.Mode=="HIDE"?"Blank from business pack":"Business pack";
            staged.Add((p,d));
        }
        gesture=null;future.Clear();
        foreach(var (p,d) in staged){
            Push(past,SnapshotOf("business pack print",p,p==item?fit:null));
            p.Pending=d;
        }
        foreach(var (p,_) in staged)p.Refresh();
        if(Queue.IsChecked==true)Populate();
        if(staged.Any(pair=>pair.Target==item))SyncEdit();
        RefreshLayers();Buttons();
    }
}
