using System.Diagnostics;
using System.Text;
using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

// Runs worlds without a screen and prints what happened, for balance work.
//   chronicle-headless [--seed N] [--years N] [--runs N] [--data DIR] [--csv FILE] [--story] [--agents] [--sandbox]

Console.OutputEncoding = Encoding.UTF8;
var opts = Options.Parse(args);
var data = opts.DataDir != null ? GameData.LoadFromDirectory(opts.DataDir) : GameData.LoadDefault();
var csv = opts.Csv != null ? new StreamWriter(opts.Csv) : null;
csv?.WriteLine("seed,year,alive,cities,wars,armies,max_era,human,sylvan,stonekin,tusk");

for (int run = 0; run < opts.Runs; run++)
{
    ulong seed = opts.Seed + (ulong)run;
    var sw = Stopwatch.StartNew();
    var w = new World(data, seed, new WorldOptions(opts.Agents || opts.Sandbox, opts.Sandbox));
    Console.WriteLine($"== seed {seed} ==");
    Console.WriteLine($"   rivers: {Enumerable.Range(0, World.N).Count(w.IsRiver)} tiles, {Enumerable.Range(0, World.N).Count(i => w.IsRiver(i) && w.RiverFlow[i] == 1)} sources, longest {Enumerable.Range(0, World.N).Max(i => (int)w.RiverFlow[i])}");
    for (int y = 0; y < opts.Years; y++)
    {
        if (opts.Check)
        {
            // Step month by month and stop at the first city whose tile has a different owner.
            for (int m = 0; m < 12; m++)
            {
                w.Step();
                var bad = w.Cities.FirstOrDefault(c => w.Owner[World.Idx(c.X, c.Y)] != c.Nation);
                if (bad == null) continue;
                Console.WriteLine($"!! {w.Year}y tick {w.Tick}: city {bad.Name} (#{bad.Id}) belongs to {bad.Nation} but its tile is owned by {w.Owner[World.Idx(bad.X, bad.Y)]}");
                foreach (var e in w.History.Where(e => e.Year >= w.Year - 1).TakeLast(12)) Console.WriteLine($"   {e.Year} {e.Type}: {EventText.Format(e)}");
                return;
            }
        }
        else w.AdvanceYears(1);
        if (w.Options.Agents && w.Year % 10 == 0) PrintVillages(w);
        if (w.Year % 100 == 0 || y == opts.Years - 1) PrintCentury(w);
        if (csv != null && w.Year % 10 == 0) WriteCsv(csv, w);
    }
    sw.Stop();

    var counts = w.History.GroupBy(e => e.Type).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}");
    Console.WriteLine($"   events  {string.Join(" ", counts)}");
    Console.WriteLine($"   people  {w.People.Count} (famous generals {w.People.Count(p => p.Famous)}), wars ended {w.WarRecords.Count}");
    var roots = w.WarRecords.Where(r => r.How.Contains("조약")).ToList();
    if (roots.Count > 0)
    {
        string Bucket(string how) => how.Contains("현상 유지") ? "stalemate" : how.Contains("반환") || how.Contains("배상") || how.Contains("독립 인정") ? "defender" : "attacker";
        var buckets = roots.GroupBy(r => Bucket(r.How)).Select(g => $"{g.Key}:{g.Count()}");
        Console.WriteLine($"   treaties {roots.Count} ({string.Join(" ", buckets)}), avg length {roots.Average(r => r.End - r.Start):0.0}y, avg dead {roots.Average(r => r.Dead):N0}");
        foreach (var r in roots.TakeLast(3)) Console.WriteLine($"     {r.Name}: {r.How} · {r.Result} · {r.End - r.Start}y · {r.Dead:N0} dead");
    }
    var built = w.Cities.SelectMany(c => c.Structures).GroupBy(s => s.Kind).OrderBy(g => g.Key).Select(g => $"{World.StructureInfo(g.Key).Name} {g.Count()}");
    Console.WriteLine($"   buildings {string.Join(", ", built)}");
    Console.WriteLine($"   ruins standing {w.Ruins.Count}: {string.Join(", ", w.Ruins.Select(r => $"{r.Name}({r.Year})"))}");
    Console.WriteLine($"   alliances {w.Alliances.Count} formed, {w.Alliances.Count(a => a.Active)} active, largest {(w.Alliances.Count > 0 ? w.Alliances.Max(a => a.PeakMembers) : 0)} members");
    Console.WriteLine($"   chapters {string.Join(" / ", w.Chapters().Select(c => $"{c.Title} {c.Start}-{c.End}"))}");
    Console.WriteLine($"   hash {w.StateHash():x16}  time {sw.ElapsedMilliseconds} ms");
    if (opts.Story)
    {
        Console.WriteLine("   -- major events --");
        foreach (var e in w.History.Where(e => e.Importance >= 2).TakeLast(25))
            Console.WriteLine($"   {e.Year,4}  {EventText.Format(e)}");
    }
}
csv?.Dispose();

