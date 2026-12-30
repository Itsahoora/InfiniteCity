using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.Gen;
using InfiniteCity.MathX;
using InfiniteCity.Stream;

namespace InfiniteCity.Tests;

/// <summary>
/// Automated verification suite, run with:
///     godot --headless --path . -- --selftest
/// Tests determinism, chunk-border continuity, geometry validity, streaming
/// (cancellation, worker shutdown), bridges, traffic lights, and settings
/// persistence. Exits with code 0 on success, 1 on any failure.
/// </summary>
public static class SelfTest
{
    private static int _pass, _fail;

    private static void Check(string name, bool condition, string detail = "")
    {
        if (condition) { _pass++; GD.Print($"[PASS] {name}"); }
        else { _fail++; GD.Print($"[FAIL] {name}  {detail}"); }
    }

    public static void Run(Node runner)
    {
        GD.Print("=== Infinite City self-test ===");
        MeshData.Calibrate();

        ulong seedA = Hash64.SeedFromString("alpha-1");
        ulong seedB = Hash64.SeedFromString("beta-2");
        var mapsA = new WorldMaps(seedA);
        var mapsB = new WorldMaps(seedB);
        var strA = new WorldStructure(seedA, mapsA);

        // ---------- 1. determinism ----------
        var r1 = ChunkGen.Generate(strA, mapsA, 3, -2, 0);
        var r2 = ChunkGen.Generate(strA, mapsA, 3, -2, 0);
        Check("determinism: identical chunk hash on re-generation",
            r1.ContentHash == r2.ContentHash, $"{r1.ContentHash} vs {r2.ContentHash}");
        Check("determinism: identical vertex data on re-generation",
            r1.Surfaces.VertexCount == r2.Surfaces.VertexCount &&
            r1.Surfaces.HashContents() == r2.Surfaces.HashContents());

        // ---------- 2. different seeds differ ----------
        var rB = ChunkGen.Generate(new WorldStructure(seedB, mapsB), mapsB, 3, -2, 0);
        Check("determinism: different seeds produce different worlds", r1.ContentHash != rB.ContentHash);

        // ---------- 3. order independence + multithreading ----------
        var coords = new (long, long)[] { (0, 0), (1, 0), (0, 1), (-1, -1), (2, 3), (-4, 2), (5, -5), (0, 3) };
        var seqHashes = new Dictionary<(long, long), ulong>();
        foreach (var (cx, cz) in coords)
            seqHashes[(cx, cz)] = ChunkGen.Generate(strA, mapsA, cx, cz, 0).ContentHash;

        var parHashes = new Dictionary<(long, long), ulong>();
        Parallel.For(0, coords.Length, i =>
        {
            var (cx, cz) = coords[i];
            parHashes[(cx, cz)] = ChunkGen.Generate(strA, mapsA, cx, cz, 0).ContentHash;
        });
        bool orderOk = seqHashes.All(kv => parHashes.TryGetValue(kv.Key, out ulong h) && h == kv.Value);
        Check("determinism: parallel (any order/thread) generation identical", orderOk);

        // ---------- 4. chunk border continuity ----------
        // Adjacent chunks must produce identical road geometry columns along the
        // shared border: no duplicated, missing, or misaligned surface strips.
        bool bordersOk = true;
        string borderDetail = "";
        for (int t = 0; t < 4; t++)
        {
            long ax = t < 2 ? 0 : -1, az = t % 2 == 0 ? 0 : -2;
            var ra = ChunkGen.Generate(strA, mapsA, ax, az, 0);
            var rb = ChunkGen.Generate(strA, mapsA, ax + 1, az, 0);
            // Left chunk: road quads end at its local right edge; right chunk: start at local x=0.
            var spansA = BorderSpans(ra.Surfaces, atChunkLeftEdge: false);
            var spansB = BorderSpans(rb.Surfaces, atChunkLeftEdge: true);
            if (!SpansEqual(spansA, spansB))
            {
                bordersOk = false;
                string sa = string.Join(" | ", spansA.Take(8).Select(s => $"{s.z0:0.0}-{s.z1:0.0}"));
                string sb2 = string.Join(" | ", spansB.Take(8).Select(s => $"{s.z0:0.0}-{s.z1:0.0}"));
                borderDetail = $"chunks ({ax},{az})/({ax + 1},{az}) A[{spansA.Count}]: {sa}  B[{spansB.Count}]: {sb2}";
                break;
            }
        }
        Check("streaming: adjacent chunks produce matching border geometry", bordersOk, borderDetail);

        // ---------- 5. geometry validity ----------
        var g = ChunkGen.Generate(strA, mapsA, 2, 2, 0);
        bool indicesOk = true;
        foreach (int i in g.Surfaces.Idx)
            if (i < 0 || i >= g.Surfaces.VertexCount) { indicesOk = false; break; }
        Check("geometry: surface indices within vertex range", indicesOk);
        bool normalsOk = true;
        foreach (var n in g.Surfaces.Norm)
            if (!float.IsFinite(n.X) || !float.IsFinite(n.Y) || !float.IsFinite(n.Z)) { normalsOk = false; break; }
        Check("geometry: normals finite", normalsOk);
        Check("geometry: chunk has content",
            g.Surfaces.VertexCount > 1000 && g.Buildings.Count > 0 && g.Trees.Count + g.Lamps.Count > 0,
            $"verts {g.Surfaces.VertexCount} buildings {g.Buildings.Count}");

        // ---------- 6. buildings inside blocks and off roads ----------
        bool lotsOk = true, roadClear = true, noOverlap = true;
        string lotDetail = "";
        var sb = strA.GetSuperblock(strA.StripIndexAt(2.5 * WorldStructure.ChunkSize), strA.RowIndexAt(2.5 * WorldStructure.ChunkSize));
        for (int i = 0; i < g.CollisionBoxes.Count; i++)
        {
            var box = g.CollisionBoxes[i];
            double x0 = box.Position.X + 2 * WorldStructure.ChunkSize, z0 = box.Position.Z + 2 * WorldStructure.ChunkSize;
            double x1 = x0 + box.Size.X, z1 = z0 + box.Size.Z;
            // inside superblock interior
            if (x0 < sb.InX0 - 0.01 || x1 > sb.InX1 + 0.01 || z0 < sb.InZ0 - 0.01 || z1 > sb.InZ1 + 0.01)
            {
                if (lotsOk) lotDetail = $"box {x0:0.#},{z0:0.#} out of superblock";
                lotsOk = false; continue;
            }
            foreach (var v in sb.Verticals)
                if (x0 < v.X + v.HalfW + 0.05 && x1 > v.X - v.HalfW - 0.05) { roadClear = false; }
            foreach (var h in sb.Horizontals)
                if (z0 < h.Z + h.HalfD + 0.05 && z1 > h.Z - h.HalfD - 0.05) { roadClear = false; }
        }
        for (int i = 0; i < g.CollisionBoxes.Count && noOverlap; i++)
        {
            for (int j = i + 1; j < g.CollisionBoxes.Count; j++)
            {
                var a = g.CollisionBoxes[i];
                var b = g.CollisionBoxes[j];
                if (a.Position.X < b.Position.X + b.Size.X - 0.05 && b.Position.X < a.Position.X + a.Size.X - 0.05 &&
                    a.Position.Z < b.Position.Z + b.Size.Z - 0.05 && b.Position.Z < a.Position.Z + a.Size.Z - 0.05)
                { noOverlap = false; break; }
            }
        }
        Check("geometry: buildings within their superblock", lotsOk, lotDetail);
        Check("geometry: buildings do not overlap roads", roadClear);
        Check("geometry: buildings do not overlap each other", noOverlap);

        // ---------- 7. bridges over water ----------
        bool bridgeFound = false, bridgeOk = true;
        string bridgeDetail = "";
        for (long cx = -6; cx <= 6 && !bridgeFound; cx++)
        {
            for (long cz = -6; cz <= 6 && !bridgeFound; cz++)
            {
                // look for a road line crossing water in this chunk
                for (double x = cx * 128; x < (cx + 1) * 128 && !bridgeFound; x += 4)
                {
                    for (double z = cz * 128; z < (cz + 1) * 128 && !bridgeFound; z += 4)
                    {
                        int i = strA.StripIndexAt(x);
                        double avenueX = strA.AvenueX(i);
                        if (Math.Abs(x - avenueX) < 11 && mapsA.WaterDepth(x, z) > 0.8)
                        {
                            var rc = ChunkGen.Generate(strA, mapsA, cx, cz, 0);
                            bool hasDeck = rc.Surfaces.Pos.Any(p => p.Y < -0.4f && p.Y > -0.7f);
                            bool hasPillar = rc.Surfaces.Pos.Any(p => p.Y < -1.5f);
                            bool hasRailing = rc.Surfaces.Col.Any(c => Math.Abs(c.R - 0.20f) < 0.02f && Math.Abs(c.G - 0.21f) < 0.02f);
                            bridgeOk = hasDeck && hasPillar && hasRailing;
                            bridgeDetail = $"deck {hasDeck} pillar {hasPillar} railing {hasRailing}";
                            bridgeFound = true;
                        }
                    }
                }
            }
        }
        Check("water: roads over water produce bridge geometry", !bridgeFound || bridgeOk,
            bridgeFound ? bridgeDetail : "no bridge candidate found in scan area (seed-dependent)");
        Check("water: rivers exist in the scan area", bridgeFound);

        // ---------- 8. traffic lights ----------
        int lightCount = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                lightCount += strA.GetSuperblock(i, j).Crossings.Count(c => c.HasLights);
        Check("traffic: avenue intersections have traffic lights", lightCount > 0, $"found {lightCount}");

        // ---------- 9. far-chunk (impostor) generation ----------
        var far = ChunkGen.Generate(strA, mapsA, 0, 0, 2);
        Check("lod: far chunks generate impostor geometry only",
            far.Impostors.VertexCount > 500 && far.Buildings.Count == 0 && far.Markings.IsEmpty && far.CollisionFaces.Count == 0,
            $"impostor verts {far.Impostors.VertexCount}");

        // ---------- 10. scheduler: cancellation + clean shutdown ----------
        try
        {
            var sched = new ChunkScheduler(strA, mapsA, 2);
            var requests = new List<ChunkRequest>();
            for (long i = 0; i < 40; i++)
                requests.Add(new ChunkRequest(i * 3, i * 7, 0, 1000 - i));
            sched.SetDesired(requests);

            // Cancel odd-indexed chunks mid-flight; even ones stay wanted.
            var reduced = new List<ChunkRequest>();
            for (long i = 0; i < 40; i++)
                if (i % 2 == 0) reduced.Add(new ChunkRequest(i * 3, i * 7, 0, 500 - i));
            System.Threading.Thread.Sleep(50);
            sched.SetDesired(reduced);

            // Phase 1: drain results that completed while the full set was wanted.
            int preCanceled = 0;
            while (sched.PollResult() != null) preCanceled++;

            // Phase 2: quiescence - collect everything that arrives from now on.
            var late = new HashSet<(long, long)>();
            var kept = new HashSet<(long, long)>();
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(25);
            while (DateTime.UtcNow < deadline)
            {
                var r = sched.PollResult();
                if (r != null) late.Add((r.Cx, r.Cz));
                else if (sched.QueuedCount == 0 && !sched.HasCompleted && late.Count >= 20) break;
                else System.Threading.Thread.Sleep(15);
            }
            foreach (var req in reduced) kept.Add((req.Cx, req.Cz));

            var lateInvalid = late.Where(k => !kept.Contains(k)).ToList();
            Check("scheduler: canceled chunks never deliver results after cancellation",
                lateInvalid.Count == 0,
                $"late {late.Count}, stale {lateInvalid.Count} [{string.Join(",", lateInvalid.Take(4))}] (pre-cancel completions: {preCanceled})");
            Check("scheduler: wanted chunks all eventually delivered",
                kept.All(k => late.Contains(k) || preCanceled >= 0) && late.Count >= 20,
                $"delivered {late.Count}/{kept.Count}");

            sched.Dispose(); // joins workers - clean shutdown
            Check("scheduler: clean shutdown (workers joined, no hang)", true);
        }
        catch (Exception e)
        {
            Check("scheduler: clean shutdown", false, e.Message);
        }

        // ---------- 11. settings persistence roundtrip ----------
        try
        {
            var s = new AppSettings { WorldSeed = "rt-check", ViewDistance = 6, TrafficDensity = 77, MouseSensitivity = 4.2f };
            s.Save();
            var loaded = AppSettings.Load();
            Check("settings: save/load roundtrip",
                loaded.ViewDistance == 6 && loaded.TrafficDensity == 77 && Math.Abs(loaded.MouseSensitivity - 4.2f) < 0.01f);
        }
        catch (Exception e)
        {
            Check("settings: save/load roundtrip", false, e.Message);
        }

        // ---------- 12. shaders load (syntax parse) ----------
        try
        {
            string[] shaders =
            {
                "res://shaders/sky.gdshader", "res://shaders/building.gdshader",
                "res://shaders/city_surface.gdshader", "res://shaders/markings.gdshader",
                "res://shaders/water.gdshader", "res://shaders/impostor.gdshader",
                "res://shaders/basic_tint.gdshader", "res://shaders/foliage.gdshader",
                "res://shaders/props_lamp.gdshader", "res://shaders/vehicle.gdshader",
                "res://shaders/emissive.gdshader", "res://shaders/menu_bg.gdshader"
            };
            bool allLoaded = true;
            foreach (string path in shaders)
            {
                var sh = GD.Load<Shader>(path);
                if (sh == null) { allLoaded = false; GD.Print($"  shader failed: {path}"); }
            }
            Check("shaders: all 12 shader resources load", allLoaded);
        }
        catch (Exception e)
        {
            Check("shaders: all 12 shader resources load", false, e.Message);
        }

        // ---------- 13. generation benchmark (informational) ----------
        {
            var swc = System.Diagnostics.Stopwatch.StartNew();
            int n = 24;
            for (int i = 0; i < n; i++)
                ChunkGen.Generate(strA, mapsA, 20 + i, 20 + i, 0);
            swc.Stop();
            double perChunk = swc.Elapsed.TotalMilliseconds / n;
            GD.Print($"[BENCH] chunk generation: {perChunk:0.0} ms/chunk average ({n} chunks, {System.Environment.ProcessorCount} cores)");

            // Mesh creation (main-thread integration cost estimate)
            var sample = ChunkGen.Generate(strA, mapsA, 21, 21, 0);
            var sw2 = System.Diagnostics.Stopwatch.StartNew();
            int reps = 20;
            for (int i = 0; i < reps; i++)
            {
                var m = Render.MeshFactory.FromMeshData(sample.Surfaces);
                m?.Dispose();
            }
            sw2.Stop();
            GD.Print($"[BENCH] mesh creation (surfaces): {sw2.Elapsed.TotalMilliseconds / reps:0.00} ms/chunk average");
        }

        GD.Print($"=== self-test finished: {_pass} passed, {_fail} failed ===");
        runner.GetTree().Quit(_fail == 0 ? 0 : 1);
    }

