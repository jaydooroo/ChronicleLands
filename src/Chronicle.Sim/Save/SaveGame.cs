using System.Text.Json;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim.Save;

/// <summary>
/// A save is the seed, the god commands and how far the world ran. Loading replays it, which works
/// because the simulation is deterministic. A hash guards against loading into a different build.
/// </summary>
public sealed class SaveGame
{
    public int Version { get; set; } = 1;
    public ulong Seed { get; set; }
    public int Tick { get; set; }
    public long Rounds { get; set; } = -1;
    public List<GodCommand> Commands { get; set; } = [];
    /// <summary>A world of individual people (and a lone village), replayed as one.</summary>
    public bool Agents { get; set; }
    public bool Sandbox { get; set; }
    public ulong StateHash { get; set; }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static SaveGame From(World w) => new()
    {
        Seed = w.Seed,
        Tick = w.Tick,
        Rounds = w.RoundCount,
        Commands = [.. w.CommandLog],
        Agents = w.Options.Agents,
        Sandbox = w.Options.Sandbox,
        StateHash = w.StateHash(),
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SaveGame FromJson(string json) =>
        JsonSerializer.Deserialize<SaveGame>(json, Json) ?? throw new InvalidDataException("Save file is empty.");

    /// <summary>Rebuilds the world. Throws if the replay does not land on the saved state.</summary>
    public World Load(GameData data)
    {
        var w = World.Replay(data, Seed, Commands, Tick, Rounds, new WorldOptions(Agents, Sandbox));
        if (StateHash != 0 && w.StateHash() != StateHash)
            throw new InvalidDataException("This save was made with different rules or a different build; the replay diverged.");
        return w;
    }
}
