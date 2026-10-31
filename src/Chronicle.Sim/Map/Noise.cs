using Chronicle.Sim.Core;

namespace Chronicle.Sim.Map;

/// <summary>Seeded 2D value noise with fractal sums, as used by the web prototype.</summary>
public sealed class ValueNoise
{
    readonly byte[] perm = new byte[512];
    readonly double[] values = new double[256];

    public ValueNoise(SimRng rng)
    {
        var p = new int[256];
        for (int i = 0; i < 256; i++) p[i] = i;
        for (int i = 255; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (p[i], p[j]) = (p[j], p[i]);
        }
        for (int i = 0; i < 512; i++) perm[i] = (byte)p[i & 255];
        for (int i = 0; i < 256; i++) values[i] = rng.NextDouble();
    }

    double Hash(int x, int y) => values[perm[perm[x & 255] + (y & 255)]];

    static double Smooth(double t) => t * t * (3 - 2 * t);

    public double Sample(double x, double y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double xf = Smooth(x - xi), yf = Smooth(y - yi);
        double a = Hash(xi, yi), b = Hash(xi + 1, yi), c = Hash(xi, yi + 1), d = Hash(xi + 1, yi + 1);
        return a + (b - a) * xf + (c - a) * yf + (a - b - c + d) * xf * yf;
    }

    public double Fbm(double x, double y, int octaves)
    {
        double amp = 1, freq = 1, sum = 0, norm = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += Sample(x * freq, y * freq) * amp;
            norm += amp;
            amp *= 0.5;
            freq *= 2;
        }
        return sum / norm;
    }
}
