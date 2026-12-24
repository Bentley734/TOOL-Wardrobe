using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Atelier;

// Work in texture space, independent of camera zoom, rotation and occlusion.
// Store the resulting scale and pan as ordinary edits so the encoder and
// every linked fit use exactly the canvas shown by the editor.
internal sealed partial class ModelView {
    internal const int GridSize=320;
    private readonly Dictionary<string,bool[]> mapped=new();
    private bool[] Coverage(string key){
        if(mapped.TryGetValue(key,out var cached))return cached;
        var cells=new bool[GridSize*GridSize];
        foreach(var d in Look.All){
            if(d.Key!=key||!d.Direct||(d.flags&4096)!=0)continue;
            foreach(var chunk in chunks){
                var coords=d.record_uv==0?chunk.U0:chunk.U1;
                var indices=chunk.T;
                for(int i=0;i<indices.Length;i+=3){
                    var a=coords[indices[i]];var b=coords[indices[i+1]];var c=coords[indices[i+2]];
                    // Follow the same base-fabric tiling as Draw. A triangle
                    // crossing a wrap boundary contributes on both sides.
                    bool tiled=d.record_uv==0&&(chunk.DoubleU||!Styled);
                    if(tiled&&chunk.DoubleU){a.X*=2;b.X*=2;c.X*=2;}
                    int start=tiled?(int)MathF.Floor(Math.Min(a.X,Math.Min(b.X,c.X))):0;
                    int end=tiled?(int)MathF.Floor(Math.Max(a.X,Math.Max(b.X,c.X))):0;
                    if((long)end-start>32||end==int.MaxValue)continue;
                    for(int tile=start;tile<=end;tile++){
                        var shift=new Vector2(tile,0);
                        CoverTriangle(cells,d,a-shift,b-shift,c-shift,tiled);
                    }
                }
            }
        }
        return mapped[key]=cells;
    }
    private static Vector2 TextureVertex(Decal d,Vector2 p,out float inverseW){
        var (x,y)=Decal.Map(d.zone,p.X,p.Y);
        var (u,v)=Decal.Map(d.uv,x,y);
        inverseW=1/(x*d.uv[0][2]+y*d.uv[1][2]+d.uv[2][2]);
        return new Vector2(u*GridSize,v*GridSize);
    }
    private static void CoverTriangle(bool[] cells,Decal d,Vector2 a,Vector2 b,Vector2 c,bool tiled){
        var p=TextureVertex(d,a,out float wa);
        var q=TextureVertex(d,b,out float wb);
        var r=TextureVertex(d,c,out float wc);
        var ab=q-p;var ac=r-p;
        float det=ab.X*ac.Y-ac.X*ab.Y;
        if(!float.IsFinite(det)||Math.Abs(det)<1e-7f)return;
        var low=Vector2.Max(Vector2.Zero,Vector2.Min(p,Vector2.Min(q,r)));
        var high=Vector2.Min(new Vector2(GridSize-.5f),Vector2.Max(p,Vector2.Max(q,r)));
        if(low.X>high.X||low.Y>high.Y)return;
        for(int y=(int)low.Y;y<=high.Y;y++)for(int x=(int)low.X;x<=high.X;x++){
            int index=y*GridSize+x;
            if(cells[index])continue;
            float dx=x+.5f-p.X,dy=y+.5f-p.Y;
            float v=(dx*ac.Y-dy*ac.X)/det,w=(dy*ab.X-dx*ab.Y)/det,u=1-v-w;
            if(u<-.00001f||v<-.00001f||w<-.00001f)continue;
            u*=wa;v*=wb;w*=wc;
            var uv=(a*u+b*v+c*w)/(u+v+w);
            if(tiled&&(uv.X<0||uv.X>1))continue;
            // Reject clipped zones, strongly faded mask edges and discontinuities.
            if(d.Project(uv.X,uv.Y,out float tx,out float ty,out float alpha)
                &&alpha>=d.opacity*.9f&&Math.Abs(tx*GridSize-x-.5f)<.5f&&Math.Abs(ty*GridSize-y-.5f)<.5f)
                cells[index]=true;
        }
    }

