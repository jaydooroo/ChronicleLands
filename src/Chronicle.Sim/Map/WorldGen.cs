using Chronicle.Sim.Core;

namespace Chronicle.Sim.Map;

/// <summary>
/// Continents from layered value noise, cut into biomes by height, moisture and latitude.
/// Thresholds are quantiles, so every seed gets roughly the same land/water split.
/// Rivers then run from the highlands down to the sea.
/// </summary>
public static class WorldGen
{
    public static void Generate(World w, ulong seed)
    {
        const int W = World.W, H = World.H, N = World.N;
        var rng = new SimRng(seed);
        var heightNoise = new ValueNoise(rng);
        var moistNoise = new ValueNoise(rng);
        var tempNoise = new ValueNoise(rng);
        var height = new double[N];
        var moist = new double[N];
        double ox = rng.NextDouble() * 1000, oy = rng.NextDouble() * 1000;

        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                double h = heightNoise.Fbm((x + ox) / 30, (y + oy) / 30, 5)
                         + 0.4 * (heightNoise.Fbm((x + ox) / 95 + 50, (y + oy) / 95 + 50, 2) - 0.5);
                double edge = Math.Min(1, Math.Min(Math.Min(x, W - 1 - x) / (W * 0.1), Math.Min(y, H - 1 - y) / (H * 0.12)));
                height[y * W + x] = h - (1 - edge) * 0.35;
                moist[y * W + x] = moistNoise.Fbm((x + ox) / 22, (y + oy) / 22, 4);
            }

        double q30 = Quantile(height, 0.30), q44 = Quantile(height, 0.44), q47 = Quantile(height, 0.47),
               q84 = Quantile(height, 0.84), q92 = Quantile(height, 0.925), q97 = Quantile(height, 0.975), qMin = Quantile(height, 0);
        double m22 = Quantile(moist, 0.22), m60 = Quantile(moist, 0.6);

        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                double h = height[i], m = moist[i];
                double temp = 1 - Math.Abs(y / (double)(H - 1) - 0.5) * 2 + (tempNoise.Fbm(x / 15.0, y / 15.0, 2) - 0.5) * 0.3;
                Terrain t;
                if (h < q30) t = Terrain.Deep;
                else if (h < q44) t = Terrain.Shallow;
                else if (h < q47) t = temp < 0.15 ? Terrain.Tundra : Terrain.Sand;
                else if (h > q97) t = Terrain.Snow;
                else if (h > q92) t = temp < 0.2 ? Terrain.Snow : Terrain.Mountain;
                else if (h > q84) t = Terrain.Hills;
                else if (temp < 0.1) t = Terrain.Snow;
                else if (temp < 0.22) t = Terrain.Tundra;
                else if (m < m22 && temp > 0.45) t = Terrain.Desert;
                else if (m > m60) t = Terrain.Forest;
                else t = Terrain.Grass;
                w.Terr[i] = (byte)t;

                double r = rng.NextDouble();
                byte res = 0;
                if (t is Terrain.Hills or Terrain.Mountain)
                {
                    if (r < 0.05) res = 2;
                    else if (r < 0.09) res = 1;
                    else if (r < 0.115) res = 3;
                    else if (t == Terrain.Mountain && r < 0.14) res = 4;
                }
                else if (t is Terrain.Forest or Terrain.Tundra) { if (r < 0.012) res = 3; }
                else if (t is Terrain.Grass or Terrain.Desert) { if (r < 0.006) res = 1; }
                w.Res[i] = res;
                if (res != 0) w.ResAmount[i] = (ushort)(60 + rng.Next(80));

                double shade = t <= Terrain.Shallow
                    ? 0.72 + 0.4 * Math.Clamp((h - qMin) / (q44 - qMin), 0, 1)
                    : 0.84 + 0.3 * Math.Clamp((h - q44) / (q97 - q44), 0, 1);
                w.Shade[i] = (float)(shade * (0.96 + rng.NextDouble() * 0.08));
            }

        CarveRivers(w, height, q84, rng);
    }

    /// <summary>
    /// Rivers rise on high ground and run downhill, always to the lowest neighbour not yet visited, until they reach
    /// the sea or join another river. A river that cannot find its way down within a short climb is abandoned.
    /// Each river tile records where its water goes next and how much river has gathered above it.
    /// </summary>
    static void CarveRivers(World w, double[] height, double highland, SimRng rng)
    {
        const int W = World.W, H = World.H;
        var sources = Enumerable.Range(0, World.N).Where(i => height[i] > highland && w.Terr[i] > (byte)Terrain.Shallow).ToList();
        int want = 10 + rng.Next(5), made = 0;
        for (int attempt = 0; attempt < 80 && made < want && sources.Count > 0; attempt++)
        {
            int start = sources[rng.Next(sources.Count)];
            if (w.RiverNext[start] != -1 || NearRiver(w, start, 3)) continue;
            var course = new List<int> { start };
            var seen = new HashSet<int> { start };
            int cur = start, climbs = 0;
            bool reached = false;
            while (course.Count < 140)
            {
                int x = cur % W, y = cur / W, best = -1;
                foreach (int j in new[] { cur - 1, cur + 1, cur - W, cur + W })
                {
                    if (j < 0 || j >= World.N || seen.Contains(j) || (j == cur - 1 && x == 0) || (j == cur + 1 && x == W - 1)) continue;
                    if (best < 0 || height[j] < height[best]) best = j;
                }
                if (best < 0) break;
                if (height[best] > height[cur] && ++climbs > 6) break; // stuck in a hollow
                if (w.Terr[best] <= (byte)Terrain.Shallow || w.RiverNext[best] != -1) { course.Add(best); reached = true; break; }
                course.Add(best);
                seen.Add(best);
                cur = best;
            }
            if (!reached || course.Count < 9) continue;
            for (int k = 0; k < course.Count - 1; k++) w.RiverNext[course[k]] = course[k + 1];
            made++;
        }
        // How much river flows through each tile, so rivers widen as they go.
        foreach (int i in Enumerable.Range(0, World.N).Where(i => w.RiverNext[i] != -1))
        {
            int cur = i, steps = 0;
            while (cur >= 0 && w.RiverNext[cur] != -1 && steps++ < 300)
            {
                w.RiverFlow[cur] = (byte)Math.Min(255, w.RiverFlow[cur] + 1);
                cur = w.RiverNext[cur];
            }
        }
    }

    static bool NearRiver(World w, int i, int r)
    {
        int x = i % World.W, y = i / World.W;
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
                if (World.InBounds(x + dx, y + dy) && w.RiverNext[World.Idx(x + dx, y + dy)] != -1) return true;
        return false;
    }

    static double Quantile(double[] values, double q)
    {
        var sorted = (double[])values.Clone();
        Array.Sort(sorted);
        return sorted[(int)Math.Floor(q * (sorted.Length - 1))];
    }
}
