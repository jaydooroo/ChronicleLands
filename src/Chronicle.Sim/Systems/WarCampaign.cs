using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// How a war runs from first threat to treaty:
/// 1. Mobilize: the aggressor masses troops in a border town for a year or two, and may still back down.
/// 2. Declare: the war gets goals, one or two of the enemy's nearest cities.
/// 3. Fight: battles, captures and holding the goals move the war score; every year of war favours the defender.
/// 4. Treaty: the attacker wins (cities ceded, tribute), the defender wins (occupied cities returned, reparations),
///    or a long stalemate ends as it stands. Both sides then keep the peace for a while.
/// </summary>
public sealed partial class World
{
    public enum Outcome { AttackerWins, DefenderWins, StatusQuo }

    const double WinScore = 60, LoseScore = -40;

    void Mobilize(Nation x, Nation y, WarKind kind, string extra = "")
    {
        x.MobilizeTarget = y.Id;
        x.MobilizeUntil = Year + 1 + Rng.Next(2);
        x.MobilizeKind = kind;
        x.MobilizeExtra = extra;

        var border = BorderCity(x, y);
        if (border == null) return;
        int musters = Math.Clamp(1 + x.NCity / 6, 1, 3);
        for (int k = 0; k < musters; k++)
        {
            double str = border.Pop * 0.16 * Data.Eras[x.Era].Mil * Eff(x, Stat.Martial) * (ArmsTrade(x) ? 1.15 : 1);
            if (str < 6) break;
            border.Pop *= 0.92;
            Armies.Add(new Army
            {
                Id = nextArmyId++, Nation = x.Id, Enemy = y.Id, X = border.X, Y = border.Y, PrevX = border.X, PrevY = border.Y,
                Str = str, InitialStr = str, Path = [Idx(border.X, border.Y)], Target = -1, Home = border.Id, State = ArmyState.Muster,
            });
        }
        Emit(EventType.Mobilized, 1, x, y, city: border.Name);
    }

    /// <summary>The city of <paramref name="x"/> closest to any city of <paramref name="y"/>.</summary>
    City? BorderCity(Nation x, Nation y)
    {
        City? best = null;
        double bd = double.MaxValue;
        foreach (var c in x.Cities)
            foreach (var e in y.Cities)
            {
                double d = Dist(c, e);
                if (d < bd) { bd = d; best = c; }
            }
        return best;
    }

    /// <summary>When the build-up is over the aggressor either strikes or, if the odds have turned, stands down.</summary>
    void ResolveMobilizations()
    {
        foreach (var n in Nations)
        {
            if (!n.Alive || n.MobilizeTarget < 0 || Year < n.MobilizeUntil) continue;
            var y = Nations[n.MobilizeTarget];
            n.MobilizeTarget = -1;
            bool go = y.Alive && !AtWar(n.Id, y.Id) && !Allied(n.Id, y.Id) && !InTruce(n.Id, y.Id)
                      && GetRelation(n, y) < 10 && StrengthWithAllies(n) > StrengthWithAllies(y) * 0.7;
            if (go) { DeclareWar(n, y, n.MobilizeKind, n.MobilizeExtra); continue; }
            foreach (var a in Armies) if (a.Nation == n.Id && a.State == ArmyState.Muster) SendHome(a, ArmyState.Return);
            Emit(EventType.StoodDown, 1, n, y.Alive ? y : null);
        }
    }

    /// <summary>One or two of the defender's cities nearest the attacker; a mine war wants the town by the ore it lacks.</summary>
    void ChooseGoals(War w, string extra)
    {
        var a = Nations[w.A];
        var b = Nations[w.B];
        if (w.Parent >= 0 || b.Cities.Count == 0) { if (b.Cities.Count > 0) w.Goals.Add(NearestTo(b.Cities, a).Id); return; }
        if (w.Kind == WarKind.Independence)
        {
            // The parent wants its rebel cities back.
            w.Goals.AddRange(b.Cities.Select(c => c.Id));
            return;
        }
        if (w.Kind == WarKind.Mine)
        {
            int res = Array.IndexOf(Data.Resources.Select(r => r.Name).ToArray(), extra);
            City? best = null;
            double bd = double.MaxValue;
            for (int i = 0; i < N && res > 0; i++)
            {
                if (Res[i] != res || Owner[i] != b.Id) continue;
                foreach (var c in b.Cities)
                {
                    double d = (c.X - i % W) * (c.X - i % W) + (c.Y - i / W) * (c.Y - i / W);
                    if (d < bd) { bd = d; best = c; }
                }
            }
            if (best != null) { w.Goals.Add(best.Id); return; }
        }
        int count = w.Kind is WarKind.Conquest or WarKind.Horde or WarKind.Divine ? 2 : 1;
        var origin = BorderCity(a, b);
        foreach (var c in b.Cities.OrderBy(c => origin == null ? 0 : Dist(c, origin)).ThenBy(c => c.Id).Take(count))
            w.Goals.Add(c.Id);
    }

