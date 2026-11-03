using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Save;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim.Tests;

public class DeterminismTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void SameSeedProducesSameWorld()
    {
        var a = new World(Data, 42);
        var b = new World(Data, 42);
        a.AdvanceYears(200);
        b.AdvanceYears(200);
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.History.Count, b.History.Count);
    }

    [Fact]
    public void DifferentSeedsDiverge()
    {
        var a = new World(Data, 1);
        var b = new World(Data, 2);
        a.AdvanceYears(50);
        b.AdvanceYears(50);
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void ReplayOfGodCommandsMatchesLiveRun()
    {
        var live = new World(Data, 7);
        live.AdvanceYears(60);
        var city = live.Cities[0];
        Assert.True(live.Apply(GodPower.Bless, city.X, city.Y).Ok);
        live.AdvanceYears(40);
        var target = live.Cities[^1];
        Assert.True(live.Apply(GodPower.Plague, target.X, target.Y).Ok);
        Assert.True(live.Apply(GodPower.Discord, target.X, target.Y).Ok);
        live.AdvanceYears(80);

        var replayed = World.Replay(Data, 7, live.CommandLog, live.Tick);
        Assert.Equal(live.StateHash(), replayed.StateHash());
    }

    [Fact]
    public void SaveRoundTripsThroughJson()
    {
        var w = new World(Data, 99);
        w.AdvanceYears(30);
        Assert.True(w.Apply(GodPower.Inspire, w.Cities[0].X, w.Cities[0].Y).Ok);
        w.AdvanceYears(30);

        var json = SaveGame.From(w).ToJson();
        var loaded = SaveGame.FromJson(json).Load(Data);
        Assert.Equal(w.StateHash(), loaded.StateHash());
        Assert.Equal(w.Year, loaded.Year);
    }

    [Fact]
    public void FailedGodPowerIsNotRecorded()
    {
        var w = new World(Data, 5);
        // Deep water in the map corner: no land, no owner, no cities.
        var result = w.Apply(GodPower.NewTribe, 0, 0);
        Assert.False(result.Ok);
        Assert.Empty(w.CommandLog);
    }
}

public class InvariantTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Theory]
    [InlineData(11UL)]
    [InlineData(2026UL)]
    public void WorldStaysConsistentOverCenturies(ulong seed)
    {
        var w = new World(Data, seed);
        for (int century = 0; century < 4; century++)
        {
            w.AdvanceYears(100);
            foreach (var c in w.Cities)
            {
                int i = World.Idx(c.X, c.Y);
                Assert.Equal(c.Id, w.CityAt[i]);
                Assert.Equal(c.Nation, w.Owner[i]);
                Assert.True(w.Nations[c.Nation].Alive, $"City {c.Name} belongs to a fallen nation");
                Assert.True(c.Stockpile >= 0, $"City {c.Name} has no stockpile");
                Assert.Equal(c.Id, w.Buildings[c.Stockpile].City);
            }
            foreach (var n in w.Nations.Where(n => n.Alive))
            {
                Assert.Contains(n.Capital, n.Cities.Select(c => c.Id));
                Assert.InRange(n.Era, 0, Data.MaxEra);
            }
            foreach (var war in w.Wars)
            {
                Assert.True(w.Nations[war.A].Alive && w.Nations[war.B].Alive, $"{war.Name} involves a fallen nation");
            }
            foreach (var a in w.Armies.Where(a => !a.Dead))
            {
                Assert.True(w.Nations[a.Nation].Alive, $"Army {a.Id} belongs to a fallen nation");
                if (a.State is ArmyState.March or ArmyState.Siege or ArmyState.Defend)
                    Assert.True(w.AtWar(a.Nation, a.Enemy), $"Army {a.Id} fights in a war that has ended");
                else if (a.State == ArmyState.Muster)
                    Assert.True(w.Nations[a.Nation].MobilizeTarget == a.Enemy || w.AtWar(a.Nation, a.Enemy), $"Army {a.Id} musters with no war coming");
                else
                    Assert.True(w.CityById(a.Home)?.Nation == a.Nation, $"Army {a.Id} is heading to a home it does not hold");
            }
            for (int i = 0; i < World.N; i++)
            {
                int o = w.Owner[i];
                if (o >= 0) Assert.True(w.Nations[o].Alive, "Fallen nation still owns land");
            }
        }
    }

    [Fact]
    public void LongRunReachesLateErasAndWritesHistory()
    {
        var w = new World(Data, 2024);
        w.AdvanceYears(500);
        var alive = w.Nations.Where(n => n.Alive).ToList();
        Assert.NotEmpty(alive);
        Assert.Contains(alive, n => n.Era >= 5);
        Assert.NotEmpty(w.WarRecords);
        Assert.NotEmpty(w.Chapters());
        Assert.Contains(w.History, e => e.Type == EventType.EraFirst);
        foreach (var e in w.History) Assert.False(string.IsNullOrWhiteSpace(EventText.Format(e)));
    }
}

