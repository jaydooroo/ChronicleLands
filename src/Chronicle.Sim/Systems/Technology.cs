using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// The technology tree. Each era has three technologies per race; a nation studies them one at a time, choosing by
/// what it needs (an army at war, food when its towns are full, otherwise learning), and enters the era once it
/// knows all three. Every technology adds a small lasting bonus; some allow new buildings or better weapons.
/// </summary>
public sealed partial class World
{
    /// <summary>A technology bonus as a fraction (0.1 is +10%).</summary>
    public static double Tech(Nation n, string effect) => n.TechBonus.TryGetValue(effect, out var v) ? v : 0;

    public TechDef? TechByKey(Nation n, string? key) =>
        key == null ? null : RaceOf(n).Techs.SelectMany(e => e).FirstOrDefault(t => t.Key == key);

    /// <summary>What one technology of the next era costs: an era's research split between its technologies.</summary>
    public double TechCost(Nation n, int era) => Data.Eras[era].Cost / Math.Max(1, RaceOf(n).Techs[era].Length);

    /// <summary>The next technology to study, or null when the next era's are all known.</summary>
    TechDef? ChooseTech(Nation n)
    {
        if (n.Era >= Data.MaxEra) return null;
        var pending = RaceOf(n).Techs[n.Era + 1].Where(t => !n.Techs.Contains(t.Key)).ToList();
        if (pending.Count == 0) return null;
        if (TechByKey(n, n.Researching) is { } current && pending.Contains(current)) return current;

        bool threatened = WarsOf(n) > 0 || n.MobilizeTarget >= 0 || Nations.Any(m => m.Alive && m.MobilizeTarget == n.Id)
                          || n.Neighbors.Any(m => GetRelation(n, Nations[m]) < -40);
        double fill = n.Cities.Count == 0 ? 0 : n.Cities.Average(c => c.Pop / Math.Max(1, c.Cap));
        string first = threatened ? "war" : fill > 0.85 ? "growth" : "science";
        var pick = pending.FirstOrDefault(t => t.Focus == first) ?? pending[0];
        n.Researching = pick.Key;
        return pick;
    }

    void Learn(Nation n, TechDef t)
    {
        n.Techs.Add(t.Key);
        n.Researching = null;
        RecomputeTech(n);
        if (firstTech.Add(t.Key)) Emit(EventType.TechFirst, 1, n, text: t.Name, text2: TechSummary(t));
    }

    readonly HashSet<string> firstTech = [];

    /// <summary>Totals the bonuses, unlocked buildings and gear tier from the technologies a nation knows.</summary>
    void RecomputeTech(Nation n)
    {
        n.TechBonus.Clear();
        n.Unlocked.Clear();
        n.GearTier = 0;
        foreach (var era in RaceOf(n).Techs)
            foreach (var t in era)
            {
                if (!n.Techs.Contains(t.Key)) continue;
                foreach (var (k, v) in t.Effects) n.TechBonus[k] = Tech(n, k) + v;
                foreach (var u in t.Unlock) if (Enum.TryParse<StructureKind>(u, out var kind)) n.Unlocked.Add(kind);
                if (t.Gear) n.GearTier = Math.Min(3, n.GearTier + 1);
            }
    }

    /// <summary>A collapse loses the learning of the eras it falls out of.</summary>
    void ForgetBeyondEra(Nation n)
    {
        var race = RaceOf(n);
        for (int e = n.Era + 1; e < race.Techs.Length; e++)
            foreach (var t in race.Techs[e]) n.Techs.Remove(t.Key);
        n.Researching = null;
        RecomputeTech(n);
    }

    /// <summary>A rebel or new nation starts knowing everything up to its era.</summary>
    internal void GrantTechsUpTo(Nation n, int era)
    {
        var race = RaceOf(n);
        for (int e = 1; e <= Math.Min(era, race.Techs.Length - 1); e++)
            foreach (var t in race.Techs[e]) n.Techs.Add(t.Key);
        RecomputeTech(n);
    }

    /// <summary>"공격 +10%, 성벽 해금, 장비 향상": what a technology does, for the chronicle and the tree.</summary>
    public static string TechSummary(TechDef t)
    {
        var parts = new List<string>();
        foreach (var (k, v) in t.Effects)
        {
            string name = k switch
            {
                "atk" => "공격", "hp" => "병력", "garrison" => "수비대", "walls" => "성벽 방어",
                "growth" => "인구 성장", "cap" => "인구 한도", "research" => "연구", _ => k,
            };
            parts.Add($"{name} +{v * 100:0}%");
        }
        foreach (var u in t.Unlock)
            if (Enum.TryParse<StructureKind>(u, out var kind)) parts.Add($"{StructureInfo(kind).Name} 건설");
        if (t.Gear) parts.Add("병사 장비 향상");
        return string.Join(", ", parts);
    }
}
