using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    Texture2D atlas;
    PrimitivesRenderer3D render;
    TexturedBatch3D soft, glow;
    FlatBatch3D flat;
    enum Tile { Haze, Spark, Leaf, Ripple, Smoke, Snow, Flare, Foam }

    void InitRendering()
    {
        // Small original procedural masks. Straight alpha is used throughout.
        var pixels = new Color[256*32];
        for(int i=0;i<8;i++)
        for(int y=0;y<32;y++)
        for(int x=0;x<32;x++)
        {
            float a=(x-15.5f)/15f,b=(y-15.5f)/15f;
            float r=a*a+b*b, f=Sat(1-r);
            float grain=Seed(x/2,y/2);
            float opacity=(Tile)i switch
            {
                Tile.Haze => f*f*(.7f+.15f*MathF.Cos(7*a+4*b)+.15f*MathF.Sin(8*b-3*a)),
                Tile.Spark => MathF.Pow(f,4)+.45f*MathF.Pow(f,12),
                Tile.Leaf => Math.Abs(a+.18f*b)<.55f*f+.1f*grain && Math.Abs(b)<.92f ? 1:0,
                Tile.Ripple => Sat(1-MathF.Abs(.7f-r)*9),
                Tile.Smoke => f*(.5f+.5f*grain),
                Tile.Snow => r<.42f && (Math.Abs(a*b)<.064f || Math.Abs(Math.Abs(a)-Math.Abs(b))<.13f) ? 1:0,
                Tile.Flare => Sat(.09f/(.09f+8*r))*f*1.8f,
                _ => f>.32f+grain*.37f?1:0
            };
            int tint=i==2 && a+.18f*b>0?174:255;
            pixels[y*256+i*32+x]=new Color(tint,tint,tint,(int)(255*Sat(opacity)));
        }
        atlas=new Texture2D(256,32,1,ColorFormat.Rgba8888);
        // The 1.9.3.1 generic upload routes through a different native overload.
        // Pin the complete RGBA array and use the pointer overload common to both versions.
        unsafe
        {
            fixed (Color* src = pixels) atlas.SetDataInternal(0, (void*)src);
        }
        render=new PrimitivesRenderer3D();
        flat=render.FlatBatch(0,DepthStencilState.DepthRead,blendState:BlendState.NonPremultiplied);
        soft=render.TexturedBatch(atlas,false,1,DepthStencilState.DepthRead,blendState:BlendState.NonPremultiplied);
        glow=render.TexturedBatch(atlas,false,2,DepthStencilState.DepthRead,blendState:BlendState.Additive);
        flat.TriangleVertices.Capacity=8192;
        flat.TriangleIndices.Capacity=12288;
        soft.TriangleVertices.Capacity=4096;
        soft.TriangleIndices.Capacity=6144;
        glow.TriangleVertices.Capacity=1024;
        glow.TriangleIndices.Capacity=1536;
    }

    static Color Ink(int r,int g,int b,float a,float strength=1) =>
        new((int)(r*Sat(strength)),(int)(g*Sat(strength)),(int)(b*Sat(strength)),(int)(Sat(a)*255));

    static void Sprite(TexturedBatch3D batch,Tile tile,Vector3 p,Vector3 right,Vector3 up,Color color)
    {
        float l=((int)tile*32+1)/256f,r=l+30/256f;
        batch.QueueQuad(p-right-up,p+right-up,p+right+up,p-right+up,
            new Vector2(l,.96f),new Vector2(r,.96f),new Vector2(r,.04f),new Vector2(l,.04f),color);
    }

    static float Visibility(Camera camera,Vector3 p,float end=19)
    {
        var delta=p-camera.ViewPosition;
        if (Vector3.Dot(delta,camera.ViewDirection)<-1) return 0;
        float range=delta.Length();
        return Sat((end-range)*.25f)*Sat((range-.35f)*2);
    }

    static Vector3 OnSide(in Column c,int side,float along,float inward) => side switch
    {
        0 => c.At(along,inward),
        1 => c.At(1-inward,along),
        2 => c.At(along,1-inward),
        _ => c.At(inward,along)
    };

    void DrawWater(Camera cam,View v,float t)
    {
        v.Edges=v.Falls=v.Floating=v.Lava=0;
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(!c.Valid || c.Surface==0 || !Ready(c.X,c.Z)) continue;
            var center=c.At(.5f,.5f);
            float visible=Visibility(cam,center);
            if(visible<=0 || BlockAt(c.X,c.Surface,c.Z) is not FluidBlock) continue;
            float brightness=c.Hot ? 1 : .18f+.82f*Sat(terrain.GetCellLight(c.X,c.Surface+1,c.Z)/15f);
            if(c.Bank!=0)
            {
                for(int side=0;side<4;side++)
                {
                    if ((c.Bank & (1<<side))==0) continue;
                    if(c.Hot) v.Lava++; else v.Edges++;
                    for(int seg=0;seg<5;seg++)
                    {
                        float a=seg*.2f,b=a+.2f;
                        float distance=(side%2==0 ? c.X:c.Z)+a;
                        float wave=.5f+.5f*MathF.Sin(distance*1.9f+c.X*.12f+c.Z*.16f-t*(c.Hot?.8f:2.4f));
                        float jitter=Seed(c.X*5+seg,c.Z,side);
                        float width=(1+(int)(wave*3+jitter))* .05f;
                        var outer=c.Hot?Ink(255,109,18,.87f*visible):Ink(139,211,224,.45f*visible,brightness);
                        var core=c.Hot?Ink(255,226,111,.93f*visible):Ink(232,251,250,.8f*visible,brightness);
                        flat.QueueQuad(OnSide(c,side,a,0),OnSide(c,side,b,0),OnSide(c,side,b,width),OnSide(c,side,a,width),outer);
                        float w=width*(.35f+jitter*.32f);
                        flat.QueueQuad(OnSide(c,side,a,0),OnSide(c,side,b,0),OnSide(c,side,b,w),OnSide(c,side,a,w),core);
                        if(jitter<.29f && wave>.35f)
                        {
                            Vector3 pos=OnSide(c,side,a+.08f,width+.075f);
                            Sprite(soft,Tile.Foam,pos,Vector3.UnitX*.05f,Vector3.UnitZ*.06f,core);
                        }
                    }
                }
                for(int corner=0;corner<4;corner++)
                {
                    if((c.Bank & (16<<corner))==0 || (c.Bank & ((1<<corner)|(1<<((corner+1)%4))))!=0) continue;
                    float x=corner<2?1:0,z=corner is 1 or 2?1:0;
                    float w=.115f+.045f*MathF.Sin(t*2+c.Seed*6);
                    float u=x==1?1-w:w, l=z==1?1-w:w;
                    flat.QueueQuad(c.At(x,z),c.At(u,z),c.At(u,l),c.At(x,l),
                        c.Hot?Ink(255,183,63,visible*.8f):Ink(219,243,250,visible*.7f,brightness));
                }
            }
            if(c.Hot) continue;
            if(c.Fall>=2) Cascade(cam,v,c,t,visible,brightness);
            if(c.Seed<.17f && NearTree(v,c.X,c.Z))
            {
                float s=Seed(c.X,c.Z,2)*6.28f, angle=s+MathF.Sin(.53f*t+s)*.34f;
                float u=.5f+.31f*MathF.Sin(.68f*t+s),w=.5f+.26f*MathF.Cos(.51f*t+s);
                var right=new Vector3(MathF.Cos(angle),0,MathF.Sin(angle));
                Sprite(soft,Tile.Leaf,c.At(u,w,.027f),right*.105f,Vector3.Cross(right,Vector3.UnitY)*.15f,
                    Ink(192,166,64,.92f*visible,brightness));
                v.Floating++;
            }
            if(v.Rain>.05f && terrain.GetTopHeight(c.X,c.Z)==c.Surface && c.Seed<v.Rain*.36f
                && weather.GetPrecipitationShaftInfo(c.X,c.Z) is {Type:PrecipitationType.Rain,Intensity:>0})
            {
                float age=Frac(t*1.7f+c.Seed*31);
                float r=.035f+.24f*age;
                Sprite(soft,Tile.Ripple,c.At(.26f+.45f*Seed(c.X,c.Z,7),.5f),Vector3.UnitX*r,Vector3.UnitZ*r,
                    Ink(191,223,239,visible*(1-age)*.58f,brightness));
            }
        }
    }

    static bool NearTree(View v,int x,int z)
    {
        for(int dx=-4;dx<=4;dx++)
        for(int dz=-4;dz<=4;dz++)
        {
            ref var n=ref v.Area[Slot(x+dx,z+dz)];
            if(n.Valid && n.X==x+dx && n.Z==z+dz && n.Canopy>0) return true;
        }
        return false;
    }

    void Cascade(Camera cam,View v,in Column c,float t,float fade,float light)
    {
        int baseY=c.Surface-c.Fall+1;
        for(int i=0;i<4;i++)
        {
            int x=c.X+DX[i],z=c.Z+DZ[i];
            if(!Ready(x,z) || terrain.GetCellContents(x,baseY+1,z)!=0 || BlockAt(x,baseY,z) is not WaterBlock) continue;
            int data=Terrain.ExtractData(terrain.GetCellValue(x,baseY,z));
            float y=baseY+((WaterBlock)BlockAt(x,baseY,z)).GetLevelHeight(FluidBlock.GetLevel(data))+.032f;
            var along=i%2==0 ? Vector3.UnitX:Vector3.UnitZ;
            var outward=new Vector3(DX[i],0,DZ[i]);
            var foot=new Vector3(c.X+.5f,y,c.Z+.5f)+outward*.523f;
            v.Falls++;
            float strength=Sat(c.Fall/5f);
            for(int j=0;j<6;j++)
            {
                float q=Frac(c.Seed*17+j*.613f+t*(.8f+strength*.24f));
                var spray=foot+outward*(.08f+q*.76f)+along*(Seed(x,z,j)-.5f)*.95f;
                float size=.18f+.37f*q;
                Sprite(soft,Tile.Foam,spray,along*size,outward*size,Ink(204,238,248,fade*(1-q)*.9f,light));
                spray.Y+=q*(1-q)*(1.4f+strength);
                Sprite(soft,Tile.Smoke,spray,cam.ViewRight*size,cam.ViewUp*size,Ink(230,246,255,fade*(1-q)*.65f,light));
                float h=(c.Surface+.8f-y);
                var run=foot+along*(j-2.5f)*.155f+Vector3.UnitY*(h*(1-q));
                Sprite(soft,Tile.Haze,run,along*.16f,Vector3.UnitY*(.23f+h*.18f),Ink(228,248,255,.7f*fade,light));
            }
        }
    }
}
