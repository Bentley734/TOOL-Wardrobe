using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

// SixNG emits more than one texture per material. Only show the 3D switch
// when there is an actual color binding (or the dynamic plate material).
internal sealed class WorldGeometry {
    // Channel bits identify which of the material's UV sets cover a rendered
    // triangle. A material can have both a base texture and a decal.
    internal sealed record Layer(string Hash,string Store,string Slot,int Channel,bool Clip);
    private sealed record Chunk(Vector3[] P,Vector3[] N,int[] T,Vector2[] Base,Vector2[]? Art,
        Raster? Surface,Vector3 Tint,bool Clamp,bool Overlay,bool Plate,
        Layer[] Layers,Vector2[]? Secondary,Vector2[]? Third,bool ClipOverlay);
    internal readonly record struct Framing(Vector3 Centre,float Extent);
    internal Framing Frame(bool focus)=>focus?new(aim,area):new(centre,extent);
    private readonly List<Chunk> chunks=new();
    private readonly Vector3 centre,aim;
    private readonly float extent,area;
    internal readonly float Front,Tilt;
    private readonly bool emissive;
    private static readonly SemaphoreSlim ExportLock=new(1);

    internal static async Task<WorldGeometry> Load(WorldLink link,CancellationToken token){
        // Imported model changes can supersede both the original ad preview
        // and the last cached export. Never reuse those for a changed archive.
        var building=ModelCatalog.All.Any(m=>m.Regions.Any(r=>link.Asset=="levels.rpf@"+r.File.Split('-')[0]));
        string archiveFile=Path.Combine(WorldCatalog.Game,"levels.rpf");
        var stamp=building&&File.Exists(archiveFile)?File.GetLastWriteTimeUtc(archiveFile).Ticks:0;
        var path=link.Path==null||stamp!=0?null:WorldCatalog.Local(link.Path);
        if(path==null||!File.Exists(path)){
            await ExportLock.WaitAsync(token);
            try{
                string folder=WorldCatalog.Local(Path.Combine("cache",link.Asset.Replace(".rpf@","-")));
                string index=Path.Combine(folder,stamp==0?"ready.txt":$"ready-{stamp}.txt");
                if(File.Exists(index))path=WorldCatalog.Local(File.ReadAllText(index));
                if(path==null||!File.Exists(path)){
                    string archive=link.Asset.Split('.')[0];
                    string output=Path.Combine(folder,Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(output);
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromMinutes(3));
                    await Command(WorldCatalog.Six,new[]{"--game",WorldCatalog.Game,"--work",WorldCatalog.Cache,
                        "--quiet","extract",archive,"--id",link.Asset,"--out",output,"--lod","0"},timeout.Token);
                    var models=Path.Combine(output,"models",archive);
                    if(!Directory.Exists(models))throw new IOException("This model has no available geometry.");
                    path=Directory.EnumerateFiles(models,"model.glb",SearchOption.AllDirectories).FirstOrDefault();
                    if(path==null)throw new IOException("No supported mesh in the model export.");
                    token.ThrowIfCancellationRequested();
                    File.WriteAllText(index,Path.GetRelativePath(WorldCatalog.Home,path));
                }
            }finally{ExportLock.Release();}
        }
        return await Task.Run(()=>new WorldGeometry(path,link,token),token);
    }
    internal static async Task Command(string exe,IEnumerable<string> args,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true,WorkingDirectory=Packs.Root};
        foreach(var a in args)info.ArgumentList.Add(a);
        using var process=Process.Start(info)??throw new IOException("The model reader did not start.");
        var stdout=process.StandardOutput.ReadToEndAsync();
        var stderr=process.StandardError.ReadToEndAsync();
        try{await process.WaitForExitAsync(token);}
        catch(OperationCanceledException){
            try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
            throw;
        }
        await Task.WhenAll(stdout,stderr);
        if(process.ExitCode!=0)throw new IOException("Model export failed. "+stderr.Result.Split('\n')[0]);
    }
    static string Text(JsonElement e,string field)=>e.TryGetProperty(field,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:"";
    static Layer[] Bindings(JsonElement mat,WorldLink link){
        if(link.Slot=="plate")return Text(mat,"shader_name_hash")=="0b11a70e"
            ?new[]{new Layer("","","plate",1,true)}:Array.Empty<Layer>();
        var layers=new Dictionary<string,Layer>(StringComparer.OrdinalIgnoreCase);
        var name=Path.GetFileNameWithoutExtension(Text(mat,"base_color"));
        if(name.Length!=0)layers[name]=new Layer(name,"","diffusetex",1,false);
        if(!mat.TryGetProperty("textures",out var slots)||slots.ValueKind!=JsonValueKind.Array)return layers.Values.ToArray();
        foreach(var tex in slots.EnumerateArray()){
            var slot=Text(tex,"param_name").ToLowerInvariant();
            if(!WorldCatalog.Color(slot))continue;
            int channel=slot switch{
                "diffusetex2" or "dirtdiffusetex" or "emissiveanimatedtexture"=>2,
                "diffusetex3"=>4,_=>1
            };
            bool clip=slot=="diffusetex2"&&Text(mat,"shader_name_hash") is "512937b5" or "3c00e189";
            foreach(var hash in new[]{Text(tex,"hash64"),Text(tex,"stored_as")}){
                if(hash.Length==0)continue;
                var store=Text(tex,"store");
                if(layers.TryGetValue(hash,out var existing)){
                    if(existing.Store=="")layers[hash]=existing with {Store=store};
                }else layers.Add(hash,new Layer(hash,store,slot,channel,clip));
            }
        }
        return layers.Values.ToArray();
    }
    internal IEnumerable<Layer> LayersAt(int pixel){
        if(pixel==0)return Array.Empty<Layer>();
        var g=chunks[(pixel>>4)-1];
        return g.Layers.Where(l=>(pixel&l.Channel)!=0&&(!l.Clip||(pixel&8)!=0));
    }
    private static Vector2[] UV(PointCollection points)=>points.Select(p=>new Vector2((float)p.X,(float)p.Y)).ToArray();
    private static float Det(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static Vector3 Unit(Vector3 v)=>v.LengthSquared()>1e-16f?Vector3.Normalize(v):Vector3.UnitZ;
    private WorldGeometry(string path,WorldLink link,CancellationToken token){
        using var file=File.OpenRead(Path.ChangeExtension(path,".json"));
        using var doc=JsonDocument.Parse(file);
        emissive=link.Slot=="emissivetex";
        var materials=doc.RootElement.GetProperty("materials");
        var parts=MeshReader.Load(path);
        var colors=new Dictionary<int,Raster>();
        Vector3 lo=new(float.MaxValue),hi=new(float.MinValue),first=lo,last=hi,normal=Vector3.UnitZ;
        float best=0;
        int budget=42_000_000;
        foreach(var part in parts){
            token.ThrowIfCancellationRequested();
            var mesh=part.Mesh;
            if(mesh.Positions.Count==0)continue;
            var p=mesh.Positions.Select(v=>new Vector3((float)v.X,(float)v.Y,(float)v.Z)).ToArray();
            var n=mesh.Normals.Select(v=>new Vector3((float)v.X,(float)v.Y,(float)v.Z)).ToArray();
            if(n.Length!=p.Length)n=new Vector3[p.Length];
            foreach(var v in p){lo=Vector3.Min(lo,v);hi=Vector3.Max(hi,v);}
            var tri=mesh.TriangleIndices.ToArray();
            var uv=UV(mesh.TextureCoordinates);
            if(uv.Length!=p.Length)uv=new Vector2[p.Length];
            var idx=part.Material;
            var layers=idx>=0&&idx<materials.GetArrayLength()?Bindings(materials[idx],link):Array.Empty<Layer>();
            var active=layers.FirstOrDefault(l=>l.Hash.Equals(link.Hash,StringComparison.OrdinalIgnoreCase));
            Vector2[]? Channel(int bit,int id)=>layers.Any(l=>l.Channel==bit)&&part.UV[id].Count==p.Length?UV(part.UV[id]):null;
            var second=Channel(2,1);
            var third=Channel(4,2);
            bool secondary=active?.Channel==2,plate=active?.Slot=="plate";
            var art=active?.Channel switch{2=>second,4=>third,1=>plate?UV(part.UV[0]):uv,_=>null};
            if(art?.Length!=p.Length)art=null;
            var tint=part.Tint;
            Vector3 baseColor=plate?new Vector3(156,162,167):new Vector3(tint.R,tint.G,tint.B);
            Raster? background=null;
            if(part.Texture!=null&&!plate&&(art==null||secondary||active?.Channel==4)&&!colors.TryGetValue(idx,out background)&&budget>0){
                try{background=Raster.Read(part.Texture);budget-=background.W*background.H;colors[idx]=background;}
                catch(Exception e)when(e is IOException or NotSupportedException or ArgumentException){}
            }
            if(background==null&&!plate)baseColor=Vector3.Clamp(baseColor,new(50),new(174));
            bool clip=active?.Clip==true;
            chunks.Add(new Chunk(p,n,tri,uv,art,background,baseColor,clip,secondary,plate,
                layers,second,third,layers.Any(l=>l.Channel==2&&l.Clip)));
            if(art==null)continue;
            for(int j=0;j+2<tri.Length;j+=3){
                int a=tri[j],b=tri[j+1],c=tri[j+2];
                float d=Det(art[b]-art[a],art[c]-art[a]);
                if(Math.Abs(d)<1e-9||plate&&n[a].Z>-.1f)continue;
                if(clip&&!Inside((art[a]+art[b]+art[c])/3))continue;
                var cross=Vector3.Cross(p[b]-p[a],p[c]-p[a]);
                var size=cross.Length();
                if(size<1e-11f)continue;
                first=Vector3.Min(first,Vector3.Min(p[a],Vector3.Min(p[b],p[c])));
                last=Vector3.Max(last,Vector3.Max(p[a],Vector3.Max(p[b],p[c])));
                if(size>best){
                    best=size; normal=Unit(cross);
                    if(Vector3.Dot(normal,n[a]+n[b]+n[c])<0)normal=-normal;
                }
            }
        }
        if(best==0)throw new InvalidDataException("No matching color surface in this model.");
        centre=(lo+hi)*.5f;aim=(first+last)*.5f;
        static float Max(Vector3 v)=>Math.Max(v.X,Math.Max(v.Y,v.Z));
        extent=Max(hi-lo);
        area=Math.Max(extent/1000,Max(last-first));
        if(!float.IsFinite(extent)||extent<=0||!float.IsFinite(area))throw new InvalidDataException("Invalid model size.");
        Front=MathF.Atan2(-normal.X,normal.Z);
        Tilt=MathF.Asin(Math.Clamp(normal.Y,-1,1));
    }
    static bool Inside(Vector2 p)=>p.X>=-.005f&&p.Y>=-.005f&&p.X<=1.005f&&p.Y<=1.005f;

    // Keep the last immutable texture in CPU memory as the camera moves.
    private readonly object pixelsLock=new();
    private BitmapSource? lastSource;
    private Raster? lastArt;
    internal BitmapSource Render(Camera camera,BitmapSource image,Framing framing,bool solo,int w,int h,CancellationToken token,
        Action? obscured=null,int[]? surfaceIds=null){
        Raster art;
        lock(pixelsLock){
            token.ThrowIfCancellationRequested();
            if(lastArt==null||!ReferenceEquals(image,lastSource)){
                lastArt=new Raster(image);
                lastSource=image.IsFrozen?image:null;
            }
            art=lastArt;
        }
        var rot=Matrix4x4.CreateRotationY(camera.Yaw)*Matrix4x4.CreateRotationX(camera.Tilt);
        float scale=Math.Min(w,h*1.28f)*.79f*camera.Scale/framing.Extent;
        Vector3 origin=framing.Centre;
        Vector3 offset=new(w*(.5f+camera.PanX),h*(.5f+camera.PanY),0);
        var parts=new List<(Chunk g,int id,Vector3[] pos,Vector3[] norm)>();
        for(int k=0;k<chunks.Count;k++){
            var g=chunks[k];
            token.ThrowIfCancellationRequested();
            if(solo&&g.Art==null)continue;
            var pos=new Vector3[g.P.Length];var norm=new Vector3[pos.Length];
            for(int i=0;i<pos.Length;i++){
                pos[i]=Vector3.Transform(g.P[i]-origin,rot)*new Vector3(scale,-scale,scale)+offset;
                norm[i]=Vector3.TransformNormal(g.N[i],rot);
            }
            parts.Add((g,(k+1)<<4,pos,norm));
        }
        int[] pixels=new int[w*h];float[] depth=new float[pixels.Length];Array.Fill(depth,float.NegativeInfinity);
        // Only on initial framing, compare projected target pixels (bit 0)
        // with those still visible after depth testing (bit 1).
        byte[]? coverage=obscured!=null?new byte[pixels.Length]:null;
        int workers=Math.Clamp(Environment.ProcessorCount/2,2,8);
        var light=Unit(new Vector3(-.46f,.68f,1.15f));
        Parallel.For(0,workers,new ParallelOptions{CancellationToken=token},band=>{
            int top=band*h/workers,bottom=(band+1)*h/workers-1;
            foreach(var (g,id,p,n) in parts){
                for(int i=0;i+2<g.T.Length;i+=3){
                    if(i%768==0)token.ThrowIfCancellationRequested();
                    int a=g.T[i],b=g.T[i+1],c=g.T[i+2];
                    var v=p[a];var s=p[b];var t=p[c];
                    int y0=Math.Max(top,(int)MathF.Floor(MathF.Min(v.Y,MathF.Min(s.Y,t.Y))));
                    int y1=Math.Min(bottom,(int)MathF.Max(v.Y,MathF.Max(s.Y,t.Y)));
                    if(y0>y1)continue;
                    int x0=Math.Max(0,(int)MathF.Floor(MathF.Min(v.X,MathF.Min(s.X,t.X))));
                    int x1=Math.Min(w-1,(int)MathF.Max(v.X,MathF.Max(s.X,t.X)));
                    if(x0>x1)continue;
                    var ab=s-v;var ac=t-v;
                    var determinant=ab.X*ac.Y-ac.X*ab.Y;
                    if(MathF.Abs(determinant)<.00001f)continue;
                    float inv=1/determinant;
                    var uv=g.Art;
                    bool Mapped(Vector2[]? coords)=>coords!=null&&Math.Abs(Det(coords[b]-coords[a],coords[c]-coords[a]))>1e-9f;
                    bool on=Mapped(uv)&&(!g.Plate||g.N[a].Z<-.1f);
                    if(solo&&!on)continue;
                    int surface=id;
                    if(surfaceIds!=null&&!g.Plate)
                        surface|=(Mapped(g.Base)?1:0)|(Mapped(g.Secondary)?2:0)|(Mapped(g.Third)?4:0);
                    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                        float dx=x+.5f-v.X,dy=y+.5f-v.Y;
                        float q=(dx*ac.Y-dy*ac.X)*inv,r=(dy*ab.X-dx*ab.Y)*inv,o=1-q-r;
                        if(q<-.00001f||r<-.00001f||o<-.00001f)continue;
                        int index=y*w+x;
                        if(coverage!=null&&on&&(!g.Clamp||Inside(uv![a]*o+uv[b]*q+uv[c]*r)))coverage[index]|=1;
                        float z=v.Z+ab.Z*q+ac.Z*r;
                        if(z<depth[index]-.0001f)continue;
                        Vector3 normal=Unit(n[a]*o+n[b]*q+n[c]*r);
                        var coord=on?uv![a]*o+uv[b]*q+uv[c]*r:default;
                        bool marked=on&&(!g.Clamp||Inside(coord));
                        if(solo&&!marked)continue;
                        Vector3 color=g.Tint;
                        if(g.Surface!=null&&(!marked||g.Overlay)){
                            var l=g.Surface.Tile(g.Base[a]*o+g.Base[b]*q+g.Base[c]*r);
                            if(l.W<30&&!marked)continue;
                            color=new Vector3(l.X,l.Y,l.Z)*g.Tint/255;
                        }
                        if(marked){
                            var l=g.Clamp?art.Sample(coord.X*art.W,coord.Y*art.H):art.Tile(coord);
                            if(l.W<15&&!g.Overlay&&!g.Plate)continue;
                            color=new Vector3(l.X,l.Y,l.Z)+color*(1-l.W/255);
                        }
                        float brightness=(marked?.72f:.51f)+(marked?.34f:.55f)*Math.Max(0,Vector3.Dot(light,normal));
                        float edge=1-MathF.Abs(normal.Z);
                        if(!marked||!emissive)
                            color=Vector3.Clamp(color*brightness+new Vector3(1+edge*edge*9),Vector3.Zero,new Vector3(255));
                        pixels[index]=unchecked((int)0xff000000)|((int)color.X<<16)|((int)color.Y<<8)|(int)color.Z;
                        depth[index]=z;
                        // Use exactly the pixel which won both depth and alpha
                        // tests. Never pick a hidden surface through an opaque one.
                        if(surfaceIds!=null){
                            var hit=surface;
                            if(g.Plate&&marked)hit|=9;
                            if(g.ClipOverlay&&g.Secondary is {} map&&Inside(map[a]*o+map[b]*q+map[c]*r))hit|=8;
                            surfaceIds[index]=hit;
                        }
                        if(coverage!=null)coverage[index]=(byte)(marked?3:coverage[index]&1);
                    }
                }
            }
        });
        if(coverage!=null){
            int total=0,visible=0;
            foreach(var bits in coverage){total+=bits&1;visible+=bits>>1;}
            if(total>0&&visible*2<total)obscured!();
        }
        var result=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);result.Freeze();return result;
    }
}
