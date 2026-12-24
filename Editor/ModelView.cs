using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

// Linear interpolation uses premultiplied channels to keep the transparent
// margins around a print from introducing dark fringes.
internal sealed class Raster {
    public readonly int W,H;
    private readonly uint[] pixels;
    public Raster(BitmapSource src) {
        W=src.PixelWidth; H=src.PixelHeight;
        var p=src.Format==PixelFormats.Pbgra32?src:new FormatConvertedBitmap(src,PixelFormats.Pbgra32,null,0);
        pixels=new uint[W*H];p.CopyPixels(pixels,W*4,0);
    }
    public static Raster Read(byte[] data){
        using var stream=new MemoryStream(data);
        var img=new BitmapImage();
        img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=stream;
        img.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
        img.EndInit();img.Freeze();return new Raster(img);
    }
    private static Vector4 Unpack(uint c)=>new((c>>16)&255,(c>>8)&255,c&255,c>>24);
    public Vector4 Sample(float x,float y){
        x=Math.Clamp(x-.5f,0,W-1);y=Math.Clamp(y-.5f,0,H-1);
        int i=(int)x,j=(int)y,k=j*W+i;
        int r=i==W-1?0:1,b=j==H-1?0:W;
        float dx=x-i,dy=y-j;
        return Vector4.Lerp(Vector4.Lerp(Unpack(pixels[k]),Unpack(pixels[k+r]),dx),
                            Vector4.Lerp(Unpack(pixels[k+b]),Unpack(pixels[k+b+r]),dx),dy);
    }
    public Vector4 Tile(Vector2 uv)=>Sample((uv.X-MathF.Floor(uv.X))*W,(uv.Y-MathF.Floor(uv.Y))*H);
}

internal sealed record CanvasSet(Raster Live,Raster Stock,Raster Tool);
internal sealed record InkLayer(Decal Layer,Raster Image,int W,int H,int X,int Y,bool Selected,Print? Box=null,StockInks? Ink=null,bool Expanded=false);
internal sealed record Camera(float Yaw,float Tilt,float Scale,float PanX,float PanY);
internal sealed record ViewFrame(BitmapSource Image,int InkPixels,int SurfacePixels,int ExtraInkPixels);
internal sealed partial class ModelView {
    internal readonly Look Look;
    internal readonly bool Styled;
    internal int Aligned {get;private set;}
    internal readonly Dictionary<Decal,StockInks> StockColors=new();
    internal readonly Dictionary<string,CanvasSet> Canvases=new();
    private readonly Vector3 centre,tint;
    private readonly float extent;
    private readonly List<Geometry> chunks=new();
    private sealed record Geometry(Vector3[] P,Vector3[] N,Vector2[] Base,Vector2[] U0,Vector2[] U1,
            int[] T,Raster? Fabric,Raster? Original,bool DoubleU);
    private static Vector3 Rgb(Vector4 v)=>new(v.X,v.Y,v.Z);
    public ModelView(Look look,Print[] prints,object gate,CancellationToken cancel,bool fabricOnly=false){
        Look=look;
        if(!fabricOnly)foreach(var d in Look.All){
            d.Mask?.Read();
            if(prints.Any(p=>p.Key==d.Key&&p.Dx==98))StockColors[d]=new StockInks(d.colours);
        }
        var styled=fabricOnly?null:Catalog.Styled(look);
        Styled=styled!=null;
        var palette=look.styling.preset_colours;
        tint=palette is {Length:>0}&&palette[0].Length>=3?
            new Vector3(palette[0][0],palette[0][1],palette[0][2]):new Vector3(116,120,126);
        var lower=new Vector3(float.MaxValue);var upper=new Vector3(float.MinValue);
        var images=new Dictionary<string,Raster>();
        foreach(var part in MeshReader.Load(styled??look.BaseFile)){
            cancel.ThrowIfCancellationRequested();
            var m=part.Mesh;
            var positions=m.Positions.Select(p=>new Vector3((float)p.X,(float)p.Y,(float)p.Z)).ToArray();
            var normals=m.Normals.Select(p=>new Vector3((float)p.X,(float)p.Y,(float)p.Z)).ToArray();
            Vector2[] Coordinates(PointCollection pc)=>pc.Count==positions.Length?pc.Select(p=>new Vector2((float)p.X,(float)p.Y)).ToArray():new Vector2[positions.Length];
            foreach(var p in positions){lower=Vector3.Min(p,lower);upper=Vector3.Max(p,upper);}
            var filename=Path.GetFileName(part.ImageName??"");
            Raster? basis=null,stock=null;
            if(part.Texture!=null){
                if(!images.TryGetValue(filename,out stock))images[filename]=stock=Raster.Read(part.Texture);
                basis=stock;
                if(Styled){
                    var plain=Regex.Replace(filename,@"_deco[0-9a-f]{16}(?=\.png$)","",RegexOptions.IgnoreCase);
                    if(plain!=filename){
                        var file=Path.Combine(Catalog.Dir,look.item,"textures","ttpf",plain);
                        if(!File.Exists(file))basis=null;
                        else if(!images.TryGetValue(plain,out basis))images[plain]=basis=new Raster(Pixels.Load(file,8192));
                    }
                }
            }
            var uv1=Coordinates(part.UV[1]);var triangles=m.TriangleIndices.ToArray();
            Aligned+=SeamAlignment.Align(positions,normals,uv1,triangles);
            chunks.Add(new Geometry(positions,normals,Coordinates(m.TextureCoordinates),Coordinates(part.UV[0]),uv1,
                triangles,basis,stock,Styled&&basis!=null&&basis.W==2*basis.H));
        }
        centre=(lower+upper)*.5f;
        var size=upper-lower;
        extent=Math.Max(size.X,Math.Max(size.Y,size.Z));
        if(!(extent>0))throw new InvalidDataException("Empty garment mesh.");
        var dir=Path.Combine(Packs.Editor,"Preview","Mapping");
        foreach(var p in prints){
            lock(gate){
                cancel.ThrowIfCancellationRequested();
                Packs.Run("editor-canvas",dir,p.N.ToString(),p.K.ToString());
                Raster Page(string suffix){
                    string path=Path.Combine(dir,p.Key+"-"+suffix+".png");
                    var image=Pixels.Load(path,8192);
                    if(image.PixelWidth!=p.W||image.PixelHeight!=p.H)throw new IOException("Incorrect texture page dimensions.");
                    var raster=new Raster(image);
                    File.Delete(path); // scratch output of this invocation only
                    return raster;
                }
                Canvases.Add(p.Key,new CanvasSet(Page("live"),Page("stock"),Page("tool")));
            }
        }
    }

