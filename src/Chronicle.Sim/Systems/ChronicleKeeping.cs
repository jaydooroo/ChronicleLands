using Chronicle.Sim.Chronicle;
using Chronicle.Sim.Core;
using Chronicle.Sim.Entities;

namespace Chronicle.Sim;

public sealed record Chapter(string Title, int Start, int End, int AliveStart, int AliveEnd, double AvgWars, IReadOnlyList<SimEvent> Highlights);

public sealed partial class World
{
    // ---------------------------------------------------------------- race mechanics

    void RaceMechanics()
    {
        foreach (var n in Nations.ToList())
            if (n.Alive) raceRules[n.Race]?.Yearly(this, n);
        MineYear();
    }

    /// <summary>Stonekin dig their veins dry; other races mine too shallowly to exhaust them.</summary>
    void MineYear()
    {
        for (int i = 0; i < N; i++)
        {
            if (Res[i] == 0) continue;
            int o = Owner[i];
            if (o < 0 || RaceOf(Nations[o]).Key != "stonekin") continue;
            if (--ResAmount[i] > 0) continue;
            int r = Res[i];
            var n = Nations[o];
            Res[i] = 0;
            n.ResCount[r]--;
            if (n.ResCount[r] <= 0) Emit(EventType.VeinExhausted, 1, n, text: Data.Resources[r].Name);
        }
    }

    // ---------------------------------------------------------------- people

    internal int AddPerson(string name, string role, int nation)
    {
        People.Add(new Person { Id = People.Count, Name = name, Role = role, Nation = nation, Born = Year });
        return People.Count - 1;
    }

    void Crown(Nation n, Leader leader)
    {
        leader.PersonId = AddPerson(leader.Name, "지도자", n.Id);
        People[leader.PersonId].Trait = Data.Traits[leader.Trait].Name;
        n.Rulers.Add(leader.PersonId);
    }

    void EndPerson(int id)
    {
        if (id >= 0 && id < People.Count && People[id].Died == 0) People[id].Died = Year;
    }

    void CheckFame(Person g)
    {
        if (g.Famous || g.Deeds < 5) return;
        g.Famous = true;
        Emit(EventType.GeneralFamous, 2, Nations[g.Nation], person: g.Name);
    }

    // ---------------------------------------------------------------- wars

    War StartWar(Nation x, Nation y, WarKind kind, string extra = "", War? parent = null)
    {
        string name;
        if (parent != null) name = parent.Name; // allies fight under the name of the war they joined
        else
        {
            name = kind switch
            {
                WarKind.Mine => $"{x.Base} {extra} 광산 전쟁",
                WarKind.Horde => $"{x.Base}의 대이동",
                WarKind.Independence => $"{y.Base} 독립 전쟁",
                WarKind.Conquest => $"{x.Base}의 {y.Base} 정복전",
                WarKind.Divine => $"신이 일으킨 {x.Base}-{y.Base} 전쟁",
                _ => x.Id < y.Id ? $"{x.Base}-{y.Base} 전쟁" : $"{y.Base}-{x.Base} 전쟁",
            };
            int count = warNameCount.GetValueOrDefault(name) + 1;
            warNameCount[name] = count;
            if (count > 1) name = $"제{count}차 {name}";
        }
        var w = new War { Id = nextWarId++, A = x.Id, B = y.Id, Start = Year, Name = name, Kind = kind, Parent = parent?.Id ?? -1 };
        wars.Add(w);
        warByKey[Key(x.Id, y.Id)] = w;
        ChooseGoals(w, extra);
        return w;
    }

