using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    RenderTarget2D frame,bloomX,bloomY,original;
    Viewport oldViewport;
    Rectangle oldScissor;
    bool capturing;
    Shader blur,composite;
    int graded;
    public bool Post {get;set;}=true;

    static void EnsureTarget(ref RenderTarget2D target,int w,int h,bool depth)
    {
        if(target!=null && target.Width==w && target.Height==h) return;
        target?.Dispose();
        target=null;
        target=new RenderTarget2D(w,h,1,ColorFormat.Rgba8888,depth?DepthFormat.Depth24Stencil8:DepthFormat.None);
    }

    void ResetPost()
    {
        if(capturing) RestoreTarget();
        blur?.Dispose();
        composite?.Dispose();
        blur=composite=null;
        frame?.Dispose();
        bloomX?.Dispose();
        bloomY?.Dispose();
        frame=bloomX=bloomY=null;
    }

    void BeginPost()
    {
        if(capturing) RestoreTarget();
        if(!Post) return;
        oldViewport=Display.Viewport;
        oldScissor=Display.ScissorRectangle;
        int w=oldViewport.Width,h=oldViewport.Height;
        if(w<8 || h<8 || oldViewport.X!=0 || oldViewport.Y!=0 || oldScissor!=oldViewport.Rectangle) return;
        EnsureTarget(ref frame,w,h,true);
        EnsureTarget(ref bloomX,w/4,h/4,false);
        EnsureTarget(ref bloomY,w/4,h/4,false);
        blur??=new Shader(ScreenVertex,BlurFragment);
        composite??=new Shader(ScreenVertex,GradeFragment);
        original=Display.RenderTarget;
        capturing=true;
        Display.RenderTarget=frame;
        Display.Clear(Color.Black,1,0);
    }

    void RestoreTarget()
    {
        Display.RenderTarget=original;
        Display.Viewport=oldViewport;
        Display.ScissorRectangle=oldScissor;
        capturing=false;
        original=null;
    }

    static void SampleFrame(Shader program,Texture2D tex)
    {
        program.GetParameter("picture").SetValue(tex);
        program.GetParameter("filterState").SetValue(SamplerState.LinearClamp);
    }

    void FinishPost()
    {
        if(!capturing) return;
        var depth=Display.DepthStencilState;
        var blend=Display.BlendState;
        var raster=Display.RasterizerState;
        try
        {
            Display.DepthStencilState=DepthStencilState.None;
            Display.BlendState=BlendState.Opaque;
            Display.RenderTarget=bloomX;
            SampleFrame(blur,frame);
            blur.GetParameter("stepSize").SetValue(new Vector2(1f/bloomX.Width,0));
            Quad(blur);
            Display.RenderTarget=bloomY;
            SampleFrame(blur,bloomX);
            blur.GetParameter("stepSize").SetValue(new Vector2(0,1f/bloomY.Height));
            Quad(blur);
            RestoreTarget();
            SampleFrame(composite,frame);
            composite.GetParameter("radiance").SetValue(bloomY);
            composite.GetParameter("haloSampler").SetValue(SamplerState.LinearClamp);
            float warmth=sky.CalculateDawnGlowIntensity(day.TimeOfDay)+sky.CalculateDuskGlowIntensity(day.TimeOfDay);
            composite.GetParameter("immersion").SetValue(new Vector2(Math.Max(0,sky.ViewUnderWaterDepth),(float)(clock.GameTime%36000)));
            composite.GetParameter("light").SetValue(new Vector3(sky.SkyLightIntensity,warmth,weather.PrecipitationIntensity));
            Quad(composite);
            graded++;
        }
        finally
        {
            if(capturing) RestoreTarget();
            Display.DepthStencilState=depth;
            Display.RasterizerState=raster;
            Display.BlendState=blend;
        }
    }

    const string ScreenVertex="""
        // <Semantic Name='POSITION' Attribute='pos' />
        // <Semantic Name='TEXCOORD' Attribute='tex' />
        attribute vec3 pos;
        attribute vec2 tex;
        varying vec2 uv;
        void main(){
            gl_Position=vec4(pos,1.);
            uv=tex;
            OPENGL_POSITION_FIX
        }
        """;

    const string FrameHeader="""
        // <Sampler Name='filterState' Texture='picture' />
        #ifdef GL_ES
        precision highp float;
        #endif
        varying vec2 uv;
        uniform sampler2D picture;

        """;

    const string BlurFragment=FrameHeader+"""
        uniform vec2 stepSize;
        vec3 extractLight(vec2 q){
            vec3 c=texture2D(picture,q).rgb;
            if(stepSize.x==0.)return c;
            float peak=max(max(c.r,c.g),c.b);
            return c*smoothstep(.76,1.,peak)*smoothstep(.35,.75,dot(c,vec3(.32,.51,.17)));
        }
        void main(){
            vec3 sum=vec3(0.);
            for(int i=-5;i<=5;i++){
                float k=float(i);
                sum+=extractLight(uv+stepSize*k)*exp(-.115*k*k);
            }
            gl_FragColor=vec4(sum*.193,1.);
        }
        """;
    const string GradeFragment=FrameHeader+"""
        // <Sampler Name='haloSampler' Texture='radiance' />
        uniform sampler2D radiance;
        uniform vec3 light;
        uniform vec2 immersion;
        void main(){
            float underwater=smoothstep(.01,.42,immersion.x);
            vec2 warp=vec2(sin(uv.y*32.+immersion.y*2.),cos(uv.x*23.-immersion.y*1.4));
            vec3 raw=texture2D(picture,uv+warp*.0017*underwater).rgb;
            raw=mix(raw,raw*vec3(.47,1.,1.16)+vec3(.006,.056,.071)*light.x,underwater);
            vec3 halo=texture2D(radiance,uv).rgb;
            float luma=dot(raw,vec3(.25,.64,.11));
            vec3 c=mix(vec3(luma),raw,1.06-.16*light.z);
            c*=mix(vec3(.90,1.01,1.18),vec3(1.03,1.,.98),light.x);
            c+=light.y*vec3(.115,.036,-.031)*c*(1.-light.z);
            c+=vec3(.012,.025,.044)*(1.-smoothstep(0.,.34,luma));
            c=mix(c,c*c*(3.-2.*c),.14);
            c+=halo*mix(.52,.22,light.x)*(1.-.7*c);
            gl_FragColor=vec4(min(c,vec3(1.)),1.);
        }
        """;
}
