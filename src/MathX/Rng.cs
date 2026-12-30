using System;

namespace InfiniteCity.MathX;

/// <summary>
/// Deterministic seeded pseudo-random generator (SplitMix64 stream).
/// Each logical stream must be seeded from its own stable hash so that
/// generation never depends on call order, thread scheduling, or shared state.
/// </summary>
public struct Rng
{
    private ulong _state;

    public Rng(ulong seed)
    {
        _state = seed;
    }

    public Rng(ulong worldSeed, ulong a, ulong b) : this(Hash64.Combine(worldSeed, a, b)) { }
    public Rng(ulong worldSeed, ulong a, ulong b, ulong c) : this(Hash64.Combine(worldSeed, a, b, c)) { }
    public Rng(ulong streamSeed, ulong salt) : this(Hash64.Mix(streamSeed ^ (salt * 0x9E3779B97F4A7C15UL))) { }

    /// <summary>Raw 64-bit value. Advances the stream.</summary>
    public ulong NextULong()
    {
        _state += 0x9E3779B97F4A7C15UL;
        return Hash64.Mix(_state);
    }

    /// <summary>Uniform double in [0,1).</summary>
    public double NextDouble()
    {
        return Hash64.ToDouble01(NextULong());
    }

    /// <summary>Uniform double in [min,max).</summary>
    public double Range(double min, double max)
    {
        return min + (max - min) * NextDouble();
    }

    /// <summary>Uniform int in [min,max] inclusive.</summary>
    public int Range(int min, int max)
    {
        if (max <= min) return min;
        return min + (int)(NextDouble() * (max - min + 1));
    }

    /// <summary>True with probability p.</summary>
    public bool Chance(double p)
    {
        return NextDouble() < p;
    }

    /// <summary>Approximate normal distribution (mean 0, stddev 1) via central limit; deterministic.</summary>
    public double NextNormal()
    {
        double s = 0.0;
        s += NextDouble() * 2 - 1;
        s += NextDouble() * 2 - 1;
        s += NextDouble() * 2 - 1;
        return s * 0.6667;
    }
}
