using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;
using Chronicle.Sim.Map;
using Chronicle.Sim.Races;

namespace Chronicle.Sim;

/// <summary>
/// The whole simulation state. One tick is one month: armies move every tick, everything else runs once a year.
/// Systems live in partial files under Systems/. Nothing here depends on Godot.
/// </summary>
public sealed partial class World
{
    public const int W = 180, H = 110, N = W * H;

    public GameData Data { get; }
    public ulong Seed { get; }
    internal SimRng Rng { get; }

    // Map layers, one entry per tile.
    public byte[] Terr { get; } = new byte[N];
    public byte[] Res { get; } = new byte[N];
    public ushort[] ResAmount { get; } = new ushort[N];
    public float[] Shade { get; } = new float[N];
    public short[] Owner { get; } = new short[N];
    public int[] CityAt { get; } = new int[N];
    /// <summary>For a river tile, the tile its water flows on to (−1 where there is no river).</summary>
    public int[] RiverNext { get; } = new int[N];
    /// <summary>How many river tiles drain through each river tile: small near the source, large near the mouth.</summary>
    public byte[] RiverFlow { get; } = new byte[N];
    public bool IsRiver(int i) => RiverNext[i] != -1;

    public int Year { get; private set; } = 1;
    public int Tick { get; private set; }

    public List<Nation> Nations { get; } = [];
    public List<City> Cities { get; } = [];
    public List<Army> Armies { get; } = [];
    /// <summary>Every soldier on the map: field armies' and the garrisons of cities under siege.</summary>
    public List<Soldier> Soldiers { get; } = [];
    /// <summary>Cities burned to the ground. A new city founded on the spot clears them away.</summary>
    public List<Ruin> Ruins { get; } = [];
    /// <summary>The borders every five years (and at the start), for replaying how the map changed.</summary>
    public List<BorderSnapshot> BorderHistory { get; } = [];
    public IReadOnlyList<War> Wars => wars;
    public List<Person> People { get; } = [];
    public List<WarRecord> WarRecords { get; } = [];
    public List<Snapshot> Snapshots { get; } = [];
    public FirstRecord?[] FirstEra { get; }
    public List<SimEvent> History { get; } = [];
    public List<GodCommand> CommandLog { get; } = [];

    /// <summary>Raised for every chronicle event, in order.</summary>
    public event Action<SimEvent>? EventRaised;

    // Renderer hand-off: consumers read and clear these.
    public List<VisualCue> Cues { get; } = [];
    public List<int> TerrainChanges { get; } = [];
    public bool TerritoryDirty { get; set; } = true;

    readonly List<War> wars = [];
    readonly Dictionary<long, War> warByKey = [];
    readonly Dictionary<long, double> relations = [];
    readonly Dictionary<long, int> truceUntil = [];
    readonly Dictionary<int, City> cityById = [];
    readonly Dictionary<string, int> warNameCount = [];
    readonly IRaceRules?[] raceRules;
    readonly int[] bfsPrev = new int[N], bfsQueue = new int[N];
    int nextCityId, nextArmyId, nextWarId, nextSoldierId;

    public const int HistoryLimit = 6000;

    public World(GameData data, ulong seed, WorldOptions? options = null)
    {
        Data = data;
        Seed = seed;
        Options = options ?? new WorldOptions();
        Array.Fill(BuildingAt, -1);
        FirstEra = new FirstRecord?[data.Eras.Length];
        Array.Fill(Owner, (short)-1);
        Array.Fill(CityAt, -1);
        Array.Fill(RiverNext, -1);
        WorldGen.Generate(this, seed);
        Rng = new SimRng(seed ^ 0x5EED_F00D_CAFEUL);
        raceRules = data.Races.Select(r => RaceRules.For(r.Key)).ToArray();
        if (Options.Sandbox) SpawnSandboxVillage();
        else SpawnInitialTribes();
        ComputeStats();
        Emit(new SimEvent { Year = Year, Type = EventType.WorldCreated, Importance = 1, Count = Nations.Count });
        SnapshotBorders();
    }

    // ---------------------------------------------------------------- stepping

    /// <summary>Combat rounds per month: soldiers move and strike once a round, so a fight plays out within the month.</summary>
    public const int RoundsPerMonth = 8;
    /// <summary>The round within the month about to run; 0 means the month has just finished.</summary>
    public int Round { get; private set; }
    /// <summary>Rounds run since the world began.</summary>
    public long RoundCount { get; private set; }

