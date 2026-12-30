using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>Scratch accumulator for one chunk generation job. Worker-thread only.</summary>
public sealed class GenCtx
{
    public ulong Seed;
    public WorldMaps Maps;
    public double X0, Z0, X1, Z1;
    public int Lod;                       // 0 = full, 2 = far/impostor
    public bool Far => Lod != 0;

    public MeshData Surfaces = new();
    public MeshData Markings = new();
    public MeshData Water = new();
    public MeshData Impostors = new();
    public MeshData Collision = new();
    public List<MMInstance> Buildings = new(128);
    public List<MMInstance> RoofProps = new(128);
    public List<MMInstance> RoofCyls = new(64);
    public List<MMInstance> Trees = new(64);
    public List<MMInstance> Lamps = new(64);
    public List<MMInstance> Emissives = new(8);
    public List<MMInstance> ParkedCars = new(64);
    public List<LampLightPos> LampLights = new(64);
    public List<Aabb> CollisionBoxes = new(128);
    public List<BuildingGen.BoxSpec> BoxPool = new(8);
    public float MaxHeight;

    public void Reset(ulong seed, WorldMaps maps, double x0, double z0, double x1, double z1, int lod)
    {
        Seed = seed; Maps = maps; X0 = x0; Z0 = z0; X1 = x1; Z1 = z1; Lod = lod; MaxHeight = 0;
        Surfaces.ClearFast(); Markings.ClearFast(); Water.ClearFast(); Impostors.ClearFast(); Collision.ClearFast();
        Buildings.Clear(); RoofProps.Clear(); RoofCyls.Clear(); Trees.Clear(); Lamps.Clear();
        Emissives.Clear(); ParkedCars.Clear(); LampLights.Clear(); CollisionBoxes.Clear(); BoxPool.Clear();
        foreach (MeshData md in new[] { Surfaces, Markings, Water, Impostors, Collision })
        {
            md.SetClip(x0, z0, x1, z1);
            md.SetOrigin(x0, z0);
        }
    }
}

/// <summary>
/// The deterministic chunk generation pipeline. Pure: no SceneTree access, no shared
/// mutable state; everything derives from (seed, global coordinates).
/// </summary>
public static class ChunkGen
{
    public const double ChunkSize = WorldStructure.ChunkSize;
    public const double GroundStep = 4.0;
    public const double FarGroundStep = 16.0;

    public static readonly Color Asphalt = new(0.062f, 0.063f, 0.068f);
    public static readonly Color AsphaltCross = new(0.075f, 0.076f, 0.082f);
    public static readonly Color PaintWhite = new(0.82f, 0.82f, 0.80f);
    public static readonly Color PaintYellow = new(0.75f, 0.62f, 0.12f);
    public static readonly Color BridgeDeck = new(0.32f, 0.33f, 0.35f);
    public static readonly Color RailingCol = new(0.20f, 0.21f, 0.24f);
    public static readonly Color PillarCol = new(0.36f, 0.36f, 0.37f);
    public static readonly Color WaterTint = new(0.06f, 0.14f, 0.17f);

    private static readonly double[] DistrictColors =
    {
        0.30, 0.30, 0.32,   // Downtown - concrete
        0.33, 0.33, 0.34,   // Commercial - concrete
        0.24, 0.31, 0.14,   // Residential - yards
        0.35, 0.32, 0.27,   // Industrial - packed dirt
        0.20, 0.29, 0.12,   // Park - grass
        0.05, 0.09, 0.13    // Water - deep bed (rarely used)
    };

