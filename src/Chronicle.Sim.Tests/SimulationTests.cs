using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Save;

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
                Assert.True(c.Pop >= 3);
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
                Assert.True(w.Nations[a.Nation].Alive);
                Assert.True(w.AtWar(a.Nation, a.Enemy));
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
