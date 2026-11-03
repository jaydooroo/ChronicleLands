using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// The village as a household, once a month: who is born and who dies of old age, who sleeps where, what to build
/// next and where, and who does which job. Population is never set here, only counted: it is however many live.
/// </summary>
public sealed partial class World
{
    const int HouseBeds = 5;
    const double BirthPerMonth = 0.016;
    /// <summary>Roughly how many a field feeds, for planning; what it really feeds depends on the soil and the walk.</summary>
    const double FedPerField = 3.5;

    static double WoodCost(BuildingKind k) => k switch { BuildingKind.House => 4, BuildingKind.Farm => 1, _ => 0 };
    static double WorkCost(BuildingKind k) => k switch { BuildingKind.House => 20, BuildingKind.Farm => 10, _ => 0 };

    /// <summary>Gives a new town its first villagers, a stockpile on the town tile, a couple of houses and fields.</summary>
    void FoundVillage(City c, int people)
    {
        var n = Nations[c.Nation];
        c.Stockpile = AddBuilding(c, BuildingKind.Stockpile, c.X, c.Y, done: true).Id;
        c.Food = people * 2;
        c.Wood = 8;
        for (int k = 0; k < (people + HouseBeds - 1) / HouseBeds; k++)
            if (PlaceSite(c, BuildingKind.House) is { } h) Finish(h);
        for (int k = 0; k < people / 4; k++)
            if (PlaceSite(c, BuildingKind.Farm) is { } f) Finish(f);
        for (int k = 0; k < people; k++)
        {
            // Mostly young adults, a few children and elders.
            double age = k < 2 ? 2 + Rng.Next(10) : 16 + Rng.Next(30);
            Agents.Add(NewAgent(n, c, c.X + 0.5f + (float)Rng.Range(-1.5, 1.5), c.Y + 0.5f + (float)Rng.Range(-1.5, 1.5), RoundCount - (long)(age * RoundsPerYear)));
        }
        c.Pop = people;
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
    static double VillageReach(City c) => Math.Min(8, 3 + Math.Sqrt(c.Pop) * 0.5);

    /// <summary>
    /// Chooses a tile for a new building and lays out the site. Houses gather near the stockpile and each other and
    /// keep off the best soil; fields want rich soil and a river, and do not mind a walk. A little chance in each, so
    /// no two villages come out alike.
    /// </summary>
    Building? PlaceSite(City c, BuildingKind kind)
    {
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
                if (t <= Terrain.Shallow || t is Terrain.Mountain or Terrain.Snow or Terrain.Forest) continue;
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
                double fert = Fert(t), score;
                if (kind == BuildingKind.House)
                    // Neighbours are welcome, but not on every side: lanes stay open between the houses.
                    score = -d + Math.Min(same, 2) * 0.4 - (same >= 3 ? 1.5 : 0) + (any > 0 ? 0.8 : 0) - fert * 0.5 + Rng.NextDouble() * 1.2;
                else
                {
                    if (fert < 0.3) continue;
                    score = fert * 2 + (water ? 0.7 : 0) - d * 0.45 + same * 0.3 + Rng.NextDouble() * 0.6;
                }
                if (score > bestScore) { bestScore = score; best = i; }
            }
        return best < 0 ? null : AddBuilding(c, kind, best % W, best / W);
    }

    /// <summary>Monthly household work for every lived-in town.</summary>
    void VillagesMonthly()
    {
        var byCity = new Dictionary<int, List<Agent>>();
        foreach (var a in Agents)
        {
            if (a.Dead) continue;
            if (!byCity.TryGetValue(a.City, out var list)) byCity[a.City] = list = [];
            list.Add(a);
        }
        foreach (var c in Cities)
        {
            if (c.Stockpile < 0) continue;
            var people = byCity.GetValueOrDefault(c.Id) ?? [];
            Household(c, people);
        }
    }

