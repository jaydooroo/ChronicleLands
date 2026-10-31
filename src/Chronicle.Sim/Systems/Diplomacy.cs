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

            foreach (var (X, Y) in new[] { (A, B), (B, A) })
            {
                // A target's allies deter attacks: they count at half strength.
                double ag = Eff(X, Stat.Aggr), sX = StrengthWithAllies(X), sY = StrengthWithAllies(Y);
                if (RaceOf(X).Key == "stonekin" && X.StalledRes > 0 && Y.Res.Contains(X.StalledRes) && r < 15 && Rng.Chance(0.1))
                {
                    DeclareWar(X, Y, WarKind.Mine, Data.Resources[X.StalledRes].Name);
                    break;
                }
                if (r < -35 && Rng.Chance(ag * 0.12) && sX > sY * 0.75) { DeclareWar(X, Y, WarKind.Border); break; }
                if (r < 0 && ag > 0.6 && sX > sY * 2.2 && Rng.Chance(0.06)) { DeclareWar(X, Y, WarKind.Conquest); break; }
            }
        }

        foreach (var w in wars.ToList())
        {
            var A = Nations[w.A];
            var B = Nations[w.B];
            if (!A.Alive || !B.Alive) { EndWar(w, ""); continue; }
            double p = 0.03 + (Year - w.Start) * 0.012;
            if (Data.Traits[A.Leader.Trait].Name == "평화주의자" || Data.Traits[B.Leader.Trait].Name == "평화주의자") p += 0.05;
            if (Rng.Chance(p)) MakePeace(A, B, false);
        }
    }

    internal War DeclareWar(Nation x, Nation y, WarKind kind, string extra = "")
    {
        var w = StartWar(x, y, kind, extra);
        AddGrudge(y, x.Id, 15);
        Emit(EventType.WarDeclared, 1, x, y, war: w.Name, text: kind.ToString(), text2: extra);
        CallToArms(w);
        return w;
    }

    /// <summary>Ends a war and every ally war that joined it, with a truce between each pair.</summary>
    internal void MakePeace(Nation a, Nation b, bool byGod)
    {
        var w = WarBetween(a.Id, b.Id);
        if (w == null) return;
        var family = wars.Where(x => x == w || x.Parent == w.Id).ToList();
        foreach (var x in family)
        {
            var A = Nations[x.A];
            var B = Nations[x.B];
            truceUntil[Key(A.Id, B.Id)] = Year + 15;
            SetRelation(A, B, Math.Max(GetRelation(A, B), -10));
            foreach (var army in Armies)
                if (!army.Dead && ((army.Nation == A.Id && army.Enemy == B.Id) || (army.Nation == B.Id && army.Enemy == A.Id)))
                    SendHome(army, ArmyState.Return);
        }
        EndWar(w, byGod ? "신의 뜻" : "평화 조약");
    }

    internal void AddGrudge(Nation holder, int other, double amount)
    {
        if (RaceOf(holder).Key != "sylvan") return;
        holder.Grudge[other] = Math.Min(120, holder.Grudge.GetValueOrDefault(other) + amount);
    }
}
