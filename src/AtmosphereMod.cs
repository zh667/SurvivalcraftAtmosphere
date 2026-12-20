using Engine;
using Engine.Graphics;
using Engine.Input;
using Game;
using GameEntitySystem;

namespace Atmosphere;

public sealed class AtmosphereMod : ModLoader
{
    public static Scene Current { get; private set; }

    public override void __ModInitialize()
    {
        ModsManager.RegisterHook(nameof(OnProjectLoaded), this);
        ModsManager.RegisterHook(nameof(OnProjectDisposed), this);
        ModsManager.RegisterHook(nameof(ChangeSkyColor), this);
    }

    public override void OnModSettingChanged(string[] path,object value)
    {
        if(path.Length==2 && path[0]=="Visuals" && value is bool on)
            Current?.Configure(path[1],on);
    }

    public override void OnProjectLoaded(Project project)
    {
        Current?.Dispose();
        Current = new Scene(project);
    }

    public override void OnProjectDisposed()
    {
        Current?.Dispose();
        Current = null;
    }

    public override Color ChangeSkyColor(Color oldColor, Vector3 direction, float timeOfDay, int temperature)
        => Current?.Tint(oldColor, direction, timeOfDay, temperature) ?? oldColor;
}

public sealed partial class Scene : IDrawable, IDisposable
{
    readonly SubsystemDrawing drawing;
    readonly SubsystemTerrain ground;
    readonly SubsystemSky sky;
    readonly SubsystemTimeOfDay day;
    readonly SubsystemWeather weather;
    readonly SubsystemTime clock;
    readonly Terrain terrain;
    readonly Dictionary<GameWidget, View> views = new();
    int lastKeys = -1;
    int failedStage;
    public int[] DrawOrders { get; } = [-110, -1, 1, 2, 6, 101, 301, 1000];
    public bool Enabled { get; set; } = true;
    public bool Shadows { get; set; }=true;
    public string Error { get; private set; }
    public int DrawCalls { get; private set; }
    public int SkyCalls { get; private set; }
    public string Counts { get; private set; }

    public Scene(Project project)
    {
        drawing = project.FindSubsystem<SubsystemDrawing>(true);
        ground = project.FindSubsystem<SubsystemTerrain>(true);
        terrain = ground.Terrain;
        sky = project.FindSubsystem<SubsystemSky>(true);
        day = project.FindSubsystem<SubsystemTimeOfDay>(true);
        clock = project.FindSubsystem<SubsystemTime>(true);
        weather = project.FindSubsystem<SubsystemWeather>(true);
        ReadOptions();
        drawing.AddDrawable(this);
        Display.DeviceReset += Reset;
    }

    public void Dispose()
    {
        Display.DeviceReset -= Reset;
        drawing.RemoveDrawable(this);
        Reset();
        views.Clear();
    }

    void Reset()
    {
        lowClouds?.Dispose();
        lowClouds=null;
        skyCopy?.Dispose();
        skyCopy=null;
        skyProgram?.Dispose();
        skyProgram=null;
        reflection?.Dispose();
        reflection=null;
        mirrored?.Dispose();
        mirrored=null;
        ResetPost();
        ResetLighting();
        ResetTerrain();
        ResetWater();
        art?.Dispose();
        art=null;
        atlas?.Dispose();
        atlas = null;
        render = null;
        failedStage = 0;
    }

    static float Sat(float q) => Math.Clamp(q, 0f, 1f);
    static float Frac(float f) => f - MathF.Floor(f);
    static float Seed(int x, int z, int salt = 0)
    {
        uint h = unchecked((uint)(x * 277803737 ^ z * 1597334677 ^ salt * 1013904223));
        h ^= h >> 16;
        h *= 0x7feb352du;
        h ^= h >> 15;
        return (h & 0xffffff) / 16777216f;
    }

    internal Color Tint(Color original, Vector3 dir, float time, int temperature)
    {
        if (!Enabled || !Clouds) return original;
        SkyCalls++;
        float upper = Sat(dir.Y * 1.6f);
        float sun = sky.CalculateLightIntensity(time);
        float dawn = sky.CalculateDawnGlowIntensity(time);
        float dusk = sky.CalculateDuskGlowIntensity(time);
        float facing = Sat(0.55f + 0.45f * (dawn > dusk ? -dir.X : dir.X));
        Color noon = Color.Lerp(new Color(162, 211, 231),
            Color.Lerp(new Color(58, 113, 182), new Color(48, 145, 197), Sat(temperature / 16f)), upper);
        var tint = Color.Lerp(Color.Lerp(new Color(26, 37, 68), new Color(7, 12, 38), upper), noon, sun);
        var sunset = Color.Lerp(new Color(255, 142, 87), new Color(103, 85, 155), upper);
        tint = Color.Lerp(tint, sunset, Sat((dawn + dusk) * facing));
        float weight = (0.26f + 0.19f * Sat(dawn + dusk)) * (1 - weather.PrecipitationIntensity * .8f);
        return Color.Lerp(original, tint, weight * (1 - Sat(sky.m_lightningStrikeBrightness)));
    }