    void EndWar(War w, string how)
    {
        if (!wars.Remove(w)) return;
        warByKey.Remove(Key(w.A, w.B));
        foreach (var army in Armies)
            if (!army.Dead && ((army.Nation == w.A && army.Enemy == w.B) || (army.Nation == w.B && army.Enemy == w.A)))
                SendHome(army, ArmyState.Return);
        foreach (var child in wars.Where(x => x.Parent == w.Id).ToList()) EndWar(child, how.Length > 0 ? "본 전쟁 종결" : "");
        var a = Nations[w.A];
        var b = Nations[w.B];
        int ca = w.Captures[0], cb = w.Captures[1];
        string result = w.Result ?? (ca > cb ? $"{NameOf(a)}의 승리" : cb > ca ? $"{NameOf(b)}의 승리" : "무승부");
        WarRecords.Add(new WarRecord(w.Name, w.A, w.B, w.Start, Year, ca, cb, Math.Round(w.Dead), result, how));
        if (how.Length == 0) return;
        bool big = w.Dead > 4000 || ca + cb >= 2;
        Emit(EventType.WarEnded, big ? 2 : 1, a, b, war: w.Name, text: how, text2: result, num: Year - w.Start, num2: Math.Round(w.Dead), count: ca + cb);
    }

    // ---------------------------------------------------------------- records

    void TrackPeaks()
    {
        foreach (var n in Nations)
        {
            if (!n.Alive) continue;
            if (n.NCity > n.PeakCities) { n.PeakCities = n.NCity; n.PeakYear = Year; }
            if (n.Pop > n.PeakPop) n.PeakPop = n.Pop;
        }
    }

    void TakeSnapshot()
    {
        var alive = Nations.Where(n => n.Alive).ToList();
        int total = Math.Max(1, Cities.Count);
        var top = alive.OrderByDescending(n => n.NCity).ThenBy(n => n.Id).FirstOrDefault();
        int disruptions = 0;
        for (int i = History.Count - 1; i >= 0 && History[i].Year > Year - 10; i--)
            if (History[i].Type is EventType.NationFell or EventType.Collapse or EventType.Independence or EventType.ClansScatter or EventType.Revolution)
                disruptions++;
        Snapshots.Add(new Snapshot(Year, wars.Count, alive.Count, alive.Count == 0 ? 0 : alive.Max(n => n.Era), disruptions,
            top?.Id ?? -1, top?.Base ?? "", top == null ? 0 : top.NCity / (double)total, top?.NCity ?? 0));
    }

    /// <summary>Cuts history into chapters: each decade gets a mood, runs of the same mood merge, chapters under 20 years fold into the one before.</summary>
    public List<Chapter> Chapters()
    {
        var raw = new List<(string label, int start, int end, List<Snapshot> snaps)>();
        foreach (var s in Snapshots)
        {
            string label =
                s.MaxEra == 0 ? "여명의 시대" :
                s.TopShare >= 0.35 && s.TopCities >= 8 ? $"{s.TopBase}의 패권기" :
                s.Wars >= 4 && s.Wars >= s.Alive * 0.3 ? "대전란기" :
                s.Disruptions >= 3 ? "대분열기" :
                s.Wars <= 1 ? "평화의 시대" : "각축의 시대";
            if (raw.Count > 0 && raw[^1].label == label)
            {
                raw[^1] = (label, raw[^1].start, s.Year, raw[^1].snaps);
                raw[^1].snaps.Add(s);
            }
            else raw.Add((label, raw.Count > 0 ? raw[^1].end + 1 : 1, s.Year, [s]));
        }

        var merged = new List<(string label, int start, int end, List<Snapshot> snaps)>();
        foreach (var c in raw)
        {
            if (merged.Count > 0 && (c.end - c.start + 1 < 20 || merged[^1].label == c.label))
            {
                var last = merged[^1];
                last.snaps.AddRange(c.snaps);
                merged[^1] = (last.label, last.start, c.end, last.snaps);
            }
            else merged.Add(c);
        }
        if (merged.Count > 0) merged[^1] = (merged[^1].label, merged[^1].start, Year, merged[^1].snaps);

        return merged.Select(c => new Chapter(
            c.label, c.start, c.end, c.snaps[0].Alive, c.snaps[^1].Alive, c.snaps.Average(s => s.Wars),
            History.Where(e => e.Importance >= 2 && e.Year >= c.start && e.Year <= c.end)
                   .OrderByDescending(e => e.Importance).ThenBy(e => e.Year).Take(5).OrderBy(e => e.Year).ToList()
        )).ToList();
    }
}
