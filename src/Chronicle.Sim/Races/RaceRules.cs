using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim.Races;

/// <summary>Yearly behaviour that only one race has. Combat and terrain differences live in the race data instead.</summary>
public interface IRaceRules
{
    void Yearly(World w, Nation n);
}

public static class RaceRules
{
    public static IRaceRules? For(string key) => key switch
    {
        "human" => new HumanRules(),
        "sylvan" => new SylvanRules(),
        "tusk" => new TuskRules(),
        _ => null, // stonekin vein depletion runs map-wide in World.MineYear
    };
}

/// <summary>Learns from other races, changes government with the eras and clears forest once industrial.</summary>
public sealed class HumanRules : IRaceRules
{
    public void Yearly(World w, Nation n)
    {
        int want = n.Era >= 4 ? 3 : n.Era >= 3 ? 2 : n.Era >= 1 ? 1 : 0;
        if (n.Gov < want && n.Gov < 4)
        {
            n.Gov = want;
            if (n.NCity >= 3) w.Emit(EventType.GovChanged, 0, n, text: w.Data.Governments[n.Gov].Name);
        }

        if (n.Gov == 3 && n.Era >= 5 && w.Rng.Chance(0.04 + w.WarsOf(n) * 0.03))
        {
            string trait = w.Data.Traits[n.Leader.Trait].Name;
            n.Gov = trait is "정복자" or "폭군" ? 5 : 4;
            foreach (var c in n.Cities) c.Pop *= 0.93;
            w.Emit(EventType.Revolution, 2, n, text: w.Data.Governments[n.Gov].Name);
            var cap = w.CityById(n.Capital);
            var far = cap == null ? [] : n.Cities.Where(c => c.Id != n.Capital && Dist(c, cap) >= 14).ToList();
            if (far.Count >= 2 && w.Rng.Chance(0.35))
            {
                var seed = w.Rng.Pick(far);
                var royalists = w.SplitOff(n, far.Where(c => Dist(c, seed) <= 9).ToList(), "혁명에 반대한 왕당파의 봉기");
                royalists.Gov = 3;
            }
        }

        foreach (int m in n.Neighbors.ToList())
        {
            var M = w.Nations[m];
            if (M.Race != n.Race && !n.Learned.Contains(M.Race) && !w.AtWar(n.Id, m) && w.GetRelation(n, M) > 25 && w.Rng.Chance(0.02))
            {
                n.Learned.Add(M.Race);
                w.Emit(EventType.TechAbsorbed, 1, n, text: w.Data.Races[M.Race].Name);
            }
        }

        if (n.Era >= 5)
        {
            int cut = 0;
            foreach (var c in n.Cities)
                for (int k = 0; k < 4; k++)
                {
                    int x = c.X + (int)Math.Round(w.Rng.NextDouble() * 6 - 3), y = c.Y + (int)Math.Round(w.Rng.NextDouble() * 6 - 3);
                    if (!World.InBounds(x, y)) continue;
                    int i = World.Idx(x, y);
                    if (w.Owner[i] == n.Id && w.Terr[i] == (byte)Terrain.Forest) { w.SetTerrain(i, Terrain.Grass); cut++; break; }
                }
            if (cut > 0 && !n.IndustrialLogged)
            {
                n.IndustrialLogged = true;
                w.Emit(EventType.Industrialized, 1, n);
            }
            if (cut > 0)
                foreach (int m in n.Neighbors)
                {
                    var M = w.Nations[m];
                    if (w.RaceOf(M).Key != "sylvan") continue;
                    w.SetRelation(n, M, w.GetRelation(n, M) - 5);
                    w.AddGrudge(M, n.Id, cut * 0.5);
                }
        }
    }

    static double Dist(City a, City b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

/// <summary>Grows forest around its cities and lets grudges fade very slowly.</summary>
public sealed class SylvanRules : IRaceRules
{
    public void Yearly(World w, Nation n)
    {
        if (n.Era >= 1)
        {
            int perCity = 1 + n.Era / 2;
            foreach (var c in n.Cities)
            {
                int grown = 0;
                for (int a = 0; a < 6 && grown < perCity; a++)
                {
                    int x = c.X + (int)Math.Round(w.Rng.NextDouble() * 8 - 4), y = c.Y + (int)Math.Round(w.Rng.NextDouble() * 8 - 4);
                    if (x < 1 || y < 1 || x >= World.W - 1 || y >= World.H - 1) continue;
                    int i = World.Idx(x, y);
                    var t = (Terrain)w.Terr[i];
                    if (w.Owner[i] != n.Id || (t != Terrain.Grass && t != Terrain.Tundra)) continue;
                    byte f = (byte)Terrain.Forest;
                    if (w.Terr[i - 1] != f && w.Terr[i + 1] != f && w.Terr[i - World.W] != f && w.Terr[i + World.W] != f) continue;
                    w.SetTerrain(i, Terrain.Forest);
                    grown++;
                }
            }
        }
        foreach (int k in n.Grudge.Keys.Order().ToList())
        {
            double v = n.Grudge[k] * 0.995 - 0.1;
            if (v <= 0) n.Grudge.Remove(k);
            else n.Grudge[k] = v;
        }
    }
}

/// <summary>Great chiefs absorb clans, crowded clans migrate as hordes, and long peace weakens them.</summary>
public sealed class TuskRules : IRaceRules
{
    public void Yearly(World w, Nation n)
    {
        if (w.WarsOf(n) > 0) n.LastWar = w.Year;

        if (n.Khan)
            foreach (int m in n.Neighbors.ToList())
            {
                var M = w.Nations[m];
                if (!M.Alive || !n.Alive || M.Race != n.Race || w.AtWar(n.Id, m)) continue;
                if (w.Strength(M) < w.Strength(n) * 0.8 && w.Rng.Chance(0.25)) w.Absorb(n, M);
            }

        if (w.WarsOf(n) == 0 && n.Cities.Count > 0 && n.PeaceUntil <= w.Year && n.MobilizeTarget < 0)
        {
            double fill = n.Cities.Average(c => c.Pop / Math.Max(1, c.Cap));
            if (fill > 0.9 && w.Rng.Chance(0.06))
            {
                Nation? target = null;
                double weakest = double.MaxValue;
                foreach (int m in n.Neighbors)
                {
                    var M = w.Nations[m];
                    if (!M.Alive || w.InTruce(n.Id, m) || w.Allied(n.Id, m)) continue;
                    double s = w.Strength(M);
                    if (s < weakest) { weakest = s; target = M; }
                }
                if (target != null) w.DeclareWar(n, target, WarKind.Horde).HordeOf = n.Id;
            }
        }
    }
}