public class ArmyTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void BeatenArmiesFallBackAndPeaceSendsArmiesHome()
    {
        int retreats = 0, returns = 0;
        foreach (ulong seed in new ulong[] { 1, 2 })
        {
            var w = new World(Data, seed);
            for (int t = 0; t < 400 * 12; t++)
            {
                w.Step();
                foreach (var a in w.Armies.Where(a => !a.Dead))
                {
                    if (a.State == ArmyState.Retreat) retreats++;
                    if (a.State == ArmyState.Return) returns++;
                }
            }
        }
        Assert.True(retreats > 0, "No beaten army ever fell back");
        Assert.True(returns > 0, "No army ever marched home after a war");
    }

    [Fact]
    public void WarsAreFewerHaveGoalsAndEndInTreaties()
    {
        var w = new World(Data, 2);
        int withGoals = 0, declared = 0, mobilized = 0;
        w.EventRaised += e =>
        {
            if (e.Type == EventType.WarDeclared) { declared++; if (e.City.Length > 0) withGoals++; }
            if (e.Type == EventType.Mobilized) mobilized++;
        };
        w.AdvanceYears(500);
        Assert.InRange(declared, 5, 90);
        Assert.Equal(declared, withGoals);
        Assert.True(mobilized > 0, "No nation ever massed troops before a war");
        var treaties = w.WarRecords.Where(r => r.How.Contains("조약")).ToList();
        Assert.NotEmpty(treaties);
        Assert.Contains(treaties, r => r.How.Contains("할양") || r.How.Contains("조공"));
        Assert.Contains(treaties, r => r.How.Contains("배상") || r.How.Contains("반환") || r.How.Contains("독립"));
        // Late eras field far larger armies (era strength and army technologies), so modern wars are bloodier.
        Assert.True(treaties.Average(r => r.Dead) < 150_000, "Wars kill implausibly many");
    }

    [Fact]
    public void GodTruceEndsAWarAsItStands()
    {
        var w = new World(Data, 31);
        w.AdvanceYears(150);
        var a = w.Nations.First(n => n.Alive && n.Cities.Count > 0);
        var b = w.Nations.First(n => n.Alive && n.Id != a.Id && n.Cities.Count > 0 && !w.Allied(a.Id, n.Id) && !w.AtWar(a.Id, n.Id));
        Assert.True(w.Apply(GodPower.War, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);
        var war = w.WarBetween(a.Id, b.Id)!;
        Assert.NotEmpty(war.Goals);
        w.AdvanceYears(1);
        if (!w.AtWar(a.Id, b.Id)) return; // already decided by a treaty
        Assert.True(w.Apply(GodPower.Truce, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);
        Assert.Contains(w.WarRecords, r => r.Name == war.Name && r.How.Contains("신의 중재"));
        Assert.True(w.InTruce(a.Id, b.Id));
    }
}

public class AllianceTests
{
    static readonly GameData Data = GameData.LoadDefault();

    static void AssertAlliancesConsistent(World w)
    {
        foreach (var al in w.Alliances.Where(a => a.Active))
        {
            Assert.True(al.Members.Count >= 2, $"{al.Name} is active with {al.Members.Count} member(s)");
            foreach (int m in al.Members)
            {
                Assert.True(w.Nations[m].Alive, $"{al.Name} keeps a fallen member");
                Assert.Equal(al.Id, w.Nations[m].AllianceId);
            }
        }
        foreach (var n in w.Nations.Where(n => n.AllianceId >= 0))
            Assert.Contains(n.Id, w.Alliances[n.AllianceId].Members);
        foreach (var war in w.Wars)
            Assert.False(w.Allied(war.A, war.B), $"{war.Name} is fought between allies");
    }

    [Theory]
    [InlineData(2024UL)]
    [InlineData(7UL)]
    public void AlliancesStayConsistentAndNeverFightEachOther(ulong seed)
    {
        var w = new World(Data, seed);
        for (int i = 0; i < 5; i++)
        {
            w.AdvanceYears(100);
            AssertAlliancesConsistent(w);
        }
    }

    [Fact]
    public void AlliancesFormOnTheirOwn()
    {
        int formed = 0;
        foreach (ulong seed in new ulong[] { 1, 2, 3 })
        {
            var w = new World(Data, seed);
            w.AdvanceYears(400);
            formed += w.Alliances.Count;
        }
        Assert.True(formed > 0, "No alliance formed in three 400-year worlds");
    }

    [Fact]
    public void GodCanStartAndStopWarsAndMakeAndBreakAlliances()
    {
        var w = new World(Data, 31);
        w.AdvanceYears(150);
        var a = w.Nations.First(n => n.Alive && n.Cities.Count > 0);
        var b = w.Nations.First(n => n.Alive && n.Id != a.Id && n.Cities.Count > 0 && !w.Allied(a.Id, n.Id));
        if (w.AtWar(a.Id, b.Id)) Assert.True(w.Apply(GodPower.Truce, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);

        Assert.True(w.Apply(GodPower.War, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);
        Assert.True(w.AtWar(a.Id, b.Id));
        Assert.False(w.Apply(GodPower.Ally, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);
        w.AdvanceYears(3);
        if (w.AtWar(a.Id, b.Id)) Assert.True(w.Apply(GodPower.Truce, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y).Ok);
        Assert.False(w.AtWar(a.Id, b.Id));

        if (a.Alive && b.Alive && a.Cities.Count > 0 && b.Cities.Count > 0)
        {
            var ally = w.Apply(GodPower.Ally, a.Cities[0].X, a.Cities[0].Y, 0, b.Cities[0].X, b.Cities[0].Y);
            if (ally.Ok)
            {
                Assert.True(w.Allied(a.Id, b.Id));
                Assert.True(w.Apply(GodPower.BreakAlliance, a.Cities[0].X, a.Cities[0].Y).Ok);
                Assert.False(w.Allied(a.Id, b.Id));
            }
        }
        AssertAlliancesConsistent(w);
        w.AdvanceYears(50);
        AssertAlliancesConsistent(w);

        var replayed = World.Replay(Data, 31, w.CommandLog, w.Tick);
        Assert.Equal(w.StateHash(), replayed.StateHash());
    }

    [Fact]
    public void TerrainBrushesReshapeLandAndReplayExactly()
    {
        var w = new World(Data, 12);
        w.AdvanceYears(40);
        int sea = Enumerable.Range(0, World.N).First(i => w.Terr[i] == (byte)Terrain.Deep && i % World.W > 5 && i / World.W > 5);
        int sx = sea % World.W, sy = sea / World.W;
        Assert.True(w.Apply(GodPower.RaiseLand, sx, sy).Ok);
        Assert.Equal((byte)Terrain.Shallow, w.Terr[sea]);
        Assert.True(w.Apply(GodPower.RaiseLand, sx, sy).Ok);
        Assert.Equal((byte)Terrain.Sand, w.Terr[sea]);

        var city = w.Cities[0];
        Assert.True(w.Apply(GodPower.LowerLand, city.X + 1, city.Y).Ok);
        Assert.Equal(city.Id, w.CityAt[World.Idx(city.X, city.Y)]);
        for (int i = 0; i < World.N; i++)
            if (w.Terr[i] <= (byte)Terrain.Shallow) Assert.Equal(-1, w.Owner[i]);

        w.AdvanceYears(60);
        var replayed = World.Replay(Data, 12, w.CommandLog, w.Tick);
        Assert.Equal(w.StateHash(), replayed.StateHash());
    }

    [Fact]
    public void TwoNationPowersNeedTwoDifferentNations()
    {
        var w = new World(Data, 3);
        var c = w.Cities[0];
        Assert.False(w.Apply(GodPower.War, c.X, c.Y, 0, c.X, c.Y).Ok);
        Assert.False(w.Apply(GodPower.War, c.X, c.Y).Ok);
        Assert.Empty(w.CommandLog);
    }
}

public class SoldierTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void SoldiersFallOneByOneAndCitiesFallWhenTheirWallsAreEmpty()
    {
        var w = new World(Data, 3);
        int deaths = 0, captures = 0;
        w.EventRaised += e => { if (e.Type == EventType.CityCaptured) captures++; };
        for (int m = 0; m < 300 * 12; m++)
        {
            w.Step();
            deaths += w.Cues.Count(c => c.Kind == CueKind.Death);
            w.Cues.Clear();
            foreach (var a in w.Armies.Where(a => !a.Dead))
            {
                Assert.All(a.Soldiers, s => Assert.True(s.Hp > 0 && !s.Dead, $"Army {a.Id} still carries a fallen soldier"));
                Assert.Equal(a.Soldiers.Sum(s => (double)s.Hp), a.Str, 3);
            }
            Assert.All(w.Soldiers, s => Assert.True(s.Army >= 0 ? w.Armies.Any(a => a.Id == s.Army) : w.CityById(s.City)?.Nation == s.Nation,
                $"Soldier {s.Id} belongs to nobody"));
        }
        Assert.True(deaths > 200, $"Only {deaths} soldiers fell in 300 years");
        Assert.True(captures > 0, "No city was ever taken");
    }

    [Fact]
    public void ReplayLandsExactlyInTheMiddleOfAMonth()
    {
        var w = new World(Data, 7);
        w.AdvanceYears(80);
        for (int r = 0; r < 3; r++) w.StepRound();
        var caps = w.Nations.Where(n => n.Alive).Select(n => w.CityById(n.Capital)).Where(c => c != null).Take(2).ToList();
        Assert.Equal(2, caps.Count);
        w.Apply(GodPower.War, caps[0]!.X, caps[0]!.Y, 0, caps[1]!.X, caps[1]!.Y);
        for (int r = 0; r < 12 * 8 * 3 + 5; r++) w.StepRound();
        var replayed = World.Replay(Data, 7, w.CommandLog, w.Tick, w.RoundCount);
        Assert.Equal(w.RoundCount, replayed.RoundCount);
        Assert.Equal(w.StateHash(), replayed.StateHash());
        var loaded = SaveGame.FromJson(SaveGame.From(w).ToJson()).Load(Data);
        Assert.Equal(w.StateHash(), loaded.StateHash());
    }
}

public class TechnologyTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void AnEraBeginsOnlyOnceAllItsTechnologiesAreKnown()
    {
        var w = new World(Data, 4);
        int firsts = 0;
        w.EventRaised += e => { if (e.Type == EventType.TechFirst) firsts++; };
        for (int century = 0; century < 4; century++)
        {
            w.AdvanceYears(100);
            foreach (var n in w.Nations.Where(n => n.Alive))
            {
                var race = w.RaceOf(n);
                for (int e = 1; e <= n.Era; e++)
                    Assert.All(race.Techs[e], t => Assert.Contains(t.Key, n.Techs));
                Assert.DoesNotContain(race.Techs.Skip(n.Era + 2).SelectMany(e => e), t => n.Techs.Contains(t.Key));
                Assert.Equal(Math.Min(3, race.Techs.SelectMany(e => e).Count(t => t.Gear && n.Techs.Contains(t.Key))), n.GearTier);
            }
        }
        Assert.True(firsts > 20, $"Only {firsts} technologies were ever invented");
    }
}

public class BorderHistoryTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void BordersAreSnapshotEveryFiveYears()
    {
        var w = new World(Data, 5);
        w.AdvanceYears(100);
        Assert.Equal(1 + 100 / 5, w.BorderHistory.Count);
        Assert.Equal(new[] { 1 }.Concat(Enumerable.Range(1, 20).Select(k => k * 5)), w.BorderHistory.Select(s => s.Year));
        // Snapshots are copies: the first still shows the world as it was created.
        Assert.Equal(new World(Data, 5).Owner, w.BorderHistory[0].Owner);
        var last = w.BorderHistory[^1];
        Assert.All(last.CityNations, n => Assert.InRange(n, 0, w.Nations.Count - 1));
        Assert.True(last.Capitals.Count(c => c) >= 1);
    }
}

public class VeteranTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void VeteransComeHomeAndMarchAgain()
    {
        // Soldiers are villagers: one who comes home from a war goes back to work, and may be called up again.
        var w = new World(Data, 2);
        bool cameHome = false, reEnlisted = false, ranked = false;
        var fought = new HashSet<int>();
        var home = new HashSet<int>();
        for (int m = 0; m < 400 * 12 && !(cameHome && reEnlisted && ranked); m++)
        {
            w.Step();
            foreach (var a in w.Agents)
            {
                if (a.Dead) continue;
                if (a.Soldier != null)
                {
                    if (a.Soldier.Rank > 0) ranked = true;
                    if (home.Contains(a.Id)) reEnlisted = true;
                    fought.Add(a.Id);
                }
                else if (fought.Contains(a.Id) && a.Doing != Doing.War) { home.Add(a.Id); cameHome = true; }
            }
        }
        Assert.True(ranked, "No soldier ever rose a rank");
        Assert.True(cameHome, "No soldier ever came home");
        Assert.True(reEnlisted, "No soldier ever marched to war again");
    }
}

