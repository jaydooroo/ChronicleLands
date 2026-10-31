using Chronicle.Sim.Entities;

namespace Chronicle.Sim.Chronicle;

/// <summary>Korean summaries of a nation for panels and reports.</summary>
public static class NationText
{
    /// <summary>One line describing the race-specific state: government, forest and grudges, veins and arms exports, or glory.</summary>
    public static string Traits(World w, Nation n, Func<int, string, string>? decorate = null)
    {
        decorate ??= (_, s) => s;
        string s;
        switch (w.RaceOf(n).Key)
        {
            case "human":
                var learned = n.Learned.Order().Select(r => w.Data.Races[r].Name).ToList();
                s = $"{w.Data.Governments[n.Gov].Name} · 흡수한 기술: {(learned.Count > 0 ? string.Join(", ", learned) : "없음")}"
                  + (n.Era >= 5 ? " · 산업화로 벌목 중" : "");
                break;
            case "sylvan":
                var grudges = n.Grudge.Where(g => w.Nations[g.Key].Alive).OrderByDescending(g => g.Value).Take(2)
                    .Select(g => $"{decorate(g.Key, w.NameOf(w.Nations[g.Key]))} {g.Value:0}").ToList();
                s = $"숲 {n.Forest:N0}칸" + (grudges.Count > 0 ? $" · 원한: {string.Join(", ", grudges)}" : "");
                break;
            case "stonekin":
                int buyers = n.Neighbors.Count(m => w.Nations[m].Alive && w.RaceOf(w.Nations[m]).Key != "stonekin"
                                                    && !w.AtWar(n.Id, m) && w.GetRelation(n, w.Nations[m]) > 20);
                var veins = Enumerable.Range(1, w.Data.Resources.Length - 1).Select(r => $"{w.Data.Resources[r].Name} {n.ResCount[r]}");
                s = $"광맥 {string.Join(", ", veins)} · 무기 수출 {buyers}곳";
                break;
            default:
                s = $"영광 {n.Glory:0.0} · 평화 {w.Year - n.LastWar}년" + (n.Khan ? " · 대족장 통치" : "");
                break;
        }
        return s + (w.ArmsTrade(n) ? " · 바위족 무기 수입" : "");
    }

    public static string Relation(World w, Nation a, Nation b)
    {
        if (w.AtWar(a.Id, b.Id)) return "전쟁";
        if (w.InTruce(a.Id, b.Id)) return "휴전";
        double r = w.GetRelation(a, b);
        return r > 25 ? "우호" : r < -25 ? "긴장" : "중립";
    }

    public static string Lifespan(World w, Nation n) =>
        n.Alive ? $"{n.Founded}년 건국 · {w.Year - n.Founded}년째" : $"{n.Founded}년 ~ {n.FallYear}년 ({n.FallHow})";

    public static IEnumerable<WarRecord> WarsOf(World w, Nation n) =>
        w.WarRecords.Where(r => r.A == n.Id || r.B == n.Id)
            .Concat(w.Wars.Where(x => x.A == n.Id || x.B == n.Id)
                .Select(x => new WarRecord(x.Name, x.A, x.B, x.Start, 0, x.Captures[0], x.Captures[1], x.Dead, "진행 중", "")));
}