static void PrintCentury(World w)
{
    var alive = w.Nations.Where(n => n.Alive).ToList();
    string byRace = string.Join(" | ", w.Data.Races.Select((r, i) =>
    {
        var ns = alive.Where(n => n.Race == i).ToList();
        return $"{r.Name} {ns.Count} [{string.Join(",", ns.Select(n => n.Era))}]";
    }));
    Console.WriteLine($"   {w.Year,4}y  nations {alive.Count}/{w.Nations.Count}  cities {w.Cities.Count}  wars {w.Wars.Count}  armies {w.Armies.Count}  {byRace}");
}

static void PrintVillages(World w)
{
    int people = w.Agents.Count(a => !a.Dead), children = w.Agents.Count(a => !a.Dead && w.AgeOf(a) < World.AdultAge);
    var jobs = w.Agents.Where(a => !a.Dead).GroupBy(a => a.Job).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
    var built = w.Buildings.Where(b => b.Done && !b.Gone).GroupBy(b => b.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}");
    var hungry = w.Agents.Count(a => !a.Dead && a.Hunger >= 1);
    Console.WriteLine($"   {w.Year,4}y  people {people} (children {children}, starving {hungry})  food {w.Cities.Sum(c => c.Food):0}  wood {w.Cities.Sum(c => c.Wood):0}  | {string.Join(", ", jobs)} | {string.Join(", ", built)}");
}

static void WriteCsv(StreamWriter csv, World w)
{
    var alive = w.Nations.Where(n => n.Alive).ToList();
    var perRace = w.Data.Races.Select((_, i) => alive.Where(n => n.Race == i).Select(n => n.Era).DefaultIfEmpty(-1).Max());
    csv.WriteLine($"{w.Seed},{w.Year},{alive.Count},{w.Cities.Count},{w.Wars.Count},{w.Armies.Count},{(alive.Count > 0 ? alive.Max(n => n.Era) : 0)},{string.Join(",", perRace)}");
}

sealed class Options
{
    public ulong Seed = 1;
    public int Years = 500;
    public int Runs = 1;
    public string? DataDir;
    public string? Csv;
    public bool Story;
    public bool Check;
    public bool Agents;
    public bool Sandbox;

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
            switch (args[i])
            {
                case "--seed": o.Seed = ulong.Parse(Next()); break;
                case "--years": o.Years = int.Parse(Next()); break;
                case "--runs": o.Runs = int.Parse(Next()); break;
                case "--data": o.DataDir = Next(); break;
                case "--csv": o.Csv = Next(); break;
                case "--story": o.Story = true; break;
                case "--check": o.Check = true; break;
                case "--agents": o.Agents = true; break;
                case "--sandbox": o.Sandbox = true; break;
                default: throw new ArgumentException($"Unknown option {args[i]}");
            }
        }
        return o;
    }
}
