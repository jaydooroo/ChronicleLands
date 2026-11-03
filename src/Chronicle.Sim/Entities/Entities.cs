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

    /// <summary>Keys of the technologies it knows (see techs.json).</summary>
    public HashSet<string> Techs { get; } = [];
    /// <summary>The technology its scholars are working on, or null between eras.</summary>
    public string? Researching { get; set; }
    /// <summary>Sum of its technologies' effects, by effect name (atk, hp, garrison, walls, growth, cap, research).</summary>
    public Dictionary<string, double> TechBonus { get; } = [];
    /// <summary>Buildings its technologies allow.</summary>
    public HashSet<StructureKind> Unlocked { get; } = [];
    /// <summary>How many kit upgrades it has learned, 0 to 3: the soldiers' gear tier.</summary>
    public int GearTier { get; set; }
    /// <summary>Veterans home from earlier wars; the next army raised takes them along.</summary>
    public List<Veteran> Veterans { get; } = [];
    public int Gov { get; set; }
    public double Glory { get; set; }
    public int LastWar { get; set; }
    public Dictionary<int, double> Grudge { get; } = [];
    public bool Khan { get; set; }
    public bool IndustrialLogged { get; set; }
    public int AllianceId { get; set; } = -1;

    // War footing.
    /// <summary>The nation this one is massing troops against, or −1.</summary>
    public int MobilizeTarget { get; set; } = -1;
    public int MobilizeUntil { get; set; }
    public WarKind MobilizeKind { get; set; }
    public string MobilizeExtra { get; set; } = "";
    /// <summary>After a treaty a nation starts no new war until this year.</summary>
    public int PeaceUntil { get; set; }
    /// <summary>Who this nation pays tribute to (part of its research) and until when.</summary>
    public int TributeTo { get; set; } = -1;
    public int TributeUntil { get; set; }

    // Chronicle.
    public List<int> Rulers { get; } = [];
    public int PeakCities { get; set; }
    public int PeakYear { get; set; }
    public double PeakPop { get; set; }
    public int FallYear { get; set; }
    public string FallHow { get; set; } = "";
}

/// <summary>The map as it stood in one year: who owned each tile, and where the cities were (capitals flagged).</summary>
public sealed record BorderSnapshot(int Year, short[] Owner, int[] CityTiles, int[] CityNations, bool[] Capitals);

/// <summary>What is left of a city burned to the ground: its name, the race that built it, the year and who did it.</summary>
public sealed record Ruin(int X, int Y, string Name, int Race, int Year, string By);

/// <summary>Buildings a city puts up beside its houses and fields.</summary>
public enum StructureKind { Walls, Tower, Barracks, Forge, Library, Market, Mine, Port }

/// <summary>A building on a tile near its city (walls stand on the city's own tile).</summary>
public sealed record Structure(StructureKind Kind, int X, int Y, int Built);

public sealed class City
{
    /// <summary>Strategic buildings, in the order they were built.</summary>
    public List<Structure> Structures { get; } = [];
    public bool Has(StructureKind k) => Structures.Any(s => s.Kind == k);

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
    /// <summary>
    /// Soldiers holding the walls, in army strength units (−1 until first counted). Besiegers must kill them all to take
    /// the city; in peace the garrison refills towards what the city can support.
    /// </summary>
    public double Garrison { get; set; } = -1;
    public int SiegeTick { get; set; } = -1;

    // Lived-in towns (WorldOptions.Agents): the stockpile building, what is in it, and every building of the town.
    public int Stockpile { get; set; } = -1;
    public double Food { get; set; }
    public double Wood { get; set; }
    public List<int> Buildings { get; } = [];
    /// <summary>No open farmland left within reach: the next generation will have to move on.</summary>
    public bool LandFull { get; set; }
    /// <summary>The round until which this town's settlers are still on the road; it sends one party at a time.</summary>
    public long SettlersOut { get; set; }
    /// <summary>Dead in the plague now going through the town (−1 when there is none).</summary>
    public int PlagueDead { get; set; } = -1;
}

