using System;
using System.Numerics;
namespace Atelier;

// Game-authored mask prints store ink weights rather than RGB. Compose only
// original masks this way. A replacement keeps the color chosen by the user.
internal sealed class StockInks {
    private readonly record struct Ramp(Vector3 Dark,Vector3 Middle,Vector3 Light,float Weight){
        public Vector3 At(float g)=>g<.5f?Vector3.Lerp(Dark,Middle,2*g):Vector3.Lerp(Middle,Light,2*g-1);
    }
    private readonly Ramp[] palette=new Ramp[3];
    private static float Linear(float s)=>s<=.04045f?s/12.92f:MathF.Pow((s+.055f)/1.055f,2.4f);
    private static float Srgb(float v)=>v<.0031308f?12.92f*v:1.055f*MathF.Pow(v,1/2.4f)-.055f;
    internal StockInks(uint[] paletteWords){
        for(int i=0;i<Math.Min(3,paletteWords.Length);i++){
            uint word=paletteWords[i];
            float h=(word&255)*6/255f,s=((word>>8)&255)/255f,v=((word>>16)&255)/255f;
            float Channel(float k,float value,float saturation){
                float phase=(h+k)%6;
                var color=value*(1-saturation*Math.Clamp(Math.Min(phase,4-phase),0,1));
                return MathF.Round(255*Linear(color))/255;
            }
            Vector3 Stop(float b,float c)=>new(Channel(5,b,c),Channel(3,b,c),Channel(1,b,c));
            palette[i]=new Ramp(Stop(v*.1f,s),Stop(v,s),Stop(.45f+.55f*v,.55f*s),(word>>24)/255f);
        }
    }
    internal Vector4 Sample(Vector4 px){
        if(px.W<=0)return Vector4.Zero;
        var mask=px/px.W;
        if(palette[0].Weight==0&&palette[1].Weight==0&&palette[2].Weight==0)return new Vector4(px.W);
        float alpha=palette[0].Weight>0?px.W:0;
        var rgb=palette[0].At(mask.Y)*palette[0].Weight;
        for(int j=1;j<=2;j++){
            var ramp=palette[j];if(ramp.Weight==0)continue;
            float channel=j==1?mask.X:mask.Z;
            rgb=Vector3.Lerp(rgb,ramp.At(mask.Y),channel*ramp.Weight);
            alpha=Math.Min(px.W,Math.Max(alpha,channel*255));
        }
        return new Vector4(Srgb(rgb.X)*alpha,Srgb(rgb.Y)*alpha,Srgb(rgb.Z)*alpha,alpha);
    }
}
