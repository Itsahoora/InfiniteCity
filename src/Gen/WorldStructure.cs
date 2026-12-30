using System;
using System.Collections.Generic;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>
/// Global road network and block structure. Every function is a pure mapping from
/// (seed, integer grid indices) to geometry, so any chunk can be generated
/// independently, in any order, on any thread, and always produce identical,
/// border-consistent results.
///
/// Layout model:
///  - Avenues: continuous axis-aligned lines at irregular (hashed) spacing (~320m, jitter +-44m).
///  - Superblock (i,j): the region between avenues i/i+1 (X) and j/j+1 (Z).
///  - Local streets: deterministic subdivision inside each superblock, terminating
///    at avenue edges (staggered T-junctions arise naturally between rows).
///  - Intersections are owned by exactly one superblock (center-in-cell rule),
///    so they are never generated twice.
/// </summary>
public sealed class WorldStructure
{
    public const double AvenueSpacing = 320.0;
    public const double AvenueJitter = 44.0;
    public const double ChunkSize = 128.0;
    public const double MaxRoadHalf = 12.0;   // largest possible half-width + margin

    public readonly ulong Seed;
    private readonly WorldMaps _maps;

    public WorldStructure(ulong seed, WorldMaps maps)
    {
        Seed = seed;
        _maps = maps;
    }

    // ------------------------------------------------------------------
    // Avenues
    // ------------------------------------------------------------------

    public double AvenueX(int i) =>
        i * AvenueSpacing + Hash64.ToDoubleSym(Hash64.Combine(Seed, 7717, (ulong)(long)i)) * AvenueJitter;

    public double AvenueZ(int j) =>
        j * AvenueSpacing + Hash64.ToDoubleSym(Hash64.Combine(Seed, 8829, (ulong)(long)j)) * AvenueJitter;

    public double AvenueHalfWidth(int i) =>
        8.0 + 3.0 * Hash64.ToDouble01(Hash64.Combine(Seed, 9931, (ulong)(long)i)); // 8..11 m

    public double AvenueHalfDepth(int j) =>
        8.0 + 3.0 * Hash64.ToDouble01(Hash64.Combine(Seed, 9933, (ulong)(long)j)); // 8..11 m

    public int StripIndexAt(double x)
    {
        int i = (int)Math.Floor(x / AvenueSpacing);
        // Jitter is far below half spacing, so at most one step of adjustment is needed.
        while (AvenueX(i + 1) <= x) i++;
        while (AvenueX(i) > x) i--;
        return i;
    }

    public int RowIndexAt(double z)
    {
        int j = (int)Math.Floor(z / AvenueSpacing);
        while (AvenueZ(j + 1) <= z) j++;
        while (AvenueZ(j) > z) j--;
        return j;
    }

    // ------------------------------------------------------------------
    // Superblocks and local streets
    // ------------------------------------------------------------------

    /// <summary>A vertical (constant-x) road segment.</summary>
    public readonly struct VSeg
    {
        public readonly double X, HalfW, Z0, Z1;
        public readonly bool Avenue;
        public readonly int LineId;    // avenue index or street hash key
        public VSeg(double x, double halfW, double z0, double z1, bool avenue, int lineId)
        { X = x; HalfW = halfW; Z0 = z0; Z1 = z1; Avenue = avenue; LineId = lineId; }
    }

    /// <summary>A horizontal (constant-z) road segment.</summary>
    public readonly struct HSeg
    {
        public readonly double Z, HalfD, X0, X1;
        public readonly bool Avenue;
        public readonly int LineId;
        public HSeg(double z, double halfD, double x0, double x1, bool avenue, int lineId)
        { Z = z; HalfD = halfD; X0 = x0; X1 = x1; Avenue = avenue; LineId = lineId; }
    }

    /// <summary>Intersection rectangle owned by a superblock.</summary>
    public readonly struct Crossing
    {
        public readonly double X, Z, HalfW, HalfD; // halfW along X, halfD along Z
        public readonly bool HasLights;           // traffic lights present
        public readonly ulong Key;                // stable identity for simulation
        public Crossing(double x, double z, double hw, double hd, bool lights, ulong key)
        { X = x; Z = z; HalfW = hw; HalfD = hd; HasLights = lights; Key = key; }
    }

