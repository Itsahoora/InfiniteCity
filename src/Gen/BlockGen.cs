using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>
/// City-block contents: sidewalk slabs, curbs, lot subdivision, buildings,
/// street furniture, parks. Static micro-geometry is merged into the chunk
/// surface mesh; repeated items become MultiMesh instances.
///
/// Ownership rule: every point item belongs to the chunk that contains its
/// position, so no item is ever generated twice across chunk borders.
/// Surface-type geometry (slabs, curbs) is emitted clipped to the chunk rect.
/// </summary>
public static class BlockGen
{
    public static readonly Color ConcreteSidewalk = new(0.50f, 0.50f, 0.48f);
    public static readonly Color ConcreteCurb = new(0.42f, 0.42f, 0.41f);
    public static readonly Color ParkPath = new(0.48f, 0.42f, 0.33f);
    public static readonly Color BenchWood = new(0.38f, 0.26f, 0.15f);
    public static readonly Color BenchMetal = new(0.25f, 0.27f, 0.30f);
    public static readonly Color HydrantRed = new(0.55f, 0.09f, 0.07f);
    public static readonly Color ShelterGray = new(0.32f, 0.34f, 0.37f);
    public static readonly Color ShelterRoof = new(0.18f, 0.19f, 0.21f);

    /// <summary>
    /// Emit everything for one city block (already known to intersect the chunk).
    /// bx*: block rect (global coords), sb: owning superblock.
    /// </summary>
    public static void Emit(GenCtx ctx, WorldStructure.Superblock sb,
        double bx0, double bz0, double bx1, double bz1)
    {
        double cx = (bx0 + bx1) * 0.5, cz = (bz0 + bz1) * 0.5;
        DistrictType district = ctx.Maps.DistrictAt(cx, cz);
        if (district == DistrictType.Water) return; // water blocks: no slab, no lots

        double sw = DistrictParams.SidewalkWidth(district);

        // ---- sidewalk slab (park blocks get a concrete ring; interior stays grass) ----
        bool park = district == DistrictType.Park;
        if (park)
        {
            EmitClippedSlab(ctx, bx0, bz0, bx0 + sw, bz1);
            EmitClippedSlab(ctx, bx1 - sw, bz0, bx1, bz1);
            EmitClippedSlab(ctx, bx0 + sw, bz0, bx1 - sw, bz0 + sw);
            EmitClippedSlab(ctx, bx0 + sw, bz1 - sw, bx1 - sw, bz1);
            if (!ctx.Far)
            {
                ctx.Surfaces.Wall(bx0, bz0, bx1, bz0, 0, 0.15, 0, -1, ConcreteCurb);
                ctx.Surfaces.Wall(bx0, bz1, bx1, bz1, 0, 0.15, 0, 1, ConcreteCurb);
                ctx.Surfaces.Wall(bx0, bz0, bx0, bz1, 0, 0.15, -1, 0, ConcreteCurb);
                ctx.Surfaces.Wall(bx1, bz0, bx1, bz1, 0, 0.15, 1, 0, ConcreteCurb);
            }
        }
        else
        {
            EmitClippedSlab(ctx, bx0, bz0, bx1, bz1);
            if (!ctx.Far)
            {
                ctx.Surfaces.Wall(bx0, bz0, bx1, bz0, 0, 0.15, 0, -1, ConcreteCurb);
                ctx.Surfaces.Wall(bx0, bz1, bx1, bz1, 0, 0.15, 0, 1, ConcreteCurb);
                ctx.Surfaces.Wall(bx0, bz0, bx0, bz1, 0, 0.15, -1, 0, ConcreteCurb);
                ctx.Surfaces.Wall(bx1, bz0, bx1, bz1, 0, 0.15, 1, 0, ConcreteCurb);
            }
        }

        // ---- lots ----
        double lx0 = bx0 + sw, lz0 = bz0 + sw, lx1 = bx1 - sw, lz1 = bz1 - sw;
        if (lx1 - lx0 > 12.0 && lz1 - lz0 > 12.0 && !park)
        {
            EmitLots(ctx, sb, district, lx0, lz0, lx1, lz1);
        }

        if (ctx.Far) return; // no street furniture or park detail at distance

        // ---- sidewalk street furniture ----
        EmitSidewalkFurniture(ctx, district, bx0, bz0, bx1, bz1, sw);

        // ---- park interior ----
        if (park) EmitPark(ctx, sb, bx0, bz0, bx1, bz1, sw);
    }