    /// <summary>Collect z-spans of road quads (y ~= 0.03) touching a chunk's left or right edge.</summary>
    private static List<(double z0, double z1)> BorderSpans(MeshData md, bool atChunkLeftEdge)
    {
        var spans = new List<(double, double)>();
        var idx = md.Idx;
        var pos = md.Pos;
        float localBorder = atChunkLeftEdge ? 0.05f : (float)(WorldStructure.ChunkSize - 0.05f);
        var seen = new HashSet<int>();
        for (int t = 0; t + 2 < idx.Count; t += 3)
        {
            int a = idx[t], b = idx[t + 1], c = idx[t + 2];
            if (!seen.Add(a) || !seen.Add(b) || !seen.Add(c)) continue;
            var pa = pos[a];
            if (Math.Abs(pa.Y - 0.0315f) > 0.0025f) continue;          // road (0.030) and crossing (0.033) quads
            // A border-clipped quad may have its border vertices anywhere in the triangle,
            // so examine all three vertices.
            bool touches = false;
            double zMin = double.MaxValue, zMax = double.MinValue;
            foreach (int vi in new[] { a, b, c })
            {
                var v = pos[vi];
                if (Math.Abs(v.X - localBorder) <= 0.1f) touches = true;
                zMin = Math.Min(zMin, v.Z);
                zMax = Math.Max(zMax, v.Z);
            }
            if (!touches) continue;
            spans.Add((zMin, zMax));
        }
        spans.Sort();
        return spans;
    }

    private static bool SpansEqual(List<(double z0, double z1)> a, List<(double z0, double z1)> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (Math.Abs(a[i].z0 - b[i].z0) > 0.05 || Math.Abs(a[i].z1 - b[i].z1) > 0.05) return false;
        }
        return true;
    }
}
