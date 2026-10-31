using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Armies on the map. Attackers march on the war's goal cities; defenders hold a line just in front of the threatened city.
/// Armies that meet trade losses month after month until one side falls below about half its strength and breaks.
/// A siege fills a progress bar; the city falls when it is full.
/// </summary>
public sealed partial class World
{
    const int MaxMarch = 90;
    const double BreakPoint = 0.45;
    /// <summary>Monthly losses at a siege, as a share of the other side's power: besiegers hitting the walls, and the garrison shooting back.</summary>
    const double SiegeLoss = 0.08, GarrisonLoss = 0.06;

    bool Passable(int t, int era) => t >= (int)Terrain.Sand || (t == (int)Terrain.Shallow && era >= 3) || (t == (int)Terrain.Deep && era >= 5);

    /// <summary>Breadth-first search from (sx, sy) to the nearest city of any nation at war with <paramref name="n"/>.</summary>
    int[]? PathToEnemy(int sx, int sy, Nation n)
    {
        int start = Idx(sx, sy);
        Array.Fill(bfsPrev, -1);
        int qh = 0, qt = 0;
        bfsQueue[qt++] = start;
        bfsPrev[start] = start;
        while (qh < qt)
        {
            int i = bfsQueue[qh++];
            int cid = CityAt[i];
            if (i != start && cid >= 0 && CityById(cid) is { } c && AtWar(n.Id, c.Nation)) return Trace(i, start);
            int x = i % W, y = i / W;
            if (x > 0) Visit(i - 1, i);
            if (x < W - 1) Visit(i + 1, i);
            if (y > 0) Visit(i - W, i);
            if (y < H - 1) Visit(i + W, i);
        }
        return null;

        void Visit(int j, int from)
        {
            if (bfsPrev[j] != -1 || !Passable(Terr[j], n.Era)) return;
            bfsPrev[j] = from;
            bfsQueue[qt++] = j;
        }
    }

    int[] Trace(int end, int start)
    {
        var path = new List<int>();
        for (int k = end; k != start; k = bfsPrev[k]) path.Add(k);
        path.Add(start);
        path.Reverse();
        return path.ToArray();
    }

    /// <summary>Breadth-first search from (sx, sy) to one tile. Water counts as passable only if the nation can sail it.</summary>
    int[]? PathTo(int sx, int sy, int goal, int era)
    {
        int start = Idx(sx, sy);
        if (start == goal) return [start];
        Array.Fill(bfsPrev, -1);
        int qh = 0, qt = 0;
        bfsQueue[qt++] = start;
        bfsPrev[start] = start;
        while (qh < qt)
        {
            int i = bfsQueue[qh++];
            if (i == goal) return Trace(i, start);
            int x = i % W, y = i / W;
            if (x > 0) Visit(i - 1, i);
            if (x < W - 1) Visit(i + 1, i);
            if (y > 0) Visit(i - W, i);
            if (y < H - 1) Visit(i + W, i);
        }
        return null;

        void Visit(int j, int from)
        {
            if (bfsPrev[j] != -1 || (j != goal && !Passable(Terr[j], era))) return;
            bfsPrev[j] = from;
            bfsQueue[qt++] = j;
        }
    }

    /// <summary>Turns an army around towards its home city (or the nearest city its nation still holds). With nowhere to go, it disbands.</summary>
    void SendHome(Army a, ArmyState state)
    {
        var n = Nations[a.Nation];
        var home = CityById(a.Home);
        if (home == null || home.Nation != n.Id)
        {
            home = null;
            int best = int.MaxValue;
            foreach (var c in Cities)
            {
                if (c.Nation != n.Id) continue;
                int d = (c.X - a.X) * (c.X - a.X) + (c.Y - a.Y) * (c.Y - a.Y);
                if (d < best) { best = d; home = c; }
            }
        }
        var path = home == null ? null : PathTo(a.X, a.Y, Idx(home.X, home.Y), n.Era);
        if (home == null || path == null) { a.Dead = true; return; }
        a.Home = home.Id;
        a.State = state;
        a.Path = path;
        a.PathIndex = 0;
    }

