using System.Reflection;
using System.Text.Json;

namespace Chronicle.Sim.Core;

public enum Terrain : byte { Deep, Shallow, Sand, Grass, Forest, Hills, Mountain, Snow, Desert, Tundra }

public enum Stat { Growth, Cur, Aggr, Martial, Coh }

/// <summary>Anything that nudges a nation's base stats: a race, a leader trait or a government.</summary>
public class StatMods
{
    public double Growth { get; set; }
    public double Cur { get; set; }
    public double Aggr { get; set; }
    public double Martial { get; set; }
    public double Coh { get; set; }

    public double Get(Stat s) => s switch
    {
        Stat.Growth => Growth,
        Stat.Cur => Cur,
        Stat.Aggr => Aggr,
        Stat.Martial => Martial,
        _ => Coh,
    };
}

/// <summary>What a race must hold before it can enter an era: a resource, forest tiles or glory.</summary>
public sealed class NeedDef
{
    public int Res { get; set; }
    public int Forest { get; set; }
    public double Glory { get; set; }
}

public sealed class RaceDef : StatMods
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Desc { get; set; } = "";
    public double[] Pref { get; set; } = [];
    public double Metal { get; set; }
    public double Loot { get; set; } = 1;
    public string[] Syllables { get; set; } = [];
    public string[] Eras { get; set; } = [];
    public NeedDef?[] Needs { get; set; } = [];
    public double[] TerrainMod { get; set; } = [];
    /// <summary>Technologies by era (index 0 is empty: every race starts there). Filled from techs.json.</summary>
    public TechDef[][] Techs { get; set; } = [];
}

/// <summary>A technology: learned on the way into its era, with small lasting effects (see techs.json).</summary>
public sealed class TechDef
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>war, growth or science: what kind of nation studies it first.</summary>
    public string Focus { get; set; } = "science";
    /// <summary>atk, hp, garrison, walls, growth, cap, research: fractions added to the nation's bonuses.</summary>
    public Dictionary<string, double> Effects { get; set; } = [];
    /// <summary>Strategic buildings it allows, by StructureKind name.</summary>
    public string[] Unlock { get; set; } = [];
    /// <summary>Raises the soldiers' kit one tier.</summary>
    public bool Gear { get; set; }
    /// <summary>Set on load: the era it belongs to.</summary>
    public int Era { get; set; }
}

public sealed class EraStep
{
    public double Cost { get; set; }
    public double Mil { get; set; }
}

public sealed class NamedMods : StatMods
{
    public string Name { get; set; } = "";
}

public sealed class TerrainDef
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int[] Color { get; set; } = [0, 0, 0];
    public double Fert { get; set; }
}

public sealed class ResourceDef
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#000000";
}

public sealed class GameData
{
    public RaceDef[] Races { get; private set; } = [];
    public double[][] Hostility { get; private set; } = [];
    public EraStep[] Eras { get; private set; } = [];
    public NamedMods[] Traits { get; private set; } = [];
    public NamedMods[] Governments { get; private set; } = [];
    public TerrainDef[] Terrain { get; private set; } = [];
    public ResourceDef[] Resources { get; private set; } = [];

    public int MaxEra => Eras.Length - 1;

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    sealed class RacesFile
    {
        public double[][] Hostility { get; set; } = [];
        public RaceDef[] Races { get; set; } = [];
    }

    sealed class RulesFile
    {
        public EraStep[] Eras { get; set; } = [];
        public NamedMods[] Traits { get; set; } = [];
        public NamedMods[] Governments { get; set; } = [];
        public TerrainDef[] Terrain { get; set; } = [];
        public ResourceDef[] Resources { get; set; } = [];
    }

    /// <summary>The data compiled into the assembly.</summary>
    public static GameData LoadDefault()
    {
        var asm = typeof(GameData).Assembly;
        return Parse(ReadResource(asm, "races.json"), ReadResource(asm, "rules.json"), ReadResource(asm, "techs.json"));
    }

    /// <summary>Loads races.json and rules.json from a folder, for mods or balance experiments.</summary>
    public static GameData LoadFromDirectory(string dir) =>
        Parse(File.ReadAllText(Path.Combine(dir, "races.json")), File.ReadAllText(Path.Combine(dir, "rules.json")),
            File.Exists(Path.Combine(dir, "techs.json")) ? File.ReadAllText(Path.Combine(dir, "techs.json")) : ReadResource(typeof(GameData).Assembly, "techs.json"));

    static string ReadResource(Assembly asm, string file)
    {
        using var s = asm.GetManifestResourceStream("Chronicle.Sim.Data." + file)
            ?? throw new InvalidOperationException($"Embedded data file '{file}' is missing.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    static GameData Parse(string racesJson, string rulesJson, string techsJson)
    {
        var races = JsonSerializer.Deserialize<RacesFile>(racesJson, Json) ?? throw new InvalidDataException("races.json is empty.");
        var rules = JsonSerializer.Deserialize<RulesFile>(rulesJson, Json) ?? throw new InvalidDataException("rules.json is empty.");
        var data = new GameData
        {
            Races = races.Races,
            Hostility = races.Hostility,
            Eras = rules.Eras,
            Traits = rules.Traits,
            Governments = rules.Governments,
            Terrain = rules.Terrain,
            Resources = rules.Resources,
        };
        var techs = JsonSerializer.Deserialize<Dictionary<string, TechDef[][]>>(techsJson, Json) ?? [];
        foreach (var r in data.Races)
        {
            var eras = techs.TryGetValue(r.Key, out var t) ? t : [];
            r.Techs = [[], .. eras];
            for (int e = 1; e < r.Techs.Length; e++) foreach (var tech in r.Techs[e]) tech.Era = e;
        }
        data.Validate();
        return data;
    }

    void Validate()
    {
        int terrains = Enum.GetValues<Terrain>().Length;
        if (Terrain.Length != terrains) throw new InvalidDataException($"rules.json needs {terrains} terrain entries.");
        if (Hostility.Length != Races.Length) throw new InvalidDataException("Hostility matrix must have one row per race.");
        foreach (var r in Races)
        {
            if (r.Pref.Length != terrains || r.TerrainMod.Length != terrains)
                throw new InvalidDataException($"Race '{r.Key}' needs {terrains} pref and terrainMod values.");
            if (r.Eras.Length != Eras.Length || r.Needs.Length != Eras.Length)
                throw new InvalidDataException($"Race '{r.Key}' needs {Eras.Length} era names and needs.");
            if (r.Syllables.Length == 0) throw new InvalidDataException($"Race '{r.Key}' has no name syllables.");
            if (r.Techs.Length != Eras.Length || r.Techs.Skip(1).Any(e => e.Length == 0))
                throw new InvalidDataException($"Race '{r.Key}' needs technologies for each of eras 1 to {MaxEra} in techs.json.");
        }
    }
}
