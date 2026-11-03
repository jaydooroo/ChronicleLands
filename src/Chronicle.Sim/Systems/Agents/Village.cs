using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// The village as a household, once a month: who is born and who dies of old age or plague, who sleeps where, what to
/// build next and where, who does which job, and when the young set off to found a village of their own.
/// Population is never set here, only counted: it is however many live.
/// </summary>
public sealed partial class World
{
    const int HouseBeds = 4;
    const double BirthPerMonth = 0.016;
    /// <summary>Roughly how many a field feeds, for planning; what it really feeds depends on the soil and the walk.</summary>
    const double FedPerField = 3.5;
    /// <summary>A town this big sends settlers even with land to spare; one out of land sends them from this size.</summary>
    const int CrowdedTown = 120, SettleFrom = 36;

    static double WoodCost(BuildingKind k) => k switch { BuildingKind.House => 4, BuildingKind.Farm => 1, _ => 0 };
    static double WorkCost(BuildingKind k) => k switch { BuildingKind.House => 20, BuildingKind.Farm => 10, _ => 0 };

    /// <summary>Gives a new tribe's town its first villagers and a camp to start from.</summary>
    void FoundVillage(City c, int people)
    {
        var n = Nations[c.Nation];
        for (int k = 0; k < people; k++)
        {
            // Mostly young adults, a few children and elders.
            double age = k < 2 ? 2 + Rng.Next(10) : 16 + Rng.Next(30);
            Agents.Add(NewAgent(n, c, c.X + 0.5f + (float)Rng.Range(-1.5, 1.5), c.Y + 0.5f + (float)Rng.Range(-1.5, 1.5), RoundCount - (long)(age * RoundsPerYear)));
        }
        MakeCamp(c, people);
        c.Food = people * 2;
    }

    /// <summary>A stockpile on the town tile, enough houses to sleep in and a few fields: what a party sets up on arrival.</summary>
    void MakeCamp(City c, int people)
    {
        c.Stockpile = AddBuilding(c, BuildingKind.Stockpile, c.X, c.Y, done: true).Id;
        c.Wood = 8;
        c.Pop = people;
        for (int k = 0; k < (people + HouseBeds - 1) / HouseBeds; k++)
            if (PlaceSite(c, BuildingKind.House) is { } h) Finish(h);
        for (int k = 0; k < people / 4; k++)
            if (PlaceSite(c, BuildingKind.Farm) is { } f) Finish(f);
    }

    Agent NewAgent(Nation n, City c, float x, float y, long born)
    {
        var (mean, sd) = RaceOf(n).Key switch { "sylvan" => (90.0, 15.0), "stonekin" => (75.0, 10.0), "tusk" => (45.0, 8.0), _ => (55.0, 10.0) };
        double spread = (Rng.NextDouble() + Rng.NextDouble() + Rng.NextDouble() - 1.5) * 2; // about normal, ±3
        return new Agent
        {
            Id = nextAgentId++, Name = GenName(n.Race, 2), Race = n.Race, Nation = n.Id, City = c.Id,
            Female = Rng.Chance(0.5), Born = born, Lifespan = (float)Math.Max(20, mean + spread * sd),
            X = x, Y = y, Hunger = (float)Rng.Range(0, 0.4),
        };
    }

    Building AddBuilding(City c, BuildingKind kind, int x, int y, bool done = false)
    {
        var b = new Building { Id = Buildings.Count, Kind = kind, X = x, Y = y, City = c.Id, Done = done, Variant = Rng.Next(3) };
        Buildings.Add(b);
        c.Buildings.Add(b.Id);
        int i = Idx(x, y);
        BuildingAt[i] = b.Id;
        if (Owner[i] != c.Nation) { Owner[i] = (short)c.Nation; TerritoryDirty = true; }
        BuildingsVersion++;
        return b;
    }

    void Finish(Building b)
    {
        b.Done = true;
        b.Work = WorkCost(b.Kind);
        b.Wood = WoodCost(b.Kind);
        BuildingsVersion++;
    }