    War? RootWar(int a, int b)
    {
        var w = WarBetween(a, b);
        if (w == null) return null;
        return w.Parent >= 0 ? wars.FirstOrDefault(x => x.Id == w.Parent) ?? w : w;
    }

    // ---------------------------------------------------------------- orders

    /// <summary>Sends an attacking army at the nearest goal city still in enemy hands, or any enemy city once the goals are taken.</summary>
    bool OrderAttack(Army a)
    {
        var n = Nations[a.Nation];
        var w = WarBetween(a.Nation, a.Enemy);
        var goal = w?.Goals.Select(CityById).Where(c => c != null && AtWar(a.Nation, c.Nation))
            .OrderBy(c => (c!.X - a.X) * (c.X - a.X) + (c.Y - a.Y) * (c.Y - a.Y)).FirstOrDefault();
        var path = goal != null ? PathTo(a.X, a.Y, Idx(goal.X, goal.Y), n.Era) : PathToEnemy(a.X, a.Y, n);
        if (path == null || path.Length > MaxMarch) return false;
        a.Path = path;
        a.PathIndex = 0;
        a.Target = CityAt[path[^1]];
        a.State = ArmyState.March;
        return true;
    }

    /// <summary>Posts a defending army one or two tiles in front of the threatened city, on the road the enemy will come by.</summary>
    bool OrderDefend(Army a)
    {
        var n = Nations[a.Nation];
        var enemy = Nations[a.Enemy];
        var w = WarBetween(a.Nation, a.Enemy);
        var city = w?.Goals.Select(CityById).Where(c => c != null && c.Nation == n.Id)
            .OrderBy(c => (c!.X - a.X) * (c.X - a.X) + (c.Y - a.Y) * (c.Y - a.Y)).FirstOrDefault();
        var threat = BorderCity(enemy, n);
        if (city == null || threat == null) return OrderAttack(a);
        var approach = PathTo(city.X, city.Y, Idx(threat.X, threat.Y), Math.Max(n.Era, enemy.Era));
        int post = approach != null && approach.Length > 2 ? approach[Math.Min(2, approach.Length - 2)] : Idx(city.X, city.Y);
        var path = PathTo(a.X, a.Y, post, n.Era);
        if (path == null) return false;
        a.Path = path;
        a.PathIndex = 0;
        a.Target = city.Id;
        a.State = ArmyState.Defend;
        return true;
    }

    void RaiseArmies()
    {
        foreach (var w in wars.ToList())
        {
            foreach (int side in new[] { w.A, w.B })
            {
                var n = Nations[side];
                var enemy = Nations[side == w.A ? w.B : w.A];
                if (!n.Alive || !enemy.Alive) continue;
                bool horde = w.HordeOf == n.Id;
                int count = Armies.Count(a => a.Nation == n.Id && !a.Dead && a.State is ArmyState.March or ArmyState.Siege or ArmyState.Defend);
                if (count >= Math.Min(4, 1 + n.NCity / 4) + (horde ? 2 : 0)) continue;
                if (!Rng.Chance(side == w.A ? 0.8 : 0.7)) continue;

                var src = BorderCity(n, enemy);
                if (src == null || src.Pop < 35) src = n.Cities.Where(c => c.Pop >= 35).OrderByDescending(c => c.Pop).FirstOrDefault();
                if (src == null) continue;

                double str = src.Pop * 0.25 * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (ArmsTrade(n) ? 1.15 : 1) * (horde ? 1.3 : 1);
                src.Pop *= 0.88;
                int general = Rng.Chance(0.3) ? AddPerson(GenName(n.Race, 2), "장군", n.Id) : -1;
                var army = new Army
                {
                    Id = nextArmyId++, Nation = n.Id, Enemy = enemy.Id, X = src.X, Y = src.Y, PrevX = src.X, PrevY = src.Y,
                    Str = str, InitialStr = str, Path = [Idx(src.X, src.Y)], Target = -1, General = general, Home = src.Id,
                };
                bool ok = side == w.A ? OrderAttack(army) : OrderDefend(army);
                if (!ok) { src.Pop += str * 0.06; continue; }
                Armies.Add(army);
            }
        }
    }

