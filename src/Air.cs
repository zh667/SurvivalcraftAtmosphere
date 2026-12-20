using Game;
using Engine;

namespace Atmosphere;

public sealed partial class Scene
{
    void DrawAir(Camera cam,View v,float time)
    {
        v.Fronts=v.Air=v.Embers=v.Fireflies=v.Fog=v.Leaves=v.RainBits=v.Dust=0;
        Vector3 right=cam.ViewRight,up=cam.ViewUp;
        float light=.22f+.78f*v.Light;
        float twilight=Sat(1.4f-1.8f*v.Light);
        float firefly=twilight*(1-v.Rain)*Sat(.22f+v.Wet+.6f*v.Forest);
        float gust=v.Wind*(.6f+.4f*MathF.Sin(time*1.4f));
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if (!c.Valid || !Ready(c.X,c.Z)) continue;
            int h=c.Surface>0?c.Surface:c.Floor;
            if(h==0 || c.Hot) continue;
            Vector3 p=new(c.X+.5f,h+1f,c.Z+.5f);
            float strength=Visibility(cam,p+Vector3.UnitY);
            if(strength<=0) continue;
            float seed=c.Seed, phase=seed*75;
            float wobble=MathF.Sin(time+phase);
            float wind=MathF.Sin(.52f*time+phase);
            var flow=Breeze(p,time,v.Wind);
            if(Particles && c.Fire>0 && v.Embers<64 && BlockAt(c.X,c.Fire,c.Z) is FireBlock)
            {
                for(int j=0;j<4;j++)
                {
                    float age=Frac(.63f*time+j*.25f+seed);
                    var pos=new Vector3(p.X+wobble*.18f+age*.42f,c.Fire+.38f+age*2.1f,p.Z+MathF.Cos(j+time)*.21f);
                    float size=.1f+.43f*age;
                    Smoke(pos,right*size,up*size,age,strength*(.54f+.19f*light));
                    Sprite(glow,Tile.Foam,pos+right*(j*.12f-.18f),right*.035f,up*.065f,Ink(255,135,26,(1-age)*strength));
                    v.Embers++;
                }
            }
            if(Particles && c.Canopy>h+1 && seed<.43f && v.Leaves<76)
            {
                float age=Frac(time*(.14f+seed*.14f)+phase);
                float theta=phase+time*2.4f;
                var pos=p+new Vector3(.44f*wobble,(c.Canopy-p.Y)*(1-age),.45f*wind)+flow*age;
                var axis=right*MathF.Cos(theta)+up*MathF.Sin(theta);
                var cross=up*MathF.Cos(theta)-right*MathF.Sin(theta);
                float alpha=Sat(MathF.Min(age,1-age)*9)*strength;
                Leaf(pos,axis*(.137f*wind),cross*.137f,c.Foliage,alpha,light);
                v.Leaves++;
            }
            if(v.Exposure>.05f && v.Haze>.025f && seed<.097f && v.Fog<65)
            {
                float a=v.Haze*strength*v.Exposure*(.22f+.1f*wind)*Sat((p-cam.ViewPosition).Length()*.35f-.5f);
                float flash=Sat(sky.m_lightningStrikeBrightness);
                Sprite(soft,Tile.Haze,p+new Vector3(wind*.72f,.44f+.12f*wobble,0)+flow*.47f,
                    right*(2.3f+seed*6),Vector3.UnitY*(.48f+v.Rain*.86f),
                    Ink(181,209,223,a,MathF.Min(1,.3f+light*.68f+flash)));
                v.Fog++;
            }
            if(Particles && firefly>.04f && v.Exposure>.05f && seed>.904f && v.Fireflies<54)
            {
                var pos=p+new Vector3(wind*.55f,1.1f+.47f*wobble,.44f*MathF.Sin(phase+time*.73f));
                float twinkle=Sat(.52f+.61f*MathF.Sin(phase+time*2.16f));
                float alpha=firefly*strength*twinkle;
                Sprite(glow,Tile.Spark,pos,right*.255f,up*.255f,Ink(166,255,49,alpha*.47f));
                Sprite(glow,Tile.Foam,pos,right*.046f,up*.046f,Ink(241,255,136,alpha));
                v.Fireflies++;
            }
            if(Particles && (c.Flower || seed>.76f && seed<.83f) && v.Dust<52)
            {
                var pos=p+new Vector3(wind*.49f,.22f+Frac(time*.18f+phase)*1.63f,.3f*wobble);
                if(c.Flower) Sprite(soft,Tile.Petal,pos+flow*.27f,right*(.045f*wind),up*.045f,
                    Ink(c.Petal.R,c.Petal.G,c.Petal.B,strength*.8f,light));
                float size=c.Flower?.045f:.026f;
                Sprite(soft,Tile.Foam,pos,right*size,up*size,Ink(246,221,159,strength*(.34f+.26f*wind),light));
                v.Dust++;
            }
            if(!Weather || v.Exposure<=.05f || v.Rain<.025f || v.RainBits>=145 || seed>v.Rain*.46f) continue;
            var shaft=weather.GetPrecipitationShaftInfo(c.X,c.Z);
            float f=Frac(time*(.72f+seed)+phase);
            float aRain=strength*v.Rain*v.Exposure;
            if(v.Dry>.22f && shaft.Intensity<=0 && c.Surface==0)
            {
                var pos=p+new Vector3((f-.5f)*3,.18f+seed*2+gust*.48f,.12f);
                Sprite(soft,Tile.Haze,pos,Vector3.UnitX*(1.5f+v.Wind),Vector3.UnitY*(.22f+.45f*v.Rain),
                    Ink(224,167,88,aRain*v.Dry*(.32f+.45f*weather.m_lightningIntensity),light));
            }
            else if(shaft.Intensity>0)
            {
                bool snow=shaft.Type==PrecipitationType.Snow;
                float y=Math.Max(shaft.YLimit,Math.Max(p.Y,cam.ViewPosition.Y-2))+(1-f)*6;
                var pos=new Vector3(p.X,y,p.Z)+flow*(1-f);
                if(snow)
                    Sprite(soft,Tile.Snow,pos,right*.075f,up*.08f,Ink(241,251,255,aRain*.83f,light));
                else
                    Sprite(soft,Tile.Haze,pos,right*.025f,new Vector3(.084f,.43f,0),Ink(191,220,251,aRain*.48f,light));
            }
            else continue;
            if(c.Canopy==0 && (c.Surface==0 || shaft.Type!=PrecipitationType.Snow))
                Front(cam,v,p,flow,seed,f,aRain*light,shaft.Intensity<=0,shaft.Type==PrecipitationType.Snow);
            v.RainBits++;
        }
        v.Air=v.Fireflies+v.Leaves+v.Fog+v.Dust+v.Embers+v.RainBits;
    }
}
