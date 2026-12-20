using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    Shader skyProgram,skyCopy;
    RenderTarget2D lowClouds;
    readonly TexturedBatch3D screen=new();
    int skies;
    void Quad(Shader shader,float depth=0)
    {
        screen.QueueQuad(new Vector3(-1,1,depth),new Vector3(1,1,depth),
            new Vector3(1,-1,depth),new Vector3(-1,-1,depth),UV0,UV1,UV2,UV3,Color.White);
        Display.RasterizerState=RasterizerState.CullNoneScissor;
        try {screen.FlushWithDeviceState(shader);} finally {screen.Clear();}
    }

    void DrawAtmosphere(Camera cam,View v,float time)
    {
        if(!sky.DrawSkyEnabled || !sky.m_viewIsSkyVisible || SettingsManager.SkyRenderingMode==SkyRenderingMode.Disabled) return;
        skyProgram??=new Shader(SkyVertex,SkyFragment);
        skyProgram.GetParameter("inverseView").SetValue(cam.InvertedProjectionMatrix*cam.InvertedViewMatrix.OrientationMatrix);
        skyProgram.GetParameter("stride").SetValue(Eco?2f:1f);
        skyProgram.GetParameter("eye").SetValue(cam.ViewPosition);
        skyProgram.GetParameter("sun").SetValue(SunVector());
        skyProgram.GetParameter("horizon").SetValue(new Vector3(sky.ViewFogColor));
        skyProgram.GetParameter("climate").SetValue(new Vector4(time,v.Light,v.Rain,
            SettingsManager.SkyRenderingMode==SkyRenderingMode.NoClouds?0:1));
        Display.BlendState=BlendState.NonPremultiplied;
        Display.DepthStencilState=DepthStencilState.DepthRead;
        if(!Eco) Quad(skyProgram,1);
        else
        {
            var target=Display.RenderTarget;
            var viewport=Display.Viewport;
            var scissor=Display.ScissorRectangle;
            EnsureTarget(ref lowClouds,Math.Max(1,viewport.Width/2),Math.Max(1,viewport.Height/2),false);
            skyCopy??=new Shader(ScreenVertex,FrameHeader+"\nvoid main(){gl_FragColor=texture2D(picture,uv);}");
            try
            {
                Display.RenderTarget=lowClouds;
                Display.DepthStencilState=DepthStencilState.None;
                Display.BlendState=BlendState.Opaque;
                Quad(skyProgram,1);
            }
            finally
            {
                Display.RenderTarget=target;
                Display.Viewport=viewport;
                Display.ScissorRectangle=scissor;
            }
            Display.DepthStencilState=DepthStencilState.DepthRead;
            Display.BlendState=BlendState.NonPremultiplied;
            SampleFrame(skyCopy,lowClouds);
            Quad(skyCopy,1);
        }
        skies++;
    }

    // Short shafts originate in canopy openings. Stop at the first solid block along the sun ray.
    void DrawShafts(Camera cam,View v,float time)
    {
        v.Rays=0;
        Vector3 sun=SunVector();
        if(sun.Y<.17f || v.Light<.3f || v.Rain>.65f) return;
        Vector3 side=Vector3.Cross(sun,cam.ViewDirection);
        if(side.LengthSquared()<.001f) return;
        side=Vector3.Normalize(side);
        foreach(ref readonly var c in v.Area.AsSpan())
        {
            if(!c.Valid || c.Canopy<1 || c.Seed>.42f || !Ready(c.X,c.Z)) continue;
            Vector3 high=new(c.X+.5f,c.Canopy-.08f,c.Z+.5f);
            float fade=Visibility(cam,high,16);
            if(fade<=0 || terrain.GetCellLight(c.X,c.Canopy-1,c.Z)<8) continue;
            float length=0;
            for(float d=.3f;d<10;d+=.34f)
            {
                var p=high-sun*d;
                int x=Terrain.ToCell(p.X),y=Terrain.ToCell(p.Y),z=Terrain.ToCell(p.Z);
                if(y<1 || !Ready(x,z)) break;
                int id=terrain.GetCellContents(x,y,z);
                if(id!=0 && BlocksManager.Blocks[id] is not (TallGrassBlock or FlowerBlock)) break;
                length=d;
            }
            if(length<1.4f) continue;
            var mid=high-sun*(length*.5f);
            float width=.13f+.36f*c.Seed+.06f*MathF.Sin(time*.6f+c.X);
            float power=fade*v.Light*(1-v.Rain)*(.165f+.08f*v.Haze);
            Sprite(glow,Tile.Haze,mid,side*(width*2.7f),sun*(length*.52f),Ink(255,227,147,power));
            Sprite(glow,Tile.Haze,mid+side*.05f,side*(width*.58f),sun*(length*.56f),Ink(255,245,194,power*.84f));
            v.Rays++;
            if(v.Rays>=32) break;
        }
    }

    const string SkyVertex="""
        // <Semantic Name='POSITION' Attribute='pos' />
        attribute vec3 pos;
        uniform mat4 inverseView;
        varying vec3 ray;
        void main(){
            ray=(inverseView*vec4(pos.xy,.5,1.)).xyz;
            gl_Position=vec4(pos,1.);
            OPENGL_POSITION_FIX
        }
        """;

    const string SkyFragment="""
        #ifdef GL_ES
        precision highp float;
        #endif
        varying vec3 ray;
        uniform vec3 sun,eye,horizon;
        uniform vec4 climate;
        uniform float stride;
        float seed(vec2 k){
            vec3 q=fract(k.xyx*vec3(.1031,.11369,.13787));
            q+=dot(q,q.yzx+19.19);
            return fract((q.x+q.y)*q.z);
        }
        float cell(vec2 q){
            vec2 f=fract(q),i=floor(q);
            f=f*f*(3.-2.*f);
            return mix(mix(seed(i),seed(i+vec2(1,0)),f.x),
                       mix(seed(i+vec2(0,1)),seed(i+1.),f.x),f.y);
        }
        float density(vec3 p){
            vec2 q=p.xz*.022;
            float billow=cell(q)*.56+cell(q*2.36+p.y*.013)*.24+cell(q*6.3-p.y*.08)*.13+cell(q*16.7+p.y*.034)*.07;
            float cap=abs((p.y-158.)/9.);
            return smoothstep(.495,.69,billow+.25*climate.z-.19*cap*cap);
        }
        void main(){
            vec3 d=normalize(ray);
            float light=climate.y,rain=climate.z;
            float align=max(dot(d,sun),0.);
            float dusk=1.-smoothstep(.01,.48,abs(sun.y));
            float y=max(d.y,0.);
            // Short wavelengths scatter more at the zenith. Long, low paths shift toward amber.
            vec3 trans=exp(-vec3(.13,.22,.41)/(y+.14));
            vec3 zenith=mix(vec3(.018,.034,.10),vec3(.14,.41,.78),light);
            vec3 rim=mix(horizon,vec3(1.,.49,.24),dusk*(.25+.73*align)*(1.-rain));
            vec3 air=mix(rim,zenith,smoothstep(0.,.73,y));
            air+=light*(1.-trans)*vec3(.12,.21,.24)*(.6+.4*align*align);
            float phase=.005/pow(max(.034,1.86-1.83*align),1.45);
            air+=vec3(1.,.76,.47)*phase*light*(1.-rain);
            air=mix(air,horizon,.6*rain);
            float alpha=.67*light*(1.-.8*smoothstep(.986,1.,align))*(.5+.5*smoothstep(0.,.25,y));
            if(y>.052 && climate.w>.5){
                // Integrate sunlight and absorption through a finite cloud layer, from near to far.
                vec3 start=vec3(eye.x+climate.x*.87,eye.y,eye.z+.16*climate.x);
                float transmission=1.;
                vec3 cloud=vec3(0.);
                for(int j=0;j<10;j++){
                    if(float(j)*stride>=10.) break;
                    float h=149.15+(float(j)*1.8+1.5*seed(gl_FragCoord.xy))*stride;
                    if(h<=eye.y) continue;
                    vec3 p=start+d*((h-eye.y)/y);
                    float cloudMass=density(p);
                    if(cloudMass>.01){
                        float lit=1.-density(p+sun*6.3);
                        float opacity=1.-exp(-.77*stride*cloudMass/max(.35,y));
                        vec3 base=mix(vec3(.39,.49,.64),vec3(1.,.99,.93),.52*lit+.32*(h-149.)/18.+.16*cell(p.xz*.27));
                        base=mix(base,vec3(1.,.58,.34),dusk*(.25+.5*lit)*align);
                        base*=mix(.10,1.,light)*(1.-rain*.5);
                        cloud+=base*opacity*transmission;
                        transmission*=1.-opacity;
                        if(transmission<.04) break;
                    }
                }
                float fade=smoothstep(.052,.23,y);
                float coverage=fade*(1.-transmission);
                float weight=alpha*(1.-coverage)+coverage;
                air=(air*alpha*(1.-coverage)+cloud*fade)/max(.001,weight);
                alpha=weight;
            }
            gl_FragColor=vec4(air,alpha);
        }
        """;
}
