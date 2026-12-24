using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Atelier;

public partial class Studio {
    // Work only with preview drafts, leaving installed prints untouched.
    private void CheckGarments(Action finish,Action<string> render,string sample){
        static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
        // A print crossing a hole in the mapped fabric would lose an edge.
        const int n=ModelView.GridSize;
        var gap=new bool[n*n];
        Check(ModelView.FitRegion(gap,1024,1024,200,200).IsEmpty,"Empty UV region");
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)gap[y*n+x]=x<n/2-2||x>n/2+2;
        var half=ModelView.FitRegion(gap,1024,1024,200,200);
        Check(half.Width>450&&half.Width==half.Height&&(half.X+half.Width<512||half.X>512),"Fit crosses UV gap");
        Models.IsChecked=true;
        GarmentType.SelectedItem="Caps";
        Search.Text="3-854";finish();
        var cap=item!;
        Check(cap.Key=="3-854"&&Fits.Items.Count>1&&fit?.Category=="Caps"&&!Extend.IsEnabled,"Full-area cap");
        CheckOriginal();
        Check(cap.VisibleLooks.All(g=>g.Category=="Caps")&&cap.VisibleLooks.Length<cap.Looks.Length,"Cap fit list");
        CycleFit(NextFit,new RoutedEventArgs());Check(fit?.Category=="Caps","Cap cycling");
        GarmentType.SelectedItem="T-shirts";
        Check(item==cap&&fit?.Category=="T-shirts"&&cap.VisibleLooks.All(g=>g.Category=="T-shirts"),"Shared print switching");
        GarmentType.SelectedItem="Bandanas";
        Check(item==null&&Fits.Items.Count==0&&Library.Items.Count==0,"Filtered zero state");
        Search.Clear();finish();
        Check(item!=null&&fit?.Category=="Bandanas","Bandana placement");
        GarmentType.SelectedItem="Caps";Search.Text="0-290";finish();
        EditLayer("3-1376");finish();
        Check(item?.Key=="3-1376"&&fit?.Category=="Caps"&&SelectedType=="Caps","Paired cap filter");
        CheckOriginal();
        Search.Clear();GarmentType.SelectedItem="T-shirts";Search.Text="3-1080";finish();
        var tee=item!;
        Check(tee.Key=="3-1080"&&tee.CanExtend&&fit?.Category=="T-shirts","T-shirt fit");
        if(installedLayout is Draft local&&!local.Expanded){
            Extend.IsChecked=true;Flush();finish();
            Scale.Value=100;Flush();PanX.Value=0;Flush();PanY.Value=0;Flush();finish();
            render("BeforeFit");
            FitClick(this,new RoutedEventArgs());finish();
            CheckBorder(tee.Pending!);
            render("AfterFit");
            var plain=camera;
            camera=new Camera(.47f,.01f,1.82f,-.08f,.12f);DrawSurface();finish();
            render("FitAngle");
            camera=plain;DrawSurface();finish();
            while(past.Count>0)Travel(false);
            finish();
        }
        // A replacement inherits an already installed expanded canvas. Exercise
        // that path and return the draft to standard size for the comparisons.
        bool inherited=installedLayout?.Expanded==true;
        ImportFile(sample);finish();
        if(inherited){
            Check(tee.Pending?.Expanded==true,"Import lost installed extended area");
            Extend.IsChecked=false;Flush();finish();
        }
        CheckOriginal();
        Check(tee.Pending?.Preview.PixelWidth==tee.BW&&tee.Pending.Preview.PixelHeight==tee.BH&&shown!.ExtraInkPixels==0,"Default area");
        int stockSize=shown!.InkPixels;
        Search.Clear();finish();render("Standard");
        Extend.IsChecked=true;Flush();finish();
        var expanded=tee.Pending!;
        Check(expanded.Expanded&&tee.FullCanvas(expanded.Preview),"Extended canvas dimensions");
        Check(shown!.ExtraInkPixels>0&&shown.InkPixels>stockSize,"No actual ink on extended fabric");
        Pixels.Save(expanded.Preview,Path.Combine(Scratch,"sample-expanded.png"));
        int afterExtend=past.Count;
        var safe=(expanded.Size,expanded.X,expanded.Y);
        Check(safe.Size>=70&&safe.Size<79&&safe.Y>80,"Fit should leave space above the collar");
        void CheckBorder(Draft d){
            var bounds=((System.Windows.Media.Imaging.CroppedBitmap)Pixels.Trim(d.Preview)).SourceRect;
            var area=tee.Area(true);
            Check(bounds.X+area.X>10&&bounds.Y+area.Y>215&&bounds.X+bounds.Width<area.Width
                &&bounds.Y+bounds.Height<area.Height,"Ink crosses a clipped edge on the red tee");
        }
        CheckBorder(expanded);
        // Check the fit against each different garment for this shared print.
        foreach(var garment in tee.Looks){
            var scene=new ModelView(garment,Array.Empty<Print>(),reader,System.Threading.CancellationToken.None);
            Check(scene.TryFit(tee,expanded.Source,out var pose)&&pose.size>0&&pose.size<=100&&Math.Abs(pose.x)<=100&&Math.Abs(pose.y)<=100,
                "Invalid fit on "+garment.item);
        }
        File.WriteAllText(Path.Combine(Scratch,"area-check.txt"),$"{tee.Key} at {safe.Size}% X={safe.X} Y={safe.Y}: original {stockSize}, expanded {shown.InkPixels}, outside old box {shown.ExtraInkPixels}. {GarmentType.Items.Count-1} garment types.");
        render("Garments");
        Guides.IsChecked=true;finish();render("UV");Guides.IsChecked=false;
        // A previously saved full-page layout must also be refitted, even
        // when its sliders already read 100%, 0, 0.
        var initialPose=camera;
        camera=new Camera(-.5f,.05f,1.35f,.03f,.03f);
        Scale.Value=100;Flush();PanX.Value=0;Flush();PanY.Value=0;Flush();
        Check((expanded.Size,expanded.X,expanded.Y)==(100,0,0),"100% layout");
        FitClick(this,new RoutedEventArgs());finish();
        Check((expanded.Size,expanded.X,expanded.Y)==safe,"Refit at 100% after rotating");
        camera=initialPose;DrawSurface();finish();
        var retry=LoadDraft(sample);
        Check((retry.Size,retry.X,retry.Y)==safe,"Replacement lost extended fit");
        CheckBorder(expanded);
        Travel(false);Check(item!.Pending?.Size==100,"Undo safe fit");
        Travel(true);Check(tee.Pending?.Size==safe.Size,"Redo safe fit");
        int steps=past.Count;
        FitClick(this,new RoutedEventArgs());Check(past.Count==steps,"Duplicate fit history");
        // Retain just the initial import and extension for the queue test.
        while(past.Count>afterExtend)Travel(false);
        finish();
        Queue.IsChecked=true;Check(Library.Items.Count==1&&item==tee,"Filtered queue");
        Scale.Value=300;Flush();finish();
        Check(tee.Pending!.Size==300&&tee.FullCanvas(tee.Pending.Preview)&&Pixels.Visible(tee.Pending.Preview),"Maximum zoom");
        Travel(false);
        Scale.Value=150;Flush();finish();
        Check(tee.Pending!.Size==150&&tee.FullCanvas(tee.Pending.Preview)&&CropHint.Visibility==Visibility.Visible,"Oversize canvas");
        PanX.Value=65;Flush();Check(tee.Pending.X==65,"Pan cropped image");
        FitClick(this,new RoutedEventArgs());finish();
        Check((tee.Pending.Size,tee.Pending.X,tee.Pending.Y)==safe&&tee.Pending.Expanded,"Fit expanded art");
        CheckBorder(tee.Pending);
        GarmentType.SelectedItem="Caps";Check(item==null,"Unrelated queued garment");
        Travel(false);finish();
        Check(item==tee&&fit?.Category=="T-shirts"&&tee.Pending.Size==150&&tee.Pending.X==65,"Undo across types");
        Travel(false);Travel(false);Travel(false);finish();
        Check(tee.Pending?.Expanded==false&&tee.Pending.Size==100&&shown!.ExtraInkPixels==0,"Undo expansion");
        Travel(true);finish();Check(tee.Pending?.Expanded==true&&shown!.ExtraInkPixels>0,"Redo expansion");
        Travel(false);Travel(false);
        if(inherited)Travel(false);
        Check(rows.All(p=>p.Pending==null),"Garment checks left edits");
        GarmentType.SelectedIndex=0;Models.IsChecked=true;Search.Clear();Populate(tee);finish();
        Check(item==tee&&Fits.Items.Count==tee.Looks.Length,"Restore all fits");
        past.Clear();future.Clear();Buttons();
    }
}
