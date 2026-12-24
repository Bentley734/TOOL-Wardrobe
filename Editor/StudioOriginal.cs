using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Atelier;

public partial class Studio {
    private bool savingOriginal;

    private static string OriginalName(Print print){
        var invalid=Path.GetInvalidFileNameChars();
        var label=new string(print.Label.Select(c=>invalid.Contains(c)?'-':c).Take(80).ToArray()).Trim();
        return $"{print.Key} - {label} - original.png";
    }

    private async void SaveOriginalClick(object sender,RoutedEventArgs e){
        if(item==null||busy||savingOriginal)return;
        var print=item;
        var garment=fit;
        var filter="Original texture PNG|*.png";
        if(!print.RawPage&&print.Dx==98){
            var style=OriginalPalette(print,garment).Any(c=>c>>24!=0)?"garment colors":"white ink";
            filter=$"Editable PNG ({style})|*.png|Raw mask PNG (original channels)|*.png";
        }
        var dialog=new SaveFileDialog{
            Title=$"Save original print {print.Key}  ·  {print.W} × {print.H}",
            FileName=OriginalName(print),Filter=filter,DefaultExt=".png",AddExtension=true,OverwritePrompt=true
        };
        if(dialog.ShowDialog(this)!=true)return;
        var path=dialog.FileName;
        bool raw=dialog.FilterIndex==2;
        savingOriginal=true;SaveOriginal.IsEnabled=false;
        try{
            Status.Text="Reading original print "+print.Key+"…";
            await Task.Run(()=>WriteOriginal(print,garment,path,raw));
            Status.Text=$"Saved {print.Key}  ·  {print.W} × {print.H}  ·  {Path.GetFileName(path)}";
        }catch(Exception ex){Error(ex);}
        finally{savingOriginal=false;SaveOriginal.IsEnabled=true;}
    }

    private static uint[] OriginalPalette(Print print,Look? garment)=>
        garment?.All.FirstOrDefault(d=>d.Key==print.Key&&d.Direct&&(d.flags&4096)==0)?.colours??Array.Empty<uint>();

    private static void WriteOriginal(Print print,Look? garment,string path,bool raw){
        if(!Path.GetExtension(path).Equals(".png",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a .png file.");
        // Write beside the destination. A failed decode must never truncate a previous export.
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,$".threadline-{Guid.NewGuid():N}.tmp");
        try{
            Packs.Run("editor-original",temp,print.N.ToString(),print.K.ToString());
            var page=Pixels.Load(temp);
            if(page.PixelWidth!=print.W||page.PixelHeight!=print.H)
                throw new InvalidDataException("The original texture has unexpected dimensions.");
            if(!print.RawPage&&print.Dx==98&&!raw)
                Pixels.Save(ColorOriginal(page,new StockInks(OriginalPalette(print,garment))),temp);
            File.Move(temp,path,true);
        }finally{File.Delete(temp);}
    }

    // Use the same palette as the model, with no lighting, fabric or other layers.
    // The renderer uses premultiplied channels. Return straight RGBA for paint programs.
    private static BitmapSource ColorOriginal(BitmapSource page,StockInks inks){
        int w=page.PixelWidth,h=page.PixelHeight;
        var data=new byte[w*h*4];
        var source=new FormatConvertedBitmap(page,PixelFormats.Bgra32,null,0);
        source.CopyPixels(data,w*4,0);
        static byte Channel(float value)=>(byte)Math.Clamp(MathF.Round(value),0,255);
        for(int i=0;i<data.Length;i+=4){
            float alpha=data[i+3];
            if(alpha==0){data[i]=data[i+1]=data[i+2]=0;continue;}
            var input=new Vector4(data[i+2],data[i+1],data[i],255)*(alpha/255f);
            var px=inks.Sample(input);
            float factor=px.W>0?255f/px.W:0;
            data[i]=Channel(px.Z*factor);
            data[i+1]=Channel(px.Y*factor);
            data[i+2]=Channel(px.X*factor);
            data[i+3]=Channel(px.W);
        }
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,data,w*4);
        result.Freeze();
        return result;
    }
}
