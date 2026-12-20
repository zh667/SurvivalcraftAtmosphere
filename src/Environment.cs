using Game;
using Engine;

namespace Atmosphere;

public sealed partial class Scene
{
    const int Radius = 20, Side = 2 * Radius + 1;
    struct Column
    {
        public int X, Z, Surface, Floor, Canopy, Fire, Fall, Depth, Bed;
        public float A, B, C, D, Seed;
        public int Bank;
        public bool Valid, Hot, Flower;
        public Color Foliage, Petal;
        public readonly float Height(float x, float z) =>
            (A + (B - A) * x) * (1 - z) + (D + (C - D) * x) * z;
        public readonly Vector3 At(float x, float z, float lift = .019f) =>
            new(X + x, Surface + Height(x, z) + lift, Z + z);
    }
    static int Wrap(int n, int size) => (n % size + size) % size;
    static int Slot(int x, int z) => Wrap(x, Side) + Side * Wrap(z, Side);
    bool Ready(int x, int z) => terrain.GetChunkAtCell(x, z) is { State: >= TerrainChunkState.InvalidLight };
    Block BlockAt(int x, int y, int z) => BlocksManager.Blocks[terrain.GetCellContents(x,y,z)];
    static readonly int[] DX = [0, 1, 0, -1, 1, 1, -1, -1];
    static readonly int[] DZ = [-1, 0, 1, 0, -1, 1, 1, -1];

    void UpdateArea(View v, Vector3 p)
    {
        int x = Terrain.ToCell(p.X), z = Terrain.ToCell(p.Z), y = Math.Clamp(Terrain.ToCell(p.Y), 1, 254);
        bool reset = v.Frame < 0 || Math.Abs(x-v.X) > Radius || Math.Abs(z-v.Z) > Radius || Math.Abs(y-v.Y)>10;
        if (reset)
        {
            Array.Clear(v.Area);
            v.Emitters.Clear();
            v.Cursor = 0;
        }
        v.Frame = Time.FrameIndex;
        v.X=x; v.Y=y; v.Z=z;
        // A rolling torus. A full refresh takes 13 frames; no callbacks from terrain worker threads.
        int work=Eco && !reset ? 96 : 136;
        for (int j=0; j<work; j++)
        {
            int k = v.Cursor;
            v.Cursor = (v.Cursor + 223) % v.Area.Length;
            int sx = x + k % Side - Radius, sz = z + k / Side - Radius;
            int slot=Slot(sx,sz);
            v.Emitters.Remove(slot);
            v.Area[slot] = Scan(sx,sz,y);
            if(Lights) ScanLight(v,slot,sx,sz,y);
        }
        int samples=0, trees=0, wet=0, exposed=0, dry=0;
        for(int i=-6;i<=6;i+=2)
        for(int j=-6;j<=6;j+=2)
        {
            int sx=x+i,sz=z+j;
            ref Column c=ref v.Area[Slot(sx,sz)];
            if (!c.Valid || c.X!=sx || c.Z!=sz) continue;
            samples++;
            if(c.Canopy>0) trees++;
            if(c.Surface>0 && !c.Hot) wet++;
            if(terrain.GetSeasonalTemperature(sx,sz)>8 && terrain.GetSeasonalHumidity(sx,sz)<8) dry++;
            if (terrain.GetTopHeight(sx,sz) <= y+1 || c.Canopy>0 && c.Floor <= y) exposed++;
        }
        float n=Math.Max(samples,1);
        float kBlend=reset ? 1 : Sat(Time.FrameDuration * 3);
        v.Wet += (Sat(wet*3/n + terrain.GetSeasonalHumidity(x,z)/24f)-v.Wet)*kBlend;
        v.Forest += (Sat(trees*4/n)-v.Forest)*kBlend;
        v.Dry += (dry/n*(1-v.Wet)-v.Dry)*kBlend;
        bool inside=terrain.GetTopHeight(x,z)>y && BlockAt(x,terrain.GetTopHeight(x,z),z) is not LeavesBlock;
        v.Exposure = inside ? 0 : Sat(exposed/n*1.5f);
        v.Light=Sat(sky.SkyLightIntensity);
        v.Rain=weather.PrecipitationIntensity;
        v.Night=Sat((.42f-v.Light)*3.3f);
        v.Haze=Sat(.09f* v.Forest + .75f*sky.CalculateDawnGlowIntensity(day.TimeOfDay)
            +.4f*sky.CalculateDuskGlowIntensity(day.TimeOfDay)+weather.FogIntensity+v.Rain*.6f+v.Night*.21f);
        v.Wind=.28f+v.Rain*1.15f+.14f*MathF.Sin((float)clock.GameTime*.7f);
    }

