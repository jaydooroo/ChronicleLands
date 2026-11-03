using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

/// <summary>
/// Towns put up great buildings as they grow, each where it is needed and paid for in timber from the stockpile:
/// walls and watchtowers on a threatened border, barracks and forges for the army, libraries for learning, markets
/// for trade and mines on ore.
/// Each has a plain effect on the simulation, listed in <see cref="StructureInfo"/>.
/// </summary>
public sealed partial class World
{
    /// <summary>Korean name and what it does, for the map and tooltips.</summary>
    public static (string Name, string Effect) StructureInfo(StructureKind k) => k switch
    {
        StructureKind.Walls => ("성벽", "수비병이 훨씬 잘 버팀"),
        StructureKind.Tower => ("망루", "수비대 +15%, 성벽 방어 +10%"),
        StructureKind.Barracks => ("병영", "수비대 +20%, 이곳에서 꾸린 군대 +20%"),
        StructureKind.Forge => ("대장간", "나라 전체 병사의 공격력 +15%"),
        StructureKind.Library => ("서고", "이 도시의 연구 +30%"),
        StructureKind.Market => ("시장", "이 도시가 먹여 살릴 수 있는 인구 +12%"),
        StructureKind.Mine => ("광산", "이 도시의 연구 +10%"),
        StructureKind.Port => ("항구", "인구 한도 +8%, 나라의 군대가 배로 바다를 건너고 바다 건너 식민지를 세움"),
        _ => ("", ""),
    };

    /// <summary>Tiles taken by a building, so they are not built on twice.</summary>
    readonly HashSet<int> structureTiles = [];

    /// <summary>Timber a great building takes out of the stockpile.</summary>
    const double StructureWood = 12;

    void Construct()
    {
        foreach (var c in Cities)
        {
            var n = Nations[c.Nation];
            bool capital = n.Capital == c.Id;
            int slots = Math.Min(5, 1 + (int)(c.Pop / 45) + (capital ? 1 : 0));
            if (c.Structures.Count >= slots || c.Pop < 20 || c.Wood < StructureWood || !Rng.Chance(0.12)) continue;
            if (Want(c, n) is not { } kind || Site(c, n, kind) is not { } tile) continue;
            c.Structures.Add(new Structure(kind, tile % W, tile / W, Year));
            if (kind != StructureKind.Walls) structureTiles.Add(tile);
            c.Wood -= StructureWood;
        }
    }

    /// <summary>What this city needs most: defences first on a hostile border, then the army, then the economy.</summary>
    StructureKind? Want(City c, Nation n)
    {
        int foe = ForeignNear(c, 4);
        bool border = foe >= 0;
        bool threatened = border && (AtWar(n.Id, foe) || GetRelation(n, Nations[foe]) < -20 || Nations[foe].MobilizeTarget == n.Id);
        bool capital = n.Capital == c.Id;
        // Watchtowers need no learning; everything else waits for the technology that allows it.
        bool Can(StructureKind k) => !c.Has(k) && n.Unlocked.Contains(k);
        if ((threatened || capital) && Can(StructureKind.Walls)) return StructureKind.Walls;
        if (border && !c.Has(StructureKind.Tower)) return StructureKind.Tower;
        if (Can(StructureKind.Port) && ShoreNear(c) >= 0) return StructureKind.Port;
        if (capital && Can(StructureKind.Barracks)) return StructureKind.Barracks;
        if (Can(StructureKind.Mine) && OreNear(c, n) >= 0) return StructureKind.Mine;
        if (Can(StructureKind.Forge) && (capital || c.Pop >= 80)) return StructureKind.Forge;
        if (c.Pop >= 60 && Can(StructureKind.Market)) return StructureKind.Market;
        if (Can(StructureKind.Library) && (capital || c.Pop >= 100)) return StructureKind.Library;
        if (border && c.Pop >= 80 && Can(StructureKind.Barracks)) return StructureKind.Barracks;
        if (border && Can(StructureKind.Walls)) return StructureKind.Walls;
        return null;
    }

