using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Villagers at war. The battles themselves are the soldier-by-soldier fights of Soldiers.cs; here a town's people
/// are called up to march or to man the walls, fall for good when their figure falls, and walk back into a town
/// (their own, or the nearest their people hold) when the army comes home or the siege lifts.
/// </summary>
public sealed partial class World
{
    /// <summary>One person's health in battle: their era's arms, their race's and leader's martial skill, their armour.</summary>
    double PersonHp(Nation n) => SoldierStr * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (ArmsTrade(n) ? 1.15 : 1) * (1 + Tech(n, "hp"));

    /// <summary>Share of a town's grown people who take to the walls when it is besieged: more in a capital and behind towers.</summary>
    public double WallShare(City c) => 0.25 * (Nations[c.Nation].Capital == c.Id ? 1.3 : 1) * (c.Has(StructureKind.Tower) ? 1.15 : 1) * (c.Has(StructureKind.Barracks) ? 1.2 : 1);

    /// <summary>
    /// Calls up <paramref name="share"/> of the town's able grown people (16 to 50, not ill, not already away),
    /// the youngest first, up to <see cref="MaxArmySoldiers"/> or <see cref="MaxGarrisonSoldiers"/>-sized bands.
    /// </summary>
    List<Agent> Conscripts(City c, double share)
    {
        var able = Agents.Where(a => !a.Dead && a.City == c.Id && a.Doing is not (Doing.War or Doing.Settle) && a.Sick == 0 && AgeOf(a) is >= 16 and <= 50)
            .OrderByDescending(a => a.Born).ThenBy(a => a.Id).ToList();
        int count = Math.Min(MaxArmySoldiers, (int)Math.Round(able.Count * share));
        return able.Take(count).ToList();
    }

    /// <summary>A villager drops their work and becomes the figure <paramref name="s"/> until they come home.</summary>
    void TakeUpArms(Agent a, Soldier s)
    {
        if (FarmOf(a) is { } farm) farm.Worker = -1;
        a.Farm = -1;
        a.Job = Job.None;
        a.Doing = Doing.War;
        a.Soldier = s;
        a.Path.Clear();
        a.PathAt = 0;
        a.Timer = 0;
        if (a.CarryKind != 0 && CityById(a.City) is { } home)
        {
            if (a.CarryKind == 1) home.Food += a.Carry; else home.Wood += a.Carry;
            a.CarryKind = 0;
            a.Carry = 0;
        }
    }

    /// <summary>
    /// Every round, for each villager under arms: follow their figure while it fights; die if it fell; come home if it
    /// was stood down (the army disbanded at home, the siege lifted, the war ended, or their town was taken).
    /// </summary>
    void SoldiersRound(Agent a)
    {
        var s = a.Soldier;
        if (s != null && !s.Dead)
        {
            a.X = s.X;
            a.Y = s.Y;
            a.Hunger = 0.2f; // the army feeds its own
            return;
        }
        if (s is { Fell: true }) { a.Kills = s.Kills; Die(a); return; }
        if (s != null) { a.Kills = s.Kills; a.X = s.X; a.Y = s.Y; }
        a.Soldier = null;
        a.Doing = Doing.Idle;
        a.Hunger = 0.3f;
        // Back to their own town if it still stands and is still their people's, else the nearest town that is.
        var home = CityById(a.City);
        if (home == null || home.Nation != a.Nation || home.Stockpile < 0)
            home = Cities.Where(o => o.Nation == a.Nation && o.Stockpile >= 0).MinBy(o => (o.X - a.X) * (o.X - a.X) + (o.Y - a.Y) * (o.Y - a.Y));
        if (home == null) { Die(a); return; }
        if (home.Id != a.City) a.Home = -1;
        a.City = home.Id;
    }

    /// <summary>The townsfolk cut down when a town is sacked, about one in ten; returns how many.</summary>
    int Sack(City c)
    {
        int killed = 0;
        foreach (var a in Agents)
            if (!a.Dead && a.City == c.Id && a.Doing != Doing.War && Rng.Chance(0.1)) { Die(a); killed++; }
        return killed;
    }

    /// <summary>Takes a town's buildings off the map when it is burned or abandoned; the land around it is left as it is.</summary>
    void ClearTown(City c)
    {
        if (c.Stockpile < 0) return;
        foreach (int id in c.Buildings)
        {
            var b = Buildings[id];
            b.Gone = true;
            if (BuildingAt[Idx(b.X, b.Y)] == id) BuildingAt[Idx(b.X, b.Y)] = -1;
        }
        BuildingsVersion++;
    }
}