public class NewPowerTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void WarPowersWorkAndReplayExactly()
    {
        var w = new World(Data, 9);
        w.AdvanceYears(150);
        var big = w.Nations.Where(n => n.Alive).OrderByDescending(n => n.NCity).First();
        var capital = w.CityById(big.Capital)!;
        var outlying = w.Cities.Where(c => c.Nation == big.Id && c.Id != big.Capital).OrderByDescending(c => (c.X - capital.X) * (c.X - capital.X) + (c.Y - capital.Y) * (c.Y - capital.Y)).First();
        int nations = w.Nations.Count;

        Assert.True(w.Apply(GodPower.Quake, capital.X, capital.Y).Ok);
        Assert.DoesNotContain(capital.Structures, s => s.Kind == StructureKind.Walls);
        Assert.True(w.Apply(GodPower.Summon, capital.X, capital.Y).Ok);
        Assert.True(w.Apply(GodPower.Smite, capital.X, capital.Y).Ok);
        Assert.True(w.Apply(GodPower.Revolt, outlying.X, outlying.Y).Ok);
        Assert.Equal(nations + 1, w.Nations.Count);
        Assert.True(w.AtWar(big.Id, w.Nations[^1].Id), "The rebels did not go to war for their independence");
        w.AdvanceYears(1);
        var army = w.Armies.FirstOrDefault(a => !a.Dead && a.General < 0);
        if (army != null) Assert.True(w.Apply(GodPower.Hero, army.X, army.Y).Ok);
        w.AdvanceYears(20);

        var replayed = World.Replay(Data, 9, w.CommandLog, w.Tick);
        Assert.Equal(w.StateHash(), replayed.StateHash());
    }
}