    /// <summary>The nation owning a tile within <paramref name="r"/> of the city that is not the city's own, or −1.</summary>
    int ForeignNear(City c, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                int x = c.X + dx, y = c.Y + dy;
                if (!InBounds(x, y)) continue;
                int o = Owner[Idx(x, y)];
                if (o >= 0 && o != c.Nation) return o;
            }
        return -1;
    }

    /// <summary>A free land tile of the city's own, right on the water within two tiles of it, or −1.</summary>
    int ShoreNear(City c)
    {
        var n = Nations[c.Nation];
        foreach (var (dx, dy) in NearRing)
        {
            int x = c.X + dx, y = c.Y + dy;
            if (x < 1 || y < 1 || x >= W - 1 || y >= H - 1) continue;
            int i = Idx(x, y);
            if (!FreeLand(i, n)) continue;
            foreach (int j in new[] { i - 1, i + 1, i - W, i + W }) if (Terr[j] <= (int)Terrain.Shallow) return i;
        }
        return -1;
    }

    /// <summary>The era a nation's armies move as, for paths over water: without a port they cannot put to sea.</summary>
    int SailEra(Nation n) => NationHas(n, StructureKind.Port) ? n.Era : Math.Min(n.Era, 2);

    int OreNear(City c, Nation n)
    {
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int x = c.X + dx, y = c.Y + dy;
                if (!InBounds(x, y)) continue;
                int i = Idx(x, y);
                if (Res[i] > 0 && Owner[i] == n.Id && CityAt[i] < 0 && !structureTiles.Contains(i)) return i;
            }
        return -1;
    }

    bool FreeLand(int i, Nation n) =>
        Owner[i] == n.Id && CityAt[i] < 0 && !structureTiles.Contains(i) && Terr[i] >= (int)Terrain.Sand && Terr[i] < (int)Terrain.Mountain;

    /// <summary>Where it goes: walls on the city, a watchtower on the frontier, a mine on the ore, the rest beside the city.</summary>
    int? Site(City c, Nation n, StructureKind kind)
    {
        if (kind == StructureKind.Walls) return Idx(c.X, c.Y);
        if (kind == StructureKind.Mine) return OreNear(c, n) is var ore and >= 0 ? ore : null;
        if (kind == StructureKind.Port) return ShoreNear(c) is var shore and >= 0 ? shore : null;
        if (kind == StructureKind.Tower)
        {
            int? best = null;
            int bd = int.MaxValue;
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = c.X + dx, y = c.Y + dy;
                    if (x < 1 || y < 1 || x >= W - 1 || y >= H - 1) continue;
                    int i = Idx(x, y);
                    if (!FreeLand(i, n)) continue;
                    bool edge = false;
                    foreach (int j in new[] { i - 1, i + 1, i - W, i + W }) if (Owner[j] >= 0 && Owner[j] != n.Id) edge = true;
                    int d = dx * dx + dy * dy;
                    if (edge && d < bd) { bd = d; best = i; }
                }
            if (best != null) return best;
        }
        foreach (var (dx, dy) in NearRing)
        {
            int x = c.X + dx, y = c.Y + dy;
            if (InBounds(x, y) && FreeLand(Idx(x, y), n)) return Idx(x, y);
        }
        return null;
    }

    static readonly (int dx, int dy)[] NearRing = Enumerable.Range(-2, 5)
        .SelectMany(dy => Enumerable.Range(-2, 5).Select(dx => (dx, dy)))
        .Where(o => o != (0, 0)).OrderBy(o => o.dx * o.dx + o.dy * o.dy).ThenBy(o => o.dy).ThenBy(o => o.dx).ToArray();

    /// <summary>A sacked city loses its walls half the time.</summary>
    void SackStructures(City c)
    {
        if (!c.Has(StructureKind.Walls) || !Rng.Chance(0.5)) return;
        c.Structures.RemoveAll(s => s.Kind == StructureKind.Walls);
    }

    bool NationHas(Nation n, StructureKind k) => n.Cities.Any(c => c.Has(k));
}
