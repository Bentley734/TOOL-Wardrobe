using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;
internal sealed class Draft {
    public string Mode="IMAGE", File="";
    public BitmapSource Source=null!,Preview=null!;
    public int Ink;
    public bool Expanded;
    public Draft Copy()=>(Draft)MemberwiseClone();
    public double Size=100,X,Y;
}

internal static class Pixels {
    public static BitmapSource Load(string path,int maximum=4096){
        if(new FileInfo(path).Length>100_000_000)throw new InvalidDataException("Choose a file under 100 MB.");
        if(Path.GetExtension(path).Equals(".webp",StringComparison.OrdinalIgnoreCase)){
            Directory.CreateDirectory(Path.Combine(Packs.Editor,"Preview"));
            Packs.Run("editor-webp",Path.GetFullPath(path));
            path=Path.Combine(Packs.Editor,"Preview","webp.png");
        }
        using var file=File.OpenRead(path);
        var meta=BitmapDecoder.Create(file,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
        int w=meta.PixelWidth,h=meta.PixelHeight;
        if(w<1||h<1||w>16384||h>16384||(long)w*h>68000000)throw new InvalidDataException("Choose an image under 68 megapixels and 16,384 pixels per side.");
        file.Position=0;
        var bmp=new BitmapImage();bmp.BeginInit(); bmp.StreamSource=file;
        bmp.CacheOption=BitmapCacheOption.OnLoad;
        bmp.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
        if(Math.Max(w,h)>maximum){
            if(w>=h)bmp.DecodePixelWidth=maximum;
            else bmp.DecodePixelHeight=maximum;
        }
        bmp.EndInit();bmp.Freeze();
        return bmp;
    }
    public static BitmapSource Blank(int width,int height){
        var blank=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,new int[width*height],width*4);
        blank.Freeze();return blank;
    }
    public static bool Visible(BitmapSource image){
        int stride=image.PixelWidth*4;
        var data=new byte[stride*image.PixelHeight];
        image.CopyPixels(data,stride,0);
        for(int i=3;i<data.Length;i+=4)if(data[i]>0)return true;
        return false;
    }
    public static BitmapSource Trim(BitmapSource image){
        var src=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
        int w=src.PixelWidth,h=src.PixelHeight,x0=w,y0=h,x1=0,y1=0;
        var data=new byte[w*h*4];src.CopyPixels(data,4*w,0);
        for(int i=3;i<data.Length;i+=4)if(data[i]!=0){
            int x=(i/4)%w,y=i/(4*w);x0=Math.Min(x0,x);y0=Math.Min(y0,y);x1=Math.Max(x1,x+1);y1=Math.Max(y1,y+1);
        }
        if(x0>=x1||y0>=y1)throw new InvalidDataException("This image is fully transparent. Choose one with visible pixels.");
        var cut=new CroppedBitmap(src,new Int32Rect(x0,y0,x1-x0,y1-y0));cut.Freeze();return cut;
    }
    // Installed custom art is already laid out on the printable canvas. Recover
    // its offsets and size before adjusting to avoid fitting the padding twice.
    internal static Draft FromCanvas(BitmapSource canvas){
        var source=(CroppedBitmap)Trim(canvas);
        var rect=source.SourceRect;
        double w=canvas.PixelWidth,h=canvas.PixelHeight;
        return new Draft{Preview=canvas,Source=source,File="Installed print",
            Size=100*Math.Max(rect.Width/w,rect.Height/h),
            X=w==rect.Width?0:200*rect.X/(w-rect.Width)-100,
            Y=h==rect.Height?0:200*rect.Y/(h-rect.Height)-100};
    }
    public static BitmapSource Fit(Print r,Draft d){
        var area=r.Area(d.Expanded);
        int w=area.Width,h=area.Height;
        double factor=Math.Min((double)w/d.Source.PixelWidth,(double)h/d.Source.PixelHeight)*d.Size/100.0;
        // Draw to a fixed-size target. Oversize art is clipped, never stretched.
        int dw=Math.Max(1,(int)Math.Round(d.Source.PixelWidth*factor));
        int dh=Math.Max(1,(int)Math.Round(d.Source.PixelHeight*factor));
        static int Move(int gap,double pan)=>(int)Math.Round((gap+Math.Abs(gap)*pan/100)/2);
        int x=Move(w-dw,d.X),y=Move(h-dh,d.Y);
        var canvas=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(canvas,BitmapScalingMode.HighQuality);
        using(var dc=canvas.RenderOpen())dc.DrawImage(d.Source,new Rect(x,y,dw,dh));
        var png=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        png.Render(canvas);png.Freeze();
        if(d.Ink==0)return png;
        var bytes=new byte[w*h*4];png.CopyPixels(bytes,w*4,0);
        for(int pos=0;pos<bytes.Length;pos+=4)bytes[pos]=bytes[pos+1]=bytes[pos+2]=d.Ink==1?bytes[pos+3]:(byte)0;
        var tinted=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,bytes,w*4);
        tinted.Freeze();return tinted;
    }
    public static void Save(BitmapSource bmp,string path){
        using var f=new FileStream(path,FileMode.Create,FileAccess.Write,FileShare.None);
        var writer=new PngBitmapEncoder();writer.Frames.Add(BitmapFrame.Create(bmp));writer.Save(f);
    }
}

