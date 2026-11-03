using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim.Tests;

public class AgentVillageTests
{
    static readonly GameData Data = GameData.LoadDefault();
    static World Sandbox(ulong seed) => new(Data, seed, new WorldOptions(Agents: true, Sandbox: true));

    [Fact]
    public void SandboxVillageGrowsAndBuildsOnItsOwn()
    {
        var w = Sandbox(7);
        int housesAtStart = w.Buildings.Count(b => b.Kind == BuildingKind.House);
        w.AdvanceYears(80);
        var people = w.Agents.Where(a => !a.Dead).ToList();
        Assert.True(people.Count >= 40, $"only {people.Count} people after 80 years");
        Assert.True(w.Buildings.Count(b => b.Kind == BuildingKind.House && b.Done) > housesAtStart + 4);
        Assert.True(w.Buildings.Count(b => b.Kind == BuildingKind.Farm && b.Done) >= 10);
        Assert.True(people.Count(a => a.Hunger >= 1) <= people.Count / 10, "a tenth of the village is starving");
        Assert.Equal(people.Count, (int)w.Cities[0].Pop);
    }

    [Fact]
    public void SandboxIsDeterministic()
    {
        var a = Sandbox(11);
        var b = Sandbox(11);
        a.AdvanceYears(40);
        b.AdvanceYears(40);
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.Agents.Count, b.Agents.Count);
    }

    [Fact]
    public void VillagesDoNotAllLookAlike()
    {
        // The same village on two different maps lays its houses out differently.
        var a = Sandbox(3);
        var b = Sandbox(5);
        a.AdvanceYears(60);
        b.AdvanceYears(60);
        static HashSet<(int, int)> Layout(World w) =>
            w.Buildings.Where(x => x.Kind == BuildingKind.House).Select(x => (x.X - w.Cities[0].X, x.Y - w.Cities[0].Y)).ToHashSet();
        var la = Layout(a);
        Assert.NotEqual(la.Count, la.Intersect(Layout(b)).Count());
    }
}

public class AgentWorldTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void SettlersSpreadTheTribesIntoManyVillages()
    {
        var w = new World(Data, 21, new WorldOptions(Agents: true));
        int start = w.Cities.Count;
        w.AdvanceYears(150);
        Assert.True(w.Cities.Count > start * 3, $"{w.Cities.Count} towns from {start}");
        Assert.Contains(w.History, e => e.Type == Chronicle.EventType.Settled);
        // A town's population is the people living there (counted at the start of the month, so give or take the few
        // born or dead since); those away at war or on the road to a new village are not counted at home.
        foreach (var c in w.Cities)
        {
            int living = w.Agents.Count(a => !a.Dead && a.City == c.Id && a.Doing is not (Doing.Settle or Doing.War));
            Assert.InRange((int)c.Pop, living - Math.Max(2, living / 20), living + Math.Max(2, living / 20));
        }
    }

    [Fact]
    public void WorldPopulationSettlesBetweenFiveAndTenThousand()
    {
        // No cap anywhere: the land, the birth rate and plague hold the world in this band once it has filled up.
        var w = new World(Data, 7, new WorldOptions(Agents: true));
        w.AdvanceYears(300);
        int people = w.Agents.Count(a => !a.Dead);
        Assert.InRange(people, 5000, 10000);
        Assert.Contains(w.History, e => e.Type == Chronicle.EventType.Raid); // bands cross the borders for grain
        Assert.True(w.Agents.Count(a => !a.Dead && a.Hunger >= 1) < people / 50, "too many starving");
    }
}

public class AgentWarTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void SoldiersAreVillagersWhoFallForGoodOrComeHome()
    {
        var w = new World(Data, 7, new WorldOptions(Agents: true));
        w.AdvanceYears(150);
        // Set the two biggest peoples at war and let it run.
        var big = w.Nations.Where(n => n.Alive).OrderByDescending(n => n.Pop).ToList();
        var (a, b) = (big[0], big[1]);
        var ca = w.CityById(a.Capital)!;
        var cb = w.CityById(b.Capital)!;
        int before = w.Agents.Count(x => !x.Dead);
        Assert.True(w.Apply(GodPower.War, ca.X, ca.Y, x2: cb.X, y2: cb.Y).Ok);
        bool sawSoldiers = false;
        for (int m = 0; m < 12 * 15; m++)
        {
            w.Step();
            foreach (var s in w.Soldiers.Where(s => !s.Dead && s.Person != null))
            {
                sawSoldiers = true;
                Assert.Equal(Doing.War, s.Person!.Doing);
                Assert.Same(s, s.Person.Soldier);
            }
        }
        Assert.True(sawSoldiers, "nobody was called up");
        // Anyone still marked as at war has a living figure on the field; the rest are back in a town of their people.
        foreach (var p in w.Agents.Where(x => !x.Dead))
        {
            if (p.Doing == Doing.War) Assert.True(p.Soldier is { Dead: false });
            else Assert.NotNull(w.CityById(p.City));
        }
        Assert.True(w.WarRecords.Count > 0 || w.Wars.Count > 0);
        Assert.True(before > 0);
    }
}

public class AgentGodPowerTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Fact]
    public void PlagueAndQuakeStrikeRealPeopleAndSavesReplayTheWorld()
    {
        var w = new World(Data, 11, new WorldOptions(Agents: true));
        w.AdvanceYears(120);
        var c = w.Cities.OrderByDescending(x => x.Pop).First();
        Assert.True(w.Apply(GodPower.Plague, c.X, c.Y).Ok);
        Assert.Contains(w.Agents, a => !a.Dead && a.Sick > 0 && a.City == c.Id);
        int housesBefore = w.Buildings.Count(b => b.City == c.Id && b.Kind == BuildingKind.House && !b.Gone);
        Assert.True(w.Apply(GodPower.Quake, c.X, c.Y).Ok);
        Assert.True(w.Buildings.Count(b => b.City == c.Id && b.Kind == BuildingKind.House && !b.Gone) < housesBefore);
        w.AdvanceYears(10);

        var back = Save.SaveGame.FromJson(Save.SaveGame.From(w).ToJson()).Load(Data);
        Assert.True(back.Options.Agents);
        Assert.Equal(w.StateHash(), back.StateHash());
    }
}

public class WorldStateTests
{
    static readonly GameData Data = GameData.LoadDefault();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALoadedWorldGoesOnExactlyAsTheSavedOneWould(bool agents)
    {
        var w = new World(Data, 21, new WorldOptions(Agents: agents));
        w.AdvanceYears(150);
        var file = new MemoryStream();
        Save.WorldState.Write(w, file);
        file.Position = 0;
        var back = Save.WorldState.Read(Data, file);
        Assert.Equal(w.StateHash(), back.StateHash());
        w.AdvanceYears(40);
        back.AdvanceYears(40);
        Assert.Equal(w.StateHash(), back.StateHash());
        Assert.Equal(w.History.Count, back.History.Count);
    }
}
