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
        // Every town is lived in, and its population is exactly the people who live there.
        foreach (var c in w.Cities)
            Assert.Equal(w.Agents.Count(a => !a.Dead && a.City == c.Id && a.Doing != Doing.Settle), (int)c.Pop);
    }

    [Fact]
    public void WorldPopulationSettlesBetweenFiveAndTenThousand()
    {
        // No cap anywhere: the land, the birth rate and plague hold the world in this band once it has filled up.
        var w = new World(Data, 7, new WorldOptions(Agents: true));
        w.AdvanceYears(300);
        int people = w.Agents.Count(a => !a.Dead);
        Assert.InRange(people, 5000, 10000);
        Assert.True(w.Agents.Count(a => !a.Dead && a.Hunger >= 1) < people / 50, "too many starving");
    }
}
