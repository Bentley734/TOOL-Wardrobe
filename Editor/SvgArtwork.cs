using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace Atelier;

internal static class SvgArtwork {
    // Render above print resolution for smooth edges. Keep the intermediate PNG
    // in memory so browsing a folder never creates files alongside the originals.
    internal static BitmapSource Load(string file,int maximum){
        string renderer=Path.Combine(Packs.Editor,"threadline-svg.exe");
        if(!File.Exists(renderer))throw new IOException("Missing SVG converter. Extract the complete ViceLine Studio release.");
        var launch=new ProcessStartInfo(renderer){
            WorkingDirectory=Packs.Editor,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        launch.ArgumentList.Add(Path.GetFullPath(file));
        launch.ArgumentList.Add(Math.Clamp(maximum,1,4096).ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var process=Process.Start(launch)??throw new IOException("Cannot start the SVG converter.");
        using var png=new MemoryStream();
        var output=process.StandardOutput.BaseStream.CopyToAsync(png);
        var error=process.StandardError.ReadToEndAsync();
        if(!process.WaitForExit(15000)){
            try{process.Kill(entireProcessTree:true);}catch(InvalidOperationException){}
            process.WaitForExit();
            throw new InvalidDataException("SVG conversion timed out. Simplify the artwork or export a PNG.");
        }
        output.GetAwaiter().GetResult();
        string message=error.GetAwaiter().GetResult().Trim();
        if(process.ExitCode!=0||png.Length==0)throw new InvalidDataException(
            process.ExitCode==1&&message.Length>0?message:"Could not render this SVG. Try exporting a standalone SVG or PNG.");
        png.Position=0;
        var frame=new PngBitmapDecoder(png,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();
        return frame;
    }
}
