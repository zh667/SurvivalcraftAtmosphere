using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    readonly FlatBatch3D meadow=new() {
        DepthStencilState=DepthStencilState.Default,BlendState=BlendState.Opaque,
        RasterizerState=RasterizerState.CullNoneScissor
    };

    // Kept in phase with windField in Landscape.cs. Wind varies in world space, not with the viewer.
    static Vector3 Breeze(Vector3 p,float t,float power)
    {
        float wave=p.X*.46f+p.Z*.31f-t*1.93f;
        float gust=.76f+.47f*MathF.Sin(wave)+.23f*MathF.Sin(p.Z*.9f-t*3.28f);
        float angle=.54f*MathF.Sin(t*.14f)+.22f*MathF.Sin(wave*.59f);
        return new Vector3(MathF.Cos(angle),0,MathF.Sin(angle))*(power*gust);
    }

    void DrawMeadow(Camera cam,View v,float t)
    {
        v.Blades=0;
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(!c.Meadow || c.Seed<.13f || !Ready(c.X,c.Z)) continue;
            var p=new Vector3(c.X+.5f,c.Floor+1,c.Z+.5f);
            float fade=Visibility(cam,p,Eco?10:16);
            if(fade<=.01f || terrain.GetCellContents(c.X,c.Floor+1,c.Z)!=0) continue;
            float light=(.13f+.87f*terrain.GetCellLight(c.X,c.Floor+1,c.Z)/15f)*(.85f+.15f*v.Light);
            float dry=Sat((terrain.GetSeasonalTemperature(c.X,c.Z)-terrain.GetSeasonalHumidity(c.X,c.Z)+3)/13f);
            var breeze=Breeze(p,t,v.Wind);
            for(int patch=0;patch<(Eco?2:2+(int)(3*c.Seed));patch++)
            {
                float a=Seed(c.X,c.Z,patch*2+3), b=Seed(c.X,c.Z,patch*2+4);
                var root=p+new Vector3((a-.5f)*.89f,-.008f,(b-.5f)*.89f);
                float height=(.16f+.29f*b)*fade*(1-.34f*dry);
                for(int i=0;i<5;i++)
                {
                    float theta=a*6.28f+i*2.4f;
                    var axis=new Vector3(MathF.Cos(theta),0,MathF.Sin(theta));
                    var width=new Vector3(-axis.Z,0,axis.X)*(.021f+.016f*a);
                    var foot=root+axis*.033f;
                    var tip=foot+height*(Vector3.UnitY*(1-.089f*i)+axis*(.16f+.08f*i)+breeze*.51f);
                    var bottom=Ink(39+(int)(41*dry),79,32,1,light);
                    var top=Ink(111+(int)(90*dry+26*a),170+(int)(34*b),62+(int)(25*a),1,light);
                    meadow.QueueTriangle(foot-width,foot+width,tip,bottom,bottom,top);
                    v.Blades++;
                }
            }
        }
        if(v.Blades>0) meadow.Flush(cam.ViewProjectionMatrix);
    }
}
