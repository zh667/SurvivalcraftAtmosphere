using Game;

namespace Atmosphere;

public sealed partial class Scene
{
    public const string Package="zh667.SurvivalcraftAtmosphere";
    public bool Eco {get;private set;}
    bool Lights=true, Grass=true, Clouds=true, Water=true, Weather=true, Particles=true;

    void ReadOptions()
    {
        foreach(string option in new[]{"Enabled","Eco","Water","Mirror","Shadows","Lights","Grass","Clouds","Weather","Particles","Post"})
            if(ModSettingsManager.TryGet<bool>(out bool value,Package,"Visuals",option))
                Configure(option,value);
    }

    internal void Configure(string option,bool value)
    {
        switch(option)
        {
            case "Enabled": Enabled=value; break;
            case "Eco": Eco=value; break;
            case "Water": Water=value; break;
            case "Mirror": Reflections=value; break;
            case "Shadows": Shadows=value; break;
            case "Lights": Lights=value; break;
            case "Grass": Grass=value; break;
            case "Clouds": Clouds=value; break;
            case "Weather": Weather=value; break;
            case "Particles": Particles=value; break;
            case "Post": Post=value; break;
        }
    }
}