    private static void EmitClippedSlab(GenCtx ctx, double x0, double z0, double x1, double z1)
    {
        // Water-adjacent slabs: drop pieces that would hang over carved terrain.
        if (ctx.Maps.WaterDepth((x0 + x1) * 0.5, (z0 + z1) * 0.5) > 0.25) return;

        double ix0 = Math.Max(x0, ctx.X0), iz0 = Math.Max(z0, ctx.Z0);
        double ix1 = Math.Min(x1, ctx.X1), iz1 = Math.Min(z1, ctx.Z1);
        if (ix1 - ix0 < 0.01 || iz1 - iz0 < 0.01) return;

        MeshData target = ctx.Far ? ctx.Impostors : ctx.Surfaces;
        target.QuadUp(ix0, iz0, ix1, iz1, 0.15, ConcreteSidewalk);
        if (!ctx.Far)
        {
            ctx.Collision.QuadUp(ix0, iz0, ix1, iz1, 0.15, ConcreteSidewalk);
            EmitCurbRamps(ctx, x0, z0, x1, z1);
        }
    }

    /// <summary>Collision-only ramps so the player can walk from street onto sidewalks.</summary>
    private static void EmitCurbRamps(GenCtx ctx, double x0, double z0, double x1, double z1)
    {
        const double depth = 0.22;
        RampStrip(ctx, x0, x1, z0 - depth, z0, xAxis: true);
        RampStrip(ctx, x0, x1, z1, z1 + depth, xAxis: true);
        RampStrip(ctx, z0, z1, x0 - depth, x0, xAxis: false);
        RampStrip(ctx, z0, z1, x1, x1 + depth, xAxis: false);
    }

    private static void RampStrip(GenCtx ctx, double a0, double a1, double e0, double e1, bool xAxis)
    {
        // Clip along the strip length so adjacent chunks do not duplicate ramps.
        double b0 = Math.Max(a0, xAxis ? ctx.X0 : ctx.Z0);
        double b1 = Math.Min(a1, xAxis ? ctx.X1 : ctx.Z1);
        if (b1 - b0 < 0.02) return;
        float yOut = 0.028f, yIn = 0.149f;
        if (xAxis)
        {
            ctx.Collision.Quad(
                new Vector3((float)(b0 - ctx.X0), yOut, (float)(e0 - ctx.Z0)),
                new Vector3((float)(b1 - ctx.X0), yOut, (float)(e0 - ctx.Z0)),
                new Vector3((float)(b1 - ctx.X0), yIn, (float)(e1 - ctx.Z0)),
                new Vector3((float)(b0 - ctx.X0), yIn, (float)(e1 - ctx.Z0)),
                Vector3.Up, Colors.White);
        }
        else
        {
            ctx.Collision.Quad(
                new Vector3((float)(e0 - ctx.X0), yOut, (float)(b0 - ctx.Z0)),
                new Vector3((float)(e0 - ctx.X0), yOut, (float)(b1 - ctx.Z0)),
                new Vector3((float)(e1 - ctx.X0), yIn, (float)(b1 - ctx.Z0)),
                new Vector3((float)(e1 - ctx.X0), yIn, (float)(b0 - ctx.Z0)),
                Vector3.Up, Colors.White);
        }
    }

    // ------------------------------------------------------------------
    // Lot subdivision
    // ------------------------------------------------------------------

