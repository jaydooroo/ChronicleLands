using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Battles fought soldier by soldier. Every combat round each army's standard moves along its path, and each soldier
/// either keeps its place in the formation or, with an enemy within reach, picks the nearest one, closes in and strikes.
/// A soldier whose health runs out falls. Garrisons appear on the walls of a city under siege; when the last defender
/// falls, the city is taken.
/// </summary>
public sealed partial class World
{
    /// <summary>Army strength carried by one figure (about fifty men).</summary>
    const float SoldierStr = 5f;
    const int MaxArmySoldiers = 40, MaxGarrisonSoldiers = 24;
    /// <summary>Damage per blow as a share of the striker's own health: a lone duel lasts many rounds, a crowd wins fast.</summary>
    const float AtkShare = 0.012f;
    const float Reach = 0.42f, ChargeSpeed = 0.1f, FormSpeed = 0.17f, SightRange = 3.5f, ContactRange = 3.2f, Leash = 3.5f, WallLeash = 0.95f;

    /// <summary>Soldiers on the walls of each city currently under siege.</summary>
    readonly Dictionary<int, List<Soldier>> garrisons = [];
    readonly Dictionary<int, Army> armyById = [];

    /// <summary>
    /// A new army of figures standing at <paramref name="src"/>. In a world of individual people,
    /// <paramref name="conscript"/> is the share of the town's grown men and women called up, each one a soldier.
    /// </summary>
    Army NewArmy(Nation n, int enemy, City src, double str, ArmyState state, int general, double conscript = 0)
    {
        var recruits = Options.Agents && conscript > 0 ? Conscripts(src, conscript) : null;
        if (recruits != null) str = recruits.Count * PersonHp(n);
        var a = new Army
        {
            Id = nextArmyId++, Nation = n.Id, Enemy = enemy, X = src.X, Y = src.Y, PrevX = src.X, PrevY = src.Y,
            Fx = src.X + 0.5f, Fy = src.Y + 0.5f, PrevFx = src.X + 0.5f, PrevFy = src.Y + 0.5f,
            Str = str, InitialStr = str, Path = [Idx(src.X, src.Y)], Target = -1, Home = src.Id, State = state, General = general,
        };
        int count = recruits?.Count ?? Math.Clamp((int)Math.Round(str / SoldierStr), 1, MaxArmySoldiers);
        if (count == 0) return a;
        float hp = (float)(str / count), atk = hp * AtkShare * Forged(n);
        // Up to a third of the ranks are veterans of earlier wars, the most battle-hardened first.
        n.Veterans.RemoveAll(v => Year - v.Enlisted > 40); // too old to march
        var vets = recruits != null ? [] : n.Veterans.OrderByDescending(v => v.Kills).ThenBy(v => v.Id).Take(count / 3).ToList();
        foreach (var v in vets) n.Veterans.Remove(v);
        for (int k = 0; k < count; k++)
        {
            var (ox, oy) = FormationOffset(k, count);
            var v = k < vets.Count ? vets[k] : null;
            var person = recruits?[k];
            int id = v?.Id ?? nextSoldierId++;
            int kills = person?.Kills ?? v?.Kills ?? 0;
            float vhp = kills == 0 ? hp : hp * (1 + 0.1f * RankFor(kills));
            var s = new Soldier
            {
                Id = id, Nation = n.Id, Army = a.Id, Slot = k, Enlisted = v?.Enlisted ?? Year, X = a.Fx + ox, Y = a.Fy + oy,
                MaxHp = vhp, Hp = vhp, Atk = atk, Name = person?.Name ?? v?.Name ?? SoldierName(n, id), Kills = kills, Person = person,
            };
            s.PrevX = s.X;
            s.PrevY = s.Y;
            a.Soldiers.Add(s);
            Soldiers.Add(s);
            if (person != null) TakeUpArms(person, s);
        }
        return a;
    }

    public static int RankFor(int kills) => kills >= 15 ? 3 : kills >= 8 ? 2 : kills >= 3 ? 1 : 0;

