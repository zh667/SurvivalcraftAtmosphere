using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    readonly TexturedBatch3D sheets=new(), ribbons=new();
    Shader surfaceShader, bedShader, ribbonShader;
    static readonly Vector2 UV0=new(0,0), UV1=new(1,0), UV2=new(1,1), UV3=new(0,1);

    void ResetWater()
    {
        surfaceShader?.Dispose();
        bedShader?.Dispose();
        ribbonShader?.Dispose();
        surfaceShader=bedShader=ribbonShader=null;
        sheets.Clear();
        ribbons.Clear();
    }

    Vector3 SunVector()
    {
        float a=(day.TimeOfDay-day.Midday)*MathF.Tau;
        float tilt=sky.CalculateSeasonAngle();
        return new(MathF.Sin(a),MathF.Cos(a)*MathF.Cos(tilt),MathF.Cos(a)*MathF.Sin(tilt));
    }

    void FlushWater(Camera cam,View v,float t,TexturedBatch3D batch,ref Shader shader,string body,bool additive=false)
    {
        if(batch.TriangleIndices.Count==0) return;
        try
        {
            shader??=new Shader(WorldVertex,WaterCommon+body);
            shader.GetParameter("u_vp").SetValue(cam.ViewProjectionMatrix);
            shader.GetParameter("u_eye").SetValue(cam.ViewPosition);
            shader.GetParameter("u_time").SetValue(t);
            if(body==SurfaceFragment)
            {
                BindLighting(shader);
                shader.GetParameter("mirrorTex").SetValue(reflection??atlas);
                shader.GetParameter("mirrorState").SetValue(SamplerState.LinearClamp);
                shader.GetParameter("mirrorHeight").SetValue(plane);
                int temp=terrain.GetSeasonalTemperature(v.X,v.Z);
                shader.GetParameter("u_up").SetValue(new Vector3(sky.CalculateSkyColor(Vector3.UnitY,temp)));
                shader.GetParameter("u_east").SetValue(new Vector3(sky.CalculateSkyColor(Vector3.UnitX,temp)));
                shader.GetParameter("u_west").SetValue(new Vector3(sky.CalculateSkyColor(-Vector3.UnitX,temp)));
                shader.GetParameter("u_sun").SetValue(SunVector());
                shader.GetParameter("u_climate").SetValue(new Vector2(v.Light,v.Rain));
            }
            Display.DepthStencilState=DepthStencilState.DepthRead;
            Display.RasterizerState=RasterizerState.CullNoneScissor;
            Display.BlendState=additive ? BlendState.Additive : BlendState.NonPremultiplied;
            batch.FlushWithDeviceState(shader);
        }
        finally {batch.Clear();}
    }

    void DrawBeds(Camera cam,View v,float time)
    {
        v.Beds=0;
        float daylight=Sat(SunVector().Y*2.4f)*v.Light*(1-.82f*v.Rain);
        if(daylight<.025f) return;
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(c.Bed<=0 || c.Fall>0 || !Ready(c.X,c.Z) || c.Canopy>0) continue;
            var p=new Vector3(c.X,c.Bed+1.009f,c.Z);
            if(Visibility(cam,p,21)<=0 || terrain.GetTopHeight(c.X,c.Z)>c.Surface) continue;
            float power=daylight*Sat(1.12f-c.Depth*.14f);
            sheets.QueueQuad(p,p+Vector3.UnitX,p+Vector3.UnitX+Vector3.UnitZ,p+Vector3.UnitZ,
                UV0,UV1,UV2,UV3,Ink(179,251,248,power));
            v.Beds++;
        }
        FlushWater(cam,v,time,sheets,ref bedShader,BedFragment,true);
    }

    // Adjacent cells share their four depth and sky-access samples, even at a bank.
    static Color WaterCorner(View v,in Column c,int u,int w)
    {
        int depth=0,shade=0,count=0;
        for(int j=-1;j<=0;j++)
        for(int i=-1;i<=0;i++)
        {
            int x=c.X+u+i,z=c.Z+w+j;
            ref var n=ref v.Area[Slot(x,z)];
            if(n.X!=x || n.Z!=z || !n.Valid) continue;
            if(n.Canopy>0 || n.Floor>c.Surface) shade++;
            if(n.Surface==c.Surface && !n.Hot){depth+=n.Depth;count++;}
        }
        return new Color((int)(255*Sat((depth/(float)Math.Max(count,1)-1)/6)),
            255-shade*42,c.Bank,255);
    }

    void QueueWater(View v,in Column c)
    {
        v.Water++;
        if(c.Depth>=3) v.Deep++;
        sheets.QueueQuad(c.At(0,0,.007f),c.At(1,0,.007f),c.At(1,1,.007f),c.At(0,1,.007f),
            UV0,UV1,UV2,UV3,WaterCorner(v,c,0,0),WaterCorner(v,c,1,0),WaterCorner(v,c,1,1),WaterCorner(v,c,0,1));
    }

    // A continuous curtain follows the lip, then widens at impact. The droplets use ballistic arcs.
    void Whitewater(Camera cam,in Column c,Vector3 foot,Vector3 along,Vector3 outward,int face,
                    float strength,float fade,float light,float t)
    {
        Vector3 left=OnSide(c,face,0,0)+outward*.027f;
        Vector3 right=OnSide(c,face,1,0)+outward*.027f;
        var white=Ink(255,255,255,fade,light);
        float lip=.36f/Math.Max(1,c.Surface-foot.Y);
        var innerLeft=OnSide(c,face,0,.4f)+Vector3.UnitY*.018f;
        var innerRight=OnSide(c,face,1,.4f)+Vector3.UnitY*.018f;
        var lowerRight=new Vector2(1,lip);
        var lowerLeft=new Vector2(0,lip);
        ribbons.QueueQuad(innerLeft,innerRight,right,left,UV0,UV1,lowerRight,lowerLeft,white);
        ribbons.QueueQuad(left,right,foot+along*.56f+outward*.072f,foot-along*.56f+outward*.072f,
            lowerLeft,lowerRight,UV2,UV3,white);
        for(int j=0;j<5;j++)
        {
            float phase=Frac(.58f*t+j*.23f+c.Seed);
            var pos=foot+outward*(.26f+.56f*phase)+along*(.25f*MathF.Sin(j*6.8f+t));
            Sprite(soft,Tile.Ripple,pos,along*(.29f+.54f*phase),outward*(.17f+.47f*phase),
                Ink(203,247,255,.47f*(1-phase)*fade,light));
        }
        for(int j=0;j<19;j++)
        {
            float seed=Seed(c.X+j,c.Z,face+73);
            float q=Frac(c.Seed*17+j*.613f+t*(.67f+strength*.31f+seed*.46f));
            var spray=foot+outward*(.04f+q*(.48f+seed*.64f))+along*(seed-.5f)*(1+q*.62f);
            float size=.115f+.18f*q;
            if(j<9)
            {
                Sprite(soft,Tile.Foam,spray,along*size,outward*size,Ink(182,232,242,fade*(1-q)*.68f,light));
                spray.Y+=q*(1-q)*(1.05f+strength);
                size+=.12f+.25f*q;
                Sprite(soft,Tile.Haze,spray,cam.ViewRight*size,cam.ViewUp*size,Ink(215,239,253,fade*(1-q)*.47f,light));
            }
            else
            {
                spray.Y+=q*(1-q)*(1.1f+strength*1.8f)*(.45f+seed);
                float r=.009f+seed*.015f;
                Sprite(soft,Tile.Foam,spray,cam.ViewRight*r,cam.ViewUp*r*(1+Math.Abs(q-.5f)*2),
                       Ink(216,250,255,fade*(1-q*q),light));
            }
        }
    }
}
