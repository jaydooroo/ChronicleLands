using System.Diagnostics;
using System.Text;
using Chronicle.Sim;
using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;

// Runs worlds without a screen and prints what happened, for balance work.
//   chronicle-headless [--seed N] [--years N] [--runs N] [--data DIR] [--csv FILE] [--story]

Console.OutputEncoding = Encoding.UTF8;
var opts = Options.Parse(args);
var data = opts.DataDir != null ? GameData.LoadFromDirectory(opts.DataDir) : GameData.LoadDefault();
var csv = opts.Csv != null ? new StreamWriter(opts.Csv) : null;
csv?.WriteLine("seed,year,alive,cities,wars,armies,max_era,human,sylvan,stonekin,tusk");

for (int run = 0; run < opts.Runs; run++)
{
    ulong seed = opts.Seed + (ulong)run;
    var sw = Stopwatch.StartNew();
    var w = new World(data, seed);
    Console.WriteLine($"== seed {seed} ==");
    for (int y = 0; y < opts.Years; y++)
    {
        w.AdvanceYears(1);
        if (w.Year % 100 == 0 || y == opts.Years - 1) PrintCentury(w);
        if (csv != null && w.Year % 10 == 0) WriteCsv(csv, w);
    }
    sw.Stop();

    var counts = w.History.GroupBy(e => e.Type).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}");
    Console.WriteLine($"   events  {string.Join(" ", counts)}");
    Console.WriteLine($"   people  {w.People.Count} (famous generals {w.People.Count(p => p.Famous)}), wars ended {w.WarRecords.Count}");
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
                default: throw new ArgumentException($"Unknown option {args[i]}");
            }
        }
        return o;
    }
}
