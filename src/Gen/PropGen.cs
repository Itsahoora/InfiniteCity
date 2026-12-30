using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>
/// Road-dependent props: parked cars along curbs and traffic-light poles at
/// intersections. All placement is deterministic in global coordinates and
/// chunk-owned by the centroid rule.
/// </summary>
public static class PropGen
{
    private static readonly Color[] CarColors =
    {
        new(0.72f, 0.72f, 0.74f), new(0.12f, 0.12f, 0.14f), new(0.55f, 0.09f, 0.08f),
        new(0.14f, 0.22f, 0.45f), new(0.80f, 0.78f, 0.70f), new(0.25f, 0.28f, 0.30f),
        new(0.60f, 0.55f, 0.20f), new(0.10f, 0.35f, 0.25f)
    };

    /// <summary>Parked cars along a road segment piece, both sides. Piece is chunk-clipped already.</summary>
    public static void EmitParkedCars(GenCtx ctx, bool vertical, double center, double halfWidth,
        double lo, double hi, int lineId, DistrictType district)
    {
        if (ctx.Lod != 0 || district == DistrictType.Water) return;

        double density = district switch
        {
            DistrictType.Downtown => 0.62,
            DistrictType.Commercial => 0.55,
            DistrictType.Residential => 0.40,
            DistrictType.Industrial => 0.32,
            _ => 0.4
        };

        double spacing = 6.2;
        double startPhase = Hash64.ToDouble01(Hash64.Combine(ctx.Seed, 9101, (ulong)lineId)) * spacing;
        for (double s = Math.Ceiling((lo + 3.0) / spacing) * spacing + startPhase; s < hi - 3.0; s += spacing)
        {
            // Quantized to a global lattice: the car belongs to the chunk containing it.
            if (s < lo + 3.0 || s >= hi - 3.0) continue;
            double pos = s;

            for (int side = -1; side <= 1; side += 2)
            {
                double off = center + side * (halfWidth - 1.35);
                double gx, gz;
                if (vertical) { gx = off; gz = pos; }
                else { gx = pos; gz = off; }
                if (gx < ctx.X0 || gx >= ctx.X1 || gz < ctx.Z0 || gz >= ctx.Z1) continue;

                ulong key = Hash64.Combine(ctx.Seed, 9103, (ulong)(long)Math.Round(gx * 2), (ulong)(long)Math.Round(gz * 2));
                if (Hash64.ToDouble01(key) > density) continue;

                // No parking where the street is bridged over water.
                if (ctx.Maps.WaterDepth(gx, gz) > 0.05) continue;

                var rng = new Rng(key);
                var color = CarColors[rng.Range(0, CarColors.Length - 1)];
                float yaw = vertical ? (side > 0 ? 0f : 180f) : (side > 0 ? 90f : 270f);
                yaw += (float)rng.Range(-3, 3); // slight parking imperfection

                var xf = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)),
                    new Vector3((float)(gx - ctx.X0), 0, (float)(gz - ctx.Z0)));
                ctx.ParkedCars.Add(new MMInstance(xf, color, new Color(0, 0, 0))); // custom.x = 0 -> lights off
            }
        }
    }

    /// <summary>Traffic light poles at the corners of an intersection owned by this chunk.</summary>
    public static void EmitTrafficLights(GenCtx ctx, in WorldStructure.Crossing cr)
    {
        if (ctx.Lod != 0) return;
        if (!cr.HasLights) return;
        if (cr.X < ctx.X0 || cr.X >= ctx.X1 || cr.Z < ctx.Z0 || cr.Z >= ctx.Z1) return;

        // Poles: visual housings merged into the static mesh; the lamp dots near
        // the player are rendered/updated by the traffic simulation.
        double inset = 0.9;
        double poleH = 5.2;
        var poleCol = new Color(0.16f, 0.17f, 0.19f);
        var headCol = new Color(0.10f, 0.11f, 0.12f);

        // Four corners: (x sign, z sign)
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                double px = cr.X + sx * (cr.HalfW + inset);
                double pz = cr.Z + sz * (cr.HalfD + inset);
                // Pole base box
                double bx0 = px - 0.11, bx1 = px + 0.11, bz0 = pz - 0.11, bz1 = pz + 0.11;
                ctx.Surfaces.Box(bx0, 0.15, bz0, bx1, 0.15 + poleH, bz1, poleCol);
                // Head housing facing the intersection, over the road
                double hx = px - sx * 1.5, hz = pz - sz * 1.5;
                double hx0 = hx - 0.22, hx1 = hx + 0.22, hz0 = hz - 0.22, hz1 = hz + 0.22;
                ctx.Surfaces.Box(hx0, 0.15 + poleH - 0.7, hz0, hx1, 0.15 + poleH, hz1, headCol);
                // Arm connecting pole to head
                double ax0 = Math.Min(px, hx) - 0.06, ax1 = Math.Max(px, hx) + 0.06;
                double az0 = Math.Min(pz, hz) - 0.06, az1 = Math.Max(pz, hz) + 0.06;
                ctx.Surfaces.Box(ax0, 0.15 + poleH - 0.22, az0, ax1, 0.15 + poleH - 0.06, az1, poleCol);
            }
        }
    }
}