    Building? NextSite(City c)
    {
        Building? best = null;
        foreach (int id in c.Buildings)
        {
            var b = Buildings[id];
            if (b.Done || b.Gone) continue;
            // Houses first when people sleep outside, else the oldest site.
            if (best == null || (b.Kind == BuildingKind.House && best.Kind != BuildingKind.House)) best = b;
        }
        return best;
    }

    /// <summary>How far from the stockpile the village builds: a hamlet keeps close, a big village spreads out.</summary>
    static double VillageReach(City c) => Math.Min(6.5, 3 + Math.Sqrt(c.Pop) * 0.45);

    /// <summary>
    /// How good a tile's soil is to this race's farmers. Sylvans tend groves inside the forest instead of clearing
    /// it, stonekin terrace the hills, and the tusk herds graze thin grass that would starve a plough.
    /// </summary>
    double FarmSoil(Nation n, Terrain t) => RaceOf(n).Key switch
    {
        "sylvan" when t == Terrain.Forest => 1.0,
        "stonekin" when t == Terrain.Hills => 0.95,
        "tusk" when t is Terrain.Tundra or Terrain.Desert or Terrain.Sand => Fert(t) + 0.3,
        _ => t == Terrain.Forest ? 0 : Fert(t),
    };

    /// <summary>
    /// Chooses a tile for a new building and lays out the site. Houses gather near the stockpile and each other on
    /// ground the race likes and keep off the best soil; fields want rich soil and a river, and do not mind a walk.
    /// A little chance in each, so no two villages come out alike.
    /// </summary>
    Building? PlaceSite(City c, BuildingKind kind)
    {
        var n = Nations[c.Nation];
        var pref = RaceOf(n).Pref;
        bool sylvan = RaceOf(n).Key == "sylvan";
        var s = Buildings[c.Stockpile];
        double reach = VillageReach(c);
        int R = (int)Math.Ceiling(reach);
        int best = -1;
        double bestScore = double.MinValue;
        for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
            {
                int x = s.X + dx, y = s.Y + dy;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > reach || x < 1 || y < 1 || x >= W - 1 || y >= H - 1) continue;
                int i = Idx(x, y);
                var t = (Terrain)Terr[i];
                if (BuildingAt[i] >= 0 || CityAt[i] >= 0 || IsRiver(i)) continue;
                if (t <= Terrain.Shallow || t is Terrain.Mountain or Terrain.Snow) continue;
                if (t == Terrain.Forest && !sylvan) continue;
                if (Owner[i] != -1 && Owner[i] != c.Nation) continue;
                int same = 0, any = 0;
                bool water = false;
                for (int ny = -1; ny <= 1; ny++)
                    for (int nx = -1; nx <= 1; nx++)
                    {
                        if (nx == 0 && ny == 0) continue;
                        int j = Idx(x + nx, y + ny);
                        if (BuildingAt[j] >= 0) { any++; if (Buildings[BuildingAt[j]].Kind == kind) same++; }
                        if (IsRiver(j)) water = true;
                    }
                double soil = FarmSoil(n, t), score;
                if (kind == BuildingKind.House)
                    // Neighbours are welcome, but not on every side: lanes stay open between the houses.
                    score = -d + Math.Min(same, 2) * 0.4 - (same >= 3 ? 1.5 : 0) + (any > 0 ? 0.8 : 0) - soil * 0.5
                          + pref[(int)t] * 0.8 + Rng.NextDouble() * 1.2;
                else
                {
                    if (soil < 0.3) continue;
                    score = soil * 2 + (water ? 0.7 : 0) - d * 0.45 + same * 0.3 + Rng.NextDouble() * 0.6;
                }
                if (score > bestScore) { bestScore = score; best = i; }
            }
        return best < 0 ? null : AddBuilding(c, kind, best % W, best / W);
    }

    /// <summary>Monthly household work for every lived-in town.</summary>
    void VillagesMonthly()
    {
        RaidsMonthly();
        var byCity = new Dictionary<int, List<Agent>>();
        foreach (var a in Agents)
        {
            if (a.Dead || a.Doing is Doing.Settle or Doing.War) continue;
            // A town that changed hands (conquest, treaty, revolt) takes its people with it.
            if (CityById(a.City) is { } town && town.Nation != a.Nation) a.Nation = town.Nation;
            if (!byCity.TryGetValue(a.City, out var list)) byCity[a.City] = list = [];
            list.Add(a);
        }
        var empty = new List<City>();
        foreach (var c in Cities.ToList())
        {
            if (c.Stockpile < 0) continue;
            var people = byCity.GetValueOrDefault(c.Id) ?? [];
            Household(c, people);
            if (c.Pop == 0 && c.SettlersOut < RoundCount && Year - c.Founded >= 2) empty.Add(c);
        }
        foreach (var c in empty) Abandon(c);
    }

    void Household(City c, List<Agent> people)
    {
        var n = Nations[c.Nation];
        // The larder spoils a little every month, the more the fuller it is, so a good harvest does not last forever.
        if (c.Food > people.Count) c.Food -= (c.Food - people.Count) * 0.02;
        RegrowWoods(c);

        foreach (var a in people)
            if (AgeOf(a) > a.Lifespan) Die(a);
        Plague(c, n, people);
        people.RemoveAll(a => a.Dead);

        foreach (var a in people) if (a.Home >= 0 && Buildings[a.Home].Gone) a.Home = -1; // their house burned or fell
        var houses = c.Buildings.Select(id => Buildings[id]).Where(b => b.Kind == BuildingKind.House && b.Done && !b.Gone).ToList();
        var farms = c.Buildings.Select(id => Buildings[id]).Where(b => b.Kind == BuildingKind.Farm && b.Done && !b.Gone).ToList();
        int beds = houses.Count * HouseBeds, pop = people.Count;
        double monthsOfFood = pop == 0 ? 99 : c.Food / (pop / 12.0);

        // Births: plenty of food and a free bed make for many children; a bare larder or a full village, few.
        double foodRoom = Math.Clamp(monthsOfFood / 6, 0, 1), houseRoom = beds > pop ? 1 : 0.15;
        // The rate is per pair of grown people of the age, not per woman: in a hamlet of twenty, chance alone can
        // leave few women, and the village would die out for want of a ratio it does not really model.
        int babies = 0;
        var mothers = people.Where(a => a.Female && AgeOf(a) is >= 16 and <= 45).ToList();
        int fertile = people.Count(a => AgeOf(a) is >= 16 and <= 45);
        for (int k = 0; k < fertile && mothers.Count > 0; k++)
        {
            if (!Rng.Chance(BirthPerMonth * 0.5 * foodRoom * houseRoom)) continue;
            var mother = mothers[Rng.Next(mothers.Count)];
            var baby = NewAgent(n, c, mother.X, mother.Y, RoundCount);
            baby.Home = mother.Home;
            baby.Hunger = 0;
            born.Add(baby);
            babies++;
        }
        pop += babies;

        // Beds: the homeless move into any house with room.
        var sleeping = new Dictionary<int, int>();
        foreach (var a in people) if (a.Home >= 0) sleeping[a.Home] = sleeping.GetValueOrDefault(a.Home) + 1;
        foreach (var a in people)
        {
            if (a.Home >= 0) continue;
            var free = houses.FirstOrDefault(h => sleeping.GetValueOrDefault(h.Id) < HouseBeds);
            if (free == null) break;
            a.Home = free.Id;
            sleeping[free.Id] = sleeping.GetValueOrDefault(free.Id) + 1;
        }

        // What to build: a house when beds run short, a field when the larder does; two sites at a time at most.
        var sites = c.Buildings.Select(id => Buildings[id]).Where(b => !b.Done && !b.Gone).ToList();
        int adults = people.Count(a => AgeOf(a) >= AdultAge);
        if (sites.Count < 2 && beds - pop < 3 && !sites.Any(s => s.Kind == BuildingKind.House)) PlaceSite(c, BuildingKind.House);
        sites = c.Buildings.Select(id => Buildings[id]).Where(b => !b.Done && !b.Gone).ToList();
        // Fields are planned from the mouths to feed, not from the larder: by the time the larder runs low the
        // children born in the good years are already hungry.
        bool shortOfFields = farms.Count * FedPerField < pop * 1.1 || monthsOfFood < 10;
        if (sites.Count < 2 && shortOfFields && farms.Count < adults && !sites.Any(s => s.Kind == BuildingKind.Farm))
            c.LandFull = PlaceSite(c, BuildingKind.Farm) == null;
        sites = c.Buildings.Select(id => Buildings[id]).Where(b => !b.Done && !b.Gone).ToList();

        c.Pop = pop;
        c.Cap = beds;
        var grown = people.Where(a => AgeOf(a) >= AdultAge).ToList();
        if (c.SiegeTick >= Tick - 1) { AssignJobs(c, grown, farms, sites, monthsOfFood, pop); return; } // nobody leaves a town under siege
        if (pop >= SettleFrom && (c.LandFull || pop >= CrowdedTown) && c.SettlersOut < RoundCount && Rng.Chance(0.2))
            SendSettlers(c, n, grown);
        AssignJobs(c, grown.Where(a => a.Doing != Doing.Settle).ToList(), farms, sites, monthsOfFood, pop);
    }

    /// <summary>Open ground at the edge of the woods around a village slowly turns back into forest.</summary>
    void RegrowWoods(City c)
    {
        var s = Buildings[c.Stockpile];
        int R = (int)VillageReach(c) + 5;
        for (int k = 0; k < 8; k++)
        {
            int x = s.X + Rng.Next(2 * R + 1) - R, y = s.Y + Rng.Next(2 * R + 1) - R;
            if (x < 1 || y < 1 || x >= W - 1 || y >= H - 1) continue;
            int i = Idx(x, y);
            if (Terr[i] != (byte)Terrain.Grass || BuildingAt[i] >= 0 || CityAt[i] >= 0) continue;
            int woods = (Terr[i - 1] == (byte)Terrain.Forest ? 1 : 0) + (Terr[i + 1] == (byte)Terrain.Forest ? 1 : 0)
                      + (Terr[i - W] == (byte)Terrain.Forest ? 1 : 0) + (Terr[i + W] == (byte)Terrain.Forest ? 1 : 0);
            if (woods >= 2 && Rng.Chance(0.25)) SetTerrain(i, Terrain.Forest);
        }
    }

    // ---------------------------------------------------------------- plague

    /// <summary>
    /// Plague breaks out more often the bigger and more crowded the town, spreads from the sick to their neighbours,
    /// and kills about one in three it touches. Those who live through it are spared the next one for a generation.
    /// </summary>
    void Plague(City c, Nation n, List<Agent> people)
    {
        var sick = people.Where(a => a.Sick > 0 && !a.Dead).ToList();
        if (sick.Count == 0)
        {
            if (c.PlagueDead >= 0)
            {
                if (c.PlagueDead >= 20) Emit(EventType.Outbreak, c.PlagueDead >= 40 ? 2 : 1, n, city: c.Name, count: c.PlagueDead);
                c.PlagueDead = -1;
            }
            double crowding = c.Cap > 0 && people.Count > c.Cap ? 2 : 1;
            if (people.Count < 20 || !Rng.Chance(people.Count * crowding / 30000.0)) return;
            var first = people[Rng.Next(people.Count)];
            if (first.ImmuneUntil > RoundCount) return;
            first.Sick = 1;
            c.PlagueDead = 0;
            return;
        }
        if (c.PlagueDead < 0) c.PlagueDead = 0;
        foreach (var a in sick)
        {
            for (int k = 0; k < 2; k++)
            {
                var b = people[Rng.Next(people.Count)];
                if (b.Sick == 0 && !b.Dead && b.ImmuneUntil <= RoundCount && Rng.Chance(0.55)) b.Sick = 1;
            }
            if (Rng.Chance(0.12)) { Die(a); c.PlagueDead++; continue; }
            if (++a.Sick > 3) { a.Sick = 0; a.ImmuneUntil = RoundCount + 25L * RoundsPerYear; }
        }
    }

    /// <summary>Plague let loose by a god: <paramref name="share"/> of the townsfolk fall ill at once.</summary>
    void Infect(City c, double share)
    {
        foreach (var a in Agents)
            if (!a.Dead && a.City == c.Id && a.Doing != Doing.War && a.Sick == 0 && Rng.Chance(share)) a.Sick = 1;
        if (c.PlagueDead < 0) c.PlagueDead = 0;
    }

    /// <summary>A building lost to fire, flood or earthquake; its farmer goes without a field.</summary>
    void Destroy(Building b)
    {
        if (b.Gone || b.Kind == BuildingKind.Stockpile) return;
        b.Gone = true;
        if (BuildingAt[Idx(b.X, b.Y)] == b.Id) BuildingAt[Idx(b.X, b.Y)] = -1;
        b.Worker = -1;
        BuildingsVersion++;
    }

    // ---------------------------------------------------------------- settling

    /// <summary>
    /// A party of young people sets off from a crowded town, carrying food, for open land a day's walk or two away
    /// that their people like and nobody else holds. The town will not send another until they are settled.
    /// </summary>
    void SendSettlers(City c, Nation n, List<Agent> adults)
    {
        var young = adults.Where(a => a.Doing != Doing.Settle && AgeOf(a) is >= 16 and <= 40 && a.Sick == 0).ToList();
        if (young.Count < 8) return;
        int site = PickSettlement(c, n);
        if (site < 0) return;
        var path = new List<int>();
        if (!FindPath(Idx(c.X, c.Y), site, path, 20000)) return;

        int size = Math.Min(young.Count / 2, 6 + Rng.Next(6));
        for (int k = 0; k < size; k++)
        {
            int pick = Rng.Next(young.Count);
            var a = young[pick];
            young.RemoveAt(pick);
            if (FarmOf(a) is { } farm) farm.Worker = -1;
            a.Farm = -1;
            a.Job = Job.None;
            a.Home = -1;
            a.Timer = 0;
            double food = Math.Min(2, c.Food);
            c.Food -= food;
            a.CarryKind = food > 0 ? (byte)1 : (byte)0;
            a.Carry = (float)food;
            GoDo(a, Doing.Settle, site, maxNodes: 20000);
        }
        c.SettlersOut = RoundCount + 3L * RoundsPerYear;
    }

    int PickSettlement(City c, Nation n)
    {
        var pref = RaceOf(n).Pref;
        int best = -1;
        double bestScore = double.MinValue;
        for (int k = 0; k < 60; k++)
        {
            double ang = Rng.NextDouble() * Math.PI * 2, dist = 8 + Rng.NextDouble() * 9;
            int x = (int)Math.Round(c.X + Math.Cos(ang) * dist), y = (int)Math.Round(c.Y + Math.Sin(ang) * dist);
            if (x < 3 || y < 3 || x >= W - 3 || y >= H - 3) continue;
            int i = Idx(x, y);
            var t = (Terrain)Terr[i];
            if (t <= Terrain.Shallow || t is Terrain.Mountain or Terrain.Snow || IsRiver(i) || BuildingAt[i] >= 0) continue;
            if (pref[(int)t] < 0.4 || (Owner[i] != -1 && Owner[i] != n.Id) || CityNear(x, y, 7)) continue;
            double soil = 0, wood = 0;
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    int j = Idx(x + dx, y + dy);
                    if (Owner[j] != -1 && Owner[j] != n.Id) continue;
                    var tj = (Terrain)Terr[j];
                    soil += FarmSoil(n, tj) * (IsRiver(j) ? 1.3 : 1);
                    if (tj == Terrain.Forest) wood++;
                }
            double score = soil + Math.Min(wood, 8) * 0.5 + pref[(int)t] * 3 - dist * 0.15 + Rng.NextDouble() * 2;
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return bestScore > 12 ? best : -1;
    }

    /// <summary>
    /// The first of a party to reach the spot founds the village (if the land is still free) and the rest join it as
    /// they come in; if someone else has settled there meanwhile, they all turn back home.
    /// </summary>
    void ArriveToSettle(Agent a)
    {
        int x = a.Target % W, y = a.Target / W;
        var n = Nations[a.Nation];
        var party = Agents.Where(o => !o.Dead && o.Doing == Doing.Settle && o.Target == a.Target && o.Nation == a.Nation).ToList();
        if (CityAt[a.Target] is int there and >= 0 && CityById(there) is { } joined && joined.Nation == a.Nation)
        {
            a.City = joined.Id;
            a.Doing = Doing.Idle;
            return;
        }
        var home = CityById(a.City);
        if (!n.Alive || CityNear(x, y, 6) || (Owner[a.Target] != -1 && Owner[a.Target] != n.Id))
        {
            foreach (var o in party) { o.Doing = Doing.Idle; o.Path.Clear(); o.PathAt = 0; }
            if (home != null) home.SettlersOut = 0;
            return;
        }
        var c = MakeCity(n, x, y, party.Count);
        ClaimRadius(n, x, y, 1);
        foreach (var o in party) o.City = c.Id;
        a.Doing = Doing.Idle;
        MakeCamp(c, party.Count);
        Emit(EventType.Settled, 1, n, city: c.Name, text: home?.Name ?? "", count: party.Count);
        if (home != null) home.SettlersOut = 0;
        Cues.Add(new VisualCue(CueKind.Settled, x, y, c.Id, home?.Id ?? c.Id));
    }

    /// <summary>A town whose last villager has died or left: its houses fall into ruin and the land goes back to the wild.</summary>
    void Abandon(City c)
    {
        var n = Nations[c.Nation];
        Emit(EventType.Abandoned, 1, n, city: c.Name);
        Ruins.Add(new Ruin(c.X, c.Y, c.Name, n.Race, Year, ""));
        foreach (int id in c.Buildings)
            if (Owner[Idx(Buildings[id].X, Buildings[id].Y)] == n.Id) Owner[Idx(Buildings[id].X, Buildings[id].Y)] = -1;
        ClearTown(c);
        if (Cities.Count(o => o.Nation == n.Id) > 1)
            for (int i = 0; i < N; i++)
                if (Owner[i] == n.Id && NearestCity(i % W, i / W) == c) Owner[i] = -1;
        Cities.Remove(c);
        cityById.Remove(c.Id);
        CityAt[Idx(c.X, c.Y)] = -1;
        BuildingsVersion++;
        TerritoryDirty = true;
        var rest = Cities.Where(o => o.Nation == n.Id).ToList();
        if (rest.Count == 0)
        {
            for (int i = 0; i < N; i++) if (Owner[i] == n.Id) Owner[i] = -1;
            Fall(n, null);
        }
        else if (n.Capital == c.Id) n.Capital = rest.MaxBy(o => o.Pop)!.Id;
        ComputeStats();
    }

    // ---------------------------------------------------------------- jobs

    /// <summary>
    /// Shares out the work. Every field gets a farmer first; a builder and a woodcutter are always found when there
    /// is something to build, taken from the fields only while the larder is full; on the coast, fishers make up what
    /// the fields cannot. People keep the job they have where they can, so the village does not reshuffle every month.
    /// </summary>
    void AssignJobs(City c, List<Agent> adults, List<Building> farms, List<Building> sites, double monthsOfFood, int pop)
    {
        int total = adults.Count;
        double woodNeeded = sites.Sum(s => Math.Max(0, WoodCost(s.Kind) - s.Wood));
        int wantBuilders = sites.Count == 0 ? 0 : Math.Max(1, Math.Min(sites.Count * 2, total / 6));
        int wantCutters = woodNeeded > c.Wood || c.Wood < 6 ? Math.Max(1, total / 10) : 0;
        int wantFishers = HasShore(c) ? Math.Clamp((int)Math.Ceiling((pop * 1.1 - farms.Count * FedPerField) / 2.5), total >= 10 ? 1 : 0, total / 4) : 0;
        int farmers = Math.Min(farms.Count, total);
        int minFarmers = monthsOfFood < 6 ? farmers : (int)Math.Ceiling(farmers * 0.6);
        int left = total - farmers;
        int builders = Math.Min(wantBuilders, left); left -= builders;
        int cutters = Math.Min(wantCutters, left); left -= cutters;
        int fishers = Math.Min(wantFishers, left); left -= fishers;
        // Most of the rest go foraging; a few stay about the houses (the old, the carers, the idle).
        int gatherers = Math.Max(0, left - (int)Math.Ceiling(total * 0.1)); left -= gatherers;
        while (builders < wantBuilders && farmers > minFarmers) { farmers--; builders++; }
        while (cutters < wantCutters && farmers > minFarmers) { farmers--; cutters++; }

        var want = new Dictionary<Job, int> { [Job.Farmer] = farmers, [Job.Builder] = builders, [Job.Woodcutter] = cutters, [Job.Fisher] = fishers, [Job.Gatherer] = gatherers };
        var have = new Dictionary<Job, int>();
        // Keep jobs while the village still needs them (the longest-serving first), let the rest go.
        foreach (var a in adults.OrderBy(a => a.Id))
        {
            if (a.Job == Job.None) continue;
            int h = have.GetValueOrDefault(a.Job);
            if (h < want.GetValueOrDefault(a.Job)) have[a.Job] = h + 1;
            else { if (FarmOf(a) is { } farm) farm.Worker = -1; a.Farm = -1; a.Job = Job.None; }
        }
        foreach (var a in adults)
        {
            if (a.Job != Job.None) continue;
            foreach (var job in new[] { Job.Farmer, Job.Builder, Job.Woodcutter, Job.Fisher, Job.Gatherer })
                if (have.GetValueOrDefault(job) < want[job]) { a.Job = job; have[job] = have.GetValueOrDefault(job) + 1; break; }
        }

        // Fields to farmers.
        var farmerIds = adults.Where(a => a.Job == Job.Farmer).Select(a => a.Id).ToHashSet();
        foreach (var f in farms)
            if (f.Worker >= 0 && !farmerIds.Contains(f.Worker)) f.Worker = -1;
        var idleFields = new Queue<Building>(farms.Where(f => f.Worker < 0));
        foreach (var a in adults)
        {
            if (a.Job != Job.Farmer || FarmOf(a) != null || idleFields.Count == 0) continue;
            var f = idleFields.Dequeue();
            f.Worker = a.Id;
            a.Farm = f.Id;
        }
    }

    /// <summary>Whether the town has a beach or riverbank within reach to fish from.</summary>
    bool HasShore(City c) => ShoreNear(c, -1) >= 0;

    /// <summary>A land tile beside open water within reach of the town, the nearest give or take; −1 if there is none.</summary>
    int ShoreNear(City c, int seed)
    {
        var s = Buildings[c.Stockpile];
        int R = (int)VillageReach(c) + 2, best = -1;
        double bd = double.MaxValue;
        for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
            {
                int x = s.X + dx, y = s.Y + dy;
                if (x < 1 || y < 1 || x >= W - 1 || y >= H - 1) continue;
                int i = Idx(x, y);
                if (Terr[i] <= (byte)Terrain.Shallow || (Owner[i] != -1 && Owner[i] != c.Nation)) continue;
                if (Terr[i - 1] > (byte)Terrain.Shallow && Terr[i + 1] > (byte)Terrain.Shallow
                    && Terr[i - W] > (byte)Terrain.Shallow && Terr[i + W] > (byte)Terrain.Shallow) continue;
                double d = Math.Sqrt(dx * dx + dy * dy) + (seed < 0 ? 0 : Jitter(seed ^ i, 5) * 4);
                if (d < bd) { bd = d; best = i; }
            }
        return best;
    }
}
