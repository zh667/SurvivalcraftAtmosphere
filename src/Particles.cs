using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    TexturedBatch3D leafBatch,smokeBatch;

    // ContentManager owns the shared textures, including replacements from the player's resource pack.
    TexturedBatch3D NativeParticles(string texture)
    {
        return render.TexturedBatch(ContentManager.Get<Texture2D>(texture),false,1,DepthStencilState.DepthRead,
            blendState:BlendState.AlphaBlend,samplerState:SamplerState.PointClamp);
    }

    void Leaf(Vector3 p,Vector3 right,Vector3 up,Color tint,float alpha,float light)
    {
        leafBatch.QueueQuad(p-right-up,p+right-up,p+right+up,p-right+up,UV3,UV2,UV1,UV0,
            Ink(tint.R,tint.G,tint.B,1,light)*Sat(alpha));
    }

    void Smoke(Vector3 p,Vector3 right,Vector3 up,float age,float strength)
    {
        int frame=Math.Min(8,(int)(age*9));
        float u=frame%3/3f,v=frame/3/3f,w=1f/3f;
        smokeBatch.QueueQuad(p-right-up,p+right-up,p+right+up,p-right+up,
            new Vector2(u,v+w),new Vector2(u+w,v+w),new Vector2(u+w,v),new Vector2(u,v),
            new Color(123,119,117)*((1-age)*.64f*strength));
    }
}
