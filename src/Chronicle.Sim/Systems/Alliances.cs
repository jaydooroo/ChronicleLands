using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed partial class World
{
    const int MaxAllianceSize = 6;
    static readonly string[] AllianceWords = ["동맹", "맹약", "연합", "협약"];

    public List<Alliance> Alliances { get; } = [];

    public Alliance? AllianceOf(Nation n) => n.AllianceId >= 0 ? Alliances[n.AllianceId] : null;

    public bool Allied(int a, int b) => a != b && Nations[a].AllianceId >= 0 && Nations[a].AllianceId == Nations[b].AllianceId;

    public IEnumerable<Nation> AlliesOf(Nation n)
    {
        var al = AllianceOf(n);
        if (al == null) yield break;
        foreach (int m in al.Members) if (m != n.Id) yield return Nations[m];
    }

    /// <summary>A nation's own strength plus half of what its allies could send.</summary>
    double StrengthWithAllies(Nation n)
    {
        double s = Strength(n);
        foreach (var ally in AlliesOf(n)) s += Strength(ally) * 0.5;
        return s;
    }

    internal Alliance FoundAlliance(Nation a, Nation b, bool byGod)
    {
        var al = new Alliance
        {
            Id = Alliances.Count, Name = $"{a.Base} {Rng.Pick(AllianceWords)}", Founded = Year,
            Hue = (Alliances.Count * 97.3 + 40) % 360,
        };
        Alliances.Add(al);
        al.Members.Add(a.Id);
        al.Members.Add(b.Id);
        al.PeakMembers = 2;
        a.AllianceId = b.AllianceId = al.Id;
        Emit(EventType.AllianceFormed, 2, a, b, text: al.Name, flag: byGod);
        return al;
    }

    internal void JoinAlliance(Nation n, Alliance al, bool byGod)
    {
        if (n.AllianceId == al.Id) return;
        if (n.AllianceId >= 0) LeaveAlliance(n, byGod ? "신의 뜻" : "");
        al.Members.Add(n.Id);
        al.PeakMembers = Math.Max(al.PeakMembers, al.Members.Count);
        n.AllianceId = al.Id;
        Emit(EventType.AllianceJoined, 1, n, text: al.Name, flag: byGod);
    }

    /// <summary>Takes a nation out of its alliance. An empty <paramref name="why"/> leaves without a chronicle entry.</summary>
    internal void LeaveAlliance(Nation n, string why)
    {
        var al = AllianceOf(n);
        if (al == null) return;
        al.Members.Remove(n.Id);
        n.AllianceId = -1;
        if (why.Length > 0) Emit(EventType.AllianceLeft, 1, n, text: al.Name, text2: why);
        if (al.Members.Count < 2) DissolveAlliance(al);
    }

    void DissolveAlliance(Alliance al)
    {
        foreach (int m in al.Members) Nations[m].AllianceId = -1;
        al.Members.Clear();
        al.Active = false;
        al.Ended = Year;
        Emit(EventType.AllianceDissolved, 2, null, text: al.Name, num: Year - al.Founded);
    }

    void AllianceDiplomacy()
    {
        // Members grow closer every year; a member that has come to hate another walks out.
        foreach (var al in Alliances.Where(a => a.Active).ToList())
        {
            var members = al.Members.Select(m => Nations[m]).ToList();
            for (int i = 0; i < members.Count; i++)
                for (int j = i + 1; j < members.Count; j++)
                    SetRelation(members[i], members[j], GetRelation(members[i], members[j]) + 3);
            foreach (var n in members)
            {
                if (!al.Active || n.AllianceId != al.Id) continue;
                bool estranged = AlliesOf(n).Any(o => GetRelation(n, o) < -10);
                if (estranged || Rng.Chance(0.008)) LeaveAlliance(n, estranged ? "불화" : "이해관계의 변화");
            }
        }

        // New pacts form between friendly nations that share an enemy.
        foreach (var a in Nations.Where(n => n.Alive).ToList())
        {
            foreach (int bId in a.Neighbors.ToList())
            {
                if (bId < a.Id) continue;
                var b = Nations[bId];
                if (!b.Alive || Allied(a.Id, b.Id) || AtWar(a.Id, b.Id) || GetRelation(a, b) < 30) continue;
                if (a.AllianceId >= 0 && b.AllianceId >= 0) continue;
                if (!SharedThreat(a, b) || !Rng.Chance(0.12)) continue;

                var existing = AllianceOf(a) ?? AllianceOf(b);
                if (existing == null) { FoundAlliance(a, b, false); continue; }
                var joiner = existing == AllianceOf(a) ? b : a;
                if (existing.Members.Count >= MaxAllianceSize || !CanJoin(joiner, existing)) continue;
                if (existing.Members.All(m => GetRelation(joiner, Nations[m]) > 15)) JoinAlliance(joiner, existing, false);
            }
        }
    }

    /// <summary>A nation cannot join a pact while it is fighting one of the members.</summary>
    public bool CanJoin(Nation n, Alliance al) => al.Members.All(m => m == n.Id || !AtWar(n.Id, m));

    /// <summary>True when some third nation is at war with, or deeply hostile to, both.</summary>
    bool SharedThreat(Nation a, Nation b)
    {
        foreach (int cId in a.Neighbors.Union(b.Neighbors))
        {
            if (cId == a.Id || cId == b.Id) continue;
            var c = Nations[cId];
            if (!c.Alive) continue;
            bool threatA = AtWar(a.Id, cId) || GetRelation(a, c) < -20;
            bool threatB = AtWar(b.Id, cId) || GetRelation(b, c) < -20;
            if (threatA && threatB) return true;
        }
        return false;
    }

    /// <summary>Allies of the defender (and, less eagerly, of the attacker) join a newly declared war.</summary>
    void CallToArms(War w)
    {
        var attacker = Nations[w.A];
        var defender = Nations[w.B];
        foreach (var ally in AlliesOf(defender).ToList())
        {
            if (!ally.Alive || ally.Id == attacker.Id || AtWar(ally.Id, attacker.Id) || Allied(ally.Id, attacker.Id)) continue;
            if (!Rng.Chance(0.55 + GetRelation(ally, defender) / 250)) continue;
            var joined = StartWar(ally, attacker, WarKind.Alliance, parent: w);
            Emit(EventType.CallToArms, 1, ally, attacker, war: joined.Name, text: NameOf(defender));
        }
        foreach (var ally in AlliesOf(attacker).ToList())
        {
            if (!ally.Alive || ally.Id == defender.Id || AtWar(ally.Id, defender.Id) || Allied(ally.Id, defender.Id)) continue;
            if (!Rng.Chance(0.25)) continue;
            var joined = StartWar(ally, defender, WarKind.Alliance, parent: w);
            Emit(EventType.CallToArms, 1, ally, defender, war: joined.Name, text: NameOf(attacker));
        }
    }
}
