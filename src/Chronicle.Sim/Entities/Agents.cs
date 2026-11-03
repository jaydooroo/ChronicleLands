namespace Chronicle.Sim.Entities;

/// <summary>
/// How a world runs. <see cref="Agents"/>: towns are lived in by individual people who farm, cut wood and build
/// (docs/agent-sim-design.md) instead of growing by formula. <see cref="Sandbox"/>: a single village and nothing else.
/// </summary>
public sealed record WorldOptions(bool Agents = false, bool Sandbox = false);

/// <summary><see cref="Gatherer"/>: picks berries, herbs and mushrooms in the country around the town.</summary>
public enum Job : byte { None, Farmer, Woodcutter, Builder, Fisher, Gatherer }

/// <summary>
/// What a person is about: the errand they are walking to, or the work they are doing there.
/// <see cref="War"/>: away as a soldier; the battle code moves them and they rejoin a town when they come back.
/// </summary>
public enum Doing : byte { Idle, Wander, Eat, Farm, Chop, Fetch, Deliver, Build, Haul, Fish, Settle, War, Gather, Raid }

public enum BuildingKind : byte { Stockpile, House, Farm }

/// <summary>A building on one tile of a village: a construction site until enough wood and work have gone into it.</summary>
public sealed class Building
{
    public int Id { get; init; }
    public BuildingKind Kind { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int City { get; set; }
    public bool Done { get; set; }
    public double Work { get; set; }
    public double Wood { get; set; }
    /// <summary>A farm's farmer, −1 while nobody tends it.</summary>
    public int Worker { get; set; } = -1;
    public int Variant { get; init; }
    public bool Gone { get; set; }
}

/// <summary>
/// One person. Fields rather than properties: there are thousands of them and they are touched every round.
/// </summary>
public sealed class Agent
{
    public int Id;
    public string Name = "";
    public int Race, Nation, City;
    /// <summary>The house they sleep in, −1 when homeless.</summary>
    public int Home = -1;
    public bool Female;
    /// <summary>The round they were born in (<see cref="World.RoundCount"/>, may be negative for the first villagers).</summary>
    public long Born;
    /// <summary>Years they will live unless something else kills them first.</summary>
    public float Lifespan;
    public float X, Y;
    public float Hunger, Hp = 1;
    public Job Job;
    public Doing Doing;
    /// <summary>The tile the current errand is about, and the building, if it is about one.</summary>
    public int Target = -1, Site = -1;
    /// <summary>Rounds of work left at the errand's end; nothing else happens until they are done.</summary>
    public int Timer;
    /// <summary>What they carry: 0 nothing, 1 food, 2 wood.</summary>
    public byte CarryKind;
    public float Carry;
    /// <summary>The field they tend, −1 for none.</summary>
    public int Farm = -1;
    /// <summary>Months they have been ill with plague (0 when well), and the round until which they cannot catch it again.</summary>
    public byte Sick;
    public long ImmuneUntil;
    /// <summary>The figure they are on the battlefield while at war, and the enemies they have struck down in all their wars.</summary>
    public Soldier? Soldier;
    public int Kills;
    /// <summary>The raid they are out on (there and back with the loot), −1 when home.</summary>
    public int RaidId = -1;
    public readonly List<int> Path = [];
    public int PathAt;
    public bool Dead;
}