    Column Scan(int x,int z,int y)
    {
        if (!Ready(x,z)) return default;
        Column c = new() { X=x, Z=z, Seed=Seed(x,z), Valid=true };
        int high=Math.Min(y+14,terrain.GetTopHeight(x,z));
        for(int h=high;h>=Math.Max(1,y-18);h--)
        {
            int val=terrain.GetCellValueFast(x,h,z);
            int id=Terrain.ExtractContents(val);
            if(id==0) continue;
            Block b=BlocksManager.Blocks[id];
            if(b is LeavesBlock tree)
            {
                c.Canopy=h;
                c.Foliage=tree.GetLeavesBlockColor(val,terrain,x,h,z);
                continue;
            }
            if(b is FireBlock) { c.Fire=h; continue; }
            if(b is FlowerBlock)
            {
                c.Flower=true;
                c.Petal=b switch {
                    RedFlowerBlock=>new Color(223,69,59),
                    PurpleFlowerBlock=>new Color(173,120,214),
                    _=>new Color(248,242,213)
                };
            }
            if(b is FluidBlock liquid && b is WaterBlock or MagmaBlock)
            {
                if(!FluidBlock.GetIsTop(Terrain.ExtractData(val))) break;
                c.Surface=h; c.Hot=b is MagmaBlock;
                Measure(ref c,liquid,val);
                break;
            }
            if (b.IsCollidable_(val))
            {
                c.Floor=h;
                break;
            }
        }
        return c;
    }

    void Measure(ref Column c, FluidBlock fluid,int val)
    {
        Span<float> rim=stackalloc float[8];
        int x=c.X,y=c.Surface,z=c.Z;
        float mid=fluid.GetLevelHeight(FluidBlock.GetLevel(Terrain.ExtractData(val)));
        for(int i=0;i<8;i++)
        {
            int u=x+DX[i],w=z+DZ[i];
            if(!Ready(u,w)){rim[i]=mid;continue;}
            int cell=terrain.GetCellValueFast(u,y,w);
            int id=Terrain.ExtractContents(cell);
            rim[i]=fluid.CalculateNeighborHeight(cell);
            if(id==0 || fluid.IsTheSameFluid(id)) continue;
            var solid=BlocksManager.Blocks[id];
            if(!solid.IsCollidable_(cell) || solid is LeavesBlock) continue;
            foreach(var box in solid.GetCustomCollisionBoxes(ground,cell))
            {
                if(box.Max.Y<mid-.035f || box.Min.Y>mid) continue;
                if(DX[i]>0 && box.Min.X>.01f || DX[i]<0 && box.Max.X<.99f ||
                   DZ[i]>0 && box.Min.Z>.01f || DZ[i]<0 && box.Max.Z<.99f) continue;
                c.Bank |= 1<<i;
                break;
            }
        }
        c.A=FluidBlock.CalculateFluidVertexHeight(mid,rim[3],rim[0],rim[7]);
        c.B=FluidBlock.CalculateFluidVertexHeight(mid,rim[0],rim[1],rim[4]);
        c.C=FluidBlock.CalculateFluidVertexHeight(mid,rim[1],rim[2],rim[5]);
        c.D=FluidBlock.CalculateFluidVertexHeight(mid,rim[2],rim[3],rim[6]);
        if(c.Hot) return;
        c.Depth=1;
        while(c.Depth<12 && y-c.Depth>0 && BlockAt(x,y-c.Depth,z) is WaterBlock) c.Depth++;
        if(c.Depth<=7 && y>c.Depth && BlockAt(x,y-c.Depth,z) is CubeBlock bed && !bed.IsTransparent)
            c.Bed=y-c.Depth;
        if(y<3 || c.Depth<2) return;
        // Stop at the first exposed outlet beside a vertical water column.
        for(int h=y-1;h>=Math.Max(1,y-16);h--)
        {
            if(BlockAt(x,h,z) is not WaterBlock) break;
            for(int i=0;i<4;i++)
            {
                int u=x+DX[i],w=z+DZ[i];
                if(!Ready(u,w) || terrain.GetCellContents(u,h+1,w)!=0) continue;
                if(BlockAt(u,h,w) is WaterBlock && y-h>=2)
                    c.Fall=Math.Max(c.Fall, y-h+1);
            }
        }
    }
}