    /// <summary>Generate one chunk. Thread-safe: creates and uses only local state.</summary>
    public static ChunkResult Generate(WorldStructure structure, WorldMaps maps, long cx, long cz, int lod)
    {
        var sw = Stopwatch.StartNew();
        double x0 = cx * ChunkSize, z0 = cz * ChunkSize;
        var ctx = new GenCtx();
        ctx.Reset(structure.Seed, maps, x0, z0, x0 + ChunkSize, z0 + ChunkSize, lod);

        EmitGround(ctx);
        EmitWater(ctx);

        // Enumerate superblocks overlapping the chunk (expanded by road width margin).
        int iMin = structure.StripIndexAt(x0 - WorldStructure.MaxRoadHalf);
        int iMax = structure.StripIndexAt(x0 + ChunkSize + WorldStructure.MaxRoadHalf);
        int jMin = structure.RowIndexAt(z0 - WorldStructure.MaxRoadHalf);
        int jMax = structure.RowIndexAt(z0 + ChunkSize + WorldStructure.MaxRoadHalf);

        for (int i = iMin; i <= iMax; i++)
        {
            for (int j = jMin; j <= jMax; j++)
            {
                var sb = structure.GetSuperblock(i, j);
                if (sb.X1 + WorldStructure.MaxRoadHalf <= x0 || sb.X0 - WorldStructure.MaxRoadHalf >= x0 + ChunkSize ||
                    sb.Z1 + WorldStructure.MaxRoadHalf <= z0 || sb.Z0 - WorldStructure.MaxRoadHalf >= z0 + ChunkSize)
                    continue;

                EmitRoads(ctx, sb);
                foreach (ref readonly WorldStructure.Crossing cr in sb.Crossings.AsSpan())
                {
                    // Crossing QUADS are surface-type: every overlapping chunk emits its
                    // clipped part (no gaps at chunk borders). Poles remain point-owned.
                    if (cr.X + cr.HalfW > x0 && cr.X - cr.HalfW < x0 + ChunkSize &&
                        cr.Z + cr.HalfD > z0 && cr.Z - cr.HalfD < z0 + ChunkSize)
                    {
                        EmitCrossing(ctx, in cr);
                    }
                    PropGen.EmitTrafficLights(ctx, in cr);
                }

                double[] ex = WorldStructure.BlockEdgesX(sb);
                double[] ez = WorldStructure.BlockEdgesZ(sb);
                for (int bi = 0; bi + 1 < ex.Length; bi++)
                {
                    for (int bj = 0; bj + 1 < ez.Length; bj++)
                    {
                        double bx0 = ex[bi], bx1 = ex[bi + 1];
                        double bz0 = ez[bj], bz1 = ez[bj + 1];
                        if (bx1 <= x0 || bx0 >= x0 + ChunkSize || bz1 <= z0 || bz0 >= z0 + ChunkSize) continue;
                        BlockGen.Emit(ctx, sb, bx0, bz0, bx1, bz1);
                    }
                }
            }
        }

        sw.Stop();
        ulong hash = ComputeHash(ctx);
        return new ChunkResult(cx, cz, structure.Seed, lod, sw.Elapsed.TotalMilliseconds,
            ctx.Surfaces, ctx.Markings, ctx.Water, ctx.Impostors,
            ctx.Buildings, ctx.RoofProps, ctx.RoofCyls, ctx.Trees, ctx.Lamps, ctx.Emissives, ctx.ParkedCars,
            ctx.LampLights, CollisionTriangles(ctx), new List<Aabb>(ctx.CollisionBoxes),
            ctx.MaxHeight, hash);
    }

    // ------------------------------------------------------------------
    // Ground
    // ------------------------------------------------------------------