    /// <summary>Cached structure data for one superblock.</summary>
    public sealed class Superblock
    {
        public int I, J;
        public double X0, X1, Z0, Z1;                 // avenue center lines bounding the block
        public double HX0, HX1, HZ0, HZ1;             // avenue half widths at those lines
        public double InX0, InX1, InZ0, InZ1;         // inner (road-edge) bounds
        public VSeg[] Verticals;                      // avenue pieces + street segments inside
        public HSeg[] Horizontals;
        public Crossing[] Crossings;                  // owned by this superblock
        public DistrictType District;
    }

    private readonly Dictionary<long, Superblock> _sbCache = new();
    private readonly object _sbLock = new();

    public Superblock GetSuperblock(int i, int j)
    {
        long key = ((long)i << 32) ^ (uint)j;
        lock (_sbLock)
        {
            if (_sbCache.TryGetValue(key, out Superblock sb)) return sb;
        }
        Superblock built = BuildSuperblock(i, j);
        lock (_sbLock)
        {
            _sbCache[key] = built;
        }
        // Bounded cache: superblocks are tiny; the cache is pruned by the streamer
        // indirectly through world lifetime. Hard cap for safety on long sessions:
        if (_sbCache.Count > 4096)
        {
            lock (_sbLock) { _sbCache.Clear(); }
        }
        return built;
    }

    private Superblock BuildSuperblock(int i, int j)
    {
        var sb = new Superblock
        {
            I = i, J = j,
            X0 = AvenueX(i), X1 = AvenueX(i + 1),
            Z0 = AvenueZ(j), Z1 = AvenueZ(j + 1),
            HX0 = AvenueHalfWidth(i), HX1 = AvenueHalfWidth(i + 1),
            HZ0 = AvenueHalfDepth(j), HZ1 = AvenueHalfDepth(j + 1)
        };
        sb.InX0 = sb.X0 + sb.HX0; sb.InX1 = sb.X1 - sb.HX1;
        sb.InZ0 = sb.Z0 + sb.HZ0; sb.InZ1 = sb.Z1 - sb.HZ1;

        double cx = (sb.X0 + sb.X1) * 0.5, cz = (sb.Z0 + sb.Z1) * 0.5;
        sb.District = _maps.DistrictAt(cx, cz);

        // --- vertical streets (constant x) ---
        double[] streetX = StreetPositions(i, j, sb, axisVertical: true);
        double[] streetZ = StreetPositions(i, j, sb, axisVertical: false);

        var verts = new List<VSeg>(4 + streetX.Length);
        // Avenue pieces bounding this superblock (full continuous avenues are the
        // union of such pieces across rows; consecutive pieces share endpoints).
        verts.Add(new VSeg(sb.X0, sb.HX0, sb.Z0, sb.Z1, true, i));
        verts.Add(new VSeg(sb.X1, sb.HX1, sb.Z0, sb.Z1, true, i + 1));
        for (int k = 0; k < streetX.Length; k++)
        {
            double hw = StreetHalfWidth(i, j, k, true);
            verts.Add(new VSeg(streetX[k], hw, sb.InZ0, sb.InZ1, false, StreetKey(i, j, k, true)));
        }

        var hors = new List<HSeg>(4 + streetZ.Length);
        hors.Add(new HSeg(sb.Z0, sb.HZ0, sb.X0, sb.X1, true, j));
        hors.Add(new HSeg(sb.Z1, sb.HZ1, sb.X0, sb.X1, true, j + 1));
        for (int k = 0; k < streetZ.Length; k++)
        {
            double hd = StreetHalfWidth(i, j, k, false);
            hors.Add(new HSeg(streetZ[k], hd, sb.InX0, sb.InX1, false, StreetKey(i, j, k, false)));
        }

        sb.Verticals = verts.ToArray();
        sb.Horizontals = hors.ToArray();

        // --- crossings owned by this superblock: vertical with X in [X0, X1), horizontal with Z in [Z0, Z1) ---
        var cross = new List<Crossing>(verts.Count * hors.Count);
        foreach (VSeg v in verts)
        {
            if (v.X < sb.X0 - 1e-9 || v.X >= sb.X1 - 1e-9) continue;
            foreach (HSeg h in hors)
            {
                if (h.Z < sb.Z0 - 1e-9 || h.Z >= sb.Z1 - 1e-9) continue;
                bool lights = v.Avenue || h.Avenue; // every intersection touching an avenue gets lights
                ulong key = Hash64.Combine(Seed, 4441, (ulong)(long)Math.Round(v.X * 4.0), (ulong)(long)Math.Round(h.Z * 4.0));
                cross.Add(new Crossing(v.X, h.Z, v.HalfW, h.HalfD, lights, key));
            }
        }
        sb.Crossings = cross.ToArray();
        return sb;
    }

