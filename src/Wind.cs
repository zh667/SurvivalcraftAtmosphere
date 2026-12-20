using Engine;

namespace Atmosphere;

public sealed partial class Scene
{
    // Kept in phase with windField in Landscape.cs. Wind varies in world space, not with the viewer.
    static Vector3 Breeze(Vector3 p,float t,float power)
    {
        float wave=p.X*.46f+p.Z*.31f-t*1.93f;
        float gust=.76f+.47f*MathF.Sin(wave)+.23f*MathF.Sin(p.Z*.9f-t*3.28f);
        float angle=.54f*MathF.Sin(t*.14f)+.22f*MathF.Sin(wave*.59f);
        return new Vector3(MathF.Cos(angle),0,MathF.Sin(angle))*(power*gust);
    }
}
