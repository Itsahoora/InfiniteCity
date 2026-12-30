using System;
using System.Text;

namespace InfiniteCity.MathX;

/// <summary>
/// Stable, platform-independent 64-bit hashing for deterministic world generation.
/// Based on SplitMix64 (public domain, Stella/SplitMix reference implementation).
/// Never use object.GetHashCode() for generation - it is randomized per process.
/// </summary>
public static class Hash64
{
    private const ulong Prime1 = 0x9E3779B97F4A7C15UL;
    private const ulong Prime2 = 0xBF58476D1CE4E5B9UL;
    private const ulong Prime3 = 0x94D049BB133111EBUL;

    /// <summary>SplitMix64 finalizer: maps a 64-bit integer to a well-distributed 64-bit integer.</summary>
    public static ulong Mix(ulong x)
    {
        x += Prime1;
        x = (x ^ (x >> 30)) * Prime2;
        x = (x ^ (x >> 27)) * Prime3;
        return x ^ (x >> 31);
    }

    /// <summary>Combine a world seed with two integer coordinates (grid index, key id, etc.).</summary>
    public static ulong Combine(ulong seed, ulong a, ulong b)
    {
        ulong h = Mix(seed ^ 0x27D4EB2F165667C5UL);
        h = Mix(h ^ (a + Prime1));
        h = Mix(h ^ (b * Prime2 + 0x165667B19E3779F9UL));
        return h;
    }

    /// <summary>Combine seed with three integers.</summary>
    public static ulong Combine(ulong seed, ulong a, ulong b, ulong c)
    {
        ulong h = Mix(seed ^ 0x27D4EB2F165667C5UL);
        h = Mix(h ^ (a + Prime1));
        h = Mix(h ^ (b * Prime2 + 0x165667B19E3779F9UL));
        h = Mix(h ^ (c * 0xC2B2AE3D27D4EB4FUL + 0x85EBCA6B2F1613C7UL));
        return h;
    }

    /// <summary>Combine seed with four integers.</summary>
    public static ulong Combine(ulong seed, ulong a, ulong b, ulong c, ulong d)
    {
        ulong h = Mix(seed ^ 0x27D4EB2F165667C5UL);
        h = Mix(h ^ (a + Prime1));
        h = Mix(h ^ (b * Prime2 + 0x165667B19E3779F9UL));
        h = Mix(h ^ (c * 0xC2B2AE3D27D4EB4FUL + 0x85EBCA6B2F1613C7UL));
        h = Mix(h ^ (d * 0x9E3779B185EBCA87UL + 0x27D4EB2F165667C5UL));
        return h;
    }

    /// <summary>Deterministic double in [0,1) from a 64-bit hash (53-bit mantissa precision).</summary>
    public static double ToDouble01(ulong h)
    {
        return (h >> 11) * (1.0 / 9007199254740992.0);
    }

    /// <summary>Deterministic double in [-1,1).</summary>
    public static double ToDoubleSym(ulong h)
    {
        return ToDouble01(h) * 2.0 - 1.0;
    }

    /// <summary>Hash a string seed into a 64-bit world seed (FNV-1a 64). Deterministic across runs/platforms.</summary>
    public static ulong SeedFromString(string text)
    {
        if (string.IsNullOrEmpty(text)) return Mix((ulong)DateTime.UtcNow.Ticks);
        // If the seed is a plain 64-bit integer, use it verbatim so numeric seeds behave intuitively.
        if (ulong.TryParse(text.Trim(), out ulong parsed)) return parsed;
        ulong h = 14695981039346656037UL;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        foreach (byte b in bytes)
        {
            h ^= b;
            h *= 1099511628211UL;
        }
        return h;
    }
}
