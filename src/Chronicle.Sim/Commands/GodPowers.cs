using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public enum GodPower { Bless, Famine, Plague, Inspire, Discord, Peace, NewTribe }

/// <summary>A player intervention, stamped with the tick it happened after. A seed plus these replays a world exactly.</summary>
public sealed record GodCommand(int Tick, GodPower Power, int X, int Y, int Race = 0);

public readonly record struct GodResult(bool Ok, string Message);

public sealed partial class World
{
    /// <summary>Applies a god power between ticks and records it for replay. Failed attempts change nothing and are not recorded.</summary>
    public GodResult Apply(GodPower power, int x, int y, int race = 0)
    {
        if (!InBounds(x, y)) return new(false, "지도 밖입니다.");
        var result = Execute(power, x, y, race);
        if (result.Ok) CommandLog.Add(new GodCommand(Tick, power, x, y, race));
        return result;
    }

    internal GodResult Execute(GodPower power, int x, int y, int race)
    {
        int i = Idx(x, y);
        var owner = Owner[i] >= 0 ? Nations[Owner[i]] : null;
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
                foreach (var c in cs) { c.FamineUntil = Year + 6; c.Pop *= 0.75; }
                Emit(EventType.GodFamine, 1, null, city: cs[0].Name);
                return new(true, "");
            }
            case GodPower.Plague:
            {
                var origin = NearestCity(x, y);
                if (origin == null || Math.Sqrt((origin.X - x) * (origin.X - x) + (origin.Y - y) * (origin.Y - y)) > 5)
                    return new(false, "도시 가까이를 클릭하세요.");
                origin.Pop *= 0.5;
                int hit = 1;
                foreach (var c in Within(origin.X, origin.Y, 14))
                    if (c != origin && Rng.Chance(0.55)) { c.Pop *= 0.6; hit++; }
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
        }
        return new(false, "알 수 없는 능력입니다.");
    }

    /// <summary>Rebuilds a world from its seed and command log, stopping at <paramref name="untilTick"/>.</summary>
    public static World Replay(GameData data, ulong seed, IReadOnlyList<GodCommand> commands, int untilTick)
    {
        var w = new World(data, seed);
        int next = 0;
        while (true)
        {
            while (next < commands.Count && commands[next].Tick == w.Tick)
            {
                var c = commands[next++];
                w.Apply(c.Power, c.X, c.Y, c.Race);
            }
            if (w.Tick >= untilTick) break;
            w.Step();
        }
        return w;
    }
}