    sealed class View
    {
        public readonly Column[] Area = new Column[Side * Side];
        public int Cursor, Frame = -1, X, Z, Y;
        public float Wet, Forest, Dry, Exposure, Rain, Light, Night, Haze, Wind;
        public void ClearAboveWater()
        {
            RainBits=Fronts=Reflected=Rays=Water=Falls=Blades=Deep=Edges=Lava=Embers=Air=Leaves=Fireflies=Floating=Fog=Dust=0;
        }
        public int Submerged, Reflected, Fronts, Rays, Blades, Water, Beds, Deep, Edges, Falls, Air, Floating, ShadowPixels, Embers, Fireflies, Leaves, Fog, Lava, RainBits, Dust;
        public readonly Dictionary<int,Lamp> Emitters=new();
    }

    public void Draw(Camera camera, int drawOrder)
    {
        if(drawOrder==1){ RestoreTerrain(); return; }
        int bit = drawOrder switch { 1000=>64, 6=>32, -1=>16, -110 => 1, 2 => 2, 101 => 4, _ => 8 };
        if ((failedStage & bit) != 0) return;
        try
        {
            if(drawOrder==1000){FinishPost();return;}
            if (drawOrder == -110 && lastKeys != Time.FrameIndex)
            {
                lastKeys = Time.FrameIndex;
                if (Keyboard.IsKeyDownOnce(Key.F8)) Enabled = !Enabled;
                if (Keyboard.IsKeyDownOnce(Key.F9)) Shadows = !Shadows;
            }
            if (!Enabled) return;
            if (!views.TryGetValue(camera.GameWidget, out View v))
            {
                if (views.Count >= 4) views.Clear();
                views.Add(camera.GameWidget, v = new View());
            }
            if (drawOrder == -110)
            {
                if (v.Frame != Time.FrameIndex) UpdateArea(v, camera.ViewPosition);
                if((failedStage&64)==0) BeginPost();
                return;
            }
            if(drawOrder==-1)
            {
                if(render==null) InitRendering();
                PrepareLighting(camera,v);
                BeginTerrain(camera,v);
                return;
            }
            if(sky.ViewUnderMagmaDepth>0) return;
            bool underwater=sky.ViewUnderWaterDepth>0;
            if (drawOrder == 2 && !Shadows) v.ShadowPixels = 0;
            var depth = Display.DepthStencilState;
            var blend = Display.BlendState;
            var raster = Display.RasterizerState;
            try
            {
                if (render == null) InitRendering();
                float t = (float)(clock.GameTime % 36000);
                if (drawOrder == 2)
                {
                    if(Water) DrawBeds(camera,v,t);
                    if(Grass && !underwater) DrawMeadow(camera,v,t);
                }
                else if(drawOrder==6) { if(Clouds && !underwater) DrawAtmosphere(camera,v,t); }
                else if(drawOrder==101)
                {
                    if(Water && !underwater){DrawReflection(camera,v); DrawWater(camera,v,t);}
                }
                else
                {
                    if(underwater)
                    {
                        v.ClearAboveWater();
                        if(Water) DrawSubmerged(camera,v,t);
                    }
                    else
                    {
                        v.Submerged=0;
                        if(Clouds) DrawShafts(camera,v,t);
                        DrawAir(camera, v, t);
                    }
                    if (Counts == null || Time.FrameIndex % 15 == 0)
                        Counts = $"art={(art!=null?1:0)} eco={(Eco?1:0)} mirror={v.Reflected} submerged={v.Submerged} fronts={v.Fronts} post={graded} clouds={skies} rays={v.Rays} blades={v.Blades} terrain={TerrainPasses} water={v.Water} beds={v.Beds} deep={v.Deep} shore={v.Edges} lava={v.Lava} falls={v.Falls} float={v.Floating} air={v.Air} fireflies={v.Fireflies} leaves={v.Leaves} mist={v.Fog} embers={v.Embers} weather={v.RainBits} dust={v.Dust} shadow={v.ShadowPixels} lamps={lampCount} blue={blueLights}";
                }
                render.Flush(camera.ViewProjectionMatrix);
                DrawCalls++;
            }
            finally
            {
                Display.DepthStencilState = depth;
                Display.BlendState = blend;
                Display.RasterizerState = raster;
            }
        }
        catch (Exception ex)
        {
            if(drawOrder==-110 && capturing) RestoreTarget();
            failedStage |= bit;
            render?.Clear();
            Error = $"Atmosphere stage {drawOrder}: {ex}";
            Log.Error(Error);
        }
    }
}
