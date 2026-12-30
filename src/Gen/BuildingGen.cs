using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.MathX;

namespace InfiniteCity.Gen;

/// <summary>
/// Procedural building composition. Produces axis-aligned box specs (global
/// coordinates) per building: rect, L-shape, U-shape, tower-on-podium, stepped,
/// or industrial sets. All variation is driven by the supplied deterministic Rng.
/// </summary>
public static class BuildingGen
{
    public struct BoxSpec
    {
        public double X0, Z0, X1, Z1;   // footprint (global coords)
        public double Y0, Y1;           // vertical extent
        public byte Facade;             // 0 concrete, 1 glass, 2 punched, 3 plain
        public double CenterX => (X0 + X1) * 0.5;
        public double CenterZ => (Z0 + Z1) * 0.5;
    }

    /// <summary>Generate the box composition for one building lot. Returns final height.</summary>
    public static double Generate(ref Rng rng, DistrictType district,
        double lotX0, double lotZ0, double lotX1, double lotZ1,
        double heightFactor, List<BoxSpec> boxes)
    {
        double inset = 0.4 + rng.NextDouble() * 0.9;
        double x0 = lotX0 + inset, z0 = lotZ0 + inset;
        double x1 = lotX1 - inset, z1 = lotZ1 - inset;
        double w = x1 - x0, d = z1 - z0;
        if (w < 6.0 || d < 6.0) return 0.0;

        (double hMin, double hMax) = DistrictParams.HeightRange(district);
        double height = (hMin + (hMax - hMin) * Math.Pow(rng.NextDouble(), 1.55)) * heightFactor;
        double floorH = district == DistrictType.Industrial ? 5.6 : 3.35;
        int floors = Math.Max(1, (int)Math.Round(height / floorH));
        height = floors * floorH + 0.9;

        byte facade = district switch
        {
            DistrictType.Downtown => (byte)(rng.Chance(0.58) ? 1 : 0),
            DistrictType.Commercial => (byte)(rng.Chance(0.35) ? 1 : (rng.Chance(0.5) ? 0 : 2)),
            DistrictType.Residential => (byte)(rng.Chance(0.3) ? 3 : 2),
            DistrictType.Industrial => (byte)3,
            _ => (byte)0
        };

        int shape;
        if (district == DistrictType.Downtown)
            shape = rng.Chance(0.45) ? 1 : (rng.Chance(0.35) ? 4 : 0); // podium-tower / stepped / rect
        else if (district == DistrictType.Commercial)
            shape = rng.Chance(0.3) ? 2 : (rng.Chance(0.25) ? 3 : 0);  // L / U / rect
        else if (district == DistrictType.Residential)
            shape = rng.Chance(0.28) ? 2 : (rng.Chance(0.22) ? 3 : 0);
        else if (district == DistrictType.Industrial)
            shape = 5; // warehouses
        else
            shape = 0;

        // Small lots are always simple rects regardless of roll.
        if (w < 16.0 && d < 16.0) shape = 0;

        switch (shape)
        {
            case 1: // tower on podium
            {
                double podiumH = Math.Min(height * 0.35, 5.0 + rng.NextDouble() * 12.0);
                boxes.Add(new BoxSpec { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, Y0 = 0, Y1 = podiumH, Facade = facade });
                double tInsetX = 1.5 + rng.NextDouble() * 3.5;
                double tInsetZ = 1.5 + rng.NextDouble() * 3.5;
                double tx0 = x0 + tInsetX, tz0 = z0 + tInsetZ, tx1 = x1 - tInsetX, tz1 = z1 - tInsetZ;
                if (tx1 - tx0 >= 7.0 && tz1 - tz0 >= 7.0)
                    boxes.Add(new BoxSpec { X0 = tx0, Z0 = tz0, X1 = tx1, Z1 = tz1, Y0 = 0, Y1 = height, Facade = facade });
                break;
            }
            case 2: // L-shape
            {
                bool flipX = rng.Chance(0.5);
                double fw = MathUtil.ClampD(w * (0.5 + rng.NextDouble() * 0.28), 7.0, w - 7.0);
                double fd = MathUtil.ClampD(d * (0.5 + rng.NextDouble() * 0.28), 7.0, d - 7.0);
                if (flipX)
                {
                    boxes.Add(new BoxSpec { X0 = x0, Z0 = z0, X1 = x0 + fw, Z1 = z1, Y0 = 0, Y1 = height, Facade = facade });
                    boxes.Add(new BoxSpec { X0 = x0 + fw, Z0 = z0, X1 = x1, Z1 = z0 + fd, Y0 = 0, Y1 = height * (0.55 + 0.35 * rng.NextDouble()), Facade = facade });
                }
                else
                {
                    boxes.Add(new BoxSpec { X0 = x0, Z0 = z0, X1 = x1, Z1 = z0 + fd, Y0 = 0, Y1 = height, Facade = facade });
                    boxes.Add(new BoxSpec { X0 = x0, Z0 = z0 + fd, X1 = x0 + fw, Z1 = z1, Y0 = 0, Y1 = height * (0.55 + 0.35 * rng.NextDouble()), Facade = facade });
                }
                break;
            }
            case 3: // U-shape (courtyard opens toward the street side facing -Z)
            {
                double wingW = MathUtil.ClampD(w * (0.22 + rng.NextDouble() * 0.14), 6.0, w * 0.4);
                double wingD = d * (0.62 + rng.NextDouble() * 0.3);
                boxes.Add(new BoxSpec { X0 = x0, Z0 = z0, X1 = x0 + wingW, Z1 = z0 + wingD, Y0 = 0, Y1 = height, Facade = facade });
                boxes.Add(new BoxSpec { X1 = x1, Z0 = z0, X0 = x1 - wingW, Z1 = z0 + wingD, Y0 = 0, Y1 = height, Facade = facade });
                boxes.Add(new BoxSpec { X0 = x0 + wingW, Z0 = z0, X1 = x1 - wingW, Z1 = Math.Min(z1, z0 + wingD * 0.45), Y0 = 0, Y1 = height, Facade = facade });
                break;
            }
            case 4: // stepped setback tower
            {
                double cx = (x0 + x1) * 0.5, cz = (z0 + z1) * 0.5;
                double t = 1.0;
                double h = 0.0;
                double step = 0.55 + rng.NextDouble() * 0.25;
                int tiers = 3;
                for (int i = 0; i < tiers; i++)
                {
                    double nextH = height * (i + 1) / (double)tiers;
                    double sw = w * t * 0.5, sd = d * t * 0.5;
                    boxes.Add(new BoxSpec { X0 = cx - sw, Z0 = cz - sd, X1 = cx + sw, Z1 = cz + sd, Y0 = h, Y1 = nextH, Facade = facade });
                    h = nextH;
                    t *= step;
                }
                break;
            }
            case 5: // industrial: warehouses + optional office block
            {
                int count = rng.Range(1, 2);
                for (int i = 0; i < count; i++)
                {
                    double fx0 = x0 + (x1 - x0) * (i == 0 ? 0.0 : 0.52);
                    double fx1 = x0 + (x1 - x0) * (i == 0 ? 0.48 : 1.0);
                    boxes.Add(new BoxSpec { X0 = fx0, Z0 = z0, X1 = fx1, Z1 = z1, Y0 = 0, Y1 = height * (0.75 + 0.5 * rng.NextDouble()), Facade = 3 });
                }
                if (rng.Chance(0.4))
                {
                    double ow = Math.Min(w * 0.3, 14.0), od = Math.Min(d * 0.35, 12.0);
                    boxes.Add(new BoxSpec
                    {
                        X0 = x1 - ow - 0.5, Z0 = z0 + 1.0, X1 = x1 - 0.5, Z1 = z0 + 1.0 + od,
                        Y0 = 0, Y1 = height + rng.Range(4, 12), Facade = 0
                    });
                }
                break;
            }
            default: // rectangular
            {
                boxes.Add(new BoxSpec { X0 = x0, Z0 = z0, X1 = x1, Z1 = z1, Y0 = 0, Y1 = height, Facade = facade });
                break;
            }
        }

        return height;
    }

