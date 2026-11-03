using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Raids: a band of young people slips across the border, without any war declared, to carry off a neighbour's
/// grain. The townsfolk they fall on fight back, and blood is spilled on both sides. Tusk clans raid as a way of
/// life; other peoples only a neighbour they already hate. Every raid sours the two peoples a little more.
/// </summary>
public sealed partial class World
{
    /// <summary>A raid under way: who sent it, where to, and what it has cost so far.</summary>
    sealed class Raid
    {
        public int Id, Nation, From, Target;
        public double Loot;
        public int Lost, Killed;
    }

    readonly List<Raid> raids = [];
    int nextRaidId;

    /// <summary>Yearly: border towns with young people to spare may send a band against a disliked neighbour's town.</summary>
    void Raids()
    {
        foreach (var n in Nations.Where(n => n.Alive).ToList())
        {
            bool tusk = RaceOf(n).Key == "tusk";
            if (!Rng.Chance(tusk ? 0.15 : 0.04)) continue;
            City? from = null, target = null;
            double best = double.MaxValue;
            foreach (var c in Cities)
            {
                if (c.Nation != n.Id || c.Stockpile < 0 || c.Pop < 30 || raids.Any(r => r.From == c.Id)) continue;
                foreach (var o in Cities)
                {
                    if (o.Nation == n.Id || o.Stockpile < 0 || o.Food < 10) continue;
                    var m = Nations[o.Nation];
                    if (AtWar(n.Id, m.Id) || InTruce(n.Id, m.Id) || Allied(n.Id, m.Id)) continue;
                    if (GetRelation(n, m) > (tusk ? 30 : -30)) continue;
                    double d = Dist(c, o);
                    if (d < 14 && d < best) { best = d; from = c; target = o; }
                }
            }
            if (from == null || target == null) continue;
            var band = Agents.Where(a => !a.Dead && a.City == from.Id && a.Doing is not (Doing.War or Doing.Settle or Doing.Raid) && a.Sick == 0 && AgeOf(a) is >= 16 and <= 35)
                .OrderByDescending(a => a.Kills).ThenBy(a => a.Id).Take(3 + Rng.Next(6)).ToList();
            if (band.Count < 3) continue;
            var raid = new Raid { Id = nextRaidId++, Nation = n.Id, From = from.Id, Target = target.Id };
            raids.Add(raid);
            int goal = StockpileTile(target);
            foreach (var a in band)
            {
                if (FarmOf(a) is { } farm) farm.Worker = -1;
                a.Farm = -1;
                a.Job = Job.None;
                a.Timer = 0;
                a.RaidId = raid.Id;
                GoDo(a, Doing.Raid, goal, maxNodes: 20000);
            }
        }
    }

    /// <summary>A raider reaches the target's stockpile and takes what they can carry home.</summary>
    void ArriveToRaid(Agent a)
    {
        var raid = raids.FirstOrDefault(r => r.Id == a.RaidId);
        var target = raid == null ? null : CityById(raid.Target);
        var home = CityById(a.City);
        if (raid == null || target == null || home == null || target.Nation == a.Nation) { a.RaidId = -1; a.Doing = Doing.Idle; return; }
        double take = Math.Min(2.5, target.Food);
        target.Food -= take;
        raid.Loot += take;
        a.CarryKind = 1;
        a.Carry = (float)take;
        GoDo(a, Doing.Haul, StockpileTile(home), maxNodes: 20000);
    }

    /// <summary>
    /// Monthly: raiders in or near the town they fell on fight its people. The more townsfolk against each raider, the
    /// likelier the raider falls; each raider may cut down a villager. A raid whose band is all home or dead is
    /// written into the chronicle and leaves the two peoples angrier with each other.
    /// </summary>
    void RaidsMonthly()
    {
        foreach (var raid in raids.ToList())
        {
            var band = Agents.Where(a => !a.Dead && a.RaidId == raid.Id).ToList();
            var target = CityById(raid.Target);
            if (target != null && band.Count > 0)
            {
                var s = Buildings[target.Stockpile];
                var near = band.Where(a => (a.X - s.X - 0.5f) * (a.X - s.X - 0.5f) + (a.Y - s.Y - 0.5f) * (a.Y - s.Y - 0.5f) < 9).ToList();
                if (near.Count > 0)
                {
                    var folk = Agents.Where(a => !a.Dead && a.City == target.Id && a.Doing is not (Doing.War or Doing.Settle or Doing.Raid) && AgeOf(a) >= 16).ToList();
                    double odds = Math.Min(0.35, 0.08 * folk.Count / (3.0 * near.Count));
                    foreach (var r in near)
                    {
                        if (folk.Count > 0 && Rng.Chance(0.2))
                        {
                            var victim = folk[Rng.Next(folk.Count)];
                            folk.Remove(victim);
                            Cues.Add(new VisualCue(CueKind.Death, (int)victim.X, (int)victim.Y, NationA: victim.Nation, NationB: r.Nation, Fx: victim.X, Fy: victim.Y));
                            Die(victim);
                            r.Kills++;
                            raid.Killed++;
                        }
                        if (Rng.Chance(odds))
                        {
                            Cues.Add(new VisualCue(CueKind.Death, (int)r.X, (int)r.Y, NationA: r.Nation, NationB: target.Nation, Fx: r.X, Fy: r.Y));
                            Die(r);
                            raid.Lost++;
                        }
                    }
                }
            }
            if (band.Count > 0) continue;
            raids.Remove(raid);
            var n = Nations[raid.Nation];
            var victimNation = target != null ? Nations[target.Nation] : null;
            if (victimNation == null || raid.Loot + raid.Killed + raid.Lost == 0) continue;
            SetRelation(n, victimNation, GetRelation(n, victimNation) - 12);
            AddGrudge(victimNation, n.Id, 8);
            if (raid.Killed + raid.Lost < 2 && raid.Loot < 5) continue; // a quiet theft goes unrecorded
            Emit(EventType.Raid, raid.Killed + raid.Lost >= 4 ? 2 : 1, n, victimNation, city: target!.Name, num: raid.Loot, count: raid.Killed, num2: raid.Lost);
        }
    }

    /// <summary>A raider's band is finished with them once they are home with the loot (or gave up).</summary>
    void LeaveRaid(Agent a) => a.RaidId = -1;
}
