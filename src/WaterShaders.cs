namespace Atmosphere;

public sealed partial class Scene
{
    const string WorldVertex="""
        // <Semantic Name='POSITION' Attribute='a_p' />
        // <Semantic Name='TEXCOORD' Attribute='a_uv' />
        // <Semantic Name='COLOR' Attribute='a_c' />
        attribute vec3 a_p;
        attribute vec2 a_uv;
        attribute vec4 a_c;
        uniform mat4 u_vp;
        varying vec3 p;
        varying vec4 data;
        varying vec2 uv;
        void main(){
            gl_Position=u_vp*vec4(a_p,1.0);
            OPENGL_POSITION_FIX
            p=a_p; data=a_c; uv=a_uv;
        }
        """;

    const string WaterCommon="""
        #ifdef GL_ES
        precision highp float;
        #endif
        uniform vec3 u_eye;
        uniform float u_time;
        varying vec3 p;
        varying vec4 data;
        varying vec2 uv;
        float hash(vec2 k){
            vec3 q=fract(k.xyx*vec3(.1031,.11369,.13787));
            q+=dot(q,q.yzx+19.19);
            return fract((q.x+q.y)*q.z);
        }
        float noise2(vec2 x){
            vec2 i=floor(x),f=fract(x);
            f=f*f*(3.0-2.0*f);
            return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),
                       mix(hash(i+vec2(0,1)),hash(i+1.0),f.x),f.y);
        }
        float rangeFade(){return 1.0-smoothstep(12.0,18.0,distance(u_eye,p));}

        """;

    const string SurfaceFragment=LightingFunctions+"""

        // <Sampler Name='mirrorState' Texture='mirrorTex' />
        uniform sampler2D mirrorTex;
        uniform float mirrorHeight;
        uniform mat4 u_vp;
        uniform vec3 u_up,u_east,u_west,u_sun;
        uniform vec2 u_climate;
        float side(float flags,float mask){return mod(floor(flags/mask),2.0);}
        void main(){
            vec2 q=p.xz;
            float day=u_climate.x,rain=u_climate.y,t=u_time;
            vec3 eye=normalize(u_eye-p);
            vec2 drift=vec2(.33,-.2)*t;
            float a=noise2(q*vec2(1.8,4.4)+drift);
            float b=noise2(q*vec2(3.1,7.1)-drift.yx*1.9);
            float c=noise2(q*vec2(5.,16.)+drift*2.9);
            float swell=sin(3.2*q.x+5.3*q.y+t*1.4+a*3.0);
            vec3 n=normalize(vec3((a-.5)*.19+.018*swell,1.,(b-.5)*.20+(c-.5)*.11+.021*swell));
            vec3 r=reflect(-eye,n);
            float grazing=pow(1.-clamp(dot(n,eye),0.,1.),3.);
            vec3 horizon=mix(u_west,u_east,clamp(.5+.56*r.x,0.,1.));
            vec3 sky=mix(horizon,u_up,smoothstep(.03,.95,r.y));
            float cloud=noise2(r.xz*4.0/(.17+abs(r.y))+vec2(t*.028,0.));
            sky=mix(sky,vec3(.94,.97,1.),.44*day*smoothstep(.55,.87,cloud));
            float clarity=data.g*(1.-.63*rain);
            float depth=data.r;
            vec3 pool=mix(vec3(.065,.62,.59),vec3(.012,.19,.34),smoothstep(0.,.84,depth));
            pool*=mix(.13,1.,day)*(.47+.53*data.g)*(.83+.15*a+.08*b);
            vec3 color=mix(pool,sky,(.15+.78*grazing)*clarity);
            float mirrorWeight=0.;
            if(abs(p.y-mirrorHeight)<.14){
                vec4 clip=u_vp*vec4(p,1.);
                vec2 coord=clip.xy/clip.w*vec2(.5,-.5)+.5+n.xz*vec2(.07,.15);
                vec4 reflected=texture2D(mirrorTex,coord);
                float border=min(min(coord.x,1.-coord.x),min(coord.y,1.-coord.y));
                mirrorWeight=reflected.a*(.28+.62*sqrt(grazing))*smoothstep(0.,.06,border);
                color=mix(color,reflected.rgb*vec3(.82,.95,1.),mirrorWeight);
            }
            float facing=dot(r,u_sun);
            float shine=pow(max(0.,facing),220.)+.19*pow(max(0.,facing),16.);
            float glitter=smoothstep(.76,.96,.43*b+.57*c+.07*swell);
            color+=vec3(1.,.94,.75)*clarity*day*(shine*1.55+glitter*.52);
            float alpha=.44+.32*grazing+.14*depth+.12*glitter+.22*mirrorWeight;
            float bank=floor(data.b*255.+.5);
            if(bank>.5){
                vec4 ds=vec4(uv.y,1.-uv.x,1.-uv.y,uv.x)+1.-
                    vec4(side(bank,1.),side(bank,2.),side(bank,4.),side(bank,8.));
                float d=min(min(ds.x,ds.y),min(ds.z,ds.w));
                vec4 corners=vec4(length(uv-vec2(1,0)),length(uv-1.),length(uv-vec2(0,1)),length(uv))+1.-
                    vec4(side(bank,16.),side(bank,32.),side(bank,64.),side(bank,128.));
                d=min(d,min(min(corners.x,corners.y),min(corners.z,corners.w)));
                float width=.026+.128*a+.036*swell+.045*(b-.5);
                float grain=noise2(floor(q*37.)*.66+drift*1.1);
                float rim=1.-smoothstep(.014,.063,abs(d-width)+.068*(grain-.5));
                float fleck=smoothstep(.66,.83,grain)*(1.-smoothstep(.06,.30,d));
                float foam=clamp(.8*rim*smoothstep(.1,.52,b)+fleck+.26*(1.-smoothstep(.0,.13,d)),0.,1.);
                color=mix(color,vec3(.81,.98,1.)*(.23+.77*day),foam);
                alpha=mix(alpha,.92,foam);
            }
            color=illuminate(p,color,vec3(.47));
            gl_FragColor=vec4(color,alpha*rangeFade());
        }
        """;