    void Household(City c, List<Agent> people)
    {
        var n = Nations[c.Nation];
        // The larder spoils a little every month, the more the fuller it is, so a good harvest does not last forever.
        if (c.Food > people.Count) c.Food -= (c.Food - people.Count) * 0.02;
        RegrowWoods(c);

        // Old age.
        foreach (var a in people)
            if (AgeOf(a) > a.Lifespan) Die(a);
        people.RemoveAll(a => a.Dead);

        var houses = c.Buildings.Select(id => Buildings[id]).Where(b => b.Kind == BuildingKind.House && b.Done && !b.Gone).ToList();
        var farms = c.Buildings.Select(id => Buildings[id]).Where(b => b.Kind == BuildingKind.Farm && b.Done && !b.Gone).ToList();
        int beds = houses.Count * HouseBeds, pop = people.Count;
        double monthsOfFood = pop == 0 ? 99 : c.Food / (pop / 12.0);

        // Births: plenty of food and a free bed make for many children; a full larder or a full village, few.
        double foodRoom = Math.Clamp(monthsOfFood / 6, 0, 1), houseRoom = beds > pop ? 1 : 0.15;
        foreach (var mother in people)
        {
            if (!mother.Female) continue;
            double age = AgeOf(mother);
            if (age < 16 || age > 45 || !Rng.Chance(BirthPerMonth * foodRoom * houseRoom)) continue;
            var baby = NewAgent(n, c, mother.X, mother.Y, RoundCount);
            baby.Home = mother.Home;
            baby.Hunger = 0;
            born.Add(baby);
        }
        pop += born.Count(b => b.City == c.Id);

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
        // Fields are planned from the mouths to feed, about three to a field, not from the larder: by the time the
        // larder runs low the children born in the good years are already hungry.
        bool shortOfFields = farms.Count * FedPerField < pop * 1.1 || monthsOfFood < 10;
        if (sites.Count < 2 && shortOfFields && farms.Count < adults && !sites.Any(s => s.Kind == BuildingKind.Farm))
            PlaceSite(c, BuildingKind.Farm);
        sites = c.Buildings.Select(id => Buildings[id]).Where(b => !b.Done && !b.Gone).ToList();

        AssignJobs(c, people.Where(a => AgeOf(a) >= AdultAge).ToList(), farms, sites, monthsOfFood);

        c.Pop = pop;
        c.Cap = beds;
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

    /// <summary>
    /// Shares out the work. Every field gets a farmer first; a builder and a woodcutter are always found when there
    /// is something to build, taken from the fields only while the larder is full. People keep the job they have
    /// where they can, so the village does not reshuffle every month.
    /// </summary>
    void AssignJobs(City c, List<Agent> adults, List<Building> farms, List<Building> sites, double monthsOfFood)
    {
        int total = adults.Count;
        double woodNeeded = sites.Sum(s => Math.Max(0, WoodCost(s.Kind) - s.Wood));
        int wantBuilders = sites.Count == 0 ? 0 : Math.Max(1, Math.Min(sites.Count * 2, total / 6));
        int wantCutters = woodNeeded > c.Wood || c.Wood < 6 ? Math.Max(1, total / 10) : 0;
        int farmers = Math.Min(farms.Count, total);
        int minFarmers = monthsOfFood < 6 ? farmers : (int)Math.Ceiling(farmers * 0.6);
        int left = total - farmers;
        int builders = Math.Min(wantBuilders, left); left -= builders;
        int cutters = Math.Min(wantCutters, left); left -= cutters;
        while (builders < wantBuilders && farmers > minFarmers) { farmers--; builders++; }
        while (cutters < wantCutters && farmers > minFarmers) { farmers--; cutters++; }

        var want = new Dictionary<Job, int> { [Job.Farmer] = farmers, [Job.Builder] = builders, [Job.Woodcutter] = cutters };
        var have = new Dictionary<Job, int>();
        // Keep jobs while the village still needs them (the longest-serving first), let the rest go.
        foreach (var a in adults.OrderBy(a => a.Id))
        {
            if (a.Job == Job.None) continue;
            int h = have.GetValueOrDefault(a.Job);
            if (h < want.GetValueOrDefault(a.Job)) have[a.Job] = h + 1;
            else Retire(a);
        }
        foreach (var a in adults)
        {
            if (a.Job != Job.None) continue;
            foreach (var job in new[] { Job.Farmer, Job.Builder, Job.Woodcutter })
                if (have.GetValueOrDefault(job) < want[job]) { a.Job = job; have[job] = have.GetValueOrDefault(job) + 1; break; }
        }

        // Fields to farmers.
        foreach (var f in farms)
            if (f.Worker >= 0 && !adults.Any(a => a.Id == f.Worker && a.Job == Job.Farmer)) f.Worker = -1;
        var tended = farms.Where(f => f.Worker >= 0).Select(f => f.Worker).ToHashSet();
        var idleFields = new Queue<Building>(farms.Where(f => f.Worker < 0));
        foreach (var a in adults)
            if (a.Job == Job.Farmer && !tended.Contains(a.Id) && idleFields.Count > 0) idleFields.Dequeue().Worker = a.Id;

        void Retire(Agent a)
        {
            if (FarmOf(a) is { } farm) farm.Worker = -1;
            a.Job = Job.None;
        }
    }
}
