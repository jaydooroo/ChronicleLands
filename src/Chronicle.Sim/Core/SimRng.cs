namespace Chronicle.Sim.Core;

/// <summary>
/// xoshiro256** seeded through splitmix64. Every random decision the simulation makes goes through
/// one of these, so a seed plus the god-command log reproduces a world exactly.
/// </summary>
public sealed class SimRng
{
    ulong s0, s1, s2, s3;

    public SimRng(ulong seed)
    {
        ulong x = seed;
        s0 = SplitMix(ref x);
        s1 = SplitMix(ref x);
        s2 = SplitMix(ref x);
        s3 = SplitMix(ref x);
    }

    static ulong SplitMix(ref ulong x)
    {
        ulong z = x += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    static ulong Rotl(ulong x, int k) => (x << k) | (x >> (64 - k));

    /// <summary>Summary of the internal state without advancing it, for determinism checks.</summary>
    public ulong Fingerprint => s0 ^ Rotl(s1, 16) ^ Rotl(s2, 32) ^ Rotl(s3, 48);

    public ulong NextU64()
    {
        ulong result = Rotl(s1 * 5, 7) * 9;
        ulong t = s1 << 17;
        s2 ^= s0;
        s3 ^= s1;
        s1 ^= s2;
        s0 ^= s3;
        s2 ^= t;
        s3 = Rotl(s3, 45);
        return result;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double NextDouble() => (NextU64() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>Uniform integer in [0, max).</summary>
    public int Next(int max) => (int)(NextDouble() * max);

    public bool Chance(double p) => NextDouble() < p;

    public double Range(double min, double max) => min + NextDouble() * (max - min);

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(items.Count)];
}