    /// <summary>Runs one combat round; the first round of a month also runs the monthly and yearly systems.</summary>
    public void StepRound()
    {
        if (Round == 0)
        {
            Tick++;
            if (Cues.Count > 20000) Cues.Clear(); // nobody is reading them (headless runs)
            MoveArmies();
            if (Tick % 12 == 0)
            {
                Year++;
                Yearly();
            }
            if (Options.Agents) VillagesMonthly();
        }
        if (Options.Agents) AgentRound();
        SoldierRound();
        RoundCount++;
        Round = (Round + 1) % RoundsPerMonth;
    }

    /// <summary>Runs to the end of the current month (a whole month from a month boundary).</summary>
    public void Step()
    {
        do StepRound(); while (Round != 0);
    }

    void SnapshotBorders() => BorderHistory.Add(new BorderSnapshot(Year, (short[])Owner.Clone(),
        Cities.Select(c => Idx(c.X, c.Y)).ToArray(), Cities.Select(c => c.Nation).ToArray(), Cities.Select(c => Nations[c.Nation].Capital == c.Id).ToArray()));

    public void AdvanceYears(int years)
    {
        for (int i = 0; i < years * 12; i++) Step();
    }

    void Yearly()
    {
        if (Options.Agents)
        {
            // Lived-in towns grow, build and feed themselves; the nations research, claim land, make friends and war.
            ComputeStats();
            Research();
            Expand();
            AllianceDiplomacy();
            Diplomacy();
            RaiseArmies();
            Raids();
            Rebellions();
            Leaders();
            CollapseCheck();
            ComputeStats();
            TrackPeaks();
            if (Year % 10 == 0) TakeSnapshot();
            if (Year % 5 == 0) SnapshotBorders();
            return;
        }
        ComputeStats();
        GrowCities();
        Construct();
        Research();
        RaceMechanics();
        Expand();
        Settle();
        AllianceDiplomacy();
        Diplomacy();
        RaiseArmies();
        Rebellions();
        Leaders();
        CollapseCheck();
        ComputeStats();
        TrackPeaks();
        if (Year % 10 == 0) TakeSnapshot();
        if (Year % 5 == 0) SnapshotBorders();
    }

    // ---------------------------------------------------------------- lookups

    public static int Idx(int x, int y) => y * W + x;
    public static bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    public Terrain TerrainAt(int i) => (Terrain)Terr[i];

    public City? CityById(int id) => cityById.TryGetValue(id, out var c) ? c : null;
    public RaceDef RaceOf(Nation n) => Data.Races[n.Race];
    public string EraName(Nation n, int? era = null) => RaceOf(n).Eras[era ?? n.Era];
    public double Fert(Terrain t) => Data.Terrain[(int)t].Fert;

    public double Eff(Nation n, Stat s)
    {
        double v = RaceOf(n).Get(s) + Data.Traits[n.Leader.Trait].Get(s);
        if (RaceOf(n).Key == "human") v += Data.Governments[n.Gov].Get(s);
        return v;
    }

    public string Title(Nation n)
    {
        switch (RaceOf(n).Key)
        {
            case "human":
                return n.Gov switch
                {
                    0 => n.NCity > 1 ? "부족연맹" : "부족",
                    4 => "공화국",
                    5 => "제국",
                    _ => n.NCity >= 9 ? "대왕국" : "왕국",
                };
            case "sylvan": return n.Era < 2 ? "부족" : n.NCity >= 9 ? "대삼림" : "숲";
            case "stonekin": return n.Era < 2 ? "씨족" : n.NCity >= 9 ? "대산왕국" : "산왕국";
            default:
                if (n.Khan) return n.NCity >= 9 ? "초원 제국" : "칸국";
                return n.NCity > 1 ? "씨족연합" : "씨족";
        }
    }

    public string NameOf(Nation n) => n.Base + " " + Title(n);