    private static void EmitGround(GenCtx ctx)
    {
        double step = ctx.Far ? FarGroundStep : GroundStep;
        int n = (int)Math.Round(ChunkSize / step);       // cells per axis
        int s = n + 1;                                   // samples per axis

        // District colors on a coarse grid, bilinearly blended.
        int dStep = Math.Max(1, n / 4);
        int ds = n / dStep + 2;
        var dcol = new double[ds * ds * 3];
        for (int i = 0; i < ds; i++)
        {
            for (int j = 0; j < ds; j++)
            {
                double gx = ctx.X0 + i * dStep * step, gz = ctx.Z0 + j * dStep * step;
                var d = ctx.Maps.DistrictAt(gx, gz);
                int idx = (i * ds + j) * 3;
                dcol[idx] = DistrictColors[(int)d * 3];
                dcol[idx + 1] = DistrictColors[(int)d * 3 + 1];
                dcol[idx + 2] = DistrictColors[(int)d * 3 + 2];
            }
        }

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double gx = ctx.X0 + i * step, gz = ctx.Z0 + j * step;
                double dAvg = 0.25 * (ctx.Maps.WaterDepth(gx, gz) + ctx.Maps.WaterDepth(gx + step, gz) +
                                      ctx.Maps.WaterDepth(gx, gz + step) + ctx.Maps.WaterDepth(gx + step, gz + step));
                // District color (bilinear over the coarse grid)
                double fx = (double)i / dStep, fz = (double)j / dStep;
                int i0 = (int)fx, j0 = (int)fz;
                double tx = fx - i0, tz = fz - j0;
                int c00 = (Math.Min(i0, ds - 1) * ds + Math.Min(j0, ds - 1)) * 3;
                int c10 = (Math.Min(i0 + 1, ds - 1) * ds + Math.Min(j0, ds - 1)) * 3;
                int c01 = (Math.Min(i0, ds - 1) * ds + Math.Min(j0 + 1, ds - 1)) * 3;
                int c11 = (Math.Min(i0 + 1, ds - 1) * ds + Math.Min(j0 + 1, ds - 1)) * 3;
                double r = Bilerp(dcol[c00], dcol[c10], dcol[c01], dcol[c11], tx, tz);
                double g = Bilerp(dcol[c00 + 1], dcol[c10 + 1], dcol[c01 + 1], dcol[c11 + 1], tx, tz);
                double b = Bilerp(dcol[c00 + 2], dcol[c10 + 2], dcol[c01 + 2], dcol[c11 + 2], tx, tz);

                double y = -dAvg;
                Color col;
                if (dAvg > 0.03)
                {
                    double t = Math.Min(dAvg / 3.2, 1.0);
                    double dark = 1.0 - 0.55 * t;
                    col = new Color(
                        (float)(0.30 * (1 - t) + 0.10 * t) * (float)dark + 0.02f,
                        (float)(0.28 * (1 - t) + 0.09 * t) * (float)dark + 0.02f,
                        (float)(0.22 * (1 - t) + 0.07 * t) * (float)dark + 0.02f);
                    y = -(dAvg + 0.25);
                }
                else if (dAvg > 0.005)
                {
                    col = new Color(0.42f, 0.38f, 0.28f); // sandy shore
                }
                else
                {
                    col = new Color((float)r, (float)g, (float)b);
                }

                if (ctx.Far)
                {
                    ctx.Impostors.QuadUp(gx, gz, gx + step, gz + step, y, col);
                }
                else
                {
                    ctx.Surfaces.QuadUp(gx, gz, gx + step, gz + step, y, col);
                    ctx.Collision.QuadUp(gx, gz, gx + step, gz + step, y, col);
                }
            }
        }
    }

    private static double Bilerp(double c00, double c10, double c01, double c11, double tx, double tz)
    {
        double a = c00 + (c10 - c00) * tx;
        double b = c01 + (c11 - c01) * tx;
        return a + (b - a) * tz;
    }

    // ------------------------------------------------------------------
    // Water surface
    // ------------------------------------------------------------------

    private static void EmitWater(GenCtx ctx)
    {
        double step = GroundStep; // water needs finer resolution than far ground
        int n = (int)Math.Round(ChunkSize / step);
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                double gx = ctx.X0 + i * step, gz = ctx.Z0 + j * step;
                double d00 = ctx.Maps.WaterDepth(gx, gz);
                if (d00 <= 0.02) continue;
                double y = -(d00 * 0.45);
                ctx.Water.QuadUp(gx, gz, gx + step, gz + step, y, WaterTint);
            }
        }
    }

    // ------------------------------------------------------------------
    // Roads
    // ------------------------------------------------------------------

    private static void EmitRoads(GenCtx ctx, WorldStructure.Superblock sb)
    {
        foreach (ref readonly WorldStructure.VSeg v in sb.Verticals.AsSpan())
        {
            if (v.X + v.HalfW <= ctx.X0 || v.X - v.HalfW >= ctx.X1) continue;
            if (v.Z1 <= ctx.Z0 || v.Z0 >= ctx.Z1) continue;

            var pieces = ClipExtent(v.Z0, v.Z1, sb.Crossings, vertical: true, segX: v.X, segHalf: v.HalfW);
            foreach (var (lo, hi) in pieces)
            {
                if (hi - lo < 0.05) continue;
                EmitRoadPiece(ctx, vertical: true, v.X, v.HalfW, lo, hi, v.Avenue, v.LineId, sb);
            }
        }
        foreach (ref readonly WorldStructure.HSeg h in sb.Horizontals.AsSpan())
        {
            if (h.Z + h.HalfD <= ctx.Z0 || h.Z - h.HalfD >= ctx.Z1) continue;
            if (h.X1 <= ctx.X0 || h.X0 >= ctx.X1) continue;

            var pieces = ClipExtent(h.X0, h.X1, sb.Crossings, vertical: false, segX: h.Z, segHalf: h.HalfD);
            foreach (var (lo, hi) in pieces)
            {
                if (hi - lo < 0.05) continue;
                EmitRoadPiece(ctx, vertical: false, h.Z, h.HalfD, lo, hi, h.Avenue, h.LineId, sb);
            }
        }
    }

    private static void EmitRoadPiece(GenCtx ctx, bool vertical, double center, double halfW,
        double lo, double hi, bool avenue, int lineId, WorldStructure.Superblock sb)
    {
        double gx = vertical ? center : lo, gz = vertical ? lo : center;
        double ex = vertical ? center : hi, ez = vertical ? hi : center;

        // Surface + collision
        if (ctx.Far)
        {
            EmitFarQuad(ctx, vertical, center, halfW, lo, hi);
        }
        else
        {
            if (vertical)
            {
                ctx.Surfaces.QuadUp(center - halfW, lo, center + halfW, hi, 0.030, Asphalt);
                ctx.Collision.QuadUp(center - halfW, lo, center + halfW, hi, 0.030, Asphalt);
            }
            else
            {
                ctx.Surfaces.QuadUp(lo, center - halfW, hi, center + halfW, 0.030, Asphalt);
                ctx.Collision.QuadUp(lo, center - halfW, hi, center + halfW, 0.030, Asphalt);
            }
            EmitMarkings(ctx, vertical, center, halfW, lo, hi, avenue, lineId);
            EmitBridges(ctx, vertical, center, halfW, lo, hi, lineId);
            double midS = (lo + hi) * 0.5;
            PropGen.EmitParkedCars(ctx, vertical, center, halfW, lo, hi, lineId,
                ctx.Maps.DistrictAt(vertical ? center : midS, vertical ? midS : center));
        }
    }

    private static void EmitFarQuad(GenCtx ctx, bool vertical, double center, double halfW, double lo, double hi)
    {
        if (vertical) ctx.Impostors.QuadUp(center - halfW, lo, center + halfW, hi, 0.030, Asphalt);
        else ctx.Impostors.QuadUp(lo, center - halfW, hi, center + halfW, 0.030, Asphalt);
    }

    /// <summary>Clip a segment extent [lo,hi] against crossing rectangles that lie on its line.</summary>
    private static List<(double lo, double hi)> ClipExtent(double lo, double hi,
        WorldStructure.Crossing[] crossings, bool vertical, double segX, double segHalf)
    {
        var result = new List<(double, double)>(4);
        // Collect removal intervals along the segment axis.
        var cuts = new List<(double a, double b)>();
        foreach (ref readonly WorldStructure.Crossing cr in crossings.AsSpan())
        {
            double crossCenter = vertical ? cr.Z : cr.X;
            double crossHalf = vertical ? cr.HalfD : cr.HalfW;
            double crossOther = vertical ? cr.X : cr.Z;
            double crossOtherHalf = vertical ? cr.HalfW : cr.HalfD;
            // Crossing lies on this line if centers coincide within tolerance.
            if (Math.Abs(crossOther - segX) > crossOtherHalf + segHalf + 1e-9) continue;
            double a = crossCenter - crossHalf - 0.001, b = crossCenter + crossHalf + 0.001;
            if (b <= lo || a >= hi) continue;
            cuts.Add((Math.Max(a, lo), Math.Min(b, hi)));
        }
        cuts.Sort((p, q) => p.a.CompareTo(q.a));
        double cur = lo;
        foreach (var (a, b) in cuts)
        {
            if (a > cur) result.Add((cur, Math.Min(a, hi)));
            cur = Math.Max(cur, b);
        }
        if (cur < hi) result.Add((cur, hi));
        return result;
    }

    // ------------------------------------------------------------------
    // Bridges (where roads cross water)
    // ------------------------------------------------------------------

    private static void EmitBridges(GenCtx ctx, bool vertical, double center, double halfW,
        double lo, double hi, int lineId)
    {
        const double sampleStep = 2.0;
        double wlo = double.NaN, whi = double.NaN;
        for (double s = lo; s < hi; s += sampleStep)
        {
            double px = vertical ? center : s, pz = vertical ? s : center;
            double depth = ctx.Maps.WaterDepth(px, pz);
            bool wet = depth > 0.18;
            if (wet && double.IsNaN(wlo)) { wlo = s - 1.5; whi = s; }
            if (wet) whi = s + sampleStep;
            if (!wet && !double.IsNaN(wlo))
            {
                whi = s + 1.0;
                EmitBridgeSpan(ctx, vertical, center, halfW, wlo, whi, lineId);
                wlo = double.NaN; whi = double.NaN;
            }
        }
        if (!double.IsNaN(wlo) && whi > wlo)
            EmitBridgeSpan(ctx, vertical, center, halfW, wlo, Math.Min(hi, whi), lineId);
    }

    private static void EmitBridgeSpan(GenCtx ctx, bool vertical, double center, double halfW,
        double wlo, double whi, int lineId)
    {
        double w0 = Math.Max(wlo, vertical ? ctx.Z0 : ctx.X0);
        double w1 = Math.Min(whi, vertical ? ctx.Z1 : ctx.X1);
        if (w1 - w0 < 0.2) return;

        // Deck sides + bottom (clip-aware walls/quad)
        if (vertical)
        {
            ctx.Surfaces.Wall(center - halfW, w0, center - halfW, w1, -0.55, 0.03, -1, 0, BridgeDeck);
            ctx.Surfaces.Wall(center + halfW, w0, center + halfW, w1, -0.55, 0.03, 1, 0, BridgeDeck);
            ctx.Surfaces.QuadDown(center - halfW, w0, center + halfW, w1, -0.55, BridgeDeck);
            ctx.Collision.Wall(center - halfW, w0, center - halfW, w1, -0.55, 0.03, 1, 0, BridgeDeck);
            ctx.Collision.Wall(center + halfW, w0, center + halfW, w1, -0.55, 0.03, -1, 0, BridgeDeck);
        }
        else
        {
            ctx.Surfaces.Wall(w0, center - halfW, w1, center - halfW, -0.55, 0.03, 0, -1, BridgeDeck);
            ctx.Surfaces.Wall(w0, center + halfW, w1, center + halfW, -0.55, 0.03, 0, 1, BridgeDeck);
            ctx.Surfaces.QuadDown(w0, center - halfW, w1, center + halfW, -0.55, BridgeDeck);
            ctx.Collision.Wall(w0, center - halfW, w1, center - halfW, -0.55, 0.03, 0, 1, BridgeDeck);
            ctx.Collision.Wall(w0, center + halfW, w1, center + halfW, -0.55, 0.03, 0, -1, BridgeDeck);
        }

        // Railings along both long edges (visual + collision)
        double rInset = 0.12, rH = 1.12;
        if (vertical)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double rx = center + side * (halfW - rInset);
                ctx.Surfaces.Wall(rx - 0.06, w0, rx - 0.06, w1, 0.03, rH, -side, 0, RailingCol);
                ctx.Surfaces.Wall(rx + 0.06, w0, rx + 0.06, w1, 0.03, rH, side, 0, RailingCol);
                ctx.Surfaces.QuadUp(rx - 0.06, w0, rx + 0.06, w1, rH, RailingCol);
                ctx.Collision.Wall(rx, w0, rx, w1, 0.03, rH, -side, 0, RailingCol);
            }
        }
        else
        {
            for (int side = -1; side <= 1; side += 2)
            {
                double rz = center + side * (halfW - rInset);
                ctx.Surfaces.Wall(w0, rz - 0.06, w1, rz - 0.06, 0.03, rH, 0, -side, RailingCol);
                ctx.Surfaces.Wall(w0, rz + 0.06, w1, rz + 0.06, 0.03, rH, 0, side, RailingCol);
                ctx.Surfaces.QuadUp(w0, rz - 0.06, w1, rz + 0.06, rH, RailingCol);
                ctx.Collision.Wall(w0, rz, w1, rz, 0.03, rH, 0, -side, RailingCol);
            }
        }

        // Pillars on a global 13m lattice (point-owned by chunk)
        double spacing = 13.0;
        double phase = Hash64.ToDouble01(Hash64.Combine(ctx.Seed, 9301, (ulong)lineId)) * spacing;
        double start = Math.Ceiling((w0 - phase) / spacing) * spacing + phase;
        for (double p = start; p <= w1; p += spacing)
        {
            double px = vertical ? center : p, pz = vertical ? p : center;
            if (px < ctx.X0 || px >= ctx.X1 || pz < ctx.Z0 || pz >= ctx.Z1) continue;
            double depth = ctx.Maps.WaterDepth(px, pz);
            if (depth < 0.7) continue;
            double topY = -0.55;
            double botY = -(depth + 0.35);
            if (vertical)
                ctx.Surfaces.Box(px - 0.55, botY, pz - 0.55, px + 0.55, topY, pz + 0.55, PillarCol);
            else
                ctx.Surfaces.Box(px - 0.55, botY, pz - 0.55, px + 0.55, topY, pz + 0.55, PillarCol);
        }
    }

    // ------------------------------------------------------------------
    // Intersections
    // ------------------------------------------------------------------

    private static void EmitCrossing(GenCtx ctx, in WorldStructure.Crossing cr)
    {
        bool overWater = ctx.Maps.WaterDepth(cr.X, cr.Z) > 0.18 ||
                         ctx.Maps.WaterDepth(cr.X + cr.HalfW, cr.Z) > 0.18 ||
                         ctx.Maps.WaterDepth(cr.X - cr.HalfW, cr.Z) > 0.18 ||
                         ctx.Maps.WaterDepth(cr.X, cr.Z + cr.HalfD) > 0.18 ||
                         ctx.Maps.WaterDepth(cr.X, cr.Z - cr.HalfD) > 0.18;
        // NOTE: no center-ownership check here - the crossing quad is emitted clipped
        // by every chunk it overlaps, so borders never split it with a gap.

        if (ctx.Far)
        {
            ctx.Impostors.QuadUp(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, 0.033, AsphaltCross);
            return;
        }

        ctx.Surfaces.QuadUp(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, 0.033, AsphaltCross);
        ctx.Collision.QuadUp(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, 0.033, AsphaltCross);

        if (overWater)
        {
            // Deck sides + bottom + corner pillars
            ctx.Surfaces.Wall(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X - cr.HalfW, cr.Z + cr.HalfD, -0.55, 0.03, -1, 0, BridgeDeck);
            ctx.Surfaces.Wall(cr.X + cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, -0.55, 0.03, 1, 0, BridgeDeck);
            ctx.Surfaces.Wall(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z - cr.HalfD, -0.55, 0.03, 0, -1, BridgeDeck);
            ctx.Surfaces.Wall(cr.X - cr.HalfW, cr.Z + cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, -0.55, 0.03, 0, 1, BridgeDeck);
            ctx.Surfaces.QuadDown(cr.X - cr.HalfW, cr.Z - cr.HalfD, cr.X + cr.HalfW, cr.Z + cr.HalfD, -0.55, BridgeDeck);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    double px = cr.X + sx * (cr.HalfW - 0.8), pz = cr.Z + sz * (cr.HalfD - 0.8);
                    if (px < ctx.X0 || px >= ctx.X1 || pz < ctx.Z0 || pz >= ctx.Z1) continue;
                    double depth = ctx.Maps.WaterDepth(px, pz);
                    if (depth < 0.7) continue;
                    ctx.Surfaces.Box(px - 0.55, -(depth + 0.35), pz - 0.55, px + 0.55, -0.55, pz + 0.55, PillarCol);
                }
            }
        }

        // Crosswalks + stop lines at lit intersections
        if (cr.HasLights)
        {
            EmitCrosswalks(ctx, in cr);
        }
    }

    private static void EmitCrosswalks(GenCtx ctx, in WorldStructure.Crossing cr)
    {
        double y = 0.048;
        // Zebra bands across each arm
        // North/south arms (across the vertical road, at z beyond crossing half depth)
        for (int side = -1; side <= 1; side += 2)
        {
            double z0 = cr.Z + side * (cr.HalfD + 0.25);
            double stripeSpan = cr.HalfW * 2 - 1.2;
            int stripes = (int)Math.Floor(stripeSpan / 1.35);
            for (int k = 0; k < stripes; k++)
            {
                double sx0 = cr.X - cr.HalfW + 0.6 + k * (stripeSpan - 0.55) / Math.Max(1, stripes - 1);
                ctx.Markings.QuadUp(sx0, z0, sx0 + 0.55, z0 + side * 2.3, y, PaintWhite);
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            double x0 = cr.X + side * (cr.HalfW + 0.25);
            double stripeSpan = cr.HalfD * 2 - 1.2;
            int stripes = (int)Math.Floor(stripeSpan / 1.35);
            for (int k = 0; k < stripes; k++)
            {
                double sz0 = cr.Z - cr.HalfD + 0.6 + k * (stripeSpan - 0.55) / Math.Max(1, stripes - 1);
                ctx.Markings.QuadUp(x0, sz0, x0 + side * 2.3, sz0 + 0.55, y, PaintWhite);
            }
        }

        // Stop lines (right-hand traffic: approach lane is the right half of the arm)
        double stopOff = 0.9;
        ctx.Markings.QuadUp(cr.X - cr.HalfW + 0.5, cr.Z - cr.HalfD - stopOff, cr.X - 0.15, cr.Z - cr.HalfD - stopOff + 0.45, y, PaintWhite);
        ctx.Markings.QuadUp(cr.X + 0.15, cr.Z + cr.HalfD + stopOff - 0.45, cr.X + cr.HalfW - 0.5, cr.Z + cr.HalfD + stopOff, y, PaintWhite);
        ctx.Markings.QuadUp(cr.X - cr.HalfW - stopOff - 0.45, cr.Z - cr.HalfD + 0.5, cr.X - cr.HalfW - stopOff, cr.Z - 0.15, y, PaintWhite);
        ctx.Markings.QuadUp(cr.X + cr.HalfW + stopOff, cr.Z + 0.15, cr.X + cr.HalfW + stopOff + 0.45, cr.Z + cr.HalfD - 0.5, y, PaintWhite);
    }

    // ------------------------------------------------------------------
    // Lane markings
    // ------------------------------------------------------------------

    private static void EmitMarkings(GenCtx ctx, bool vertical, double center, double halfW,
        double lo, double hi, bool avenue, int lineId)
    {
        double yMark = 0.045;

        if (avenue)
        {
            // Double yellow center line
            for (int s = -1; s <= 1; s += 2)
            {
                double off = center + s * 0.16;
                if (vertical) ctx.Markings.QuadUp(off - 0.05, lo, off + 0.05, hi, yMark, PaintYellow);
                else ctx.Markings.QuadUp(lo, off - 0.05, hi, off + 0.05, yMark, PaintYellow);
            }
            // Solid white edge lines
            for (int s = -1; s <= 1; s += 2)
            {
                double off = center + s * (halfW - 0.35);
                if (vertical) ctx.Markings.QuadUp(off - 0.06, lo, off + 0.06, hi, yMark, PaintWhite);
                else ctx.Markings.QuadUp(lo, off - 0.06, hi, off + 0.06, yMark, PaintWhite);
            }
            // Dashed lane divider at half width (global 3m/8m lattice)
            double phase = Hash64.ToDouble01(Hash64.Combine(ctx.Seed, 9403, (ulong)lineId)) * 8.0;
            for (double p = Math.Ceiling((lo - phase) / 8.0) * 8.0 + phase; p < hi; p += 8.0)
            {
                double d0 = Math.Max(p, lo + 0.5), d1 = Math.Min(p + 3.0, hi - 0.5);
                if (d1 - d0 < 0.4) continue;
                for (int s = -1; s <= 1; s += 2)
                {
                    double off = center + s * halfW * 0.5;
                    if (vertical) ctx.Markings.QuadUp(off - 0.05, d0, off + 0.05, d1, yMark, PaintWhite);
                    else ctx.Markings.QuadUp(d0, off - 0.05, d1, off + 0.05, yMark, PaintWhite);
                }
            }
        }
        else
        {
            // Dashed white center on local streets
            double phase = Hash64.ToDouble01(Hash64.Combine(ctx.Seed, 9405, (ulong)lineId)) * 9.0;
            for (double p = Math.Ceiling((lo - phase) / 9.0) * 9.0 + phase; p < hi; p += 9.0)
            {
                double d0 = Math.Max(p, lo + 0.5), d1 = Math.Min(p + 3.2, hi - 0.5);
                if (d1 - d0 < 0.4) continue;
                if (vertical) ctx.Markings.QuadUp(center - 0.05, d0, center + 0.05, d1, yMark, PaintWhite);
                else ctx.Markings.QuadUp(d0, center - 0.05, d1, center + 0.05, yMark, PaintWhite);
            }
        }
    }

    // ------------------------------------------------------------------
    // Finalization
    // ------------------------------------------------------------------

    private static List<Vector3> CollisionTriangles(GenCtx ctx)
    {
        var faces = new List<Vector3>(ctx.Collision.Idx.Count);
        ctx.Collision.AppendTo(faces);
        return faces;
    }

    private static ulong ComputeHash(GenCtx ctx)
    {
        ulong h = 14695981039346656037UL;
        void MixMesh(MeshData md)
        {
            h = (h ^ md.HashContents()) * 1099511628211UL;
        }
        MixMesh(ctx.Surfaces);
        MixMesh(ctx.Markings);
        MixMesh(ctx.Water);
        MixMesh(ctx.Impostors);

        void MixList(List<MMInstance> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var xf = list[i].Xf;
                h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(xf.Origin.X)) * 1099511628211UL;
                h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(xf.Origin.Y)) * 1099511628211UL;
                h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(xf.Origin.Z)) * 1099511628211UL;
                h = (h ^ (ulong)(long)(list[i].Color.R8)) * 1099511628211UL;
                h = (h ^ (ulong)(long)(list[i].Color.G8)) * 1099511628211UL;
                h = (h ^ (ulong)(long)(list[i].Color.B8)) * 1099511628211UL;
            }
        }
        MixList(ctx.Buildings);
        MixList(ctx.Trees);
        MixList(ctx.Lamps);
        MixList(ctx.ParkedCars);
        return h;
    }
}
