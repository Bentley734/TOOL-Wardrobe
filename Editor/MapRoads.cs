using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

namespace Atelier;

// Only the branch directory ships with the editor. The road layer is rebuilt
// from the user's local levels archive and cached separately from object setup.
internal static class MapRoads {
    internal sealed record Tile(int Layer,StreamGeometry Shape,Rect Bounds);
    private readonly record struct Node(float X,float Y,int Layer);
    private readonly record struct Edge(float X,float Y,float U,float V,int Layer);
    private const int Version=1;
    private static Node ReadNode(JsonElement n){
        var p=n.GetProperty("p");
        // Two sentinel records have null coordinates. Keep their indices so
        // the graph references remain stable, but never draw their links.
        if(p[0].ValueKind!=JsonValueKind.Number||p[1].ValueKind!=JsonValueKind.Number)return new Node(0,0,-1);
        int layer=n.TryGetProperty("road_class_name",out var c)?c.GetString() switch{
            "Expressway" or "Highway"=>3,"A" or "B"=>2,"C" or "Offroad"=>1,
            "TrainTrack"=>-1,_=>0
        }:0;
        if(n.GetProperty("flag_names").EnumerateArray().Any(f=>f.GetString()=="WaterNode"))layer=-1;
        return new Node(p[0].GetSingle(),p[1].GetSingle(),layer);
    }
    private static List<Edge> FromGraph(string path){
        using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
        var nodes=doc.RootElement.GetProperty("nodes").EnumerateArray().Select(ReadNode).ToArray();
        var edges=new List<Edge>();
        var seen=new HashSet<(int,int)>();
        foreach(var l in doc.RootElement.GetProperty("links").EnumerateArray()){
            int a=l.GetProperty("from").GetInt32(),b=l.GetProperty("to").GetInt32();
            if(a==b||!seen.Add((Math.Min(a,b),Math.Max(a,b))))continue;
            var start=nodes[a];var end=nodes[b];
            int layer=Math.Min(start.Layer,end.Layer);
            if(layer>=0)edges.Add(new Edge(start.X,start.Y,end.X,end.Y,layer));
        }
        if(edges.Count==0)throw new InvalidDataException("No roads matched the game version.");
        return edges;
    }
    private static Tile[] Tiles(List<Edge> edges){
        // Group by region to avoid submitting every street when zoomed in.
        return edges.GroupBy(e=>((int)Math.Floor(e.X/800),(int)Math.Floor(e.Y/800),e.Layer))
            .OrderBy(g=>g.Key.Layer).Select(g=>{
                var path=new StreamGeometry();
                using(var dc=path.Open()){
                    foreach(var e in g){
                        dc.BeginFigure(new Point(e.X,-e.Y),false,false);
                        dc.LineTo(new Point(e.U,-e.V),true,false);
                    }
                }
                path.Freeze();
                return new Tile(g.Key.Layer,path,path.Bounds);
            }).ToArray();
    }
    private static List<Edge>? Cached(string path){
        if(!File.Exists(path))return null;
        try{
            using var r=new BinaryReader(File.OpenRead(path));
            if(r.ReadInt32()!=Version)return null;
            int n=r.ReadInt32();
            if(n<=0||n>500000||r.BaseStream.Length!=8+17*n)return null;
            var edges=new List<Edge>(n);
            for(int i=0;i<n;i++){
                var e=new Edge(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadByte());
                if(e.Layer>3||!(Math.Abs(e.X)+Math.Abs(e.Y)+Math.Abs(e.U)+Math.Abs(e.V)<100000))return null;
                edges.Add(e);
            }
            return edges;
        }catch(IOException){return null;}
    }
    internal static async Task<Tile[]> Load(CancellationToken cancel){
        var archive=new FileInfo(Path.Combine(WorldCatalog.Game,"levels.rpf"));
        if(!archive.Exists)throw new FileNotFoundException("Missing levels.rpf.");
        string root=Path.Combine(Packs.Root,"work","Atlas");
        string path=Path.Combine(root,$"roads-{archive.Length}-{archive.LastWriteTimeUtc.Ticks}.bin");
        if(Cached(path) is {} existing)return Tiles(existing);
        if(!File.Exists(WorldCatalog.Six))throw new IOException("Set up the 3D tools to see roads.");
        string scratch=Path.Combine(root,"read-"+Guid.NewGuid().ToString("N"));
        try{
            Directory.CreateDirectory(Path.Combine(scratch,"index"));
            var seed=Path.Combine(WorldCatalog.Cache,"index","levels.json");
            if(File.Exists(seed))File.Copy(seed,Path.Combine(scratch,"index","levels.json"));
            cancel.ThrowIfCancellationRequested();
            var info=new ProcessStartInfo(WorldCatalog.Six){WorkingDirectory=Packs.Root,
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            // Only the global GPS nodes and links are required, no regional exports.
            foreach(string s in new[]{"--game",WorldCatalog.Game,"--work",scratch,"--quiet","paths",
                "--id","levels.rpf@1098a50010","--id","levels.rpf@1098971010","--out",scratch})
                info.ArgumentList.Add(s);
            info.Environment["RAYON_NUM_THREADS"]="4";
            using var proc=Process.Start(info)??throw new IOException("Unable to run the local road reader.");
            using var stop=cancel.Register(()=>{
                try{if(!proc.HasExited)proc.Kill(true);}
                catch(Exception err)when(err is InvalidOperationException or System.ComponentModel.Win32Exception){Trace.WriteLine(err);}
            });
            await Task.WhenAll(proc.StandardOutput.ReadToEndAsync(),proc.StandardError.ReadToEndAsync(),proc.WaitForExitAsync());
            cancel.ThrowIfCancellationRequested();
            if(proc.ExitCode!=0)throw new IOException("Unable to read roads from this game folder.");
            var edges=FromGraph(Path.Combine(scratch,"paths","levels","graph.json"));
            string temp=Path.Combine(scratch,"roads.bin");
            using(var w=new BinaryWriter(File.Create(temp))){
                w.Write(Version);w.Write(edges.Count);
                foreach(var e in edges){w.Write(e.X);w.Write(e.Y);w.Write(e.U);w.Write(e.V);w.Write((byte)e.Layer);}
            }
            File.Move(temp,path,true);
            return Tiles(edges);
        }finally{
            try{if(Directory.Exists(scratch))Directory.Delete(scratch,true);}
            catch(Exception err)when(err is IOException or UnauthorizedAccessException){Trace.WriteLine(err);}
        }
    }
}