/// <summary>
/// What an army is doing: gathering at the border before a war, marching on a goal city, holding the line in front of
/// a threatened city, besieging, falling back after being broken, or going home after peace.
/// </summary>
public enum ArmyState { March, Siege, Retreat, Return, Muster, Defend }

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
    public int General { get; set; } = -1;
    public bool Dead { get; set; }
    /// <summary>Strength when it set out; an army that falls below about half of it breaks.</summary>
    public double InitialStr { get; set; }
    /// <summary>The tick it last fought; renderers show it swinging while engaged.</summary>
    public int EngagedTick { get; set; } = -1;

    /// <summary>The army's standard: where it is along its path, in tiles, moving a little every round.</summary>
    public float Fx { get; set; }
    public float Fy { get; set; }
    public float PrevFx { get; set; }
    public float PrevFy { get; set; }
    /// <summary>How far it is from the current path tile to the next, 0 to 1.</summary>
    public float Progress { get; set; }
    /// <summary>The soldiers marching under its standard. <see cref="Str"/> is the sum of their health.</summary>
    public List<Soldier> Soldiers { get; } = [];
    /// <summary>True while its soldiers are within reach of an enemy; it stops marching to fight.</summary>
    public bool InContact { get; set; }
    /// <summary>The enemy army it was last fighting, for deciding who won when it breaks.</summary>
    public int Foe { get; set; } = -1;
}

/// <summary>
/// One figure on the battlefield, standing for a few dozen men. It has health and an attack, picks an enemy within
/// reach and fights it until one of them falls. Field soldiers follow their army's standard; garrison soldiers
/// hold the walls of their city and appear only while it is under siege.
/// </summary>
public sealed class Soldier
{
    public int Id { get; init; }
    public int Nation { get; init; }
    /// <summary>The army it marches with, or −1 for a garrison soldier.</summary>
    public int Army { get; init; } = -1;
    /// <summary>The city whose walls it holds, or −1 for a field soldier.</summary>
    public int City { get; init; } = -1;
    /// <summary>Its place in the formation: column and row around the standard, or the angle around the walls.</summary>
    public int Slot { get; init; }
    public float X { get; set; }
    public float Y { get; set; }
    /// <summary>Position at the start of the last round, so a renderer can interpolate.</summary>
    public float PrevX { get; set; }
    public float PrevY { get; set; }
    public float Hp { get; set; }
    public float MaxHp { get; init; }
    /// <summary>Damage per blow, before terrain and luck.</summary>
    public float Atk { get; init; }
    public Soldier? Target { get; set; }
    /// <summary>The round it last struck (see <see cref="World.RoundCount"/>), so renderers can show the blow.</summary>
    public long StruckRound { get; set; } = -100;
    public bool FacesLeft { get; set; }
    public bool Dead { get; set; }
    /// <summary>The year it took up arms, and how many enemies it has struck down since.</summary>
    public int Enlisted { get; init; }
    /// <summary>The villager under arms, in a world of individual people; null for a figure standing for many.</summary>
    public Agent? Person { get; init; }
    public int Kills { get; set; }
    /// <summary>True if it was killed, rather than going home with its army or stepping down from the walls.</summary>
    public bool Fell { get; set; }
    /// <summary>Its name, made from its race's syllables; a veteran keeps it from war to war.</summary>
    public string Name { get; init; } = "";
    /// <summary>0 recruit, 1 숙련병 (3 kills), 2 정예병 (8), 3 전설 (15): each rank strikes 10% harder.</summary>
    public int Rank => World.RankFor(Kills);
}

/// <summary>A soldier who came home from a war with kills to their name, waiting in their nation's pool to march again.</summary>
public sealed record Veteran(int Id, string Name, int Kills, int Enlisted);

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

    /// <summary>Cities the attacker set out to take.</summary>
    public List<int> Goals { get; } = [];
    /// <summary>War score from the attacker's side, −100 to 100: battles, captures and holding the goals push it up; time pushes it down.</summary>
    public double Score { get; set; }
    /// <summary>Cities the attacker took from the defender in this war (returned if the defender wins).</summary>
    public List<int> Taken { get; } = [];
    /// <summary>Set by the peace treaty: who won and on what terms.</summary>
    public string? Result { get; set; }
}

public sealed record WarRecord(string Name, int A, int B, int Start, int End, int CapturesA, int CapturesB, double Dead, string Result, string How);

public sealed record FirstRecord(int Nation, int Year);

public sealed record Snapshot(int Year, int Wars, int Alive, int MaxEra, int Disruptions, int TopId, string TopBase, double TopShare, int TopCities);
