using Engine;
using Engine.Graphics;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    Shader solid,leaves,previousSolid,previousLeaves;
    public int TerrainPasses { get; private set; }

    void RestoreTerrain()
    {
        if(previousSolid!=null && TerrainRenderer.m_opaqueShader==solid)
            TerrainRenderer.m_opaqueShader=previousSolid;
        if(previousLeaves!=null && TerrainRenderer.m_alphaTestedShader==leaves)
            TerrainRenderer.m_alphaTestedShader=previousLeaves;
        previousSolid=previousLeaves=null;
    }

    void ResetTerrain()
    {
        RestoreTerrain();
        solid?.Dispose();
        leaves?.Dispose();
        solid=leaves=null;
        meadow.Clear();
    }

    static string PlantSlots(bool tree)
    {
        var slots=new SortedSet<int>();
        foreach(var b in BlocksManager.Blocks)
        {
            if(tree ? b is not LeavesBlock : b is not (FlowerBlock or TallGrassBlock)) continue;
            if(b.GetType().Assembly!=typeof(GrassBlock).Assembly) continue;
            foreach(int d in new[]{0,1,8,16,24})
            {
                int value=Terrain.MakeBlockValue(b.BlockIndex,0,d);
                if(b.GetTextureSlotCount(value)==16) slots.Add(b.GetFaceTextureSlot(0,value));
            }
        }
        return slots.Count==0 ? "false" : string.Join(" || ",slots.Select(s=>"slot=="+s+".0"));
    }

    void BeginTerrain(Camera cam,View v)
    {
        RestoreTerrain();
        if(TerrainRenderer.m_opaqueShader==null || TerrainRenderer.m_alphaTestedShader==null) return;
        solid??=new Shader(LandscapeVertex,LandscapeFragment);
        leaves??=new Shader(LandscapeVertex.Replace("TREE_TEST",PlantSlots(true)).Replace("HERB_TEST",PlantSlots(false)),
            LandscapeFragment,new ShaderMacro("PLANTS"));
        var climate=new Vector4((float)(clock.GameTime%36000),v.Wind,v.Light,v.Rain);
        solid.GetParameter("animate").SetValue(Grass?1f:0f);
        leaves.GetParameter("animate").SetValue(Grass?1f:0f);
        solid.GetParameter("u_climate").SetValue(climate);
        leaves.GetParameter("u_climate").SetValue(climate);
        BindLighting(solid);
        BindLighting(leaves);
        previousSolid=TerrainRenderer.m_opaqueShader;
        previousLeaves=TerrainRenderer.m_alphaTestedShader;
        TerrainRenderer.m_opaqueShader=solid;
        TerrainRenderer.m_alphaTestedShader=leaves;
        TerrainPasses++;
    }

    const string LandscapeVertex="""
        // <Semantic Name='POSITION' Attribute='pos' />
        // <Semantic Name='TEXCOORD' Attribute='tex' />
        // <Semantic Name='COLOR' Attribute='tint' />
        attribute vec3 pos;
        attribute vec2 tex;
        attribute vec4 tint;
        uniform vec4 u_climate;
        uniform float animate;
        uniform vec2 u_origin,u_hazeStartDensity;
        uniform vec3 u_viewPosition,u_fogBottomTopDensity;
        uniform float u_fogYMultiplier;
        uniform mat4 u_viewProjectionMatrix;
        varying vec4 color;
        varying vec2 uv;
        varying float fog;
        varying vec3 world;
        vec2 windField(vec3 p){
            float t=u_climate.x;
            float wave=p.x*.46+p.z*.31-t*1.93;
            float gust=.76+.47*sin(wave)+.23*sin(p.z*.9-t*3.28);
            float angle=.54*sin(t*.14)+.22*sin(wave*.59);
            return vec2(cos(angle),sin(angle))*u_climate.y*gust;
        }
        void main(){
            uv=tex;
            color=tint;
            vec3 p=pos;
            vec2 tile=floor(tex*16.);
            float slot=tile.x+16.*tile.y;
            float distanceToEye=distance(pos,u_viewPosition);
            float patchiness=.5+.28*sin(p.x*.35+p.z*.53)+.22*cos(p.z*.24-p.x*.41);
            #ifdef PLANTS
            bool tree=TREE_TEST;
            bool flower=HERB_TEST;
            if(animate>.5 && (tree||flower)){
                float root=tree?.083:.27*(1.-step(.5,fract(tex.y*16.)));
                p.xz+=windField(p)*root*(1.-smoothstep(24.,65.,distanceToEye));
                color.rgb*=mix(vec3(.81,.90,1.09),vec3(1.24,1.03,.86),patchiness);
            }
            #else
            if(animate>.5 && slot==0.0) color.rgb*=mix(vec3(.78,.91,1.14),vec3(1.27,1.04,.86),patchiness);
            #endif
            world=p;
            vec3 offset=p-u_viewPosition;
            vec3 fd=u_fogBottomTopDensity;
            float skyFog=1.-smoothstep(fd.x,max(fd.x+.01,fd.y),p.y+.5*(u_viewPosition.y-p.y));
            float d=length(offset*vec3(1.,u_fogYMultiplier,1.));
            fog=clamp(max(0.,(d-u_hazeStartDensity.x)*u_hazeStartDensity.y)+skyFog*fd.z*d,0.,1.);
            float haze=(.0028+.011*u_climate.w)*max(0.,d-12.);
            fog=1.-(1.-fog)*exp(-haze*(.74+.26*u_climate.z));
            color.rgb*=1.-u_climate.w*.035;
            gl_Position=u_viewProjectionMatrix*vec4(p-vec3(u_origin.x,0.,u_origin.y),1.);
            OPENGL_POSITION_FIX
        }
        """;

    const string LandscapeFragment="""
        // <Sampler Name='u_samplerState' Texture='u_texture' />
        #ifdef GL_ES
        precision highp float;
        #endif
        """ + LightingFunctions + """

        uniform sampler2D u_texture;
        uniform vec3 u_fogColor;
        #ifdef PLANTS
        uniform float u_alphaThreshold;
        #endif
        varying vec4 color;
        varying vec2 uv;
        varying float fog;
        varying vec3 world;
        void main(){
            vec4 result=texture2D(u_texture,uv)*color;
            #ifdef PLANTS
            if(result.a<=u_alphaThreshold) discard;
            #endif
            result.rgb=illuminate(world,result.rgb,texture2D(u_texture,uv).rgb);
            result.rgb=mix(result.rgb,u_fogColor,fog);
            gl_FragColor=result;
        }
        """;
}
