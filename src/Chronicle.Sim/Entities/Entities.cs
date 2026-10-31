namespace Chronicle.Sim.Entities;

public sealed class Leader
{
    public string Name { get; init; } = "";
    public int Trait { get; init; }
    public int Since { get; init; }
    public int PersonId { get; set; } = -1;
}

public sealed class Nation
{
    public int Id { get; init; }
    public int Race { get; init; }
    public string Base { get; set; } = "";
    public double Hue { get; init; }
    public bool Alive { get; set; } = true;
    public int Founded { get; init; }
    public int Parent { get; init; } = -1;

    public int Capital { get; set; } = -1;
    public int Era { get; set; }
    public double Rp { get; set; }
    public double RpRate { get; set; }
    public Leader Leader { get; set; } = new();

    // Recomputed every year from the map and city list.
    public double Pop { get; internal set; }
    public int NCity { get; internal set; }
    public int Tiles { get; internal set; }
    public int Forest { get; internal set; }
    public int[] ResCount { get; } = new int[8];
    public HashSet<int> Res { get; } = [];
    public HashSet<int> TradeRes { get; } = [];
    public SortedSet<int> Neighbors { get; } = [];
    public List<City> Cities { get; } = [];

    public List<double> PopHistory { get; } = [];
    public int CollapseUntil { get; set; }
    public int CalmUntil { get; set; }
    public string? Stalled { get; set; }
    public int StalledRes { get; set; }
    public int InspiredUntil { get; set; }

    // Race mechanics.
    public HashSet<int> Learned { get; } = [];
    public int Gov { get; set; }
    public double Glory { get; set; }
    public int LastWar { get; set; }
    public Dictionary<int, double> Grudge { get; } = [];
    public bool Khan { get; set; }
    public bool IndustrialLogged { get; set; }
    public int AllianceId { get; set; } = -1;

    // Chronicle.
    public List<int> Rulers { get; } = [];
    public int PeakCities { get; set; }
    public int PeakYear { get; set; }
    public double PeakPop { get; set; }
    public int FallYear { get; set; }
    public string FallHow { get; set; } = "";
}

public sealed class City
{
    public int Id { get; init; }
    public int Nation { get; set; }
    public int X { get; init; }
    public int Y { get; init; }
    public double Pop { get; set; }
    public string Name { get; init; } = "";
    public double Cap { get; set; }
    public int BlessUntil { get; set; }
    public int FamineUntil { get; set; }
    public int Founded { get; init; }
}

/// <summary>What an army is doing: marching on an enemy city, besieging it, falling back after a defeat, or going home after peace.</summary>
public enum ArmyState { March, Siege, Retreat, Return }

public sealed class Army
{
    public ArmyState State { get; set; } = ArmyState.March;
    /// <summary>The city it was raised from and goes back to.</summary>
    public int Home { get; set; } = -1;
    public int Id { get; init; }
    public int Nation { get; init; }
    public int Enemy { get; init; }
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Tile at the start of the last tick, so a renderer can interpolate the march.</summary>
    public int PrevX { get; set; }
    public int PrevY { get; set; }
    public double Str { get; set; }
    public int[] Path { get; set; } = [];
    public int PathIndex { get; set; }
    public int Target { get; set; }
    public int General { get; init; } = -1;
    public bool Dead { get; set; }
}

public sealed class Person
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Role { get; set; } = "";
    public int Nation { get; init; }
    public int Born { get; init; }
    public int Died { get; set; }
    public string Fate { get; set; } = "";
    public int Deeds { get; set; }
    public string Trait { get; set; } = "";
    public bool Famous { get; set; }
}

public enum WarKind { Border, Conquest, Independence, Mine, Horde, Alliance, Divine }

/// <summary>A pact whose members never attack each other, share trade and answer each other's calls to arms.</summary>
public sealed class Alliance
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Founded { get; init; }
    public List<int> Members { get; } = [];
    public bool Active { get; set; } = true;
    public int Ended { get; set; }
    public int PeakMembers { get; set; }
    public double Hue { get; init; }
}

public sealed class War
{
    public int Id { get; init; }
    public int A { get; init; }
    public int B { get; init; }
    public int Start { get; init; }
    public string Name { get; init; } = "";
    public WarKind Kind { get; init; }
    /// <summary>Cities captured by A (index 0) and by B (index 1).</summary>
    public int[] Captures { get; } = new int[2];
    public double Dead { get; set; }
    public int HordeOf { get; set; } = -1;
    /// <summary>For an ally answering a call to arms: the war they joined. It ends when that war ends.</summary>
    public int Parent { get; init; } = -1;
}

public sealed record WarRecord(string Name, int A, int B, int Start, int End, int CapturesA, int CapturesB, double Dead, string Result, string How);

public sealed record FirstRecord(int Nation, int Year);

public sealed record Snapshot(int Year, int Wars, int Alive, int MaxEra, int Disruptions, int TopId, string TopBase, double TopShare, int TopCities);
