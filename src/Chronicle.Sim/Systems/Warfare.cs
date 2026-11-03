using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Armies on the map. Attackers march on the war's goal cities; defenders hold a line just in front of the threatened city.
/// The fighting itself is soldier by soldier (see Soldiers.cs); here each month the armies take their orders, an army
/// that has lost more than half its men breaks, and a besieger keeps the city's garrison on its walls until none remain.
/// </summary>
public sealed partial class World
{
    const int MaxMarch = 90;
    const double BreakPoint = 0.45;

    bool Passable(int t, int era) => t >= (int)Terrain.Sand || (t == (int)Terrain.Shallow && era >= 3) || (t == (int)Terrain.Deep && era >= 5);

    /// <summary>Breadth-first search from (sx, sy) to the nearest city of any nation at war with <paramref name="n"/>.</summary>
    int[]? PathToEnemy(int sx, int sy, Nation n)
    {
        int sail = SailEra(n);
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
            if (bfsPrev[j] != -1 || !Passable(Terr[j], sail)) return;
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
        var path = home == null ? null : PathTo(a.X, a.Y, Idx(home.X, home.Y), SailEra(n));
        if (home == null || path == null) { a.Dead = true; return; }
        a.Home = home.Id;
        a.State = state;
        SetPath(a, path);
    }

    static void SetPath(Army a, int[] path)
    {
        a.Path = path;
        a.PathIndex = 0;
        a.Progress = 0;
    }

    static bool AtPathEnd(Army a) => a.PathIndex >= a.Path.Length - 1;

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
        var path = goal != null ? PathTo(a.X, a.Y, Idx(goal.X, goal.Y), SailEra(n)) : PathToEnemy(a.X, a.Y, n);
        if (path == null || path.Length > MaxMarch) return false;
        SetPath(a, path);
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
        var approach = PathTo(city.X, city.Y, Idx(threat.X, threat.Y), Math.Max(SailEra(n), SailEra(enemy)));
        int post = approach != null && approach.Length > 2 ? approach[Math.Min(2, approach.Length - 2)] : Idx(city.X, city.Y);
        var path = PathTo(a.X, a.Y, post, SailEra(n));
        if (path == null) return false;
        SetPath(a, path);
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

