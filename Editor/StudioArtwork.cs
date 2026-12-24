using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;

namespace Atelier;

public partial class Studio {
    private sealed record FolderOwner(IntPtr Handle) : Forms.IWin32Window;
    private static readonly string[] supported={".svg",".png",".jpg",".jpeg",".webp",".bmp",".tif",".tiff"};
    private string[] artwork=Array.Empty<string>();
    private string artDir="";
    private int artIndex=-1;
    private Draft? trial;
    private bool comparedOriginal;
    private static string Preference=>Path.Combine(Packs.Editor,"artwork-folder.txt");

    private void InitArtwork(){
        var folder=Path.Combine(Packs.Root,"Artwork");
        try{
            if(File.Exists(Preference)){
                string stored=File.ReadAllText(Preference);
                if(Path.IsPathFullyQualified(stored)&&!stored.StartsWith(@"\\")&&Directory.Exists(stored))folder=stored;
            }
            if(Directory.Exists(folder))SetFolder(folder,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        UpdateStrip();
    }
    private void ChooseArtClick(object sender,RoutedEventArgs e){
        using var dialog=new Forms.FolderBrowserDialog{
            Description="Choose artwork to try on this print", UseDescriptionForTitle=true,
            SelectedPath=artDir, ShowNewFolderButton=false};
        if(dialog.ShowDialog(new FolderOwner(new WindowInteropHelper(this).Handle))==Forms.DialogResult.OK)
            SetFolder(dialog.SelectedPath,true);
    }
    private void SetFolder(string path,bool show){
        string[] list;
        try{
            list=Directory.EnumerateFiles(path).Where(p=>supported.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase))
                .OrderBy(p=>Path.GetFileName(p),StringComparer.OrdinalIgnoreCase).ToArray();
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException){
            Status.Text="Could not read that folder. Choose another artwork folder.";return;
        }
        if(list.Length==0){Status.Text="No images found. Try SVG, PNG, JPG, WebP, BMP or TIFF.";return;}
        if(trial!=null)CancelTrial();
        artDir=path;artwork=list;artIndex=-1;
        if(show){
            try{File.WriteAllText(Preference,path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        UpdateStrip();
        if(show&&item!=null)CycleArtwork(1);
    }
    private void UpdateStrip(){
        bool any=artwork.Length>0,live=trial!=null;
        string folder=any?new DirectoryInfo(artDir).Name:"";
        ArtThumbBox.Visibility=live?Visibility.Visible:Visibility.Collapsed;
        ArtThumb.Source=trial?.Source;
        ArtName.Text=live?trial!.File:any?folder:"Choose artwork folder";
        ArtCount.Text=live?$"{artIndex+1} of {artwork.Length}   ·   Preview only":
            any?$"{artwork.Length} {(artwork.Length==1?"image":"images")}   ·   Click to preview":"Browse images on this print";
        ArtFile.ToolTip=live?artwork[artIndex]:any?artDir:"Choose an artwork folder";
        PrevArt.IsEnabled=NextArt.IsEnabled=any&&item!=null;
        UseArt.Visibility=CancelArt.Visibility=live?Visibility.Visible:Visibility.Collapsed;
        UseArt.IsEnabled=live&&After.IsChecked==true;
    }
    private void OpenArt(object sender,RoutedEventArgs e){
        if(artwork.Length==0)ChooseArtClick(sender,e);
        else if(trial!=null)After.IsChecked=true;
        else CycleArtwork(0);
    }
    private void StepArt(object sender,RoutedEventArgs e)=>CycleArtwork(sender==PrevArt?-1:1);
    private Draft LoadDraft(string path){
        bool expand=item!.CanExtend&&(trial??item.Pending??installedLayout)?.Expanded==true;
        var area=item.Area(expand);
        var source=Path.GetExtension(path).Equals(".svg",StringComparison.OrdinalIgnoreCase)
            ?SvgArtwork.Load(path,Math.Clamp(2*Math.Max(area.Width,area.Height),1024,4096))
            :Pixels.Load(path);
        // A raw page may encode material weights in RGB even where alpha
        // is zero. Avoid cropping and WPF's premultiplied drawing surface.
        if(item.RawPage){
            BitmapSource page=source;
            if(source.PixelWidth!=item.W||source.PixelHeight!=item.H){
                page=new TransformedBitmap(source,new System.Windows.Media.ScaleTransform(
                    (double)item.W/source.PixelWidth,(double)item.H/source.PixelHeight));
                page.Freeze();
                if(page.PixelWidth!=item.W||page.PixelHeight!=item.H)
                    throw new InvalidDataException($"Use an image sized {item.W} × {item.H}.");
            }
            return new Draft{Source=source,Preview=page,File=Path.GetFileName(path)};
        }
        var d=new Draft{Source=Pixels.Trim(source),File=Path.GetFileName(path),Expanded=expand};
        if(!Placement(item,d.Source,d.Expanded,out var position))throw new InvalidOperationException(Status.Text);
        (d.Size,d.X,d.Y)=position;
        d.Preview=Pixels.Fit(item,d);
        if(!Pixels.Visible(d.Preview))throw new InvalidDataException("This image has no visible ink at this size.");
        return d;
    }
    private void CycleArtwork(int delta){
        if(busy||item==null||artwork.Length==0)return;
        Flush();
        int count=artwork.Length;
        int index=artIndex<0?(delta<0?count-1:0):(artIndex+delta+count)%count;
        for(int i=0;i<count;i++,index=(index+(delta<0?-1:1)+count)%count){
            Draft candidate;
            try{candidate=LoadDraft(artwork[index]);}
            catch(InvalidOperationException ex){Status.Text=ex.Message;return;}
            catch(Exception ex)when(ex is IOException or InvalidDataException or ArgumentException or FormatException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException){continue;}
            if(trial==null)comparedOriginal=Before.IsChecked==true;
            trial=candidate;artIndex=index;
            block=true;After.IsChecked=true;block=false;
            SyncEdit();RefreshLayers();UpdateStrip();
            Status.Text=(i>0?"Skipped unreadable images. ":"")+"Use image to queue this print. Escape returns to the previous artwork.";
            return;
        }
        Status.Text="No readable images in this folder. Choose another folder or refresh it.";
    }
    private void CancelTrial(){
        if(trial==null)return;
        trial=null;
        block=true;if(comparedOriginal)Before.IsChecked=true;else After.IsChecked=true;block=false;
        SyncEdit();RefreshLayers();UpdateStrip();
        Status.Text="Preview closed. Your queue is unchanged.";
    }
    private void CancelArtClick(object sender,RoutedEventArgs e)=>CancelTrial();
    private void UseArtClick(object sender,RoutedEventArgs e){
        if(trial==null||busy||item==null||Before.IsChecked==true)return;
        var chosen=trial;
        CancelTrial();QueueArtwork(chosen);
    }
    private void QueueArtwork(Draft d){
        if(item==null)return;
        Flush();Remember("replacement");RevealActive();item.Pending=d;
        After.IsChecked=true;SyncEdit();RefreshList();
        Status.Text=item.RawPage?"Queued full texture "+item.Key:"Queued "+item.Key+"   ·   Adjust size or ink, or choose another print.";
    }
}