    // ---------------------------------------------------------------- monthly movement and combat

    void MoveArmies()
    {
        foreach (var a in Armies)
        {
            if (a.Dead) continue;
            a.PrevX = a.X;
            a.PrevY = a.Y;

            switch (a.State)
            {
                case ArmyState.Retreat or ArmyState.Return:
                {
                    // Walking home; on arrival the soldiers rejoin the city.
                    var home = CityById(a.Home);
                    if (home == null || home.Nation != a.Nation) { SendHome(a, a.State); if (a.Dead) continue; home = CityById(a.Home)!; }
                    if (a.PathIndex < a.Path.Length - 1) Advance(a);
                    else { home.Pop += a.Str * 0.06; a.Dead = true; }
                    continue;
                }
                case ArmyState.Muster:
                    // Massing on the border; once the war is declared the troops take their orders.
                    if (!AtWar(a.Nation, a.Enemy)) continue;
                    var war = WarBetween(a.Nation, a.Enemy)!;
                    if (!(a.Nation == war.A ? OrderAttack(a) : OrderDefend(a))) SendHome(a, ArmyState.Return);
                    continue;
            }

            if (!AtWar(a.Nation, a.Enemy)) { SendHome(a, ArmyState.Return); continue; }

            // Fight whatever enemy stands next to us; engaged armies hold their ground this month.
            if (a.EngagedTick != Tick)
                foreach (var b in Armies)
                {
                    if (b.Dead || b == a || b.EngagedTick == Tick || b.State is ArmyState.Return or ArmyState.Muster) continue;
                    if (Math.Abs(b.X - a.X) <= 1 && Math.Abs(b.Y - a.Y) <= 1 && AtWar(a.Nation, b.Nation)) { Engage(a, b); break; }
                }
            if (a.Dead || a.State == ArmyState.Retreat || a.EngagedTick == Tick) continue;

            if (a.State == ArmyState.Defend)
            {
                if (a.PathIndex < a.Path.Length - 1) Advance(a);
                else if (CityById(a.Target) is not { } held || held.Nation != a.Nation) OrderAttack(a); // the city fell: try to retake it
                continue;
            }

            var target = CityById(a.Target);
            if (target == null || !AtWar(a.Nation, target.Nation))
            {
                if (!OrderAttack(a)) { SendHome(a, ArmyState.Return); continue; }
                target = CityById(a.Target)!;
            }
            if (a.PathIndex < a.Path.Length - 1) { a.State = ArmyState.March; Advance(a); }
            else { a.State = ArmyState.Siege; SiegeStep(a, target); }
        }

        foreach (var a in Armies)
        {
            if (!a.Dead || a.General < 0) continue;
            var g = People[a.General];
            if (g.Died == 0) { g.Died = Year; g.Fate = "은퇴"; }
        }
        Armies.RemoveAll(a => a.Dead);

        // Garrisons are recruited back up to strength once the besiegers leave.
        foreach (var c in Cities)
        {
            if (Tick - c.SiegeTick <= 1) continue;
            double cap = GarrisonCap(c);
            c.Garrison = c.Garrison < 0 ? cap : c.Garrison + (cap - c.Garrison) * 0.04;
        }
    }

    /// <summary>How many soldiers a city keeps on its walls: grows with its people, era and martial skill; capitals keep more.</summary>
    public double GarrisonCap(City c)
    {
        var n = Nations[c.Nation];
        return Math.Max(1, c.Pop * 0.16 * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (n.Capital == c.Id ? 1.4 : 1));
    }

    /// <summary>How much each defender on the walls is worth: walls, high ground (stonekin fortresses most of all) and home terrain.</summary>
    double WallBonus(City c, Army attacker)
    {
        var defender = Nations[c.Nation];
        var t = (Terrain)Terr[Idx(c.X, c.Y)];
        double fort = t is Terrain.Hills or Terrain.Mountain ? (RaceOf(defender).Key == "stonekin" ? 1.7 : 1.15) : 1;
        return 1.3 * fort * RaceOf(defender).TerrainMod[(int)t] * (RaceOf(Nations[attacker.Nation]).Key == "tusk" ? 1.2 : 1);
    }

