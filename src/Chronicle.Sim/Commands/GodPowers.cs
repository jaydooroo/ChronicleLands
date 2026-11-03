using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public enum GodPower { Bless, Famine, Plague, Inspire, Discord, Peace, NewTribe, War, Truce, Ally, BreakAlliance, RaiseLand, LowerLand, PlantForest, Summon, Hero, Smite, Revolt, Quake }

/// <summary>
/// A player intervention, stamped with the tick it happened after. A seed plus these replays a world exactly.
/// Two-nation powers (war, truce, alliance) use (X, Y) for the first nation and (X2, Y2) for the second.
/// At is <see cref="World.RoundCount"/> when it was applied (−1 in saves from before combat rounds: then Tick is used).
/// </summary>
public sealed record GodCommand(int Tick, GodPower Power, int X, int Y, int Race = 0, int X2 = -1, int Y2 = -1, long At = -1)
{
    public long Position => At >= 0 ? At : (long)Tick * World.RoundsPerMonth;
}

public readonly record struct GodResult(bool Ok, string Message);

public sealed partial class World
{
    /// <summary>Applies a god power between ticks and records it for replay. Failed attempts change nothing and are not recorded.</summary>
    public GodResult Apply(GodPower power, int x, int y, int race = 0, int x2 = -1, int y2 = -1)
    {
        if (!InBounds(x, y)) return new(false, "지도 밖입니다.");
        var result = Execute(power, x, y, race, x2, y2);
        if (result.Ok) CommandLog.Add(new GodCommand(Tick, power, x, y, race, x2, y2, RoundCount));
        return result;
    }

    /// <summary>True for powers that need a second nation picked.</summary>
    public static bool NeedsTwoNations(GodPower p) => p is GodPower.War or GodPower.Truce or GodPower.Ally;

    /// <summary>True for terrain brushes, which paint a small disc and can be dragged.</summary>
    public static bool IsBrush(GodPower p) => p is GodPower.RaiseLand or GodPower.LowerLand or GodPower.PlantForest;

    public const int BrushRadius = 2;

    static Terrain? Reshape(GodPower p, Terrain t) => p switch
    {
        GodPower.RaiseLand => t switch
        {
            Terrain.Deep => Terrain.Shallow,
            Terrain.Shallow => Terrain.Sand,
            Terrain.Sand => Terrain.Grass,
            Terrain.Grass or Terrain.Forest or Terrain.Desert or Terrain.Tundra => Terrain.Hills,
            Terrain.Hills => Terrain.Mountain,
            _ => null,
        },
        GodPower.LowerLand => t switch
        {
            Terrain.Snow => Terrain.Mountain,
            Terrain.Mountain => Terrain.Hills,
            Terrain.Hills => Terrain.Grass,
            Terrain.Grass or Terrain.Forest or Terrain.Desert or Terrain.Tundra => Terrain.Sand,
            Terrain.Sand => Terrain.Shallow,
            Terrain.Shallow => Terrain.Deep,
            _ => null,
        },
        _ => t is Terrain.Grass or Terrain.Sand or Terrain.Desert or Terrain.Tundra ? Terrain.Forest : null,
    };

