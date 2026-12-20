using Atmosphere;
using Engine;
using Game;

namespace SceneProbe;

// For a disposable test copy created by tools/prepare-probe.ps1. Never include this DLL in the playable mod.
public sealed class Probe : ModLoader
{
    readonly string root = AppContext.BaseDirectory;
    IEnumerator<int> tour;
    string Report => Path.Combine(root,"probe.txt");
    public override void __ModInitialize()
    {
        if (!File.Exists(Path.Combine(root,"isolated-probe.flag"))) return;
        SettingsManager.FileAssociationEnabled=false;
        SettingsManager.MusicVolume=SettingsManager.SoundsVolume=0;
        File.WriteAllText(Report,ModsManager.APIVersionString+" initialized\n");
    }

    public override void OnLoadingFinished(List<Action> actions)
    {
        if (!File.Exists(Path.Combine(root,"isolated-probe.flag"))) return;
        actions.Add(()=> {tour=Visit().GetEnumerator();Window.Frame+=Step;});
    }

    void Step()
    {
        try { if(tour.MoveNext()) return; Note("PASS"); }
        catch(Exception ex) { Note("FAIL "+ex); }
        Window.Frame-=Step;
        Window.Close();
    }

    void Note(string text)=>File.AppendAllText(Report,text+"\n");