    void Advance(Army a)
    {
        a.PathIndex = Math.Min(a.Path.Length - 1, a.PathIndex + (Nations[a.Nation].Era >= 4 ? 2 : 1));
        int i = a.Path[a.PathIndex];
        a.X = i % W;
        a.Y = i / W;
    }

    double FieldPower(Army a)
    {
        int t = Idx(a.X, a.Y);
        double p = a.Str * RaceOf(Nations[a.Nation]).TerrainMod[Terr[t]];
        if (Owner[t] == a.Nation) p *= 1.1;
        if (a.State == ArmyState.Defend) p *= 1.25; // dug in
        return p * (0.85 + Rng.NextDouble() * 0.3);
    }

    /// <summary>One month of fighting between two armies: both bleed; one that drops below its break point gives way.</summary>
    void Engage(Army a, Army b)
    {
        var w = WarBetween(a.Nation, b.Nation);
        double pa = FieldPower(a), pb = FieldPower(b);
        double lossA = Math.Min(a.Str, pb * 0.07), lossB = Math.Min(b.Str, pa * 0.07);
        a.Str -= lossA;
        b.Str -= lossB;
        a.EngagedTick = b.EngagedTick = Tick;
        if (w != null) w.Dead += (lossA + lossB) * 10;
        AddScore(RootWar(a.Nation, b.Nation), a.Nation, (lossB - lossA) / Math.Max(1, a.InitialStr + b.InitialStr) * 30);
        var (front, back) = pa >= pb ? (a, b) : (b, a);
        Cues.Add(new VisualCue(CueKind.Battle, (a.X + b.X) / 2, (a.Y + b.Y) / 2, NationA: front.Nation, NationB: back.Nation, Size: Math.Min(a.Str, b.Str),
            LossA: front == a ? lossA : lossB, LossB: front == a ? lossB : lossA));

        bool aBreaks = a.Str < a.InitialStr * BreakPoint, bBreaks = b.Str < b.InitialStr * BreakPoint;
        if (aBreaks && (!bBreaks || a.Str / a.InitialStr <= b.Str / b.InitialStr)) Break(a, b);
        else if (bBreaks) Break(b, a);
    }

    /// <summary>A beaten army falls back home if it still has men, or is wiped out if it was already running or too small.</summary>
    void Break(Army loser, Army winner)
    {
        var w = WarBetween(loser.Nation, winner.Nation);
        var victor = Nations[winner.Nation];
        var beaten = Nations[loser.Nation];
        if (loser.State == ArmyState.Retreat || loser.Str < 8) loser.Dead = true;
        else SendHome(loser, ArmyState.Retreat);
        AddScore(RootWar(winner.Nation, loser.Nation), winner.Nation, 8);

        if (RaceOf(victor).Key == "tusk") victor.Glory += 0.5;
        if (winner.General >= 0) { People[winner.General].Deeds++; CheckFame(People[winner.General]); }
        if (loser.General >= 0 && loser.Dead)
        {
            var g = People[loser.General];
            g.Died = Year;
            g.Fate = Rng.Chance(0.6) ? "전사" : "패주";
            if (g.Famous) Emit(EventType.GeneralFell, 2, beaten, person: g.Name, flag: g.Fate == "전사");
        }
        if (winner.InitialStr > 150 && loser.InitialStr > 150 && Rng.Chance(0.6))
        {
            var near = NearestCity(winner.X, winner.Y);
            Emit(EventType.GreatBattle, 1, victor, beaten, city: near?.Name ?? "", war: w?.Name ?? "");
        }
    }

