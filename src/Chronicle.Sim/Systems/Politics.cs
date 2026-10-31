using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed partial class World
{
    void Rebellions()
    {
        foreach (var n in Nations.ToList())
        {
            if (!n.Alive || n.NCity < 8 || n.CalmUntil > Year) continue;
            var cap = CityById(n.Capital);
            if (cap == null) continue;
            double instability = n.NCity * 0.025 + WarsOf(n) * 0.08 - Eff(n, Stat.Coh) * 0.6;
            if (instability <= 0) continue;
            var far = n.Cities.Where(c => c.Id != n.Capital && Dist(c, cap) >= 18).ToList();
            if (far.Count == 0 || !Rng.Chance(instability * 0.06)) continue;
            n.CalmUntil = Year + 40;
            var seed = Rng.Pick(far);
            SplitOff(n, far.Where(c => Dist(c, seed) <= 9).ToList(), "변방의 반란");
        }
    }

    /// <summary>Carves <paramref name="group"/> out of <paramref name="n"/> as a new nation. A null reason splits quietly without a war.</summary>
    internal Nation SplitOff(Nation n, List<City> group, string? reason)
    {
        var rebel = MakeNation(n.Race, era: n.Era, parent: n.Id);
        rebel.Gov = n.Gov;
        TransferTerritory(n, group, rebel.Id);
        foreach (var c in group) c.Nation = rebel.Id;
        rebel.Capital = group.MaxBy(c => c.Pop)!.Id;
        rebel.Cities.AddRange(group);
        rebel.NCity = group.Count;
        n.Cities.RemoveAll(group.Contains);
        n.NCity = n.Cities.Count;
        if (reason == null)
        {
            SetRelation(n, rebel, -20);
        }
        else
        {
            SetRelation(n, rebel, -60);
            var w = StartWar(n, rebel, WarKind.Independence);
            Emit(EventType.Independence, 2, n, rebel, war: w.Name, text: reason, count: group.Count);
        }
        return rebel;
    }

    void Leaders()
    {
        foreach (var n in Nations.ToList())
        {
            if (!n.Alive) continue;
            var race = RaceOf(n);
            if (!Rng.Chance(race.Key == "sylvan" ? 1.0 / 80 : 1.0 / 28)) continue;
            bool wasKhan = n.Khan;
            EndPerson(n.Leader.PersonId);
            n.Leader = NewLeader(n.Race);
            Crown(n, n.Leader);

            if (race.Key == "tusk")
            {
                n.Khan = Data.Traits[n.Leader.Trait].Name == "정복자";
                if (n.Khan)
                {
                    People[n.Leader.PersonId].Role = "대족장";
                    Emit(EventType.KhanRises, 2, n, person: n.Leader.Name);
                    continue;
                }
                if (wasKhan && n.NCity >= 5 && Rng.Chance(0.6))
                {
                    Emit(EventType.ClansScatter, 2, n);
                    var cap = CityById(n.Capital);
                    var rest = n.Cities.Where(c => c.Id != n.Capital).ToList();
                    for (int f = 0; f < 2 && rest.Count >= 2; f++)
                    {
                        var seed = Rng.Pick(rest);
                        var g = rest.Where(c => Dist(c, seed) <= 10 && (cap == null || Dist(c, cap) >= 8)).ToList();
                        if (g.Count == 0) continue;
                        SplitOff(n, g, null);
                        rest.RemoveAll(g.Contains);
                    }
                    continue;
                }
            }
            if (n.NCity >= 3) Emit(EventType.LeaderCrowned, 0, n, person: n.Leader.Name, text: Data.Traits[n.Leader.Trait].Name);
        }
    }

    void CollapseCheck()
    {
        foreach (var n in Nations)
        {
            if (!n.Alive) continue;
            n.PopHistory.Add(n.Pop);
            if (n.PopHistory.Count > 12) n.PopHistory.RemoveAt(0);
            double peak = n.PopHistory.Max();
            if (n.Era > 0 && peak > 250 && n.Pop < peak * 0.4 && Year > n.CollapseUntil)
            {
                n.Era--;
                ForgetBeyondEra(n);
                n.Rp = 0;
                n.CollapseUntil = Year + 40;
                Emit(EventType.Collapse, 3, n, text: EraName(n));
            }
        }
    }

    void Fall(Nation n, Nation? by)
    {
        n.Alive = false;
        n.FallYear = Year;
        n.FallHow = "멸망";
        EndPerson(n.Leader.PersonId);
        LeaveAlliance(n, "");
        for (int i = 0; i < N; i++) if (Owner[i] == n.Id) Owner[i] = (short)(by?.Id ?? -1);
        foreach (var w in wars.ToList()) if (w.A == n.Id || w.B == n.Id) EndWar(w, $"{NameOf(n)} 멸망");
        foreach (var a in Armies)
        {
            if (a.Nation == n.Id) a.Dead = true;
            else if (a.Enemy == n.Id && !a.Dead) SendHome(a, ArmyState.Return);
        }
        Emit(EventType.NationFell, 3, n, num: n.Founded);
        TerritoryDirty = true;
    }

    /// <summary>A great chief folds a weaker tusk clan into their own without a war.</summary>
    internal void Absorb(Nation into, Nation clan)
    {
        for (int i = 0; i < N; i++) if (Owner[i] == clan.Id) Owner[i] = (short)into.Id;
        foreach (var c in Cities) if (c.Nation == clan.Id) c.Nation = into.Id;
        foreach (var a in Armies)
        {
            if (a.Nation == clan.Id) a.Dead = true;
            else if (a.Enemy == clan.Id && !a.Dead) SendHome(a, ArmyState.Return);
        }
        foreach (var w in wars.ToList()) if (w.A == clan.Id || w.B == clan.Id) EndWar(w, "씨족 통합");
        clan.Alive = false;
        clan.FallYear = Year;
        clan.FallHow = "통합";
        EndPerson(clan.Leader.PersonId);
        LeaveAlliance(clan, "");
        TerritoryDirty = true;
        Emit(EventType.ClanJoined, 2, clan, into, person: into.Leader.Name);
    }
}
