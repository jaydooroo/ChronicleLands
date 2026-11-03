using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed partial class World
{
    /// <summary>Rebuilds per-nation totals, resources, forest counts and land neighbours from the map.</summary>
    internal void ComputeStats()
    {
        foreach (var n in Nations)
        {
            n.Pop = 0; n.NCity = 0; n.Tiles = 0; n.Forest = 0;
            n.Res.Clear(); n.Neighbors.Clear(); n.Cities.Clear();
            Array.Clear(n.ResCount);
        }
        foreach (var c in Cities)
        {
            var n = Nations[c.Nation];
            n.Pop += c.Pop;
            n.NCity++;
            n.Cities.Add(c);
        }
        for (int i = 0; i < N; i++)
        {
            int o = Owner[i];
            if (o < 0) continue;
            var n = Nations[o];
            n.Tiles++;
            if (Res[i] != 0) { n.Res.Add(Res[i]); n.ResCount[Res[i]]++; }
            if (Terr[i] == (byte)Terrain.Forest) n.Forest++;
            if (i % W < W - 1) Touch(n, o, Owner[i + 1]);
            if (i + W < N) Touch(n, o, Owner[i + W]);
        }
        foreach (var n in Nations)
        {
            n.TradeRes.Clear();
            n.TradeRes.UnionWith(n.Res);
            foreach (int m in n.Neighbors)
            {
                var M = Nations[m];
                if (!AtWar(n.Id, m) && GetRelation(n, M) > 15) n.TradeRes.UnionWith(M.Res);
            }
            // Allies trade across any distance.
            foreach (var ally in AlliesOf(n)) n.TradeRes.UnionWith(ally.Res);
        }

        void Touch(Nation n, int o, int o2)
        {
            if (o2 < 0 || o2 == o) return;
            n.Neighbors.Add(o2);
            Nations[o2].Neighbors.Add(o);
        }
    }

    public bool NeedMet(Nation n, NeedDef need)
    {
        if (need.Res > 0) return n.TradeRes.Contains(need.Res);
        if (need.Forest > 0) return n.Forest >= need.Forest;
        if (need.Glory > 0) return n.Glory >= need.Glory;
        return true;
    }

    public string NeedLabel(NeedDef need)
    {
        if (need.Res > 0) return Data.Resources[need.Res].Name;
        if (need.Forest > 0) return $"숲 {need.Forest}칸";
        return $"영광 {need.Glory:0.#}";
    }

    void Research()
    {
        foreach (var n in Nations)
        {
            if (!n.Alive) continue;
            if (n.Era >= Data.MaxEra) { n.RpRate = 0; continue; }
            var race = RaceOf(n);
            var next = Data.Eras[n.Era + 1];
            var need = race.Needs[n.Era + 1];

            double rp = 0;
            foreach (var c in n.Cities) rp += Math.Pow(c.Pop, 0.8) * (c.Has(StructureKind.Library) ? 1.3 : 1) * (c.Has(StructureKind.Mine) ? 1.1 : 1);
            rp *= 0.06 * Eff(n, Stat.Cur);
            if (race.Metal > 0 && (n.Era + 1 == 1 || n.Era + 1 == 2)) rp *= race.Metal;
            double diff = 0;
            foreach (int m in n.Neighbors) if (Nations[m].Era > n.Era && !AtWar(n.Id, m) && !Allied(n.Id, m)) diff += 0.25;
            foreach (var ally in AlliesOf(n)) if (ally.Era > n.Era) diff += 0.25;
            rp *= race.Key == "human"
                ? 1 + Math.Min(diff * 2, 1.5) + 0.12 * n.Learned.Count
                : 1 + Math.Min(diff, 1);
            if (n.InspiredUntil > Year) rp *= 1.5;
            rp *= 1 + Tech(n, "research");
            if (n.TributeTo >= 0 && n.TributeUntil > Year && Nations[n.TributeTo].Alive)
            {
                // A beaten nation hands part of its learning (scholars, books, gold for academies) to the victor.
                Nations[n.TributeTo].Rp += rp * 0.15;
                rp *= 0.85;
            }
            n.RpRate = rp;
            n.Rp += rp;
            // Study the next era's technologies one at a time; the era begins once all of them are known.
            while (n.Era < Data.MaxEra && Advance(n)) { }
        }
    }

    /// <summary>Learns one technology, or enters the next era once they are all known. False when nothing more happens this year.</summary>
    bool Advance(Nation n)
    {
        var race = RaceOf(n);
        if (ChooseTech(n) is { } tech)
        {
            double cost = TechCost(n, n.Era + 1);
            if (n.Rp < cost) return false;
            n.Rp -= cost;
            Learn(n, tech);
            return true;
        }

        var need = race.Needs[n.Era + 1];
        if (need != null && !NeedMet(n, need))
        {
            n.Rp = Math.Min(n.Rp, TechCost(n, n.Era + 1));
            n.StalledRes = need.Res;
            string label = NeedLabel(need);
            if (n.Stalled != label)
            {
                n.Stalled = label;
                Emit(EventType.ResearchStalled, 1, n, text: EraName(n, n.Era + 1), text2: label);
            }
            return false;
        }

        {
            n.Era++;
            n.Stalled = null;
            n.StalledRes = 0;
            string sage = "";
            if (Rng.Chance(0.4))
            {
                sage = GenName(n.Race, 2);
                People[AddPerson(sage, "현자", n.Id)].Deeds = 1;
            }
            if (FirstEra[n.Era] == null)
            {
                FirstEra[n.Era] = new FirstRecord(n.Id, Year);
                Emit(EventType.EraFirst, 3, n, person: sage, text: EraName(n), num: n.Era + 1);
            }
            else Emit(EventType.EraEntered, 1, n, person: sage, text: EraName(n));
        }
        return true;
    }

    void Expand()
    {
        var cand = new List<(int i, double score)>();
        foreach (var c in Cities)
        {
            var n = Nations[c.Nation];
            if (c.Pop < 8) continue;
            int k = 1 + (int)(c.Pop / 150);
            double R = Math.Min(11, 3 + Math.Sqrt(c.Pop) / 4 + n.Era * 0.5);
            int Ri = (int)Math.Ceiling(R);
            var pref = RaceOf(n).Pref;
            cand.Clear();
            for (int dy = -Ri; dy <= Ri; dy++)
                for (int dx = -Ri; dx <= Ri; dx++)
                {
                    int d2 = dx * dx + dy * dy;
                    if (d2 > R * R) continue;
                    int X = c.X + dx, Y = c.Y + dy;
                    if (X < 1 || Y < 1 || X >= W - 1 || Y >= H - 1) continue;
                    int i = Idx(X, Y);
                    if (Owner[i] != -1) continue;
                    int t = Terr[i];
                    if (t <= (int)Terrain.Shallow || pref[t] < 0.05) continue;
                    if (Owner[i - 1] != n.Id && Owner[i + 1] != n.Id && Owner[i - W] != n.Id && Owner[i + W] != n.Id) continue;
                    cand.Add((i, pref[t] + Rng.NextDouble() * 0.4 - Math.Sqrt(d2) * 0.06));
                }
            cand.Sort((a, b) => b.score.CompareTo(a.score));
            for (int j = 0; j < Math.Min(k, cand.Count); j++)
            {
                Owner[cand[j].i] = (short)n.Id;
                TerritoryDirty = true;
            }
        }
    }
}