    // Enumerate solid rectangles using a histogram of consecutive valid cells.
    // A bounding box alone can span holes, sloping sides or separate UV islands.
    internal static Int32Rect FitRegion(bool[] cells,int width,int height,int artWidth,int artHeight){
        const int n=GridSize;
        int left=n,top=n,right=0,bottom=0;
        for(int i=0;i<cells.Length;i++)if(cells[i]){
            left=Math.Min(left,i%n);right=Math.Max(right,i%n+1);
            top=Math.Min(top,i/n);bottom=Math.Max(bottom,i/n+1);
        }
        if(right<=left||bottom<=top)return Int32Rect.Empty;
        double cx=(left+right)*.5*width/n,cy=(top+bottom)*.5*height/n;
        var heights=new int[n+1];var stack=new int[n+1];
        double best=0,distance=double.MaxValue;
        var chosen=Int32Rect.Empty;
        // Margin for the grid, integer pixel rounding and texture filtering.
        int padX=Math.Max(3,(int)Math.Ceiling(width*.009));
        int padY=Math.Max(3,(int)Math.Ceiling(height*.009));
        for(int y=0;y<n;y++){
            int count=0;
            for(int x=0;x<=n;x++){
                heights[x]=x<n&&cells[y*n+x]?heights[x]+1:0;
                while(count>0&&heights[stack[count-1]]>heights[x]){
                    int h=heights[stack[--count]],start=count==0?0:stack[count-1]+1;
                    int x0=(start*width+n-1)/n+padX,x1=x*width/n-padX;
                    int y0=((y+1-h)*height+n-1)/n+padY,y1=(y+1)*height/n-padY;
                    double factor=Math.Min((x1-x0)/(double)artWidth,(y1-y0)/(double)artHeight);
                    if(factor<=0||factor<best)continue;
                    int w=Math.Min(x1-x0,Math.Max(1,(int)Math.Round(artWidth*factor)));
                    int hh=Math.Min(y1-y0,Math.Max(1,(int)Math.Round(artHeight*factor)));
                    int xx=Math.Clamp((int)Math.Round(cx-w*.5),x0,x1-w);
                    int yy=Math.Clamp((int)Math.Round(cy-hh*.5),y0,y1-hh);
                    double dx=xx+w*.5-cx,dy=yy+hh*.5-cy,dist=dx*dx+dy*dy;
                    if(factor==best&&dist>=distance)continue;
                    best=factor;distance=dist;chosen=new Int32Rect(xx,yy,w,hh);
                }
                stack[count++]=x;
            }
        }
        return chosen;
    }

    private (string key,int width,int height) lastSource;
    private (double size,double x,double y) lastPlacement;
    internal bool TryFit(Print p,BitmapSource source,out (double size,double x,double y) placement){
        placement=default;
        int sw=source.PixelWidth,sh=source.PixelHeight;
        if(lastSource==(p.Key,sw,sh)){placement=lastPlacement;return true;}
        var rect=FitRegion(Coverage(p.Key),p.W,p.H,sw,sh);
        if(rect.IsEmpty)return false;
        var page=p.Area(true);
        double scale=Math.Min((double)page.Width/sw,(double)page.Height/sh);
        double size=Math.Floor(100*Math.Min(rect.Width/(double)sw,rect.Height/(double)sh)/scale);
        if(size<10)return false;
        static double Pan(double center,int length,int ink){
            if(length<=ink)return 0;
            return Math.Clamp(Math.Round((2*center-length)*100/(length-ink)),-100,100);
        }
        placement=(size,Pan(rect.X+rect.Width*.5-page.X,page.Width,(int)Math.Round(sw*scale*size/100)),
                        Pan(rect.Y+rect.Height*.5-page.Y,page.Height,(int)Math.Round(sh*scale*size/100)));
        lastSource=(p.Key,sw,sh);lastPlacement=placement;
        return true;
    }
}