    private static void EmitLots(GenCtx ctx, WorldStructure.Superblock sb, DistrictType district,
        double lx0, double lz0, double lx1, double lz1)
    {
        double target = DistrictParams.TargetLotSize(district);
        var lots = new List<(double x0, double z0, double x1, double z1)>(16);
        var srng = new Rng(ctx.Seed, 8203, (ulong)(long)sb.I, (ulong)(long)sb.J);
        Subdivide(lots, lx0, lz0, lx1, lz1, target, ref srng);

        double fill = DistrictParams.LotFill(district);
        double density = ctx.Maps.DensityFactor((lx0 + lx1) * 0.5, (lz0 + lz1) * 0.5);
        double occ = Math.Min(0.985, fill * (0.35 + 0.65 * density));

        for (int i = 0; i < lots.Count; i++)
        {
            var (x0, z0, x1, z1) = lots[i];
            // Deterministic per-lot rng keyed on the lot's quantized min corner:
            // identical everywhere, independent of chunk iteration order.
            var rng = new Rng(ctx.Seed, 8101, (ulong)(long)Math.Round(x0 * 4.0), (ulong)(long)Math.Round(z0 * 4.0));
            if (!rng.Chance(occ)) continue; // empty lot -> yard

            // Lot must be on solid ground at all four corners.
            if (ctx.Maps.WaterDepth(x0, z0) > 0.05 || ctx.Maps.WaterDepth(x1, z0) > 0.05 ||
                ctx.Maps.WaterDepth(x0, z1) > 0.05 || ctx.Maps.WaterDepth(x1, z1) > 0.05) continue;

            var boxes = ctx.BoxPool;
            boxes.Clear();
            double height = BuildingGen.Generate(ref rng, district, x0, z0, x1, z1,
                ctx.Maps.HeightFactor((x0 + x1) * 0.5, (z0 + z1) * 0.5), boxes);
            if (boxes.Count == 0) continue;

            // Ownership: the building belongs to the chunk containing its first box centroid.
            double bCx = boxes[0].CenterX, bCz = boxes[0].CenterZ;
            if (bCx < ctx.X0 || bCx >= ctx.X1 || bCz < ctx.Z0 || bCz >= ctx.Z1) continue;

            EmitBuilding(ctx, district, ref rng, boxes);
        }
    }

    private static void Subdivide(List<(double, double, double, double)> lots,
        double x0, double z0, double x1, double z1, double target, ref Rng rng)
    {
        double w = x1 - x0, d = z1 - z0;
        if (w < target * 1.75 && d < target * 1.75)
        {
            lots.Add((x0, z0, x1, z1));
            return;
        }
        if (w >= d)
        {
            double r = rng.Range(0.38, 0.62);
            double split = x0 + w * r;
            if (split - x0 < target * 0.55 || x1 - split < target * 0.55)
            {
                lots.Add((x0, z0, x1, z1));
                return;
            }
            double gap = rng.Range(0.2, 1.2);
            Subdivide(lots, x0, z0, split - gap * 0.5, z1, target, ref rng);
            Subdivide(lots, split + gap * 0.5, z0, x1, z1, target, ref rng);
        }
        else
        {
            double r = rng.Range(0.38, 0.62);
            double split = z0 + d * r;
            if (split - z0 < target * 0.55 || z1 - split < target * 0.55)
            {
                lots.Add((x0, z0, x1, z1));
                return;
            }
            double gap = rng.Range(0.2, 1.2);
            Subdivide(lots, x0, z0, x1, split - gap * 0.5, target, ref rng);
            Subdivide(lots, x0, split + gap * 0.5, x1, z1, target, ref rng);
        }
    }

    // ------------------------------------------------------------------
    // Building emission
    // ------------------------------------------------------------------