    const string BedFragment="""
        void main(){
            vec2 q=p.xz*2.6;
            float t=u_time*.68;
            q+=.23*sin(q.yx*1.62+t)+.18*cos(q*2.07-t*.9);
            float nearest=8.,second=8.;
            for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){
                vec2 off=vec2(float(x),float(y));
                float phase=6.283*hash(floor(q)+off);
                vec2 d=off+.5+.34*sin(vec2(phase,phase*4.)+t)-fract(q);
                float r=dot(d,d);
                second=min(second,max(nearest,r)); nearest=min(nearest,r);
            }
            float net=1.-smoothstep(.003,.105,second-nearest);
            float pulse=.58+.27*sin(3.*q.x+q.y+t)+.15*cos(q.y*3.-t);
            gl_FragColor=vec4(data.rgb,rangeFade()*data.a*net*pulse*.96);
        }
        """;

    const string RibbonFragment="""
        void main(){
            float t=u_time;
            float across=p.x+p.z;
            float flow=1.7*sqrt(uv.y+.05);
            vec2 coords=vec2(across*9.,flow*4.-t*4.6);
            float streak=noise2(coords);
            float spray=noise2(coords*2.9+vec2(t*.11,-t));
            float fine=noise2(coords*vec2(5.4,3.0)-t*.48);
            float edge=smoothstep(.0,.08,min(uv.x,1.-uv.x)+.055*(fine-.45));
            float froth=smoothstep(.79,.99,uv.y+spray*.092);
            float air=smoothstep(.23,.93,.56*streak+.27*spray+.17*fine+.32*froth);
            vec3 color=mix(vec3(.05,.42,.47),vec3(.91,1.,1.),air*.84+froth*.16);
            gl_FragColor=vec4(color*data.rgb,rangeFade()*edge*(.59+.33*air)*data.a);
        }
        """;
}