    // Static bind pose. Transform positions and normals once, then rasterize
    // independent horizontal bands. All channels are interpolated per fragment.
    public ViewFrame Draw(Camera camera,InkLayer[] layers,bool stock,bool highlight,int side,CancellationToken cancel,Vector3? fabricTint=null){
        // A precomposited texture cannot switch off individual prints or correct UV seams.
        bool baked=stock&&Styled&&Aligned==0&&Look.Partner==null&&layers.Length==Look.All.Length;
        var model=Matrix4x4.CreateRotationY(camera.Yaw)*Matrix4x4.CreateRotationX(camera.Tilt);
        var scaled=new Vector3(1,-1,1)*(side*.92f*camera.Scale/extent);
        var offset=new Vector3(side*(.5f+camera.PanX),side*(.5f+camera.PanY),0);
        var parts=chunks.Select(g=>(g,pos:g.P.Select(p=>Vector3.Transform(p-centre,model)*scaled+offset).ToArray(),
            norm:g.N.Select(n=>Vector3.TransformNormal(n,model)).ToArray())).ToArray();
        var buffer=new int[side*side];var depths=new float[side*side];Array.Fill(depths,float.NegativeInfinity);
        int ink=0,filled=0,extra=0;
        var key=Vector3.Normalize(new Vector3(-.52f,.85f,.92f));
        var fill=Vector3.Normalize(new Vector3(.89f,.4f,.12f));
        int stripes=Math.Clamp(Environment.ProcessorCount,2,12);
        var opts=new ParallelOptions{CancellationToken=cancel,MaxDegreeOfParallelism=stripes};
        Parallel.For(0,stripes,opts,section=>{
            int begin=section*side/stripes,end=(section+1)*side/stripes-1;
            var marks=new byte[(end-begin+1)*side];
            int local=0;
            foreach(var (g,pos,norm) in parts){
                var texture=baked?g.Original:g.Fabric;
                for(int t=0;t<g.T.Length;t+=3){
                    if(t%384==0)cancel.ThrowIfCancellationRequested();
                    int i=g.T[t],j=g.T[t+1],k=g.T[t+2];
                    Vector3 a=pos[i],b=pos[j],c=pos[k];
                    int minY=Math.Max(begin,(int)MathF.Floor(Math.Min(a.Y,Math.Min(b.Y,c.Y))));
                    int maxY=Math.Min(end,(int)Math.Max(a.Y,Math.Max(b.Y,c.Y)));
                    if(maxY<minY)continue;
                    int minX=Math.Max(0,(int)MathF.Floor(Math.Min(a.X,Math.Min(b.X,c.X))));
                    int maxX=Math.Min(side-1,(int)Math.Max(a.X,Math.Max(b.X,c.X)));
                    if(maxX<minX)continue;
                    var ab=b-a;var ac=c-a;
                    float det=ab.X*ac.Y-ac.X*ab.Y;
                    if(Math.Abs(det)<.00001f)continue;
                    float inv=1/det;
                    for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++){
                        float sx=x+.5f-a.X,sy=y+.5f-a.Y;
                        float v=(sx*ac.Y-sy*ac.X)*inv,w=(sy*ab.X-sx*ab.Y)*inv,u=1-v-w;
                        if(u<-.00001f||v<-.00001f||w<-.00001f)continue;
                        float z=a.Z+v*ab.Z+w*ac.Z;
                        int idx=y*side+x;
                        if(z<=depths[idx])continue;
                        Vector2 Map(Vector2[] uv)=>uv[i]*u+uv[j]*v+uv[k]*w;
                        var n=norm[i]*u+norm[j]*v+norm[k]*w;
                        n=n.LengthSquared()>1e-9f?Vector3.Normalize(n):Vector3.UnitZ;
                        var cloth=fabricTint??tint;
                        if(texture!=null){
                            Vector4 sample=texture.Tile(Map(g.Base));
                            if(Styled)cloth=Rgb(sample);
                            else cloth*=Math.Clamp((sample.X+sample.Y+sample.Z)/423f,.32f,1.7f);
                        }
                        byte selected=0;
                        if(!baked||highlight){
                            var uv0=Map(g.U0);var uv1=Map(g.U1);
                            if(g.DoubleU){uv0.X*=2;uv0.X-=MathF.Floor(uv0.X);}
                            else if(!Styled&&(uv0.X>1||uv0.X<0))uv0.X-=MathF.Floor(uv0.X);
                            foreach(var layer in layers){
                                var d=layer.Layer;
                                var uv=d.record_uv==0?uv0:uv1;
                                if(!d.Project(uv.X,uv.Y,out float tx,out float ty,out float scale))continue;
                                float px=tx*layer.W-layer.X,py=ty*layer.H-layer.Y;
                                if(px<0||py<0||px>=layer.Image.W||py>=layer.Image.H)continue;
                                Vector4 print=layer.Image.Sample(px,py);
                                if(print.W>0&&layer.Ink!=null)print=layer.Ink.Sample(print);
                                // Count only ink that survives the model's projection, mask
                                // and depth test. The same boundary drives the two-tone guide.
                                bool outside=layer.Expanded&&layer.Box is Print bounds&&
                                    (tx*layer.W<bounds.X||tx*layer.W>=bounds.X+bounds.BW||
                                     ty*layer.H<bounds.Y||ty*layer.H>=bounds.Y+bounds.BH);
                                if(print.W>0){
                                    float alpha=Math.Clamp(print.W/255f*scale,0,1);
                                    if(layer.Selected&&alpha>.025f)selected=outside?(byte)2:(byte)1;
                                    if(!baked)cloth=cloth*(1-alpha)+Rgb(print)*(255f*alpha/print.W);
                                }
                                if(highlight&&layer.Selected&&layer.Box is Print box){
                                    var area=box.Area(layer.Expanded);
                                    float bu=(tx*box.W-area.X)/area.Width,bv=(ty*box.H-area.Y)/area.Height;
                                    float edge=Math.Min(Math.Min(bu,bv),Math.Min(1-bu,1-bv));
                                    var colour=outside?new Vector3(54,219,255):new Vector3(183,255,87);
                                    if(edge>=0){
                                        float strength=edge<.009f?.9f:outside?.48f:.25f;
                                        cloth=Vector3.Lerp(cloth,colour,strength*Math.Clamp(scale,0,1));
                                    }
                                }
                            }
                        }
                        float keyLight=MathF.Max(0,Vector3.Dot(key,n));
                        float sideLight=MathF.Max(0,Vector3.Dot(fill,n));
                        float rim=1-MathF.Abs(n.Z);
                        float brightness=.46f+.67f*keyLight+.21f*sideLight;
                        cloth=cloth*brightness+new Vector3(3+rim*rim*24f+keyLight*keyLight*6);
                        if(n.Z<-.05f)cloth*=.53f;
                        cloth=Vector3.Clamp(cloth,Vector3.Zero,new Vector3(255));
                        if(buffer[idx]==0)local++;
                        depths[idx]=z;marks[idx-begin*side]=selected;
                        buffer[idx]=unchecked((int)0xff000000)|((int)cloth.X<<16)|((int)cloth.Y<<8)|(int)cloth.Z;
                    }
                }
            }
            int total=0,extended=0;
            foreach(byte b in marks){if(b>0)total++;if(b==2)extended++;}
            Interlocked.Add(ref filled,local);Interlocked.Add(ref ink,total);Interlocked.Add(ref extra,extended);
        });
        var image=BitmapSource.Create(side,side,96,96,PixelFormats.Bgra32,null,buffer,side*4);
        image.Freeze();return new ViewFrame(image,ink,filled,extra);
    }
}