    /// <summary>A month of siege: the walls give way in proportion to the besiegers' strength against the defence.</summary>
    void SiegeStep(Army a, City target)
    {
        // A month of fighting at the walls: besiegers and garrison both bleed, the garrison fighting from cover.
        if (target.Garrison < 0) target.Garrison = GarrisonCap(target);
        double attack = a.Str * (0.85 + Rng.NextDouble() * 0.3);
        double hold = target.Garrison * WallBonus(target, a) * (0.85 + Rng.NextDouble() * 0.3);
        double lossA = Math.Min(a.Str, hold * GarrisonLoss), lossG = Math.Min(target.Garrison, attack * SiegeLoss);
        a.Str -= lossA;
        target.Garrison -= lossG;
        target.SiegeTick = Tick;
        target.Pop *= 0.995;
        a.EngagedTick = Tick;
        Cues.Add(new VisualCue(CueKind.Siege, target.X, target.Y, target.Id, NationA: a.Nation, NationB: target.Nation, Size: a.Str, LossA: lossA, LossB: lossG));
        var w = WarBetween(a.Nation, target.Nation);
        if (w != null) w.Dead += (lossA + lossG) * 10;

        if (target.Garrison < 0.5) Capture(target, Nations[a.Nation], a);
        else if (a.Str < a.InitialStr * 0.35) SendHome(a, ArmyState.Retreat);
    }

    /// <summary>Gives every tile of <paramref name="from"/> whose nearest city is in <paramref name="moving"/> to <paramref name="to"/>.</summary>
    void TransferTerritory(Nation from, IReadOnlyCollection<City> moving, int to)
    {
        var all = Cities.Where(c => c.Nation == from.Id).ToList();
        var set = moving.ToHashSet();
        for (int i = 0; i < N; i++)
        {
            if (Owner[i] != from.Id) continue;
            int x = i % W, y = i / W;
            City? best = null;
            int bd = int.MaxValue;
            foreach (var c in all)
            {
                int d = (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y);
                if (d < bd) { bd = d; best = c; }
            }
            if (best != null && set.Contains(best)) Owner[i] = (short)to;
        }
        TerritoryDirty = true;
    }

    void Capture(City c, Nation conqueror, Army a)
    {
        var old = Nations[c.Nation];
        var w = WarBetween(conqueror.Id, old.Id);
        var root = RootWar(conqueror.Id, old.Id);
        if (w != null)
        {
            w.Captures[conqueror.Id == w.A ? 0 : 1]++;
            w.Dead += c.Pop * 50 * 0.02; // townsfolk lost in the sack
            if (conqueror.Id == w.A && old.Id == w.B) w.Taken.Add(c.Id);
        }
        AddScore(root, conqueror.Id, root != null && root.Goals.Contains(c.Id) ? 25 : 10);
        var general = a.General >= 0 ? People[a.General] : null;
        if (general != null) { general.Deeds += 2; CheckFame(general); }

        TransferTerritory(old, [c], conqueror.Id);
        c.Nation = conqueror.Id;
        c.Pop = c.Pop * 0.7 + a.Str * 0.08;
        a.Dead = true;
        c.Garrison = Math.Min(GarrisonCap(c), a.Str * 0.5); // the victors man the walls

        var race = RaceOf(conqueror);
        if (race.Key == "tusk")
        {
            conqueror.Glory += 1;
            var home = CityById(conqueror.Capital);
            if (home != null && home != c) home.Pop += c.Pop * 0.25;
        }
        if (race.Key == "human" && old.Race != conqueror.Race && conqueror.Learned.Add(old.Race))
            Emit(EventType.TechAbsorbed, 1, conqueror, text: Data.Races[old.Race].Name, flag: true);
        AddGrudge(old, conqueror.Id, 40);
        if (old.Era > conqueror.Era && conqueror.Era < Data.MaxEra)
            conqueror.Rp += Data.Eras[conqueror.Era + 1].Cost * 0.25 * race.Loot;

        bool wasCapital = old.Capital == c.Id;
        Emit(EventType.CityCaptured, wasCapital ? 2 : 1, conqueror, old, city: c.Name, person: general?.Name ?? "", flag: wasCapital);

        var rest = Cities.Where(x => x.Nation == old.Id).ToList();
        if (rest.Count == 0) { Fall(old, null); return; }
        if (wasCapital)
        {
            var nc = rest.MaxBy(x => x.Pop)!;
            old.Capital = nc.Id;
            Emit(EventType.CapitalMoved, 1, old, city: nc.Name);
        }
    }
}
