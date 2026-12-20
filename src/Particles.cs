using Engine;
using Engine.Graphics;
using SixLabors.ImageSharp.PixelFormats;

namespace Atmosphere;

public sealed partial class Scene
{
    Texture2D art;
    TexturedBatch3D motes;

    // An optional original four-cell sheet can be embedded at build time.
    // Public builds without the sheet use the procedural masks from Rendering.
    void LoadArt()
    {
        using var stream=typeof(Scene).Assembly.GetManifestResourceStream("Atmosphere.Particles.png");
        if(stream==null) return;
        using var source=SixLabors.ImageSharp.Image.Load<Rgba32>(stream);
        if(source.Width!=source.Height || source.Width>4096) return;
        var rgba=new Rgba32[source.Width*source.Height];
        source.CopyPixelDataTo(rgba);
        art=new Texture2D(source.Width,source.Height,1,ColorFormat.Rgba8888);
        unsafe {fixed(Rgba32* pixels=rgba) art.SetDataInternal(0,(void*)pixels);}
        motes=render.TexturedBatch(art,false,1,DepthStencilState.DepthRead,blendState:BlendState.NonPremultiplied);
    }

    void Particle(int cell,Vector3 p,Vector3 right,Vector3 up,float alpha,float light)
    {
        if(art==null)
        {
            Color fallback=cell switch{
                0=>Ink(151,191,61,alpha,light),1=>Ink(247,139,41,alpha,light),
                2=>Ink(255,187,202,alpha,light),_=>Ink(137,133,128,alpha,light)
            };
            Sprite(soft,cell==3?Tile.Smoke:Tile.Leaf,p,right,up,fallback);
            return;
        }
        float l=(cell&1)*.5f+.004f,t=(cell>>1)*.5f+.004f;
        motes.QueueQuad(p-right-up,p+right-up,p+right+up,p-right+up,
            new Vector2(l,t+.492f),new Vector2(l+.492f,t+.492f),new Vector2(l+.492f,t),new Vector2(l,t),
            Ink(255,255,255,alpha,light));
    }
}
