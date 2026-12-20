using Engine;
using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    // Limited ground receiver test. The regular terrain shader and scene depth stay untouched.
    const int ShadowSide=23;
    struct Shade
    {
        public int X,Y,Z,Mask;
    }

    void DrawShadows(Camera cam,View v)
    {
        float angle=(day.TimeOfDay-day.Midday)*MathF.Tau;
        float tilt=sky.CalculateSeasonAngle();
        float c=MathF.Cos(angle);
        Vector3 sun=new(MathF.Sin(angle),c*MathF.Cos(tilt),c*MathF.Sin(tilt));
        v.ShadowPixels=0;
        if(sun.Y<.13f || v.Light<.2f) return;
        for(int q=0;q<42;q++)
        {
            int i=v.ShadowCursor;
            v.ShadowCursor=(i+73)%v.Map.Length;
            int x=v.X+i%ShadowSide-11,z=v.Z+i/ShadowSide-11;
            ref var s=ref v.Map[Wrap(x,ShadowSide)+Wrap(z,ShadowSide)*ShadowSide];
            s=default;
            ref Column col=ref v.Area[Slot(x,z)];
            if(!col.Valid || col.X!=x || col.Z!=z || col.Floor==0 || !Ready(x,z)) continue;
            int y=col.Floor;
            Block b=BlockAt(x,y,z);
            if(b is not CubeBlock || b is IceBlock || b is FluidBlock || b.IsTransparent) continue;
            s.X=x; s.Y=y; s.Z=z;
            for(int j=0;j<4;j++)
            {
                Vector3 start=new(x+.25f+.5f*(j&1),y+1.04f,z+.25f+.5f*(j>>1));
                for(float distance=.18f;distance<13;distance+=.44f)
                {
                    Vector3 p=start+sun*distance;
                    int u=Terrain.ToCell(p.X),h=Terrain.ToCell(p.Y),w=Terrain.ToCell(p.Z);
                    int id=terrain.GetCellContents(u,h,w);
                    if(id==0) continue;
                    var obstacle=BlocksManager.Blocks[id];
                    if(obstacle is LeavesBlock ? Seed(u+h,w,j)>.28f : obstacle is CubeBlock && !obstacle.IsTransparent)
                    {
                        s.Mask|=1<<j;
                        break;
                    }
                }
            }
        }
        foreach(ref readonly var s in v.Map.AsSpan())
        {
            if(s.Mask==0 || Math.Abs(s.X-v.X)>11 || Math.Abs(s.Z-v.Z)>11) continue;
            Vector3 origin=new(s.X,s.Y+1.009f,s.Z);
            float alpha=Visibility(cam,origin,11)*.29f*v.Light*(1-.85f*v.Rain);
            if(alpha<.01f || !Ready(s.X,s.Z) || BlockAt(s.X,s.Y,s.Z) is not CubeBlock) continue;
            for(int j=0;j<4;j++)
            {
                if((s.Mask & (1<<j))==0) continue;
                var p=origin+new Vector3((j&1)*.5f,0,(j>>1)*.5f);
                var x=Vector3.UnitX*.5f;
                var z=Vector3.UnitZ*.5f;
                flat.QueueQuad(p,p+x,p+x+z,p+z,Ink(13,23,46,alpha));
                v.ShadowPixels++;
            }
        }
    }
}
