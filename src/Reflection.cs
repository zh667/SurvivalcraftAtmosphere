using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    RenderTarget2D reflection;
    Shader mirrored;
    float plane;
    int lastMirrorFrame=-100;
    Vector3 mirrorEye,mirrorForward;
    int mirrorSections;
    float previousPlane;
    public bool Reflections {get;set;}=true;

    // Render the local shoreline from a camera reflected in the dominant horizontal water plane.
    // All other levels retain the sky reflection. Never feed the main framebuffer back into itself.
    void DrawReflection(Camera cam,View v)
    {
        v.Reflected=0;
        plane=-1000;
        if(!Reflections || v.Exposure<.01f) return;
        Span<int> levels=stackalloc int[256];
        levels.Clear();
        int best=0;
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(!c.Valid || c.Hot || c.Fall>0 || c.Surface<=0 || c.Surface>=levels.Length) continue;
            var p=c.At(.5f,.5f,0);
            if(p.Y>=cam.ViewPosition.Y || Visibility(cam,p,18)<.05f) continue;
            if(++levels[c.Surface]>best)
            {
                best=levels[c.Surface];
                plane=p.Y;
            }
        }
        if(best<3) {plane=-1000;return;}
        var target=Display.RenderTarget;
        var viewport=Display.Viewport;
        var scissor=Display.ScissorRectangle;
        try
        {
            int scale=Eco?4:2;
            if(Eco && reflection!=null && reflection.Width==viewport.Width/scale &&
               Time.FrameIndex-lastMirrorFrame<3 && plane==previousPlane &&
               (cam.ViewPosition-mirrorEye).LengthSquared()<.0001f && Vector3.Dot(cam.ViewDirection,mirrorForward)>.999999f)
            {
                v.Reflected=mirrorSections;
                return;
            }
            EnsureTarget(ref reflection,Math.Max(8,viewport.Width/scale),Math.Max(8,viewport.Height/scale),true);
            mirrored??=new Shader(MirrorVertex,MirrorFragment);
            Matrix mirror=Matrix.CreateScale(1,-1,1)*Matrix.CreateTranslation(0,2*plane,0)*cam.ViewProjectionMatrix;
            mirrored.GetParameter("mirror").SetValue(mirror);
            mirrored.GetParameter("plane").SetValue(plane);
            mirrored.GetParameter("u_samplerState").SetValue(SamplerState.PointClamp);
            mirrored.GetParameter("eye").SetValue(cam.ViewPosition);
            Display.RenderTarget=reflection;
            Display.Clear(new Color(0,0,0,0),1,0);
            Display.DepthStencilState=DepthStencilState.Default;
            Display.RasterizerState=RasterizerState.CullNoneScissor;
            Display.BlendState=BlendState.Opaque;
            var frustum=new BoundingFrustum(mirror);
            foreach(var chunk in terrain.AllocatedChunks)
            {
                if(chunk.Buffers.Count==0 || Vector2.DistanceSquared(cam.ViewPosition.XZ,chunk.Center)>52*52
                    || !frustum.Intersection(chunk.BoundingBox)) continue;
                ground.TerrainRenderer.DrawTerrainChunkGeometrySubsets(mirrored,chunk,63);
                v.Reflected++;
            }
            lastMirrorFrame=Time.FrameIndex;
            mirrorEye=cam.ViewPosition;
            mirrorForward=cam.ViewDirection;
            mirrorSections=v.Reflected;
            previousPlane=plane;
        }
        finally
        {
            Display.RenderTarget=target;
            Display.Viewport=viewport;
            Display.ScissorRectangle=scissor;
        }
    }

    const string MirrorVertex="""
        // <Semantic Name='POSITION' Attribute='pos' />
        // <Semantic Name='TEXCOORD' Attribute='tex' />
        // <Semantic Name='COLOR' Attribute='tint' />
        attribute vec3 pos;
        attribute vec2 tex;
        attribute vec4 tint;
        uniform mat4 mirror;
        varying vec4 color;
        varying vec2 uv;
        varying vec3 surface;
        void main(){
            surface=pos;
            uv=tex;
            color=tint;
            gl_Position=mirror*vec4(pos,1.);
            OPENGL_POSITION_FIX
        }
        """;

    const string MirrorFragment="""
        // <Sampler Name='u_samplerState' Texture='u_texture' />
        #ifdef GL_ES
        precision highp float;
        #endif
        uniform sampler2D u_texture;
        uniform vec3 eye;
        uniform float plane;
        varying vec3 surface;
        varying vec4 color;
        varying vec2 uv;
        void main(){
            if(surface.y<plane-.015) discard;
            vec4 sampleColor=texture2D(u_texture,uv)*color;
            if(sampleColor.a<.5) discard;
            gl_FragColor=vec4(sampleColor.rgb,1.-smoothstep(23.,40.,distance(eye,surface)));
        }
        """;
}
