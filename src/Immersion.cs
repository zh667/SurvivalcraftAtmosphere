using Game;
using Engine;

namespace Atmosphere;

public sealed partial class Scene
{
    void DrawSubmerged(Camera cam,View v,float time)
    {
        v.Submerged=0;
        Vector3 sun=SunVector();
        if(sun.Y<.15f || v.Light<.18f) return;
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(!c.Valid || c.Surface<1 || c.Hot || c.Fall>0 || c.Depth<2 || !Ready(c.X,c.Z)) continue;
            Vector3 top=c.At(.5f,.5f,-.09f);
            float fade=Visibility(cam,top,14);
            if(fade<=0 || terrain.GetTopHeight(c.X,c.Z)>c.Surface) continue;
            var direction=Vector3.Normalize(new Vector3(sun.X*.7f,.65f+sun.Y*.35f,sun.Z*.7f));
            var across=Vector3.Cross(direction,cam.ViewDirection);
            if(across.LengthSquared()<.001f) continue;
            across=Vector3.Normalize(across);
            if(c.Seed<.32f)
            {
                float d=0;
                for(float k=.25f;k<=Math.Min(9,c.Depth);k+=.27f)
                {
                    var p=top-direction*k;
                    int x=Terrain.ToCell(p.X),z=Terrain.ToCell(p.Z),y=Terrain.ToCell(p.Y);
                    if(!Ready(x,z) || y<1 || BlockAt(x,y,z) is not WaterBlock) break;
                    d=k;
                }
                if(d>.6f)
                {
                    float flicker=.66f+.33f*MathF.Sin(time*1.4f+c.Seed*81);
                    Sprite(glow,Tile.Haze,top-direction*d*.5f,across*(.24f+.53f*flicker),direction*d*.53f,
                        Ink(112,222,243,.26f*fade*flicker*v.Light*(1-v.Rain*.83f)));
                    v.Submerged++;
                }
            }
            var mote=top-Vector3.UnitY*(Frac(c.Seed*31-time*.092f)*Math.Min(6,c.Depth));
            Sprite(soft,Tile.Foam,mote,cam.ViewRight*.017f,cam.ViewUp*.017f,Ink(161,249,242,.63f*fade*v.Light));
            if(v.Submerged>=64) break;
        }
    }

    void Front(Camera cam,View v,Vector3 p,Vector3 wind,float seed,float f,float alpha,bool sand,bool snow)
    {
        float strength=Sat((v.Rain-.38f)*1.76f+weather.m_lightningIntensity*.4f);
        if(strength<=0 || v.Fronts>=55) return;
        Vector3 drift=wind*(f-.5f)*2;
        if(sand || snow)
        {
            var gust=p+drift+Vector3.UnitY*(.29f+.45f*f);
            var color=sand?Ink(218,157,77,alpha*.38f*strength):Ink(212,231,254,alpha*.41f*strength);
            Sprite(soft,Tile.Haze,gust,Vector3.UnitX*(.65f+1.2f*strength),Vector3.UnitY*(.22f+seed),color);
            if(sand && seed<.23f)
                Sprite(soft,Tile.Smoke,gust+Vector3.UnitY*1.3f,cam.ViewRight*2.7f,Vector3.UnitY*2.6f,
                    Ink(208,158,98,.21f*alpha*strength));
        }
        else
        {
            var gust=p+drift+Vector3.UnitY*(1.1f+seed*3);
            Sprite(soft,Tile.Haze,gust,cam.ViewRight*1.65f,Vector3.UnitY*3.6f-wind*.36f,Ink(177,204,232,alpha*strength*.17f));
            if(seed<.25f)
            {
                var splash=p+new Vector3(f*.18f,.13f*f*(1-f),-f*.12f);
                Sprite(soft,Tile.Foam,splash,cam.ViewRight*.018f,Vector3.UnitY*.032f,Ink(198,230,255,alpha*strength*(1-f)));
            }
        }
        v.Fronts++;
    }
}
