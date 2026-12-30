using System;
using Godot;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>
/// Environmental maps: districts, water, building density/height variation.
/// All sampling is pure: results depend only on (seed, coordinates).
/// FastNoiseLite instances are configured once (on the main thread when a world
/// is created) and are read-only afterwards; sampling itself is stateless and
/// thread-safe. No SceneTree access happens here.
/// </summary>
public sealed class WorldMaps
{
    public readonly ulong Seed;

    // Noise fields
    private readonly FastNoiseLite _river;      // ridged: |n| near 0 = river center
    private readonly FastNoiseLite _riverWide;  // widens rivers into lakes/deltas
    private readonly FastNoiseLite _park;
    private readonly FastNoiseLite _industrial;
    private readonly FastNoiseLite _height;     // building height variation
    private readonly FastNoiseLite _density;     // building fill variation
    private readonly FastNoiseLite _warp;        // district boundary wobble
    private readonly FastNoiseLite _veg;        // vegetation density in parks

    public const double CoreCell = 1600.0;   // downtown core lattice size (m)
    public const double RiverScale = 950.0; // characteristic river width scale (m)

    public WorldMaps(ulong seed)
    {
        Seed = seed;

        _river = MakeNoise(seed, 101, 1.0 / RiverScale, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.5f);
        _riverWide = MakeNoise(seed, 102, 1.0 / 700.0, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.5f);
        _park = MakeNoise(seed, 103, 1.0 / 380.0, FastNoiseLite.NoiseTypeEnum.Simplex, 3, 0.5f);
        _industrial = MakeNoise(seed, 104, 1.0 / 520.0, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.55f);
        _height = MakeNoise(seed, 105, 1.0 / 620.0, FastNoiseLite.NoiseTypeEnum.Simplex, 3, 0.5f);
        _density = MakeNoise(seed, 106, 1.0 / 300.0, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.5f);
        _warp = MakeNoise(seed, 107, 1.0 / 430.0, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.5f);
        _veg = MakeNoise(seed, 108, 1.0 / 90.0, FastNoiseLite.NoiseTypeEnum.Simplex, 2, 0.5f);
    }

    private static FastNoiseLite MakeNoise(ulong seed, uint id, double freq,
        FastNoiseLite.NoiseTypeEnum type, int octaves, float gain)
    {
        int noiseSeed = (int)(Hash64.Mix(seed ^ (0xB5026F5AA96619C9UL + id)) & 0x7FFFFFFF);
        return new FastNoiseLite
        {
            Seed = noiseSeed,
            NoiseType = type,
            Frequency = (float)freq,
            FractalOctaves = octaves,
            FractalGain = gain,
            FractalLacunarity = 2.1f
        };
    }

    // ------------------------------------------------------------------
    // Water
    // ------------------------------------------------------------------

    /// <summary>River/lake field: water exists where this returns true. Smooth near boundaries.</summary>
    public bool WaterAt(double x, double z)
    {
        double n = Math.Abs((double)_river.GetNoise2D((float)x, (float)z));
        double wide = (double)_riverWide.GetNoise2D((float)x, (float)z);
        double thr = 0.052 + 0.055 * Math.Max(0.0, wide);
        return n < thr;
    }

    /// <summary>Water depth in meters at a position (0 on land).</summary>
    public double WaterDepth(double x, double z)
    {
        double n = Math.Abs((double)_river.GetNoise2D((float)x, (float)z));
        double wide = (double)_riverWide.GetNoise2D((float)x, (float)z);
        double thr = 0.052 + 0.055 * Math.Max(0.0, wide);
        if (n >= thr) return 0.0;
        double t = 1.0 - n / thr;              // 0 at shore, 1 at river center
        return t * t * 4.2;                     // up to ~4.2 m deep at center
    }

    // ------------------------------------------------------------------
    // Districts
    // ------------------------------------------------------------------

    /// <summary>Distance to nearest downtown core center, normalized (0 = at core).</summary>
    public double CoreDistance(double x, double z)
    {
        double cx = Math.Floor(x / CoreCell);
        double cz = Math.Floor(z / CoreCell);
        double best = double.MaxValue;
        for (int i = -1; i <= 1; i++)
        {
            for (int j = -1; j <= 1; j++)
            {
                double bx = (cx + i) * CoreCell;
                double bz = (cz + j) * CoreCell;
                ulong h = Hash64.Combine(Seed, 528302, (ulong)(long)(cx + i), (ulong)(long)(cz + j));
                var r = new Rng(h);
                double px = bx + r.Range(0.22, 0.78) * CoreCell;
                double pz = bz + r.Range(0.22, 0.78) * CoreCell;
                double dx = x - px, dz = z - pz;
                double d = Math.Sqrt(dx * dx + dz * dz);
                if (d < best) best = d;
            }
        }
        double nd = best / CoreCell;
        // Organic boundary wobble
        nd += 0.035 * (double)_warp.GetNoise2D((float)x, (float)z);
        return Math.Max(0.0, nd);
    }

    public DistrictType DistrictAt(double x, double z)
    {
        if (WaterAt(x, z)) return DistrictType.Water;

        double core = CoreDistance(x, z);
        if (core < 0.058) return DistrictType.Downtown;
        if (core < 0.125) return DistrictType.Commercial;

        double park = (double)_park.GetNoise2D((float)x, (float)z);
        if (core > 0.16 && park > 0.34) return DistrictType.Park;

        double ind = (double)_industrial.GetNoise2D((float)x, (float)z);
        if (core > 0.21 && ind > 0.24) return DistrictType.Industrial;

        return DistrictType.Residential;
    }

    // ------------------------------------------------------------------
    // Variation fields
    // ------------------------------------------------------------------

    /// <summary>Multiplicative height factor 0.45..1.35 (spatially smooth).</summary>
    public double HeightFactor(double x, double z)
    {
        double n = (double)_height.GetNoise2D((float)x, (float)z);
        double core = CoreDistance(x, z);
        double coreBoost = MathUtil.ClampD(1.25 - core, 0.0, 1.0); // up to +25% near core
        return MathUtil.ClampD(0.55 + 0.5 * (n * 0.5 + 0.5) + 0.5 * coreBoost, 0.4, 1.45);
    }

    /// <summary>Lot occupancy factor 0..1 (spatially smooth, adds city texture).</summary>
    public double DensityFactor(double x, double z)
    {
        double n = (double)_density.GetNoise2D((float)x, (float)z);
        return MathUtil.ClampD(0.5 + 0.5 * n, 0.0, 1.0);
    }

    /// <summary>Vegetation density 0..1 for park interiors.</summary>
    public double VegDensity(double x, double z)
    {
        double n = (double)_veg.GetNoise2D((float)x, (float)z);
        return MathUtil.ClampD(0.45 + 0.55 * n, 0.0, 1.0);
    }
}
