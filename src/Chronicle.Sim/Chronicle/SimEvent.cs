namespace Chronicle.Sim.Chronicle;

public enum EventType
{
    WorldCreated, TribeFounded, EraEntered, EraFirst, ResearchStalled, Colony,
    WarDeclared, WarEnded, GreatBattle, CityCaptured, CapitalMoved, NationFell, Independence,
    LeaderCrowned, Collapse, GovChanged, Revolution, TechAbsorbed, Industrialized, VeinExhausted,
    KhanRises, ClanJoined, ClansScatter, GeneralFamous, GeneralFell,
    GodBless, GodFamine, GodPlague, GodSage, GodDiscord, GodPeace, GodNewTribe,
    AllianceFormed, AllianceJoined, AllianceLeft, AllianceDissolved, CallToArms,
    Mobilized, StoodDown, TechFirst, CityRazed, GodArmy, GodHero, GodSmite, GodQuake, LegendSoldier,
    Settled, Outbreak, Abandoned, Raid,
}

/// <summary>
/// A structured record of something that happened. The simulation never builds sentences;
/// <see cref="EventText"/> (or a localization layer) turns these into prose.
/// Names are captured at the moment of the event so old entries keep the titles of their time.
/// </summary>
public sealed class SimEvent
{
    public int Year { get; init; }
    public EventType Type { get; init; }
    /// <summary>3 = world-shaping, 2 = chapter-worthy, 1 = nation-level, 0 = flavour.</summary>
    public int Importance { get; init; }
    public int A { get; init; } = -1;
    public int B { get; init; } = -1;
    public string AName { get; init; } = "";
    public string BName { get; init; } = "";
    public string City { get; init; } = "";
    public string Person { get; init; } = "";
    public string War { get; init; } = "";
    public string Text { get; init; } = "";
    public string Text2 { get; init; } = "";
    public double Num { get; init; }
    public double Num2 { get; init; }
    public int Count { get; init; }
    public bool Flag { get; init; }

    public bool Involves(int nation) => A == nation || B == nation;
}

public enum CueKind { Battle, Siege, Settled, Death, Sacked, Razed, Lightning, Quake, Promoted }

/// <summary>
/// Presentation hints (skirmishes, siege fires, settlers walking). Never read by the simulation.
/// For battles NationA won and NationB lost; for sieges NationA is the attacker. Size is the smaller army's strength.
/// </summary>
/// <remarks>
/// A Battle cue marks an army broken (A the winner, B the loser); a Siege cue a month of fighting at a city's walls.
/// A Death cue is one soldier of NationA falling at (Fx, Fy) in tiles; it faced left if FacesLeft.
/// </remarks>
public readonly record struct VisualCue(CueKind Kind, int X, int Y, int CityId = -1, int FromCityId = -1, int NationA = -1, int NationB = -1, double Size = 0,
    float Fx = 0, float Fy = 0, bool FacesLeft = false);
