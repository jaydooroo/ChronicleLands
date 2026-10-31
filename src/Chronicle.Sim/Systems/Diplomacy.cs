using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed partial class World
{
    void Diplomacy()
    {
        // Pairs that share a land border, visited in id order so the outcome never depends on hashing.
        var pairs = new List<(Nation A, Nation B)>();
        foreach (var n in Nations)
        {
            if (!n.Alive) continue;
            foreach (int m in n.Neighbors) if (n.Id < m) pairs.Add((n, Nations[m]));
        }

        foreach (var (A, B) in pairs)
        {
            if (!A.Alive || !B.Alive) continue;
            bool war = AtWar(A.Id, B.Id);
            double baseRel = BaseRel(A, B) - A.Grudge.GetValueOrDefault(B.Id) - B.Grudge.GetValueOrDefault(A.Id);
            double r = GetRelation(A, B);
            r += (baseRel - r) * 0.06;
            r -= (Eff(A, Stat.Aggr) + Eff(B, Stat.Aggr)) * 1.6;
            r += (Rng.NextDouble() - 0.5) * 8;
            if (war) r -= 2;
            else if (SharedThreat(A, B)) r += 3; // a common enemy draws neighbours together
            SetRelation(A, B, r);
            r = GetRelation(A, B);
            if (war || InTruce(A.Id, B.Id) || Allied(A.Id, B.Id)) continue;
            if (A.MobilizeTarget >= 0 || B.MobilizeTarget >= 0) continue;

            // Wars no longer start on the spot: the aggressor first masses troops on the border (see Mobilize).
            foreach (var (X, Y) in new[] { (A, B), (B, A) })
            {
                if (X.PeaceUntil > Year) continue;
                double ag = Eff(X, Stat.Aggr), sX = StrengthWithAllies(X), sY = StrengthWithAllies(Y);
                if (RaceOf(X).Key == "stonekin" && X.StalledRes > 0 && Y.Res.Contains(X.StalledRes) && r < 15 && Rng.Chance(0.06))
                {
                    Mobilize(X, Y, WarKind.Mine, Data.Resources[X.StalledRes].Name);
                    break;
                }
                if (r < -45 && Rng.Chance(ag * 0.07) && sX > sY * 0.8) { Mobilize(X, Y, WarKind.Border); break; }
                if (r < -10 && ag > 0.6 && sX > sY * 2.5 && Rng.Chance(0.04)) { Mobilize(X, Y, WarKind.Conquest); break; }
            }
        }

        ResolveMobilizations();
        AdvanceWars();
    }

    internal War DeclareWar(Nation x, Nation y, WarKind kind, string extra = "")
    {
        if (x.MobilizeTarget == y.Id) x.MobilizeTarget = -1;
        var w = StartWar(x, y, kind, extra);
        AddGrudge(y, x.Id, 15);
        string goals = string.Join(", ", w.Goals.Select(g => CityById(g)?.Name).Where(s => s != null));
        Emit(EventType.WarDeclared, 1, x, y, war: w.Name, text: kind.ToString(), text2: extra, city: goals);
        CallToArms(w);
        return w;
    }

    /// <summary>Ends the war between two nations as it stands (used by the god's truce and when a side gives up).</summary>
    internal void MakePeace(Nation a, Nation b, bool byGod)
    {
        var w = WarBetween(a.Id, b.Id);
        if (w == null) return;
        if (w.Parent >= 0)
        {
            // Only this ally's front closes; the war it joined goes on.
            truceUntil[Key(a.Id, b.Id)] = Year + 15;
            EndWar(w, byGod ? "신의 뜻" : "단독 강화");
            return;
        }
        Conclude(w, Outcome.StatusQuo, byGod);
    }

    internal void AddGrudge(Nation holder, int other, double amount)
    {
        if (RaceOf(holder).Key != "sylvan") return;
        holder.Grudge[other] = Math.Min(120, holder.Grudge.GetValueOrDefault(other) + amount);
    }
}
