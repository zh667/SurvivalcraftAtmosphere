using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    struct CascadeMap
    {
        public RenderTarget2D Target;
        public Matrix Transform;
        public Vector3 Center,Sun;
        public int Frame,Drawn;
    }

    CascadeMap nearMap,farMap;
    Shader caster;
    float sunlight;
    const int MaxLights=6;
    readonly record struct Lamp(Vector3 Position,Vector3 Color,float Radius);
    readonly Vector4[] lightPositions=new Vector4[MaxLights], lightColors=new Vector4[MaxLights];
    readonly float[] distances=new float[MaxLights];
    int lampCount,blueLights;

    void ResetLighting()
    {
        nearMap.Target?.Dispose();
        farMap.Target?.Dispose();
        nearMap=farMap=default;
        caster?.Dispose();
        caster=null;
    }

    void ScanLight(View v,int slot,int x,int z,int y)
    {
        if(!Ready(x,z) || Math.Abs(x-v.X)>12 || Math.Abs(z-v.Z)>12) return;
        int high=Math.Min(y+8,254);
        for(int h=high;h>=Math.Max(1,y-9);h--)
        {
            int val=terrain.GetCellValueFast(x,h,z);
            int id=Terrain.ExtractContents(val);
            if(id==0) continue;
            var block=BlocksManager.Blocks[id];
            if(block is not (LightbulbBlock or FireBlock or TorchBlock or WickerLampBlock or CampfireBlock
                or JackOLanternBlock or LitFurnaceBlock or MagmaBlock)) continue;
            int level=block.GetEmittedLightAmount(val);
            if(level<=0) continue;
            var color=block switch {
                LightbulbBlock=>new Vector3(SubsystemPalette.GetColor(ground,LightbulbBlock.GetColor(Terrain.ExtractData(val)))),
                MagmaBlock=>new Vector3(1,.23f,.045f),
                WickerLampBlock=>new Vector3(1,.82f,.45f),
                _=>new Vector3(1,.46f,.13f)
            };
            if(block is LightbulbBlock) color=Vector3.Normalize(color+new Vector3(.001f));
            v.Emitters[slot]=new(new Vector3(x+.5f,h+.57f,z+.5f),color,level*.39f);
            return;
        }
    }

    void CollectLights(Camera cam,View v)
    {
        Array.Clear(lightPositions);
        Array.Clear(lightColors);
        lampCount=blueLights=0;
        if(!Lights) return;
        int held=cam.GameWidget.PlayerData?.ComponentPlayer?.ComponentMiner?.ActiveBlockValue??0;
        if(BlocksManager.Blocks[Terrain.ExtractContents(held)] is TorchBlock or WickerLampBlock)
        {
            lightPositions[0]=new Vector4(cam.ViewPosition+cam.ViewRight*.31f-Vector3.UnitY*.22f,5.6f);
            lightColors[0]=new Vector4(1,.55f,.23f,1);
            distances[0]=-1;
            lampCount++;
        }
        float time=(float)clock.GameTime;
        foreach(var lamp in v.Emitters.Values)
        {
            if(lamp.Color.Z>lamp.Color.X*1.5f) blueLights++;
            float d=(lamp.Position-cam.ViewPosition).LengthSquared();
            if(d>196) continue;
            int i=lampCount;
            while(i>0 && distances[i-1]>d)
            {
                if(i<MaxLights)
                {
                    distances[i]=distances[i-1];
                    lightPositions[i]=lightPositions[i-1];
                    lightColors[i]=lightColors[i-1];
                }
                i--;
            }
            if(i>=MaxLights) continue;
            distances[i]=d;
            lightPositions[i]=new Vector4(lamp.Position,lamp.Radius);
            lightColors[i]=new Vector4(lamp.Color,(1-.58f*v.Light)*(.94f+.06f*MathF.Sin(time*7+lamp.Position.X)));
            lampCount=Math.Min(MaxLights,lampCount+1);
        }
    }

    void PrepareLighting(Camera cam,View v)
    {
        CollectLights(cam,v);
        var sun=SunVector();
        sunlight=Shadows?Sat((sun.Y-.035f)*6)*v.Light*(1-.89f*v.Rain):0;
        v.ShadowPixels=0;
        if(sunlight<.001f) return;
        var target=Display.RenderTarget;
        var viewport=Display.Viewport;
        var scissor=Display.ScissorRectangle;
        var depth=Display.DepthStencilState;
        var raster=Display.RasterizerState;
        var blend=Display.BlendState;
        try
        {
            caster??=new Shader(CasterVertex,CasterFragment);
            var eye=cam.ViewPosition;
            Bake(ref nearMap,eye,sun,56,Eco?640:1024,Eco?7:3);
            Bake(ref farMap,eye,sun,Math.Max(96,sky.VisibilityRange*2.15f),Eco?768:1536,Eco?24:12);
            v.ShadowPixels=nearMap.Drawn+farMap.Drawn;
        }
        finally
        {
            Display.RenderTarget=target;
            Display.Viewport=viewport;
            Display.ScissorRectangle=scissor;
            Display.DepthStencilState=depth;
            Display.RasterizerState=raster;
            Display.BlendState=blend;
        }
    }

    void Bake(ref CascadeMap map,Vector3 eye,Vector3 sun,float span,int size,int interval)
    {
        if(map.Target!=null && map.Target.Width==size && Time.FrameIndex-map.Frame<interval &&
           (map.Center-eye).LengthSquared()<4 && Vector3.Dot(map.Sun,sun)>.99999f) return;
        EnsureTarget(ref map.Target,size,size,true);
        map.Center=eye;
        map.Frame=Time.FrameIndex;
        map.Sun=sun;
        float reach=span+270;
        Vector3 focus=new(MathF.Round(eye.X),MathF.Round(eye.Y),MathF.Round(eye.Z));
        var view=Matrix.CreateLookAt(focus+sun*reach,focus,Vector3.UnitZ);
        var proj=Matrix.CreateOrthographic(span,span,1,reach*2);
        map.Transform=view*proj;
        Display.RenderTarget=map.Target;
        Display.Clear(Color.White,1,0);
        Display.DepthStencilState=DepthStencilState.Default;
        Display.RasterizerState=RasterizerState.CullNoneScissor;
        Display.BlendState=BlendState.Opaque;
        caster.GetParameter("lightMatrix").SetValue(map.Transform);
        caster.GetParameter("u_samplerState").SetValue(SamplerState.PointClamp);
        map.Drawn=0;
        var frustum=new BoundingFrustum(map.Transform);
        foreach(var chunk in terrain.AllocatedChunks)
        {
            if(chunk.Buffers.Count==0) continue;
            // Include off-camera occluders. Terrain subsets 0..4 are solid, 5 contains cutouts.
            if(!frustum.Intersection(chunk.BoundingBox)) continue;
            ground.TerrainRenderer.DrawTerrainChunkGeometrySubsets(caster,chunk,63);
            map.Drawn++;
        }
    }

    void BindLighting(Shader s)
    {
        s.GetParameter("sunStrength").SetValue(sunlight);
        s.GetParameter("nearVP").SetValue(nearMap.Transform);
        s.GetParameter("farVP").SetValue(farMap.Transform);
        s.GetParameter("nearDepth").SetValue(nearMap.Target??atlas);
        s.GetParameter("farDepth").SetValue(farMap.Target??atlas);
        s.GetParameter("nearState").SetValue(SamplerState.PointClamp);
        s.GetParameter("farState").SetValue(SamplerState.PointClamp);
        s.GetParameter("lamps").SetValue(lightPositions,MaxLights);
        s.GetParameter("tones").SetValue(lightColors,MaxLights);
    }

    const string CasterVertex="""
        // <Semantic Name='POSITION' Attribute='pos' />
        // <Semantic Name='TEXCOORD' Attribute='tex' />
        attribute vec3 pos;
        attribute vec2 tex;
        uniform mat4 lightMatrix;
        varying float z;
        varying vec2 uv;
        void main(){
            gl_Position=lightMatrix*vec4(pos,1.);
            z=gl_Position.z;
            uv=tex;
            OPENGL_POSITION_FIX
        }
        """;
    const string CasterFragment="""
        // <Sampler Name='u_samplerState' Texture='u_texture' />
        #ifdef GL_ES
        precision highp float;
        #endif
        uniform sampler2D u_texture;
        varying float z;
        varying vec2 uv;
        void main(){
            if(texture2D(u_texture,uv).a<.5) discard;
            vec2 pair=fract(z*vec2(1.,255.));
            gl_FragColor=vec4(pair.x-pair.y/255.,pair.y,0.,1.);
        }
        """;

    const string LightingFunctions="""

        // <Sampler Name='nearState' Texture='nearDepth' />
        // <Sampler Name='farState' Texture='farDepth' />
        uniform sampler2D nearDepth,farDepth;
        uniform mat4 nearVP,farVP;
        uniform float sunStrength;
        uniform vec4 lamps[6],tones[6];
        float shadowTap(sampler2D tex,vec2 xy,float depth){
            vec2 packedDepth=texture2D(tex,xy).rg;
            return step(dot(packedDepth,vec2(1.,1./255.)),depth);
        }
        float shade(sampler2D tex,vec3 proj,float stepUV,float bias){
            vec2 p=proj.xy*vec2(.5,-.5)+.5;
            if(max(abs(proj.x),abs(proj.y))>=1.) return 0.;
            vec2 d=vec2(stepUV*.55,0.);
            float z=proj.z-bias;
            return .25*(shadowTap(tex,p+d.xy,z)+shadowTap(tex,p-d.xy,z)+
                        shadowTap(tex,p+d.yx,z)+shadowTap(tex,p-d.yx,z));
        }
        float sunlightBlocked(vec3 p){
            if(sunStrength<.001) return 0.;
            vec3 a=(nearVP*vec4(p,1.)).xyz;
            float border=max(abs(a.x),abs(a.y));
            float closeShadow=shade(nearDepth,a,1./1024.,.000155);
            if(border<.84) return closeShadow*sunStrength;
            float distant=shade(farDepth,(farVP*vec4(p,1.)).xyz,1./1536.,.00029);
            return mix(closeShadow,distant,smoothstep(.84,1.,border))*sunStrength;
        }
        vec3 illuminate(vec3 p,vec3 base,vec3 pigment){
            base*=mix(vec3(1.),vec3(.48,.59,.74),sunlightBlocked(p));
            for(int i=0;i<6;i++){
                if(lamps[i].w<=0.) break;
                vec3 delta=lamps[i].xyz-p;
                float attenuation=max(0.,1.-length(delta)/lamps[i].w);
                base+=(pigment+.14)*tones[i].rgb*tones[i].w*attenuation*attenuation*.95;
                float emissive=1.-smoothstep(.37,.81,length(delta));
                base+=emissive*tones[i].rgb*(.28+.52*pigment);
            }
            return base;
        }
        """;
}