    /// <summary>A soldier's name from its race's syllables and its number: stable, and it uses no randomness.</summary>
    string SoldierName(Nation n, int id)
    {
        var syl = RaceOf(n).Syllables;
        uint h = (uint)(id + 1) * 2654435761u, len = (uint)syl.Length;
        uint a = (h >> 7) % len, b = (a + 1 + (h >> 15) % Math.Max(1, len - 1)) % len;
        string name = syl[a] + syl[b];
        return (h >> 23) % 3 == 0 ? name + syl[(h >> 25) % len] : name;
    }

    /// <summary>Rising a rank: second wind, a cheer on screen, and a line in the chronicle for a legend.</summary>
    void Promote(Soldier s, Soldier victim)
    {
        s.Hp = Math.Min(s.Hp + s.MaxHp * 0.5f, s.MaxHp * (1 + 0.1f * s.Rank));
        Cues.Add(new VisualCue(CueKind.Promoted, (int)s.X, (int)s.Y, NationA: s.Nation, Size: s.Rank, Fx: s.X, Fy: s.Y));
        if (s.Rank == 3)
            Emit(EventType.LegendSoldier, 1, Nations[s.Nation], person: s.Name, count: s.Kills, war: WarBetween(s.Nation, victim.Nation)?.Name ?? "");
    }

    /// <summary>Soldiers with kills to their name join their nation's veteran pool when they come home.</summary>
    void Retire(Nation n, IEnumerable<Soldier> men)
    {
        foreach (var s in men)
            if (!s.Fell && s.Kills >= 3 && s.Person == null) n.Veterans.Add(new Veteran(s.Id, s.Name, s.Kills, s.Enlisted));
        if (n.Veterans.Count > 40)
        {
            var keep = n.Veterans.OrderByDescending(v => v.Kills).ThenBy(v => v.Id).Take(40).ToList();
            n.Veterans.Clear();
            n.Veterans.AddRange(keep);
        }
    }

    /// <summary>Soldiers strike harder with a forge in the nation and with weapon technologies.</summary>
    float Forged(Nation n) => (NationHas(n, StructureKind.Forge) ? 1.15f : 1f) * (1 + (float)Tech(n, "atk"));

    /// <summary>Rows of six behind and around the standard.</summary>
    static (float, float) FormationOffset(int slot, int count)
    {
        int rows = (count + 5) / 6;
        return ((slot % 6 - 2.5f) * 0.27f, (slot / 6 - (rows - 1) / 2f) * 0.27f);
    }

    /// <summary>Puts a city's garrison on its walls as figures, if they are not there already.</summary>
    void ManWalls(City c)
    {
        if (garrisons.ContainsKey(c.Id)) return;
        if (c.Garrison < 0) c.Garrison = GarrisonCap(c);
        var list = new List<Soldier>();
        garrisons[c.Id] = list;
        // With individual people the townsfolk themselves take to the walls.
        var defenders = Options.Agents ? Conscripts(c, WallShare(c)) : null;
        if (defenders == null && c.Garrison < 0.5) return;
        int count = defenders?.Count ?? Math.Clamp((int)Math.Round(c.Garrison / SoldierStr), 1, MaxGarrisonSoldiers);
        if (count == 0) return;
        float hp = defenders != null ? (float)PersonHp(Nations[c.Nation]) : (float)(c.Garrison / count), atk = hp * AtkShare * Forged(Nations[c.Nation]);
        for (int k = 0; k < count; k++)
        {
            var (ox, oy) = WallSpot(k, count);
            int sid = nextSoldierId++;
            var person = defenders?[k];
            var s = new Soldier
            {
                Id = sid, Name = person?.Name ?? SoldierName(Nations[c.Nation], sid), Nation = c.Nation, City = c.Id, Slot = k, Enlisted = Year,
                X = c.X + 0.5f + ox, Y = c.Y + 0.5f + oy, MaxHp = hp, Hp = hp, Atk = atk, Person = person, Kills = person?.Kills ?? 0,
            };
            s.PrevX = s.X;
            s.PrevY = s.Y;
            list.Add(s);
            Soldiers.Add(s);
            if (person != null) TakeUpArms(person, s);
        }
    }

