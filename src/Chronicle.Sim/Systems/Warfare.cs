using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed partial class World
{
    const int MaxMarch = 90;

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
            if (i != start && cid >= 0 && CityById(cid) is { } c && AtWar(n.Id, c.Nation))
            {
                var path = new List<int>();
                for (int k = i; k != start; k = bfsPrev[k]) path.Add(k);
                path.Add(start);
                path.Reverse();
                return path.ToArray();
            }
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
            if (i == goal)
            {
                var path = new List<int>();
                for (int k = i; k != start; k = bfsPrev[k]) path.Add(k);
                path.Add(start);
                path.Reverse();
                return path.ToArray();
            }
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
                int count = Armies.Count(a => a.Nation == n.Id && !a.Dead && a.State is ArmyState.March or ArmyState.Siege);
                if (count >= Math.Min(6, 1 + n.NCity / 3) + (horde ? 2 : 0)) continue;
                if (!Rng.Chance(side == w.A ? 0.9 : 0.6)) continue;

                City? src = null;
                double best = double.MaxValue;
                foreach (var c in n.Cities)
                {
                    if (c.Pop < 35) continue;
                    foreach (var e in enemy.Cities)
                    {
                        double d = Dist(c, e);
                        if (d < best) { best = d; src = c; }
                    }
                }
                if (src == null) continue;
                var path = PathToEnemy(src.X, src.Y, n);
                if (path == null || path.Length > MaxMarch) continue;

                double str = src.Pop * 0.28 * Data.Eras[n.Era].Mil * Eff(n, Stat.Martial) * (ArmsTrade(n) ? 1.15 : 1) * (horde ? 1.3 : 1);
                src.Pop *= 0.86;
                int general = Rng.Chance(0.3) ? AddPerson(GenName(n.Race, 2), "장군", n.Id) : -1;
                Armies.Add(new Army
                {
                    Id = nextArmyId++, Nation = n.Id, Enemy = enemy.Id, X = src.X, Y = src.Y, PrevX = src.X, PrevY = src.Y,
                    Str = str, Path = path, Target = CityAt[path[^1]], General = general, Home = src.Id,
                });
            }
        }
    }

    void MoveArmies()
    {
        foreach (var a in Armies)
        {
            if (a.Dead) continue;
            a.PrevX = a.X;
            a.PrevY = a.Y;

            if (a.State is ArmyState.Retreat or ArmyState.Return)
            {
                // Walking home; on arrival the soldiers rejoin the city.
                var home = CityById(a.Home);
                if (home == null || home.Nation != a.Nation) { SendHome(a, a.State); if (a.Dead) continue; home = CityById(a.Home)!; }
                if (a.PathIndex < a.Path.Length - 1) Advance(a);
                else { home.Pop += a.Str * 0.06; a.Dead = true; }
                continue;
            }

            var target = CityById(a.Target);
            if (target == null || !AtWar(a.Nation, target.Nation))
            {
                var path = PathToEnemy(a.X, a.Y, Nations[a.Nation]);
                if (path == null || path.Length > MaxMarch) { SendHome(a, ArmyState.Return); continue; }
                a.Path = path;
                a.PathIndex = 0;
                a.Target = CityAt[path[^1]];
                a.State = ArmyState.March;
                target = CityById(a.Target)!;
            }

            foreach (var b in Armies)
            {
                if (b.Dead || b == a || b.State == ArmyState.Return) continue;
                if (Math.Abs(b.X - a.X) <= 1 && Math.Abs(b.Y - a.Y) <= 1 && AtWar(a.Nation, b.Nation))
                {
                    Battle(a, b);
                    if (a.Dead || a.State == ArmyState.Retreat) break;
                }
            }
            if (a.Dead || a.State == ArmyState.Retreat) continue;

            if (a.PathIndex < a.Path.Length - 1) { a.State = ArmyState.March; Advance(a); }
            else { a.State = ArmyState.Siege; Siege(a, target); }
        }

        foreach (var a in Armies)
        {
            if (!a.Dead || a.General < 0) continue;
            var g = People[a.General];
            if (g.Died == 0) { g.Died = Year; g.Fate = "은퇴"; }
        }
        Armies.RemoveAll(a => a.Dead);
    }

    void Advance(Army a)
    {
        a.PathIndex = Math.Min(a.Path.Length - 1, a.PathIndex + (Nations[a.Nation].Era >= 4 ? 2 : 1));
        int i = a.Path[a.PathIndex];
        a.X = i % W;
        a.Y = i / W;
    }

    void Battle(Army a, Army b)
    {
        int ta = Idx(a.X, a.Y), tb = Idx(b.X, b.Y);
        double pa = a.Str * (0.6 + Rng.NextDouble() * 0.8) * (Owner[ta] == a.Nation ? 1.15 : 1) * RaceOf(Nations[a.Nation]).TerrainMod[Terr[ta]];
        double pb = b.Str * (0.6 + Rng.NextDouble() * 0.8) * (Owner[tb] == b.Nation ? 1.15 : 1) * RaceOf(Nations[b.Nation]).TerrainMod[Terr[tb]];
        bool big = a.Str > 150 && b.Str > 150;
        var (win, lose) = pa >= pb ? (a, b) : (b, a);

        var w = WarBetween(a.Nation, b.Nation);
        // The loser leaves about half its strength on the field. A beaten army that still has men falls back home;
        // one caught while already retreating, or too small to matter, is wiped out.
        double fallen = lose.Str * 0.55;
        if (w != null) w.Dead += (fallen + Math.Min(win.Str, lose.Str * 0.5)) * 10;
        win.Str = Math.Max(1, win.Str - lose.Str * 0.5);
        bool routed = lose.State != ArmyState.Retreat && lose.Str - fallen >= 10;
        if (routed)
        {
            lose.Str -= fallen;
            SendHome(lose, ArmyState.Retreat);
        }
        else lose.Dead = true;
        Cues.Add(new VisualCue(CueKind.Battle, (a.X + b.X) / 2, (a.Y + b.Y) / 2, NationA: win.Nation, NationB: lose.Nation, Size: Math.Min(a.Str, b.Str)));

        var winner = Nations[win.Nation];
        var loser = Nations[lose.Nation];
        if (RaceOf(winner).Key == "tusk") winner.Glory += 0.5;
        if (win.General >= 0) { People[win.General].Deeds++; CheckFame(People[win.General]); }
        if (lose.General >= 0 && lose.Dead)
        {
            var g = People[lose.General];
            g.Died = Year;
            g.Fate = Rng.Chance(0.6) ? "전사" : "패주";
            if (g.Famous) Emit(EventType.GeneralFell, 2, loser, person: g.Name, flag: g.Fate == "전사");
        }
        if (big && Rng.Chance(0.6))
        {
            var near = NearestCity(win.X, win.Y);
            Emit(EventType.GreatBattle, 1, winner, loser, city: near?.Name ?? "", war: w?.Name ?? "");
        }
    }

    void Siege(Army a, City target)
    {
        var defender = Nations[target.Nation];
        var t = (Terrain)Terr[Idx(target.X, target.Y)];
        double fort = t is Terrain.Hills or Terrain.Mountain ? (RaceOf(defender).Key == "stonekin" ? 2.2 : 1.3) : 1;
        double def = target.Pop * 0.32 * Data.Eras[defender.Era].Mil * Eff(defender, Stat.Martial)
                   * (defender.Capital == target.Id ? 1.4 : 1) * fort * RaceOf(defender).TerrainMod[(int)t]
                   * (RaceOf(Nations[a.Nation]).Key == "tusk" ? 1.25 : 1);
        Cues.Add(new VisualCue(CueKind.Siege, target.X, target.Y, target.Id, NationA: a.Nation, NationB: target.Nation, Size: a.Str));
        if (a.Str * (0.5 + Rng.NextDouble()) > def * (0.5 + Rng.NextDouble()))
        {
            Capture(target, Nations[a.Nation], a);
        }
        else
        {
            var w = WarBetween(a.Nation, target.Nation);
            if (w != null) w.Dead += a.Str * 1.2;
            a.Str *= 0.88;
            target.Pop *= 0.985;
            if (a.Str < 4) a.Dead = true;
        }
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
        if (w != null)
        {
            w.Captures[conqueror.Id == w.A ? 0 : 1]++;
            w.Dead += c.Pop * 0.35 * 50;
        }
        var general = a.General >= 0 ? People[a.General] : null;
        if (general != null) { general.Deeds += 2; CheckFame(general); }

        TransferTerritory(old, [c], conqueror.Id);
        c.Nation = conqueror.Id;
        c.Pop = c.Pop * 0.65 + a.Str * 0.08;
        a.Dead = true;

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