    internal string GenName(int race, int len = 0)
    {
        var syl = Data.Races[race].Syllables;
        int count = len > 0 ? len : 2 + (Rng.Chance(0.45) ? 1 : 0);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < count; i++) sb.Append(Rng.Pick(syl));
        return sb.ToString();
    }

    Leader NewLeader(int race) => new() { Name = GenName(race, 2), Trait = Rng.Next(Data.Traits.Length), Since = Year };

    static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    double BaseRel(Nation a, Nation b) => (a.Race == b.Race ? 20 : 0) - Data.Hostility[a.Race][b.Race] * 40;

    public double GetRelation(Nation a, Nation b) => relations.TryGetValue(Key(a.Id, b.Id), out var v) ? v : BaseRel(a, b);

    internal void SetRelation(Nation a, Nation b, double v) => relations[Key(a.Id, b.Id)] = Math.Clamp(v, -100, 100);

    public bool AtWar(int a, int b) => a != b && warByKey.ContainsKey(Key(a, b));

    public War? WarBetween(int a, int b) => warByKey.TryGetValue(Key(a, b), out var w) ? w : null;

    public bool InTruce(int a, int b) => truceUntil.TryGetValue(Key(a, b), out var y) && y > Year;

    public int WarsOf(Nation n)
    {
        int c = 0;
        foreach (var w in wars) if (w.A == n.Id || w.B == n.Id) c++;
        return c;
    }

    public double Strength(Nation n)
    {
        double s = n.Pop * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (ArmsTrade(n) ? 1.15 : 1);
        foreach (var a in Armies) if (a.Nation == n.Id) s += a.Str;
        return s;
    }

    /// <summary>True when a friendly stonekin neighbour sells this nation weapons.</summary>
    public bool ArmsTrade(Nation n)
    {
        if (RaceOf(n).Key == "stonekin") return false;
        foreach (int m in n.Neighbors)
        {
            var M = Nations[m];
            if (M.Alive && RaceOf(M).Key == "stonekin" && !AtWar(n.Id, m) && GetRelation(n, M) > 20) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- chronicle plumbing

    internal void Emit(SimEvent e)
    {
        History.Add(e);
        if (History.Count > HistoryLimit) History.RemoveRange(0, 1000);
        EventRaised?.Invoke(e);
    }

    internal void Emit(EventType type, int importance, Nation? a = null, Nation? b = null, string city = "", string person = "",
        string war = "", string text = "", string text2 = "", double num = 0, double num2 = 0, int count = 0, bool flag = false)
    {
        Emit(new SimEvent
        {
            Year = Year, Type = type, Importance = importance,
            A = a?.Id ?? -1, B = b?.Id ?? -1, AName = a != null ? NameOf(a) : "", BName = b != null ? NameOf(b) : "",
            City = city, Person = person, War = war, Text = text, Text2 = text2, Num = num, Num2 = num2, Count = count, Flag = flag,
        });
    }

    // ---------------------------------------------------------------- map helpers

    internal void SetTerrain(int i, Terrain t)
    {
        Terr[i] = (byte)t;
        TerrainChanges.Add(i);
    }

    public bool CityNear(int x, int y, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (InBounds(X, Y) && CityAt[Idx(X, Y)] >= 0) return true;
            }
        return false;
    }

    bool OwnedNear(Nation n, int x, int y, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (InBounds(X, Y) && Owner[Idx(X, Y)] == n.Id) return true;
            }
        return false;
    }

    bool NearWater(int x, int y, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (InBounds(X, Y) && Terr[Idx(X, Y)] <= (byte)Terrain.Shallow) return true;
            }
        return false;
    }

    public City? NearestCity(double x, double y)
    {
        City? best = null;
        double bd = double.MaxValue;
        foreach (var c in Cities)
        {
            double d = (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y);
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    static double Dist(City a, City b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------------------------------------------------------------- entities

    internal Nation MakeNation(int race, int? x = null, int? y = null, int era = 0, int parent = -1, double pop = 40)
    {
        int id = Nations.Count;
        var n = new Nation
        {
            Id = id, Race = race, Base = GenName(race), Hue = (id * 137.508 + race * 23) % 360,
            Founded = Year, Parent = parent, Era = era, LastWar = Year,
        };
        n.Leader = NewLeader(race);
        Nations.Add(n);
        Crown(n, n.Leader);
        if (x is int cx && y is int cy)
        {
            var c = MakeCity(n, cx, cy, pop);
            n.Capital = c.Id;
            ClaimRadius(n, cx, cy, 2);
            n.Cities.Add(c);
            n.NCity = 1;
            if (Options.Agents) FoundVillage(c, 12);
        }
        if (era > 0) GrantTechsUpTo(n, era);
        return n;
    }

    internal City MakeCity(Nation n, int x, int y, double pop)
    {
        var c = new City { Id = nextCityId++, Nation = n.Id, X = x, Y = y, Pop = pop, Name = GenName(n.Race, 2), Cap = pop, Founded = Year };
        Cities.Add(c);
        cityById[c.Id] = c;
        CityAt[Idx(x, y)] = c.Id;
        Ruins.RemoveAll(r => Math.Abs(r.X - x) <= 1 && Math.Abs(r.Y - y) <= 1); // built over the ruins
        Owner[Idx(x, y)] = (short)n.Id;
        TerritoryDirty = true;
        return c;
    }

    void ClaimRadius(Nation n, int x, int y, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (!InBounds(X, Y) || dx * dx + dy * dy > r * r + 1) continue;
                int i = Idx(X, Y);
                if (Terr[i] >= (byte)Terrain.Sand && Owner[i] == -1) Owner[i] = (short)n.Id;
            }
        TerritoryDirty = true;
    }

    void SpawnInitialTribes(int perRace = 2)
    {
        var placed = new List<(int x, int y)>();
        for (int r = 0; r < Data.Races.Length; r++)
            for (int k = 0; k < perRace; k++)
                for (int attempt = 0; attempt < 600; attempt++)
                {
                    int x = 4 + Rng.Next(W - 8), y = 4 + Rng.Next(H - 8), i = Idx(x, y);
                    int minD = attempt < 400 ? 22 : 12;
                    if (Data.Races[r].Pref[Terr[i]] < 0.9 || Owner[i] != -1) continue;
                    if (placed.Any(p => Math.Sqrt((p.x - x) * (p.x - x) + (p.y - y) * (p.y - y)) < minD)) continue;
                    var n = MakeNation(r, x, y);
                    placed.Add((x, y));
                    Emit(EventType.TribeFounded, 1, n, text: Data.Terrain[Terr[i]].Name, text2: Data.Races[r].Name);
                    break;
                }
    }

    /// <summary>One human village on the best open farmland with woods nearby, for watching a village grow on its own.</summary>
    void SpawnSandboxVillage()
    {
        int race = Array.FindIndex(Data.Races, r => r.Key == "human");
        int best = -1;
        double bestScore = double.MinValue;
        for (int y = 12; y < H - 12; y++)
            for (int x = 12; x < W - 12; x++)
            {
                if (Terr[Idx(x, y)] != (byte)Terrain.Grass) continue;
                double fert = 0, wood = 0;
                for (int dy = -6; dy <= 6; dy++)
                    for (int dx = -6; dx <= 6; dx++)
                    {
                        var t = (Terrain)Terr[Idx(x + dx, y + dy)];
                        if (t == Terrain.Forest) wood++;
                        else fert += Fert(t);
                    }
                double score = fert + Math.Min(wood, 30) * 0.8;
                if (score > bestScore) { bestScore = score; best = Idx(x, y); }
            }
        var n = MakeNation(race, best % W, best / W);
        Emit(EventType.TribeFounded, 1, n, text: Data.Terrain[Terr[best]].Name, text2: Data.Races[race].Name);
    }

    // ---------------------------------------------------------------- determinism

    /// <summary>Hash of everything that drives future ticks. Two worlds with equal hashes will keep evolving identically.</summary>
    public ulong StateHash()
    {
        ulong h = 1469598103934665603UL;
        void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
        Mix((ulong)Year); Mix((ulong)Tick);
        foreach (short o in Owner) Mix((ulong)(o + 1));
        foreach (byte t in Terr) Mix(t);
        foreach (var c in Cities) { Mix((ulong)c.Id); Mix((ulong)c.Nation); Mix((ulong)BitConverter.DoubleToInt64Bits(c.Pop)); Mix((ulong)BitConverter.DoubleToInt64Bits(c.Garrison)); Mix((ulong)c.Structures.Count); }
        foreach (var n in Nations) { Mix(n.Alive ? 1UL : 0UL); Mix((ulong)n.Era); Mix((ulong)(n.AllianceId + 1)); Mix((ulong)BitConverter.DoubleToInt64Bits(n.Rp)); Mix((ulong)n.Techs.Count); Mix((ulong)n.Veterans.Count); }
        foreach (var a in Armies) { Mix((ulong)a.Id); Mix((ulong)Idx(a.X, a.Y)); Mix((ulong)BitConverter.DoubleToInt64Bits(a.Str)); }
        foreach (var s in Soldiers) { Mix((ulong)s.Id); Mix((ulong)BitConverter.SingleToInt32Bits(s.X)); Mix((ulong)BitConverter.SingleToInt32Bits(s.Hp)); }
        foreach (var a in Agents) { Mix((ulong)a.Id); Mix((ulong)BitConverter.SingleToInt32Bits(a.X)); Mix((ulong)BitConverter.SingleToInt32Bits(a.Y)); Mix((ulong)a.Job); }
        foreach (var c in Cities) { Mix((ulong)BitConverter.DoubleToInt64Bits(c.Food)); Mix((ulong)BitConverter.DoubleToInt64Bits(c.Wood)); }
        Mix((ulong)Buildings.Count);
        Mix((ulong)Round);
        Mix((ulong)Ruins.Count);
        Mix(Rng.Fingerprint);
        return h;
    }
}
