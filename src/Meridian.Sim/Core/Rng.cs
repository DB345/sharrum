namespace Meridian.Sim.Core;

/// <summary>
/// The simulation's only source of randomness: xoshiro256** seeded with SplitMix64.
/// Fully deterministic, and its state is serializable so save/load continues the same stream.
/// </summary>
public sealed class Rng
{
    private ulong _s0, _s1, _s2, _s3;

    public Rng(ulong seed) => Reseed(seed);

    private Rng() { }

    /// <summary>Restores an RNG from a saved state.</summary>
    public static Rng FromState(RngState state)
    {
        if ((state.S0 | state.S1 | state.S2 | state.S3) == 0) throw new ArgumentException("RNG state cannot be all zeros.");
        return new Rng { _s0 = state.S0, _s1 = state.S1, _s2 = state.S2, _s3 = state.S3 };
    }

    public RngState GetState() => new(_s0, _s1, _s2, _s3);

    public void Reseed(ulong seed)
    {
        ulong x = seed;
        _s0 = SplitMix64(ref x);
        _s1 = SplitMix64(ref x);
        _s2 = SplitMix64(ref x);
        _s3 = SplitMix64(ref x);
    }

    private static ulong SplitMix64(ref ulong x)
    {
        ulong z = x += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static ulong Rotl(ulong x, int k) => (x << k) | (x >> (64 - k));

    public ulong NextULong()
    {
        ulong result = Rotl(_s1 * 5, 7) * 9;
        ulong t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = Rotl(_s3, 45);
        return result;
    }

    /// <summary>Uniform integer in [0, maxExclusive). Unbiased (Lemire's method).</summary>
    public int NextInt(int maxExclusive)
    {
        if (maxExclusive <= 0) throw new ArgumentOutOfRangeException(nameof(maxExclusive), "Must be positive.");
        return (int)NextBounded((ulong)maxExclusive);
    }

    /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive) throw new ArgumentOutOfRangeException(nameof(maxExclusive), "max must exceed min.");
        return minInclusive + (int)NextBounded((ulong)((long)maxExclusive - minInclusive));
    }

    private ulong NextBounded(ulong bound)
    {
        ulong x = NextULong();
        UInt128 m = (UInt128)x * bound;
        ulong low = (ulong)m;
        if (low < bound)
        {
            ulong threshold = (0UL - bound) % bound;
            while (low < threshold)
            {
                x = NextULong();
                m = (UInt128)x * bound;
                low = (ulong)m;
            }
        }
        return (ulong)(m >> 64);
    }

    /// <summary>Uniform double in [0, 1) with 53 bits of precision.</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Uniform double in [min, max).</summary>
    public double NextDouble(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>True with probability p (clamped to [0, 1]).</summary>
    public bool Chance(double p) => p >= 1.0 || (p > 0.0 && NextDouble() < p);

    /// <summary>Picks a uniformly random element. The list order must itself be stable (sorted by ID).</summary>
    public T Pick<T>(IReadOnlyList<T> items)
    {
        if (items.Count == 0) throw new ArgumentException("Cannot pick from an empty list.", nameof(items));
        return items[NextInt(items.Count)];
    }

    /// <summary>
    /// Creates an independent child stream from this RNG's current state and a salt, without advancing this RNG.
    /// Useful for per-entity streams that must not shift when other entities draw numbers.
    /// </summary>
    public Rng Derive(ulong salt)
    {
        ulong x = _s0 ^ Rotl(_s1, 13) ^ Rotl(_s2, 29) ^ Rotl(_s3, 47) ^ (salt * 0xD1B54A32D192ED03UL);
        return new Rng(x);
    }
}

public readonly record struct RngState(ulong S0, ulong S1, ulong S2, ulong S3);