    static City NearestTo(List<City> cities, Nation n) =>
        cities.OrderBy(c => n.Cities.Count == 0 ? 0 : n.Cities.Min(o => (o.X - c.X) * (o.X - c.X) + (o.Y - c.Y) * (o.Y - c.Y))).ThenBy(c => c.Id).First();

    void AddScore(War? w, int capturingNation, double amount)
    {
        if (w == null) return;
        w.Score = Math.Clamp(w.Score + (capturingNation == w.A ? amount : -amount), -100, 100);
    }

    /// <summary>Yearly: holding the goals pays, time favours the defender, and a war that is won, lost or stuck ends in a treaty.</summary>
    void AdvanceWars()
    {
        foreach (var w in wars.Where(w => w.Parent < 0).ToList())
        {
            var a = Nations[w.A];
            var b = Nations[w.B];
            if (!a.Alive || !b.Alive) { EndWar(w, ""); continue; }
            int years = Year - w.Start;
            foreach (int g in w.Goals) if (CityById(g)?.Nation == a.Id) w.Score += 3;
            w.Score -= w.Kind == WarKind.Independence ? 4 : 2;
            w.Score = Math.Clamp(w.Score, -100, 100);

            bool goalsTaken = w.Goals.Count > 0 && w.Goals.All(g => CityById(g) is not { } c || c.Nation == a.Id);
            if (goalsTaken || w.Score >= WinScore) { Conclude(w, Outcome.AttackerWins, false); continue; }
            if (w.Score <= LoseScore) { Conclude(w, Outcome.DefenderWins, false); continue; }

            // The losing side's peace-loving ruler may sue for terms early.
            var losing = w.Score < 0 ? a : b;
            if (years >= 3 && Data.Traits[losing.Leader.Trait].Name == "평화주의자" && Rng.Chance(0.2))
            {
                Conclude(w, losing == a ? Outcome.DefenderWins : Outcome.AttackerWins, false);
                continue;
            }
            if (years >= 12 && Rng.Chance(0.15 + (years - 12) * 0.05)) Conclude(w, Outcome.StatusQuo, false);
        }
    }

    /// <summary>Signs the peace: cities change hands, tribute is set, and both sides keep the peace for years.</summary>
    void Conclude(War w, Outcome outcome, bool byGod)
    {
        var a = Nations[w.A];
        var b = Nations[w.B];
        var place = w.Goals.Select(CityById).FirstOrDefault(c => c != null) ?? CityById(b.Capital) ?? CityById(a.Capital);
        string treaty = $"{place?.Name ?? b.Base} 조약";
        string terms, result;

        switch (outcome)
        {
            case Outcome.AttackerWins:
            {
                var ceded = w.Goals.Select(CityById).Where(c => c != null && c.Nation == b.Id).Take(2).ToList();
                foreach (var c in ceded) CedeCity(c!, a);
                int lost = ceded.Count + w.Taken.Count(t => CityById(t)?.Nation == a.Id);
                if (b.Alive) { b.TributeTo = a.Id; b.TributeUntil = Year + 10; }
                result = $"{NameOf(a)}의 승리";
                terms = w.Kind == WarKind.Independence ? "반란 진압" : lost > 0 ? $"도시 {lost}곳 할양, 10년 조공" : "10년 조공";
                break;
            }
            case Outcome.DefenderWins:
            {
                var returned = w.Taken.Select(CityById).Where(c => c != null && c.Nation == a.Id).ToList();
                foreach (var c in returned) CedeCity(c!, b);
                if (a.Alive) { a.TributeTo = b.Id; a.TributeUntil = Year + 5; }
                result = $"{NameOf(b)}의 승리";
                terms = w.Kind == WarKind.Independence ? "독립 인정" : returned.Count > 0 ? $"점령지 {returned.Count}곳 반환, 5년 배상" : "5년 배상";
                break;
            }
            default:
                result = "무승부";
                terms = byGod ? "신의 중재, 현상 유지" : "현상 유지";
                break;
        }

        w.Result = result;
        foreach (var x in wars.Where(x => x == w || x.Parent == w.Id).ToList())
        {
            truceUntil[Key(x.A, x.B)] = Year + 20;
            SetRelation(Nations[x.A], Nations[x.B], Math.Max(GetRelation(Nations[x.A], Nations[x.B]), -5));
        }
        a.PeaceUntil = b.PeaceUntil = Year + 15;
        EndWar(w, $"{treaty}: {terms}");
        ComputeStats(); // ceded cities must leave their old owner's city list before anything else this year reads it
    }

    /// <summary>Hands a city and the land around it to another nation by treaty.</summary>
    void CedeCity(City c, Nation to)
    {
        var from = Nations[c.Nation];
        if (from.Id == to.Id) return;
        TransferTerritory(from, [c], to.Id);
        c.Nation = to.Id;
        c.Garrison = Math.Min(c.Garrison, GarrisonCap(c) * 0.5); // the new owner's men take over half-manned walls
        var rest = Cities.Where(x => x.Nation == from.Id).ToList();
        if (rest.Count == 0) { Fall(from, to); return; }
        if (from.Capital == c.Id) from.Capital = rest.MaxBy(x => x.Pop)!.Id;
    }
}