    IEnumerable<int> Visit()
    {
        while(ScreensManager.CurrentScreen is not MainMenuScreen) yield return 0;
        SettingsManager.VisibilityRange=64;
        SettingsManager.ShowGuiInScreenshots=false;
        SettingsManager.ShowLogoInScreenshots=false;
        string worlds=Path.GetFullPath(Storage.GetSystemPath(WorldsManager.WorldsDirectoryName));
        if(!worlds.StartsWith(root,StringComparison.OrdinalIgnoreCase)) throw new Exception("Worlds outside test root");
        var w=WorldsManager.CreateWorld(new WorldSettings {
            Name="Reedbank",Seed="714",TerrainGenerationMode=TerrainGenerationMode.FlatContinent,
            GameMode=GameMode.Creative,TerrainLevel=64,EnvironmentBehaviorMode=EnvironmentBehaviorMode.Static,
            AreSeasonsChanging=false,TimeOfDayMode=TimeOfDayMode.Day,AreWeatherEffectsEnabled=false
        });
        var container=ScreensManager.FindScreen<GameScreen>("Game").Children.Find<ContainerWidget>("GamesWidget");
        GameManager.LoadProject(w,container);
        var project=GameManager.Project;
        var player=new PlayerData(project){Name="Probe",InputDevice=WidgetInputDevice.All};
        project.FindSubsystem<SubsystemPlayers>(true).AddPlayerData(player);
        ScreensManager.SwitchScreen("Game");
        Note("waiting for world");
        while(!player.IsReadyForPlaying) yield return 0;
        player.ComponentPlayer.ComponentLocomotion.IsCreativeFlyEnabled=true;
        for(int j=0;j<25;j++) yield return 0;
        var p=player.ComponentPlayer.ComponentBody.Position;
        int x=Terrain.ToCell(p.X),z=Terrain.ToCell(p.Z)-11;
        var ground=project.FindSubsystem<SubsystemTerrain>(true);
        int y=ground.Terrain.GetTopHeight(x,z);
        Note($"site {x},{y},{z}");
        if(AtmosphereMod.Current is not Scene scene) throw new Exception("Mod not attached");
        var game=project.FindSubsystem<SubsystemGameInfo>(true);
        var weather=project.FindSubsystem<SubsystemWeather>(true);
        void Set(int i,int h,int j,int id,int data=0) => ground.ChangeCell(x+i,y+h,z+j,Terrain.MakeBlockValue(id,0,data));
        int water=WaterBlock.Index;
        int top=FluidBlock.SetIsTop(0,true);
        for(int i=-9;i<=9;i++)
        for(int j=-7;j<=7;j++)
        {
            if(i*i+j*j*1.52f<38+3*MathF.Sin(j))
                Set(i,0,j,water,top);
            if(j<=-5 && Math.Abs(i)<=5)
            {
                int hill=4+(int)(1.2f*MathF.Cos(i*1.3f+j));
                for(int h=1;h<=hill;h++) Set(i,h,j,h==hill?GrassBlock.Index:GraniteBlock.Index);
            }
        }
        for(int i=-1;i<=0;i++)
        for(int h=0;h<=4;h++) Set(i,h,-4,water,h==4?top:0);
        foreach(var (dx,dz) in new (int,int)[]{(-6,2),(-5,-3),(6,-2),(6,3),(-8,-5),(8,-5),(-4,5)})
        {
            for(int h=1;h<=5;h++) Set(dx,h,dz,OakWoodBlock.Index);
            for(int i=-2;i<=2;i++)
            for(int j=-2;j<=2;j++)
            for(int h=4;h<=7;h++)
                if(i*i+j*j+(h-5)*(h-5)<8 && (i!=0 || j!=0 || h>5)) Set(dx+i,h,dz,OakLeavesBlock.Index);
        }
        for(int a=-14;a<=-2;a++)
        for(int b=6;b<=13;b++)
        {
            Set(a,0,b,GrassBlock.Index);
            if((a+b)%3==0) Set(a,1,b,(a+b)%2==0?RedFlowerBlock.Index:TallGrassBlock.Index);
        }
        Set(5,0,5,MagmaBlock.Index,top);
        Set(4,0,5,OakWoodBlock.Index);
        Set(4,1,5,FireBlock.Index);
        var fixedCam=player.GameWidget.FindCamera<FixedCamera>();
        player.GameWidget.ActiveCamera=fixedCam;
        var eye=new Vector3(x+1.5f,y+3.6f,z+8.4f);
        fixedCam.SetupPerspectiveCamera(eye,Vector3.Normalize(new Vector3(x,y+1.5f,z-2)-eye),Vector3.UnitY);
        for(int j=0;j<85;j++) yield return 0;
        void Check(string name)
        {
            Note(name+" "+scene.DrawCalls+" sky="+scene.SkyCalls+" "+scene.Counts);
            if(scene.Error!=null || scene.DrawCalls==0 || scene.SkyCalls==0) throw new Exception(scene.Error??"draw not reached");
            ScreenCaptureManager.Capture(1152,648,name+".png");
        }
        for(int i=0;i<=5;i++) Note($"w{i} "+
            string.Join(" ",Enumerable.Range(-5,4).Select(j=> {int cell=ground.Terrain.GetCellValue(x,y+i,z+j);return Terrain.ExtractContents(cell)+"/"+Terrain.ExtractData(cell);})));
        Note("Fire="+ground.Terrain.GetCellContents(x+4,y+1,z+5));
        Check("day");
        scene.Enabled=false;
        for(int j=0;j<4;j++) yield return 0;
        Check("without");
        scene.Enabled=true;
        // A shallow shelf and a central basin distinguish bed illumination from surface tint.
        for(int i=-3;i<=3;i++)
        for(int j=-3;j<=3;j++)
        {
            int depth=Math.Max(1,6-Math.Max(Math.Abs(i),Math.Abs(j))*2);
            for(int h=1;h<depth;h++) Set(i,-h,j,water);
            Set(i,-depth,j,SandBlock.Index);
        }
        fixedCam.SetupPerspectiveCamera(new Vector3(x+1.3f,y+6.4f,z+3.9f),
            Vector3.Normalize(new Vector3(-1.1f,-6.5f,-3.9f)),Vector3.UnitY);
        for(int j=0;j<39;j++) yield return 0;
        Check("basin");
        for(int j=0;j<35;j++) yield return 0;
        Check("basinLater");

        fixedCam.SetupPerspectiveCamera(new Vector3(x-2,y+2.08f,z+10.7f),
            Vector3.Normalize(new Vector3(-6,-.82f,-2)),Vector3.UnitY);
        for(int j=0;j<31;j++) yield return 0;
        Check("wind");
        double stop=Time.RealTime+.8;
        while(Time.RealTime<stop) yield return 0;
        Check("windLater");
        fixedCam.SetupPerspectiveCamera(new Vector3(x+1,y+10,z+8),
            Vector3.Normalize(new Vector3(-1,.43f,-.22f)),Vector3.UnitY);
        for(int j=0;j<25;j++) yield return 0;
        Check("clouds");
        fixedCam.SetupPerspectiveCamera(eye,Vector3.Normalize(new Vector3(x,y+1.5f,z-2)-eye),Vector3.UnitY);
        scene.Shadows=true;
        for(int j=0;j<38;j++) yield return 0;
        Check("shadow");
        scene.Reflections=false;
        for(int j=0;j<18;j++) yield return 0;
        Check("skyOnly");
        scene.Reflections=true;
        scene.Shadows=false;
        for(int j=0;j<18;j++) yield return 0;
        Check("unshadowed");
        scene.Shadows=true;
        game.WorldSettings.TimeOfDayMode=TimeOfDayMode.Sunset;
        for(int j=0;j<35;j++) yield return 0;
        Check("sunset");
        game.WorldSettings.TimeOfDayMode=TimeOfDayMode.Night;
        for(int j=0;j<37;j++) yield return 0;
        Check("night");
        scene.Post=false;
        for(int j=0;j<19;j++) yield return 0;
        Check("rawNight");
        scene.Post=true;
        int lamp=LightbulbBlock.SetLightIntensity(LightbulbBlock.SetColor(4,11),15);
        Set(-3,0,5,GraniteBlock.Index);
        Set(-3,1,5,LightbulbBlock.Index,lamp);
        // Maintain a fixed blue test signal independently of the electricity simulation.
        double until=Time.RealTime+4;
        for(int j=0;j<300 && Time.RealTime<until;j++)
        {
            if(j>60 && scene.Counts.Contains("blue=1") && scene.Counts.Contains("lamps=3")) break;
            ground.Terrain.SetCellValueFast(x-3,y+1,z+5,Terrain.MakeBlockValue(LightbulbBlock.Index,15,lamp));
            yield return 0;
        }
        Note($"lampCell={ground.Terrain.GetCellValue(x-3,y+1,z+5)} state={ground.Terrain.GetChunkAtCell(x-3,z+5).State}");
        Check("lantern");
        Set(-3,1,5,0);
        game.WorldSettings.TimeOfDayMode=TimeOfDayMode.Day;
        game.WorldSettings.AreWeatherEffectsEnabled=true;
        weather.ManualPrecipitationStart();
        for(int j=0;j<33;j++){weather.PrecipitationIntensity=1; yield return 0;}
        Check("rain");
        game.WorldSettings.AreWeatherEffectsEnabled=false;
        for(int i=-1;i<=0;i++)
        for(int h=1;h<=4;h++) Set(i,h,-4,0);
        for(int j=0;j<50;j++) yield return 0;
        Check("dam");

        // Force the two climate branches in the disposable world only.
        game.WorldSettings.AreWeatherEffectsEnabled=true;
        foreach(bool cold in new[]{true,false})
        {
            int cx=Terrain.ToCell(eye.X),cz=Terrain.ToCell(eye.Z);
            for(int a=cx-21;a<=cx+21;a++)
            for(int b=cz-21;b<=cz+21;b++)
            {
                ground.Terrain.SetTemperature(a,b,cold?0:15);
                ground.Terrain.SetHumidity(a,b,cold?15:0);
            }
            if(!cold)
            {
                // Remove the water next to the camera. A dry climate alone can still be a wet shore.
                for(int a=cx-20;a<=cx+20;a++)
                for(int b=cz-20;b<=cz+20;b++)
                {
                    int dune=(int)(1.4f+MathF.Sin((a-cx)*.42f+(b-cz)*.37f));
                    int height=y+(Math.Abs(b-cz)>6?dune:0);
                    int upper=Math.Min(y+10,ground.Terrain.GetTopHeight(a,b));
                    for(int h=upper;h>height;h--) Set(a-x,h-y,b-z,0);
                    for(int h=y;h<=height;h++) Set(a-x,h-y,b-z,SandBlock.Index);
                }
            }
            weather.ManualPrecipitationStart();
            double end=Time.RealTime+2.0;
            do {weather.PrecipitationIntensity=1;yield return 0;} while(Time.RealTime<end);
            var shaft=weather.GetPrecipitationShaftInfo(cx,cz);
            Note($"climate {ground.Terrain.GetSeasonalTemperature(cx,cz)} {ground.Terrain.GetSeasonalHumidity(cx,cz)} {shaft.Type} {shaft.Intensity}");
            if(cold ? shaft.Type!=PrecipitationType.Snow || shaft.Intensity<=0 : shaft.Intensity>0)
                throw new Exception("Climate setup failed");
            Check(cold?"snow":"sand");
            if(scene.Counts.Contains("weather=0 ")) throw new Exception("Missing weather particles");
        }
        game.WorldSettings.AreWeatherEffectsEnabled=false;
        weather.PrecipitationIntensity=0;
        for(int a=-8;a<=8;a++)
        for(int b=-10;b<=7;b++)
        {
            int depth=5+(int)(MathF.Cos(a*.74f)+MathF.Sin(b));
            for(int h=y+3;h>y;h--) Set(a,h-y,b,0);
            for(int h=0;h<depth;h++) Set(a,-h,b,water,h==0?top:0);
            Set(a,-depth,b,SandBlock.Index);
        }
        fixedCam.SetupPerspectiveCamera(new Vector3(x+.45f,y-1.0f,z+4.8f),
            Vector3.Normalize(new Vector3(.12f,-.23f,-1)),Vector3.UnitY);
        for(int j=0;j<115;j++) yield return 0;
        Check("underwater");
        if(scene.Error!=null) throw new Exception(scene.Error);
        GameManager.DisposeProject();
        if(AtmosphereMod.Current!=null) throw new Exception("world lifecycle leak");
    }
}