public class RuinTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void ARazedCityLeavesRuinsAndIsGoneFromTheMap()
    {
        // Razing is rare: look through a few worlds for one.
        World w = null!;
        string? razed = null;
        for (ulong seed = 1; seed <= 24 && razed == null; seed++)
        {
            w = new World(Data, seed);
            w.EventRaised += e => { if (e.Type == EventType.CityRazed) razed ??= e.City; };
            for (int y = 0; y < 500 && razed == null; y++) w.AdvanceYears(1);
        }
        Assert.NotNull(razed);
        Assert.DoesNotContain(w.Cities, c => c.Name == razed);
        var ruin = w.Ruins.FirstOrDefault(r => r.Name == razed);
        if (ruin != null) Assert.Equal(-1, w.CityAt[World.Idx(ruin.X, ruin.Y)]);
        Assert.All(w.Cities, c => Assert.Equal(c.Id, w.CityAt[World.Idx(c.X, c.Y)]));
    }
}

public class TextTests
{
    [Theory]
    [InlineData("왕국", "이", "가", "이")]
    [InlineData("부족", "이", "가", "이")]
    [InlineData("숲", "을", "를", "을")]
    [InlineData("카아", "이", "가", "가")]
    [InlineData("서울", "으로", "로", "로")]
    [InlineData("왕정", "으로", "로", "으로")]
    [InlineData("공화정", "이", "가", "이")]
    public void JosaFollowsFinalConsonant(string word, string a, string b, string expected) =>
        Assert.Equal(expected, EventText.Josa(word, a, b));
}