    private int StreetKey(int i, int j, int k, bool vertical) => (int)(Hash64.Combine(Seed, 6113, (ulong)(long)i, (ulong)(long)j, (ulong)((vertical ? 1u : 2u) << 16 | (uint)k)) & 0x7FFFFFFF);

    private double StreetHalfWidth(int i, int j, int k, bool vertical) =>
        3.8 + 1.4 * Hash64.ToDouble01(Hash64.Combine(Seed, vertical ? 6217u : 6219u, (ulong)(long)i, (ulong)(long)j, (ulong)k));

    /// <summary>
    /// Existing local street positions inside superblock (i,j). Pure function of
    /// (seed, i, j, axis). Streets that fail an existence roll are omitted, which
    /// merges the adjacent cells into one larger block.
    /// </summary>
    private double[] StreetPositions(int i, int j, Superblock sb, bool axisVertical)
    {
        (int min, int max) = DistrictParams.StreetCount(sb.District);
        if (max <= 0) return Array.Empty<double>();

        var rng = new Rng(Seed, axisVertical ? 6311u : 6313u, (ulong)(long)i, (ulong)(long)j);
        int count = rng.Range(min, max);
        if (count <= 0) return Array.Empty<double>();

        double lo = axisVertical ? sb.InX0 : sb.InZ0;
        double hi = axisVertical ? sb.InX1 : sb.InZ1;
        double span = hi - lo;
        if (span < count * 24.0) return Array.Empty<double>(); // superblock too small to subdivide

        // Deterministic partition with a minimum relative gap of 0.13.
        double[] cuts = new double[count];
        for (int k = 0; k < count; k++)
            cuts[k] = 0.10 + 0.80 * rng.NextDouble();
        Array.Sort(cuts);
        // enforce gap
        for (int k = 1; k < count; k++)
            if (cuts[k] - cuts[k - 1] < 0.13) cuts[k] = cuts[k - 1] + 0.13;
        if (cuts[count - 1] > 0.94) // keep space near far avenue
        {
            double shift = cuts[count - 1] - 0.94;
            for (int k = 0; k < count; k++) cuts[k] -= shift * (k + 1) / count;
        }

        var list = new List<double>(count);
        for (int k = 0; k < count; k++)
        {
            // Existence roll per street - omitting one merges neighboring cells.
            ulong eh = Hash64.Combine(Seed, 6413, (ulong)(long)i, (ulong)(long)j,
                (ulong)((axisVertical ? 1u : 2u) << 16 | (uint)k));
            if (Hash64.ToDouble01(eh) < 0.86)
                list.Add(lo + cuts[k] * span);
        }
        return list.ToArray();
    }

    // ------------------------------------------------------------------
    // Road edge lists for block generation
    // ------------------------------------------------------------------

    /// <summary>Sorted road-edge coordinates (X) inside a superblock: block cells lie between consecutive edges.</summary>
    public static double[] BlockEdgesX(Superblock sb)
    {
        var edges = new List<double> { sb.InX0 };
        foreach (VSeg v in sb.Verticals)
        {
            if (v.Avenue) continue;
            edges.Add(v.X - v.HalfW);
            edges.Add(v.X + v.HalfW);
        }
        edges.Add(sb.InX1);
        edges.Sort();
        return edges.ToArray();
    }

    public static double[] BlockEdgesZ(Superblock sb)
    {
        var edges = new List<double> { sb.InZ0 };
        foreach (HSeg h in sb.Horizontals)
        {
            if (h.Avenue) continue;
            edges.Add(h.Z - h.HalfD);
            edges.Add(h.Z + h.HalfD);
        }
        edges.Add(sb.InZ1);
        edges.Sort();
        return edges.ToArray();
    }
}