    private static void EmitBuilding(GenCtx ctx, DistrictType district, ref Rng rng,
        List<BuildingGen.BoxSpec> boxes)
    {
        Color tint = Palette(district, ref rng);
        float density = district switch
        {
            DistrictType.Downtown => 0.62f,
            DistrictType.Commercial => 0.55f,
            DistrictType.Residential => 0.40f,
            DistrictType.Industrial => 0.24f,
            _ => 0.3f
        };
        bool storefront = rng.Chance(DistrictParams.StorefrontChance(district));
        ushort seed16 = (ushort)(rng.NextULong() & 0xFFFF);

        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            float w = (float)(b.X1 - b.X0), dep = (float)(b.Z1 - b.Z0), h = (float)(b.Y1 - b.Y0);
            if (w < 0.5f || dep < 0.5f || h < 0.5f) continue;

            if (ctx.Far)
            {
                // Impostor silhouette: vertex-colored box, alpha = night lit ratio
                ctx.Impostors.Box(b.X0 - ctx.X0, b.Y0, b.Z0 - ctx.Z0, b.X1 - ctx.X0, b.Y1, b.Z1 - ctx.Z0,
                    new Color(tint.R, tint.G, tint.B, density * 0.55f));
                continue;
            }

            var xf = new Transform3D(Basis.Identity, new Vector3(
                (float)(b.CenterX - ctx.X0), (float)(b.Y0 + h * 0.5), (float)(b.CenterZ - ctx.Z0)));
            xf = xf.Scaled(new Vector3(w, h, dep));

            var custom = new Color(density, storefront ? 1f : 0f, b.Facade / 255f, (seed16 & 0xFF) / 255f);
            ctx.Buildings.Add(new MMInstance(xf, tint, custom));
            if (b.Y1 > ctx.MaxHeight) ctx.MaxHeight = (float)b.Y1;

            BuildingGen.EmitRoofDetails(ref rng, b, district, ctx.X0, ctx.Z0,
                ctx.RoofProps, ctx.RoofCyls, ctx.Emissives);

            ctx.CollisionBoxes.Add(new Aabb(
                new Vector3((float)(b.X0 - ctx.X0), (float)b.Y0, (float)(b.Z0 - ctx.Z0)),
                new Vector3(w, h, dep)));
        }
    }

    public static Color Palette(DistrictType district, ref Rng rng)
    {
        double r = rng.NextDouble();
        return district switch
        {
            DistrictType.Downtown => r < 0.3 ? new Color(0.20f, 0.24f, 0.28f)
                                  : r < 0.6 ? new Color(0.32f, 0.37f, 0.43f)
                                            : new Color(0.42f, 0.44f, 0.48f),
            DistrictType.Commercial => r < 0.3 ? new Color(0.46f, 0.40f, 0.32f)
                                     : r < 0.6 ? new Color(0.55f, 0.48f, 0.40f)
                                               : new Color(0.38f, 0.36f, 0.35f),
            DistrictType.Residential => r < 0.3 ? new Color(0.58f, 0.48f, 0.38f)
                                      : r < 0.6 ? new Color(0.52f, 0.35f, 0.28f)
                                                : new Color(0.62f, 0.58f, 0.50f),
            DistrictType.Industrial => r < 0.5 ? new Color(0.42f, 0.43f, 0.44f)
                                       : new Color(0.48f, 0.42f, 0.36f),
            _ => new Color(0.5f, 0.5f, 0.5f)
        };
    }

    // ------------------------------------------------------------------
    // Sidewalk furniture
    // ------------------------------------------------------------------

    private static void EmitSidewalkFurniture(GenCtx ctx, DistrictType district,
        double bx0, double bz0, double bx1, double bz1, double sw)
    {
        double lampSpacing = 100.0 / Math.Max(0.1, DistrictParams.LampDensity(district));
        double treeSpacing = 100.0 / Math.Max(0.1, DistrictParams.TreeDensity(district));

        var corners = new (double x, double z)[]
        { (bx0, bz0), (bx1, bz0), (bx1, bz1), (bx0, bz1) };
        double perim = 2 * (bx1 - bx0 + bz1 - bz0);
        ulong blockKey = Hash64.Combine(ctx.Seed, 8301,
            (ulong)(long)Math.Round(bx0 * 4.0), (ulong)(long)Math.Round(bz0 * 4.0));

        // Lamps: hashed global phase keeps spacing sensible across blocks
        double phase = (((blockKey & 0xFF) / 255.0)) * lampSpacing;
        for (double dist = phase; dist < perim; dist += lampSpacing)
        {
            (double px, double pz, double nx, double nz) = PerimeterPoint(bx0, bz0, bx1, bz1, dist);
            double ix = px - nx * 0.9, iz = pz - nz * 0.9;
            if (ix < ctx.X0 || ix >= ctx.X1 || iz < ctx.Z0 || iz >= ctx.Z1) continue;
            if (ctx.Maps.WaterDepth(px, pz) > 0.05) continue;
            EmitLamp(ctx, ix, iz, Math.Atan2(nx, nz));
        }

        // Street trees
        if (treeSpacing < 90.0)
        {
            double t = (((blockKey >> 8) & 0xFF) / 255.0) * treeSpacing;
            for (double dist = t; dist < perim; dist += treeSpacing)
            {
                (double px, double pz, double nx, double nz) = PerimeterPoint(bx0, bz0, bx1, bz1, dist);
                double ix = px - nx * 1.1, iz = pz - nz * 1.1;
                if (ix < ctx.X0 || ix >= ctx.X1 || iz < ctx.Z0 || iz >= ctx.Z1) continue;
                if (ctx.Maps.WaterDepth(px, pz) > 0.05) continue;
                EmitTree(ctx, ix, iz, blockKey + (ulong)(long)dist * 31);
            }
        }

        // Benches on parks and residential sidewalks
        if (district == DistrictType.Park || district == DistrictType.Residential)
        {
            double b = (((blockKey >> 16) & 0xFF) / 255.0) * 47.0;
            for (double dist = b; dist < perim; dist += 47.0)
            {
                (double px, double pz, double nx, double nz) = PerimeterPoint(bx0, bz0, bx1, bz1, dist);
                double ix = px - nx * 1.5, iz = pz - nz * 1.5;
                if (ix < ctx.X0 || ix >= ctx.X1 || iz < ctx.Z0 || iz >= ctx.Z1) continue;
                ulong bh = Hash64.Mix(blockKey + (ulong)(long)dist);
                if (Hash64.ToDouble01(bh) < 0.5) continue;
                EmitBench(ctx, ix, iz, Math.Atan2(nz, nx));
            }
        }

        // Fire hydrants on dense districts
        if (district == DistrictType.Downtown || district == DistrictType.Commercial || district == DistrictType.Industrial)
        {
            double h = (((blockKey >> 24) & 0xFF) / 255.0) * 88.0;
            for (double dist = h; dist < perim; dist += 88.0)
            {
                (double px, double pz, double nx, double nz) = PerimeterPoint(bx0, bz0, bx1, bz1, dist);
                double ix = px - nx * 0.6, iz = pz - nz * 0.6;
                if (ix < ctx.X0 || ix >= ctx.X1 || iz < ctx.Z0 || iz >= ctx.Z1) continue;
                ctx.Surfaces.Box(ix - 0.14, 0.15, iz - 0.14, ix + 0.14, 0.55, iz + 0.14, HydrantRed);
                ctx.Surfaces.Box(ix - 0.08, 0.55, iz - 0.08, ix + 0.08, 0.68, iz + 0.08, HydrantRed);
            }
        }

        // Bus stops on commercial/downtown corners
        if (district == DistrictType.Commercial || district == DistrictType.Downtown)
        {
            var cornerRng = new Rng(blockKey, 8401);
            if (cornerRng.Chance(0.35))
            {
                int ci = cornerRng.Range(0, 3);
                double cornerDist = ci switch
                {
                    0 => 0,
                    1 => bx1 - bx0,
                    2 => bx1 - bx0 + bz1 - bz0,
                    _ => 2 * (bx1 - bx0) + bz1 - bz0
                };
                (double px, double pz, double nx, double nz) = PerimeterPoint(bx0, bz0, bx1, bz1, cornerDist + 2.0);
                double ix = px - nx * 1.2, iz = pz - nz * 1.2;
                if (ix >= ctx.X0 && ix < ctx.X1 && iz >= ctx.Z0 && iz < ctx.Z1 &&
                    ctx.Maps.WaterDepth(px, pz) <= 0.05)
                {
                    EmitBusStop(ctx, ix, iz, Math.Atan2(nz, nx));
                }
            }
        }
    }

    private static (double x, double z, double nx, double nz) PerimeterPoint(
        double bx0, double bz0, double bx1, double bz1, double dist)
    {
        double w = bx1 - bx0, d = bz1 - bz0;
        if (dist < w) return (bx0 + dist, bz0, 0, -1);
        dist -= w;
        if (dist < d) return (bx1, bz0 + dist, 1, 0);
        dist -= d;
        if (dist < w) return (bx1 - dist, bz1, 0, 1);
        dist -= w;
        return (bx0, bz1 - dist, -1, 0);
    }

    // ------------------------------------------------------------------
    // Park interiors
    // ------------------------------------------------------------------

    private static void EmitPark(GenCtx ctx, WorldStructure.Superblock sb,
        double bx0, double bz0, double bx1, double bz1, double sw)
    {
        double cx = (bx0 + bx1) * 0.5, cz = (bz0 + bz1) * 0.5;
        ulong parkKey = Hash64.Combine(ctx.Seed, 8501,
            (ulong)(long)Math.Round(bx0 * 4.0), (ulong)(long)Math.Round(bz0 * 4.0));

        double px0 = bx0 + sw, pz0 = bz0 + sw, px1 = bx1 - sw, pz1 = bz1 - sw;

        // Paths: cross through the center (emission is clip-aware)
        ctx.Surfaces.QuadUp(px0, cz - 1.1, px1, cz + 1.1, 0.05, ParkPath);
        ctx.Surfaces.QuadUp(cx - 1.1, pz0, cx + 1.1, pz1, 0.05, ParkPath);

        // Fountain at the crossing (about half of parks)
        var prng = new Rng(parkKey);
        if (prng.Chance(0.5) && cx >= ctx.X0 && cx < ctx.X1 && cz >= ctx.Z0 && cz < ctx.Z1)
        {
            double r = 3.2 + prng.NextDouble() * 2.5;
            for (int i = 0; i < 8; i++)
            {
                double a0 = i * Math.PI / 4.0, a1 = (i + 1) * Math.PI / 4.0;
                double am = (a0 + a1) * 0.5;
                double ox0 = cx + Math.Cos(a0) * r, oz0 = cz + Math.Sin(a0) * r;
                double ox1 = cx + Math.Cos(a1) * r, oz1 = cz + Math.Sin(a1) * r;
                ctx.Surfaces.Wall(ox0, oz0, ox1, oz1, 0.05, 0.6,
                    Math.Cos(am), Math.Sin(am), new Color(0.55f, 0.55f, 0.53f));
            }
            ctx.Surfaces.QuadUp(cx - r, cz - r, cx + r, cz + r, 0.14, new Color(0.10f, 0.22f, 0.30f));
        }

        // Interior trees on a jittered grid, density from vegetation noise
        double step = 9.0;
        for (double gx = px0 + step * 0.5; gx < px1 - step * 0.5; gx += step)
        {
            for (double gz = pz0 + step * 0.5; gz < pz1 - step * 0.5; gz += step)
            {
                ulong jh = Hash64.Combine(parkKey, 8601, (ulong)(long)(gx * 2), (ulong)(long)(gz * 2));
                double wx = gx + (Hash64.ToDouble01(jh) - 0.5) * step;
                double wz = gz + (Hash64.ToDouble01(Hash64.Mix(jh)) - 0.5) * step;
                if (Math.Abs(wx - cx) < 2.4 || Math.Abs(wz - cz) < 2.4) continue;
                if (wx < ctx.X0 || wx >= ctx.X1 || wz < ctx.Z0 || wz >= ctx.Z1) continue;
                double veg = ctx.Maps.VegDensity(wx, wz);
                ulong th = Hash64.Combine(parkKey, 8605, (ulong)(long)(wx * 2), (ulong)(long)(wz * 2));
                if (Hash64.ToDouble01(th) > veg * 0.85) continue;
                if (ctx.Maps.WaterDepth(wx, wz) > 0.05) continue;
                EmitTree(ctx, wx, wz, th);
            }
        }

        // Benches along the paths
        var brng = new Rng(parkKey, 8701);
        int benches = brng.Range(2, 6);
        for (int i = 0; i < benches; i++)
        {
            bool alongX = brng.Chance(0.5);
            double t = brng.NextDouble();
            double bx = alongX ? px0 + t * (px1 - px0) : cx + (brng.Chance(0.5) ? -1.9 : 1.9);
            double bz = alongX ? cz + (brng.Chance(0.5) ? -1.9 : 1.9) : pz0 + t * (pz1 - pz0);
            if (bx < ctx.X0 || bx >= ctx.X1 || bz < ctx.Z0 || bz >= ctx.Z1) continue;
            EmitBench(ctx, bx, bz, alongX ? Math.PI * 0.5 : 0);
        }
    }

    // ------------------------------------------------------------------
    // Reusable emitters
    // ------------------------------------------------------------------

    private static void EmitLamp(GenCtx ctx, double gx, double gz, double facing)
    {
        float lx = (float)(gx - ctx.X0), lz = (float)(gz - ctx.Z0);
        var xf = new Transform3D(new Basis(Vector3.Up, (float)facing), new Vector3(lx, 0, lz));
        ulong lh = Hash64.Combine(ctx.Seed, 8801, (ulong)(long)(gx * 4), (ulong)(long)(gz * 4));
        ctx.Lamps.Add(new MMInstance(xf, Colors.White, new Color((float)Hash64.ToDouble01(lh), 0, 0)));
        ctx.LampLights.Add(new LampLightPos(new Vector3((float)gx, 5.6f, (float)gz),
            (float)Hash64.ToDouble01(Hash64.Mix(lh))));
    }

    private static void EmitTree(GenCtx ctx, double gx, double gz, ulong key)
    {
        float lx = (float)(gx - ctx.X0), lz = (float)(gz - ctx.Z0);
        var r = new Rng(key);
        double scale = r.Range(0.8, 1.5);
        var xf = new Transform3D(new Basis(Vector3.Up, (float)r.Range(0, 360)), new Vector3(lx, 0, lz));
        xf = xf.ScaledLocal(new Vector3((float)scale, (float)scale, (float)scale));
        Color leaf = new(
            (float)r.Range(0.13, 0.28), (float)r.Range(0.30, 0.46), (float)r.Range(0.10, 0.20));
        ctx.Trees.Add(new MMInstance(xf, leaf, new Color((float)Hash64.ToDouble01(Hash64.Mix(key)), 0, 0)));
    }

    private static void EmitBench(GenCtx ctx, double gx, double gz, double yaw)
    {
        bool alongX = Math.Abs(Math.Cos(yaw)) > Math.Abs(Math.Sin(yaw));
        var seat = BenchWood;
        if (alongX)
        {
            ctx.Surfaces.QuadUp(gx - 0.9, gz - 0.22, gx + 0.9, gz + 0.22, 0.46, seat);
            ctx.Surfaces.Box(gx - 0.9, 0.46, gz - 0.28, gx + 0.9, 0.70, gz - 0.22, seat);
            ctx.Surfaces.Box(gx - 0.86, 0.15, gz - 0.20, gx - 0.78, 0.46, gz - 0.12, BenchMetal);
            ctx.Surfaces.Box(gx + 0.78, 0.15, gz - 0.20, gx + 0.86, 0.46, gz - 0.12, BenchMetal);
        }
        else
        {
            ctx.Surfaces.QuadUp(gx - 0.22, gz - 0.9, gx + 0.22, gz + 0.9, 0.46, seat);
            ctx.Surfaces.Box(gx - 0.28, 0.46, gz - 0.9, gx - 0.22, 0.70, gz + 0.9, seat);
            ctx.Surfaces.Box(gx - 0.20, 0.15, gz - 0.86, gx - 0.12, 0.46, gz - 0.78, BenchMetal);
            ctx.Surfaces.Box(gx - 0.20, 0.15, gz + 0.78, gx - 0.12, 0.46, gz + 0.86, BenchMetal);
        }
    }

    private static void EmitBusStop(GenCtx ctx, double gx, double gz, double yaw)
    {
        bool alongX = Math.Abs(Math.Cos(yaw)) > Math.Abs(Math.Sin(yaw));
        if (alongX)
        {
            double backZ = gz + (Math.Sin(yaw) >= 0 ? -1.1 : 1.1);
            double zLo = Math.Min(backZ, gz + 0.9), zHi = Math.Max(backZ, gz + 0.9);
            ctx.Surfaces.Box(gx - 2.2, 0.15, backZ - 0.12, gx + 2.2, 2.45, backZ + 0.12, ShelterGray);
            ctx.Surfaces.Box(gx + 2.08, 0.15, zLo, gx + 2.2, 2.45, zHi, ShelterGray);
            ctx.Surfaces.QuadUp(gx - 2.45, zLo - 0.1, gx + 2.45, zHi + 0.1, 2.55, ShelterRoof);
        }
        else
        {
            double backX = gx + (Math.Cos(yaw) >= 0 ? -1.1 : 1.1);
            double xLo = Math.Min(backX, gx + 0.9), xHi = Math.Max(backX, gx + 0.9);
            ctx.Surfaces.Box(backX - 0.12, 0.15, gz - 2.2, backX + 0.12, 2.45, gz + 2.2, ShelterGray);
            ctx.Surfaces.Box(xLo, 0.15, gz + 2.08, xHi, 2.45, gz + 2.2, ShelterGray);
            ctx.Surfaces.QuadUp(xLo - 0.1, gz - 2.45, xHi + 0.1, gz + 2.45, 2.55, ShelterRoof);
        }
    }
}