                double str = src.Pop * 0.25 * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (ArmsTrade(n) ? 1.15 : 1) * (horde ? 1.3 : 1) * (src.Has(StructureKind.Barracks) ? 1.2 : 1) * (1 + Tech(n, "hp"));
                src.Pop *= 0.88;
                int general = Rng.Chance(0.3) ? AddPerson(GenName(n.Race, 2), "장군", n.Id) : -1;
                var army = NewArmy(n, enemy.Id, src, str, ArmyState.March, general, conscript: horde ? 0.4 : 0.3);
                bool ok = army.Soldiers.Count > 0 && (side == w.A ? OrderAttack(army) : OrderDefend(army));
                if (!ok)
                {
                    src.Pop += str * 0.06;
                    foreach (var s in army.Soldiers) s.Dead = true;
                    Soldiers.RemoveAll(s => s.Dead);
                    continue;
                }
                Armies.Add(army);
            }
        }
    }

    // ---------------------------------------------------------------- monthly orders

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
                    if (AtPathEnd(a)) { home.Pop += a.Str * 0.06; Retire(Nations[a.Nation], a.Soldiers); a.Dead = true; }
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

            // Locked in battle with another army: hold on, or break once more than half the men have fallen.
            if (a.Foe >= 0)
            {
                if (a.Str < a.InitialStr * BreakPoint) Break(a, Armies.FirstOrDefault(b => b.Id == a.Foe && !b.Dead));
                continue;
            }

            if (a.State == ArmyState.Defend)
            {
                if (AtPathEnd(a) && (CityById(a.Target) is not { } held || held.Nation != a.Nation)) OrderAttack(a); // the city fell: try to retake it
                continue;
            }

            var target = CityById(a.Target);
            if (target == null || !AtWar(a.Nation, target.Nation))
            {
                if (!OrderAttack(a)) { SendHome(a, ArmyState.Return); continue; }
                target = CityById(a.Target)!;
            }
            if (!AtPathEnd(a)) a.State = ArmyState.March;
            else { a.State = ArmyState.Siege; SiegeMonth(a, target); }
        }

        foreach (var a in Armies)
        {
            if (!a.Dead || a.General < 0) continue;
            var g = People[a.General];
            if (g.Died == 0) { g.Died = Year; g.Fate = "은퇴"; }
        }
        Armies.RemoveAll(a => a.Dead);

        // Garrisons come off the walls when the besiegers leave, and are recruited back up to strength.
        foreach (var c in Cities)
        {
            if (Tick - c.SiegeTick <= 1) continue;
            if (garrisons.ContainsKey(c.Id)) StandDownWalls(c);
            double cap = GarrisonCap(c);
            c.Garrison = c.Garrison < 0 ? cap : c.Garrison + (cap - c.Garrison) * 0.04;
        }
    }

    /// <summary>How many soldiers a city keeps on its walls: grows with its people, era and martial skill; capitals keep more.</summary>
    public double GarrisonCap(City c)
    {
        var n = Nations[c.Nation];
        return Math.Max(1, c.Pop * 0.13 * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (n.Capital == c.Id ? 1.4 : 1)
            * (c.Has(StructureKind.Tower) ? 1.15 : 1) * (c.Has(StructureKind.Barracks) ? 1.2 : 1) * (1 + Tech(n, "garrison")));
    }

    /// <summary>How much harder a defender on the walls is to kill: walls, high ground (stonekin fortresses most of all) and home terrain.</summary>
    double WallBonus(City c, int attacker)
    {
        var defender = Nations[c.Nation];
        var t = (Terrain)Terr[Idx(c.X, c.Y)];
        double fort = t is Terrain.Hills or Terrain.Mountain ? (RaceOf(defender).Key == "stonekin" ? 1.7 : 1.15) : 1;
        return 1.05 * fort * RaceOf(defender).TerrainMod[(int)t] * (RaceOf(Nations[attacker]).Key == "tusk" ? 1.2 : 1)
            * (c.Has(StructureKind.Walls) ? 1.4 : 1) * (c.Has(StructureKind.Tower) ? 1.1 : 1) * (1 + Tech(defender, "walls"));
    }

    /// <summary>
    /// A month camped before a city: the garrison mans the walls and the soldiers fight it out round by round.
    /// The city falls when its last defender does (see <see cref="BuryTheDead"/>); a besieger worn down too far gives up.
    /// </summary>
    void SiegeMonth(Army a, City target)
    {
        ManWalls(target);
        target.SiegeTick = Tick;
        target.Pop *= 0.995;
        Cues.Add(new VisualCue(CueKind.Siege, target.X, target.Y, target.Id, NationA: a.Nation, NationB: target.Nation, Size: a.Str));
        if (a.Str < a.InitialStr * 0.35) SendHome(a, ArmyState.Retreat);
    }

    /// <summary>A beaten army falls back home if it still has men, or is wiped out if it was already running or too small.</summary>
    void Break(Army loser, Army? winner)
    {
        var beaten = Nations[loser.Nation];
        if (loser.State == ArmyState.Retreat || loser.Str < 8) loser.Dead = true;
        else SendHome(loser, ArmyState.Retreat);
        if (loser.General >= 0 && loser.Dead)
        {
            var g = People[loser.General];
            g.Died = Year;
            g.Fate = Rng.Chance(0.6) ? "전사" : "패주";
            if (g.Famous) Emit(EventType.GeneralFell, 2, beaten, person: g.Name, flag: g.Fate == "전사");
        }
        if (winner == null) return;

        var w = WarBetween(loser.Nation, winner.Nation);
        var victor = Nations[winner.Nation];
        AddScore(RootWar(winner.Nation, loser.Nation), winner.Nation, 8);
        Cues.Add(new VisualCue(CueKind.Battle, loser.X, loser.Y, NationA: winner.Nation, NationB: loser.Nation, Size: loser.InitialStr, Fx: loser.Fx, Fy: loser.Fy));
        if (RaceOf(victor).Key == "tusk") victor.Glory += 0.5;
        if (winner.General >= 0) { People[winner.General].Deeds++; CheckFame(People[winner.General]); }
        if (winner.InitialStr > 150 && loser.InitialStr > 150 && Rng.Chance(0.6))
        {
            var near = NearestCity(winner.X, winner.Y);
            Emit(EventType.GreatBattle, 1, victor, beaten, city: near?.Name ?? "", war: w?.Name ?? "");
        }
    }

    /// <summary>Burns a city to the ground: it leaves ruins, its people scatter to the conqueror's other towns, its land stays taken.</summary>
    void Raze(City c, Nation conqueror, Nation old)
    {
        Ruins.Add(new Ruin(c.X, c.Y, c.Name, old.Race, Year, NameOf(conqueror)));
        Emit(EventType.CityRazed, 2, conqueror, old, city: c.Name);
        Cues.Add(new VisualCue(CueKind.Razed, c.X, c.Y, c.Id, NationA: conqueror.Id, NationB: old.Id));
        if (CityById(conqueror.Capital) is { } home) home.Pop += c.Pop * 0.3;
        foreach (var st in c.Structures) structureTiles.Remove(Idx(st.X, st.Y));
        garrisons.Remove(c.Id);
        ClearTown(c);
        Cities.Remove(c);
        cityById.Remove(c.Id);
        CityAt[Idx(c.X, c.Y)] = -1;
        foreach (var w in wars) w.Goals.Remove(c.Id);
        TerritoryDirty = true;
        ComputeStats();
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
            w.Dead += Options.Agents ? Sack(c) : c.Pop * 50 * 0.02; // townsfolk lost in the sack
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
        SackStructures(c);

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
        Cues.Add(new VisualCue(CueKind.Sacked, c.X, c.Y, c.Id, NationA: conqueror.Id, NationB: old.Id));
        // A horde on the move takes what it can carry and burns the rest of a small town.
        if (w != null && c.Pop < 120 && conqueror.Capital != c.Id && (w.Kind == WarKind.Horde ? Rng.Chance(0.5) : race.Key == "tusk" && Rng.Chance(0.15)))
            Raze(c, conqueror, old);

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