    /// <summary>
    /// Roof-top detailing for one building box: mechanical units, stairwells,
    /// water tanks, antennas with red beacons. Instances are emitted chunk-local.
    /// </summary>
    public static void EmitRoofDetails(ref Rng rng, in BoxSpec box, DistrictType district,
        double chunkOriginX, double chunkOriginZ,
        List<MMInstance> roofBoxes, List<MMInstance> roofCyls, List<MMInstance> props)
    {
        double topY = box.Y1;
        double lw = box.X1 - box.X0, ld = box.Z1 - box.Z0;
        if (lw < 8.0 || ld < 8.0) return;

        double ox = chunkOriginX, oz = chunkOriginZ;
        var white = new Color(1, 1, 1);

        // Stairwell / rooftop access box
        if (rng.Chance(0.85))
        {
            double sw = Math.Min(lw * 0.18, 3.4), sd = Math.Min(ld * 0.18, 2.8);
            double px = box.X0 + rng.Range(1.5, Math.Max(1.6, lw - sw - 1.5));
            double pz = box.Z0 + rng.Range(1.5, Math.Max(1.6, ld - sd - 1.5));
            roofBoxes.Add(MMInstance.Box(px + sw / 2 - ox, topY + 1.35 - 0, pz + sd / 2 - oz, sw, 2.7, sd,
                new Color(0.42f, 0.44f, 0.47f), white));
        }

        // AC / mechanical units
        int acCount = rng.Range(district == DistrictType.Industrial ? 1 : 2, district == DistrictType.Industrial ? 4 : 7);
        for (int i = 0; i < acCount; i++)
        {
            double uw = rng.Range(1.1, 2.6), ud = rng.Range(1.1, 2.4), uh = rng.Range(0.8, 1.7);
            double px = box.X0 + rng.Range(1.2, Math.Max(1.3, lw - uw - 1.2));
            double pz = box.Z0 + rng.Range(1.2, Math.Max(1.3, ld - ud - 1.2));
            roofBoxes.Add(MMInstance.Box(px + uw / 2 - ox, topY + uh / 2, pz + ud / 2 - oz, uw, uh, ud,
                new Color(0.35f, 0.37f, 0.40f), white));
        }

        // Water tank (cylinder)
        if (rng.Chance(0.4))
        {
            double r = rng.Range(0.9, 1.5), h = rng.Range(1.6, 3.0);
            double px = box.X0 + rng.Range(1.5, Math.Max(1.6, lw - 1.5));
            double pz = box.Z0 + rng.Range(1.5, Math.Max(1.6, ld - 1.5));
            roofCyls.Add(MMInstance.Box(px - ox, topY + h / 2, pz - oz, r * 2, h, r * 2,
                new Color(0.55f, 0.35f, 0.22f), white));
        }

        // Antenna + red aviation beacon (tall downtown buildings only)
        if (topY > 60.0 && rng.Chance(0.55))
        {
            double ah = rng.Range(6, 16);
            double px = box.CenterX, pz = box.CenterZ;
            roofBoxes.Add(MMInstance.Box(px - ox, topY + ah / 2, pz - oz, 0.28, ah, 0.28,
                new Color(0.2f, 0.2f, 0.22f), white));
            // Beacon: emissive red via props custom data (custom.g = 3 selects red beacon)
            props.Add(MMInstance.Box(px - ox, topY + ah + 0.25, pz - oz, 0.5, 0.5, 0.5,
                new Color(1, 1, 1), new Color(3, 0.05f, 0.05f)));
        }
    }
}