    /// <summary>Reshapes a disc of tiles one step. Cities are left alone; land that sinks under water loses its owner.</summary>
    GodResult Terraform(GodPower power, int x, int y)
    {
        int changed = 0, r = BrushRadius;
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (!InBounds(X, Y) || dx * dx + dy * dy > r * r + 1) continue;
                int i = Idx(X, Y);
                if (CityAt[i] >= 0 || Reshape(power, (Terrain)Terr[i]) is not { } next) continue;
                SetTerrain(i, next);
                if (next <= Terrain.Shallow)
                {
                    Res[i] = 0;
                    if (Owner[i] >= 0) { Owner[i] = -1; TerritoryDirty = true; }
                    if (BuildingAt[i] >= 0) Destroy(Buildings[BuildingAt[i]]); // houses and fields go under the water
                }
                changed++;
            }
        return changed > 0 ? new(true, "") : new(false, "더 바꿀 수 있는 땅이 없습니다.");
    }

    internal GodResult Execute(GodPower power, int x, int y, int race, int x2, int y2)
    {
        int i = Idx(x, y);
        var owner = Owner[i] >= 0 ? Nations[Owner[i]] : null;
        Nation? second = InBounds(x2, y2) && Owner[Idx(x2, y2)] >= 0 ? Nations[Owner[Idx(x2, y2)]] : null;

        if (NeedsTwoNations(power))
        {
            if (owner == null || second == null) return new(false, "두 국가의 영토를 차례로 클릭하세요.");
            if (owner == second) return new(false, "서로 다른 두 국가를 고르세요.");
        }
        if (IsBrush(power)) return Terraform(power, x, y);
        List<City> Within(int cx, int cy, int r) => Cities.Where(c => (c.X - cx) * (c.X - cx) + (c.Y - cy) * (c.Y - cy) <= r * r).ToList();

        switch (power)
        {
            case GodPower.Bless:
            {
                var cs = Within(x, y, 7);
                if (cs.Count == 0) return new(false, "주변에 도시가 없습니다.");
                foreach (var c in cs) c.BlessUntil = Year + 25;
                Emit(EventType.GodBless, 1, null, city: cs[0].Name);
                return new(true, "");
            }
            case GodPower.Famine:
            {
                var cs = Within(x, y, 7);
                if (cs.Count == 0) return new(false, "주변에 도시가 없습니다.");
                foreach (var c in cs)
                {
                    c.FamineUntil = Year + 6;
                    if (Options.Agents) c.Food *= 0.3; // the larder rots; the fields wither until the famine ends
                    else c.Pop *= 0.75;
                }
                Emit(EventType.GodFamine, 1, null, city: cs[0].Name);
                return new(true, "");
            }
            case GodPower.Plague:
            {
                var origin = NearestCity(x, y);
                if (origin == null || Math.Sqrt((origin.X - x) * (origin.X - x) + (origin.Y - y) * (origin.Y - y)) > 5)
                    return new(false, "도시 가까이를 클릭하세요.");
                int hit = 1;
                if (Options.Agents)
                {
                    // The sickness itself is let loose; it spreads and kills as any plague does.
                    Infect(origin, 0.3);
                    foreach (var c in Within(origin.X, origin.Y, 14))
                        if (c != origin && Rng.Chance(0.55)) { Infect(c, 0.1); hit++; }
                }
                else
                {
                    origin.Pop *= 0.5;
                    foreach (var c in Within(origin.X, origin.Y, 14))
                        if (c != origin && Rng.Chance(0.55)) { c.Pop *= 0.6; hit++; }
                }
                Emit(EventType.GodPlague, 1, Nations[origin.Nation], city: origin.Name, count: hit);
                return new(true, "");
            }
            case GodPower.Inspire:
            {
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                if (owner.Era < Data.MaxEra) owner.Rp += Data.Eras[owner.Era + 1].Cost * 0.35;
                owner.InspiredUntil = Year + 20;
                string sage = GenName(owner.Race, 2);
                People[AddPerson(sage, "현자", owner.Id)].Deeds = 1;
                Emit(EventType.GodSage, 1, owner, person: sage);
                return new(true, "");
            }
            case GodPower.Discord:
            {
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                foreach (int m in owner.Neighbors) SetRelation(owner, Nations[m], GetRelation(owner, Nations[m]) - 60);
                Emit(EventType.GodDiscord, 1, owner);
                return new(true, "");
            }
            case GodPower.Peace:
            {
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                int ended = 0;
                // Calm any build-up of troops by this nation or against it.
                foreach (var m in Nations.Where(m => m.MobilizeTarget >= 0 && (m.Id == owner.Id || m.MobilizeTarget == owner.Id)).ToList())
                {
                    m.MobilizeTarget = -1;
                    foreach (var a in Armies) if (a.Nation == m.Id && a.State == ArmyState.Muster) SendHome(a, ArmyState.Return);
                    ended++;
                }
                foreach (var w in wars.ToList())
                {
                    if (w.A != owner.Id && w.B != owner.Id) continue;
                    MakePeace(Nations[w.A], Nations[w.B], true);
                    ended++;
                }
                foreach (int m in owner.Neighbors) SetRelation(owner, Nations[m], GetRelation(owner, Nations[m]) + 40);
                Emit(EventType.GodPeace, 1, owner, count: ended);
                return new(true, "");
            }
            case GodPower.NewTribe:
            {
                if (race < 0 || race >= Data.Races.Length) return new(false, "알 수 없는 종족입니다.");
                if (Terr[i] <= (byte)Terrain.Shallow) return new(false, "땅을 클릭하세요.");
                if (Owner[i] != -1) return new(false, "이미 주인이 있는 땅입니다.");
                if (CityNear(x, y, 4)) return new(false, "다른 도시와 너무 가깝습니다.");
                var n = MakeNation(race, x, y);
                ComputeStats();
                Emit(EventType.GodNewTribe, 1, n, text: Data.Terrain[Terr[i]].Name, text2: Data.Races[race].Name);
                return new(true, "");
            }
            case GodPower.War:
            {
                var (a, b) = (owner!, second!);
                if (AtWar(a.Id, b.Id)) return new(false, "두 나라는 이미 전쟁 중입니다.");
                if (Allied(a.Id, b.Id)) LeaveAlliance(a, "신의 뜻");
                truceUntil.Remove(Key(a.Id, b.Id));
                SetRelation(a, b, Math.Min(GetRelation(a, b), -60));
                DeclareWar(a, b, WarKind.Divine);
                return new(true, "");
            }
            case GodPower.Truce:
            {
                var (a, b) = (owner!, second!);
                var w = WarBetween(a.Id, b.Id);
                if (w == null) return new(false, "두 나라는 전쟁 중이 아닙니다.");
                // Stopping an ally's side war stops only that front; stopping the main war stops everyone who joined it.
                MakePeace(a, b, true);
                return new(true, "");
            }
            case GodPower.Ally:
            {
                var (a, b) = (owner!, second!);
                if (Allied(a.Id, b.Id)) return new(false, "이미 같은 동맹입니다.");
                if (AtWar(a.Id, b.Id)) return new(false, "전쟁 중인 나라끼리는 먼저 휴전시키세요.");
                var target = AllianceOf(b) ?? AllianceOf(a);
                var joiner = target == null ? null : target == AllianceOf(b) ? a : b;
                if (target != null && !CanJoin(joiner!, target)) return new(false, "그 동맹에 전쟁 중인 상대가 있습니다.");
                SetRelation(a, b, Math.Max(GetRelation(a, b), 0) + 30);
                if (target == null) FoundAlliance(a, b, true);
                else if (target == AllianceOf(b)) JoinAlliance(a, target, true);
                else JoinAlliance(b, target, true);
                return new(true, "");
            }
            case GodPower.Summon:
            {
                // A nation at war gets a fresh army at the city clicked; at peace, that city's walls are fully manned.
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                var c = Cities.Where(c => c.Nation == owner.Id).OrderBy(c => (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y)).FirstOrDefault();
                if (c == null) return new(false, "이 나라에는 도시가 없습니다.");
                var war = wars.FirstOrDefault(w => w.A == owner.Id || w.B == owner.Id);
                if (war == null)
                {
                    c.Garrison = Math.Max(c.Garrison, GarrisonCap(c) * 1.5);
                    Emit(EventType.GodArmy, 1, owner, city: c.Name);
                    return new(true, "");
                }
                int enemy = war.A == owner.Id ? war.B : war.A;
                double str = Math.Max(40, c.Pop * 0.3) * Data.Eras[owner.Era].Mil * (1 + Tech(owner, "hp"));
                var army = NewArmy(owner, enemy, c, str, ArmyState.March, -1);
                if (!(owner.Id == war.A ? OrderAttack(army) : OrderDefend(army)))
                {
                    foreach (var s in army.Soldiers) s.Dead = true;
                    Soldiers.RemoveAll(s => s.Dead);
                    return new(false, "이 도시에서는 적에게 갈 길이 없습니다.");
                }
                Armies.Add(army);
                Emit(EventType.GodArmy, 1, owner, city: c.Name, war: war.Name, flag: true);
                return new(true, "");
            }
            case GodPower.Hero:
            {
                // A famed general takes command of the nearest army without one, and every soldier in it fights on harder.
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                var army = Armies.Where(a => !a.Dead && a.Nation == owner.Id && a.General < 0)
                    .OrderBy(a => (a.X - x) * (a.X - x) + (a.Y - y) * (a.Y - y)).FirstOrDefault();
                if (army == null) return new(false, "장군이 없는 이 나라의 군대가 필요합니다. 전쟁 중일 때 써 보세요.");
                string name = GenName(owner.Race, 2);
                int hero = AddPerson(name, "영웅", owner.Id);
                People[hero].Deeds = 6;
                People[hero].Famous = true;
                army.General = hero;
                foreach (var s in army.Soldiers) s.Hp = Math.Max(s.Hp, s.MaxHp) * 1.3f;
                army.Str = army.Soldiers.Sum(s => (double)s.Hp);
                Emit(EventType.GodHero, 2, owner, person: name);
                return new(true, "");
            }
            case GodPower.Smite:
            {
                // Lightning: every soldier near the strike falls; a city struck takes a fire.
                var struck = Soldiers.Where(s => !s.Dead && (s.X - x - 0.5f) * (s.X - x - 0.5f) + (s.Y - y - 0.5f) * (s.Y - y - 0.5f) <= 1.6f * 1.6f).ToList();
                var hit = CityAt[i] >= 0 ? CityById(CityAt[i]) : null;
                // Villagers caught in the open and the roof the bolt lands on.
                var burnt = Agents.Where(a => !a.Dead && a.Doing != Doing.War && (a.X - x - 0.5f) * (a.X - x - 0.5f) + (a.Y - y - 0.5f) * (a.Y - y - 0.5f) <= 1.2f * 1.2f).ToList();
                var roof = BuildingAt[i] >= 0 && Buildings[BuildingAt[i]].Kind != BuildingKind.Stockpile ? Buildings[BuildingAt[i]] : null;
                if (struck.Count == 0 && hit == null && burnt.Count == 0 && roof == null) return new(false, "병사나 사람, 도시 위에 번개를 내리세요.");
                foreach (var a in burnt)
                {
                    Cues.Add(new VisualCue(CueKind.Death, (int)a.X, (int)a.Y, NationA: a.Nation, Fx: a.X, Fy: a.Y));
                    Die(a);
                }
                if (roof != null) Destroy(roof);
                Cues.Add(new VisualCue(CueKind.Lightning, x, y));
                foreach (var s in struck)
                {
                    s.Hp = 0;
                    s.Dead = true;
                    s.Fell = true;
                    Cues.Add(new VisualCue(CueKind.Death, (int)s.X, (int)s.Y, NationA: s.Nation, Fx: s.X, Fy: s.Y, FacesLeft: s.FacesLeft));
                }
                if (hit != null)
                {
                    hit.Pop *= 0.92;
                    Cues.Add(new VisualCue(CueKind.Sacked, hit.X, hit.Y, hit.Id, NationA: hit.Nation, NationB: hit.Nation));
                }
                var victims = struck.GroupBy(s => s.Nation).OrderByDescending(g => g.Count()).FirstOrDefault();
                var whose = victims != null ? Nations[victims.Key] : hit != null ? Nations[hit.Nation] : owner;
                Emit(EventType.GodSmite, 1, whose, city: (hit ?? NearestCity(x, y))?.Name ?? "", count: struck.Count + burnt.Count);
                return new(true, "");
            }
            case GodPower.Revolt:
            {
                // The city clicked, and its neighbours far from the capital, rise up and declare independence.
                var c = CityAt[i] >= 0 ? CityById(CityAt[i]) : Cities.Where(c => (c.X - x) * (c.X - x) + (c.Y - y) * (c.Y - y) <= 4).FirstOrDefault();
                if (c == null) return new(false, "반란을 일으킬 도시를 클릭하세요.");
                var n = Nations[c.Nation];
                if (n.Capital == c.Id) return new(false, "수도는 반란을 일으키지 않습니다. 다른 도시를 고르세요.");
                var group = Cities.Where(o => o.Nation == n.Id && o.Id != n.Capital && (o.X - c.X) * (o.X - c.X) + (o.Y - c.Y) * (o.Y - c.Y) <= 36).ToList();
                SplitOff(n, group, "신의 선동으로 일어난 반란");
                ComputeStats();
                return new(true, "");
            }
            case GodPower.Quake:
            {
                // An earthquake topples walls and buildings and kills some townsfolk; garrisons are shaken.
                var hit = Within(x, y, 4);
                if (hit.Count == 0) return new(false, "도시 가까이를 클릭하세요.");
                Cues.Add(new VisualCue(CueKind.Quake, x, y));
                foreach (var c in hit)
                {
                    c.Structures.RemoveAll(st => st.Kind == StructureKind.Walls || Rng.Chance(0.35));
                    if (Options.Agents)
                    {
                        // Houses come down on the people inside them.
                        foreach (int id in c.Buildings.ToList())
                            if (Buildings[id] is { Kind: BuildingKind.House, Gone: false } house && Rng.Chance(0.3)) Destroy(house);
                        foreach (var a in Agents)
                            if (!a.Dead && a.City == c.Id && a.Doing != Doing.War && Rng.Chance(0.12)) Die(a);
                    }
                    else c.Pop *= 0.88;
                    c.Garrison = Math.Max(0, c.Garrison * 0.5);
                    if (garrisons.TryGetValue(c.Id, out var men)) foreach (var s in men) s.Hp *= 0.5f;
                }
                structureTiles.Clear();
                foreach (var c in Cities) foreach (var st in c.Structures) if (st.Kind != StructureKind.Walls) structureTiles.Add(Idx(st.X, st.Y));
                Emit(EventType.GodQuake, 2, Nations[hit[0].Nation], city: hit[0].Name, count: hit.Count);
                return new(true, "");
            }
            case GodPower.BreakAlliance:
            {
                if (owner == null) return new(false, "국가의 영토를 클릭하세요.");
                var al = AllianceOf(owner);
                if (al == null) return new(false, "동맹에 속하지 않은 나라입니다.");
                foreach (var ally in AlliesOf(owner).ToList()) SetRelation(owner, ally, GetRelation(owner, ally) - 30);
                LeaveAlliance(owner, "신의 뜻");
                return new(true, "");
            }
        }
        return new(false, "알 수 없는 능력입니다.");
    }

    /// <summary>
    /// Rebuilds a world from its seed and command log, stopping after <paramref name="untilRounds"/> combat rounds
    /// (or, if that is −1, at the end of month <paramref name="untilTick"/>).
    /// </summary>
    public static World Replay(GameData data, ulong seed, IReadOnlyList<GodCommand> commands, int untilTick, long untilRounds = -1, WorldOptions? options = null)
    {
        var w = new World(data, seed, options);
        long until = untilRounds >= 0 ? untilRounds : (long)untilTick * RoundsPerMonth;
        int next = 0;
        while (true)
        {
            while (next < commands.Count && commands[next].Position == w.RoundCount)
            {
                var c = commands[next++];
                w.Apply(c.Power, c.X, c.Y, c.Race, c.X2, c.Y2);
            }
            if (w.RoundCount >= until) break;
            w.StepRound();
        }
        return w;
    }
}