    static (float, float) WallSpot(int slot, int count)
    {
        float ang = 0.4f + slot * MathF.Tau / count;
        return (MathF.Cos(ang) * 0.72f, MathF.Sin(ang) * 0.5f + 0.15f);
    }

    /// <summary>Takes the garrison off the walls again once the besiegers have gone; the survivors become a number.</summary>
    void StandDownWalls(City c)
    {
        if (!garrisons.Remove(c.Id, out var list)) return;
        c.Garrison = list.Where(s => !s.Dead).Sum(s => (double)s.Hp);
        Retire(Nations[c.Nation], list);
        foreach (var s in list) s.Dead = true;
        Soldiers.RemoveAll(s => s.Dead);
    }

    void SoldierRound()
    {
        armyById.Clear();
        foreach (var a in Armies) if (!a.Dead) armyById[a.Id] = a;

        // Standards advance unless their army has stopped to fight; a beaten army keeps running.
        foreach (var a in Armies)
        {
            if (a.Dead) continue;
            bool moving = a.State is ArmyState.Retreat or ArmyState.Return || (!a.InContact && a.State is ArmyState.March or ArmyState.Defend);
            MoveStandard(a, moving);
            a.InContact = false;
            a.Foe = -1;
        }

        // Fighting groups: field armies at war and the garrisons on besieged walls. Groups near an enemy group can fight.
        var groups = new List<(Army? army, City? city, List<Soldier> men, int nation, float x, float y)>();
        foreach (var a in Armies)
            if (!a.Dead && a.Soldiers.Count > 0 && a.State is not (ArmyState.Muster or ArmyState.Return))
                groups.Add((a, null, a.Soldiers, a.Nation, a.Fx, a.Fy));
        foreach (var (cid, men) in garrisons)
            if (CityById(cid) is { } c && men.Count > 0) groups.Add((null, c, men, c.Nation, c.X + 0.5f, c.Y + 0.5f));

        var enemies = new List<Soldier>[groups.Count];
        for (int i = 0; i < groups.Count; i++) enemies[i] = [];
        for (int i = 0; i < groups.Count; i++)
            for (int j = i + 1; j < groups.Count; j++)
            {
                var (gi, gj) = (groups[i], groups[j]);
                if (gi.nation == gj.nation || !AtWar(gi.nation, gj.nation)) continue;
                float dx = gi.x - gj.x, dy = gi.y - gj.y;
                if (dx * dx + dy * dy > ContactRange * ContactRange) continue;
                enemies[i].AddRange(gj.men);
                enemies[j].AddRange(gi.men);
            }

        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            bool fleeing = g.army?.State == ArmyState.Retreat;
            foreach (var s in g.men) Act(s, g.army, g.city, fleeing ? [] : enemies[i]);
        }
        // Soldiers of armies that are only marching keep step with their standard.
        foreach (var a in Armies)
            if (!a.Dead && a.State is ArmyState.Muster or ArmyState.Return)
                foreach (var s in a.Soldiers) Act(s, a, null, []);
        foreach (var a in Armies) if (!a.Dead) Spread(a.Soldiers);
        foreach (var men in garrisons.Values) Spread(men);

        BuryTheDead();
    }

    /// <summary>Comrades never stand in one another's boots: any two closer than a body's width step apart.</summary>
    static void Spread(List<Soldier> men)
    {
        const float Room = 0.24f;
        for (int i = 0; i < men.Count; i++)
            for (int j = i + 1; j < men.Count; j++)
            {
                Soldier a = men[i], b = men[j];
                float dx = b.X - a.X, dy = b.Y - a.Y, d2 = dx * dx + dy * dy;
                if (d2 >= Room * Room) continue;
                float d = MathF.Sqrt(d2);
                // Exactly on top of each other: part along a fixed direction picked from their places in the ranks.
                if (d < 1e-4f) { dx = MathF.Cos(i * 2.39996f + j); dy = MathF.Sin(i * 2.39996f + j); d = 1; }
                float push = (Room - Math.Min(d, Room)) * 0.5f;
                a.X -= dx / d * push; a.Y -= dy / d * push;
                b.X += dx / d * push; b.Y += dy / d * push;
            }
    }

    void MoveStandard(Army a, bool moving)
    {
        a.PrevFx = a.Fx;
        a.PrevFy = a.Fy;
        int last = a.Path.Length - 1;
        if (moving && a.PathIndex < last)
        {
            a.Progress += (Nations[a.Nation].Era >= 4 ? 2f : 1f) / RoundsPerMonth;
            while (a.Progress >= 1 && a.PathIndex < last) { a.Progress -= 1; a.PathIndex++; }
        }
        if (a.PathIndex >= last) a.Progress = 0;
        int i = a.Path[a.PathIndex], j = a.Path[Math.Min(last, a.PathIndex + 1)];
        a.X = i % W;
        a.Y = i / W;
        float tx = i % W + 0.5f + (j % W - i % W) * a.Progress, ty = i / W + 0.5f + (j / W - i / W) * a.Progress;
        // Ease towards the path point, so a new order never makes the standard jump.
        float dx = tx - a.Fx, dy = ty - a.Fy, d = MathF.Sqrt(dx * dx + dy * dy), max = 0.45f;
        if (d > max) { a.Fx += dx / d * max; a.Fy += dy / d * max; }
        else { a.Fx = tx; a.Fy = ty; }
    }

    /// <summary>One soldier's round: fight the nearest enemy in sight, or keep its place.</summary>
    void Act(Soldier s, Army? army, City? city, List<Soldier> foes)
    {
        s.PrevX = s.X;
        s.PrevY = s.Y;
        if (s.Target is { } t && (t.Dead || Dist2(s, t) > SightRange * SightRange)) s.Target = null;
        if (s.Target == null && foes.Count > 0)
        {
            float best = SightRange * SightRange;
            foreach (var f in foes)
            {
                if (f.Dead) continue;
                float d = Dist2(s, f);
                if (d < best) { best = d; s.Target = f; }
            }
        }

        float homeX = city != null ? city.X + 0.5f : army!.Fx, homeY = city != null ? city.Y + 0.5f : army!.Fy;
        float leash = city != null ? WallLeash : Leash;
        if (s.Target is { } foe)
        {
            if (army != null)
            {
                army.InContact = true;
                if (foe.Army >= 0) army.Foe = foe.Army;
            }
            float dx = foe.X - s.X, dy = foe.Y - s.Y, d = MathF.Sqrt(dx * dx + dy * dy);
            s.FacesLeft = dx < 0;
            if (d <= Reach) { Strike(s, foe, army); return; }
            float step = Math.Min(ChargeSpeed, d - Reach * 0.8f);
            float nx = s.X + dx / d * step, ny = s.Y + dy / d * step;
            // Never chase too far from the standard (or off the walls).
            if ((nx - homeX) * (nx - homeX) + (ny - homeY) * (ny - homeY) <= leash * leash) { s.X = nx; s.Y = ny; }
            return;
        }

        var (ox, oy) = city != null ? WallSpot(s.Slot, garrisons[city.Id].Count) : FormationOffset(s.Slot, army!.Soldiers.Count);
        float gx = homeX + ox - s.X, gy = homeY + oy - s.Y, gd = MathF.Sqrt(gx * gx + gy * gy);
        if (gd < 0.01f) return;
        float move = Math.Min(gd, FormSpeed);
        s.X += gx / gd * move;
        s.Y += gy / gd * move;
        if (gd > 0.05f) s.FacesLeft = gx < 0;
    }

    static float Dist2(Soldier a, Soldier b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    void Strike(Soldier s, Soldier foe, Army? army)
    {
        int tile = Idx(Math.Clamp((int)s.X, 0, W - 1), Math.Clamp((int)s.Y, 0, H - 1));
        float dmg = s.Atk * (1 + 0.1f * s.Rank) * (float)RaceOf(Nations[s.Nation]).TerrainMod[Terr[tile]] * (Owner[tile] == s.Nation ? 1.1f : 1f) * (0.6f + (float)Rng.NextDouble() * 0.8f);
        if (foe.City >= 0 && CityById(foe.City) is { } walls) dmg /= (float)WallBonus(walls, s.Nation);
        if (foe.Army >= 0 && armyById.TryGetValue(foe.Army, out var held) && held.State == ArmyState.Defend) dmg /= 1.25f; // dug in
        foe.Hp -= dmg;
        s.StruckRound = RoundCount;
        if (army != null) army.EngagedTick = Tick;
        if (foe.Hp <= 0 && !foe.Dead) Fell(foe, s);
    }

    /// <summary>A soldier falls: counted among the war dead, and for the war score when two field armies fight.</summary>
    void Fell(Soldier victim, Soldier killer)
    {
        victim.Dead = true;
        victim.Fell = true;
        int before = killer.Rank;
        killer.Kills++;
        if (killer.Rank > before) Promote(killer, victim);
        Cues.Add(new VisualCue(CueKind.Death, (int)victim.X, (int)victim.Y, NationA: victim.Nation, NationB: killer.Nation, Fx: victim.X, Fy: victim.Y, FacesLeft: victim.FacesLeft));
        var w = WarBetween(victim.Nation, killer.Nation);
        if (w != null) w.Dead += victim.Person != null ? 1 : victim.MaxHp * 10; // a person, or the fifty a figure stands for
        if (victim.Army >= 0 && killer.Army >= 0 && armyById.TryGetValue(victim.Army, out var va) && armyById.TryGetValue(killer.Army, out var ka))
            AddScore(RootWar(killer.Nation, victim.Nation), killer.Nation, victim.MaxHp / Math.Max(40, va.InitialStr + ka.InitialStr) * 30);
    }

    /// <summary>Removes the fallen and the strays, recounts every army and garrison, and hands over walls left with no defenders.</summary>
    void BuryTheDead()
    {
        foreach (var s in Soldiers)
        {
            if (s.Dead) continue;
            if (s.Army >= 0 && !armyById.ContainsKey(s.Army)) s.Dead = true; // disbanded or rejoined its city
            else if (s.City >= 0 && (CityById(s.City) is not { } c || c.Nation != s.Nation)) s.Dead = true; // the city changed hands
        }
        Soldiers.RemoveAll(s => s.Dead);

        foreach (var a in Armies)
        {
            if (a.Dead) continue;
            a.Soldiers.RemoveAll(s => s.Dead);
            a.Str = a.Soldiers.Sum(s => (double)s.Hp);
            if (a.Soldiers.Count == 0) WipedOut(a);
        }

        List<(City, Army)>? taken = null;
        foreach (var (cid, men) in garrisons)
        {
            var c = CityById(cid);
            men.RemoveAll(s => s.Dead);
            if (c == null) continue;
            if (men.Count > 0) { c.Garrison = men.Sum(s => (double)s.Hp); continue; }
            // The walls are empty: the besieger standing at the gates takes the city.
            var victor = Armies.FirstOrDefault(a => !a.Dead && a.State == ArmyState.Siege && a.Target == cid && AtWar(a.Nation, c.Nation));
            if (victor != null) { c.Garrison = 0; (taken ??= []).Add((c, victor)); }
        }
        // Walls that emptied without a besieger (the city changed hands by treaty or revolt) simply stand down.
        foreach (var gone in garrisons.Where(kv => CityById(kv.Key) == null || (kv.Value.Count == 0 && taken?.Any(t => t.Item1.Id == kv.Key) != true))
                     .Select(kv => kv.Key).ToList())
            garrisons.Remove(gone);
        if (taken == null) return;
        foreach (var (c, a) in taken)
        {
            if (a.Dead || !AtWar(a.Nation, c.Nation)) continue;
            garrisons.Remove(c.Id);
            Capture(c, Nations[a.Nation], a);
        }
    }

    void WipedOut(Army a)
    {
        a.Dead = true;
        if (a.General < 0) return;
        var g = People[a.General];
        if (g.Died != 0) return;
        g.Died = Year;
        g.Fate = "전사";
        if (g.Famous) Emit(EventType.GeneralFell, 2, Nations[a.Nation], person: g.Name, flag: true);
    }
}
