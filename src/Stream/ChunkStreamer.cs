using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using InfiniteCity.Core;
using InfiniteCity.Gen;
using InfiniteCity.Render;
using InfiniteCity.Sim;

namespace InfiniteCity.Stream;

/// <summary>
/// Main-thread chunk lifecycle manager:
/// - requests the wanted chunk set from the scheduler (view radius + far ring)
/// - integrates completed results into the SceneTree within a time budget
/// - toggles LOD levels by distance (detail nodes, collision)
/// - maintains a capped pool of real PointLights at the nearest street lamps
/// - unloads distant chunks (bounded memory)
/// - supports floating-origin shifts
/// </summary>
public sealed partial class ChunkStreamer : Node3D
{
    private sealed class ChunkNode
    {
        public long Cx, Cz;
        public int Lod;
        public Node3D Root;
        public MeshInstance3D Surfaces, Markings, Water;
        public MultiMeshInstance3D Buildings, RoofProps, RoofCyls, Trees, Lamps, Emissives, ParkedCars;
        public List<LampLightPos> LampLights = new(16);
        public List<Vector3> CollisionFaces;
        public List<Aabb> CollisionBoxes;
        public StaticBody3D Collision;
        public bool CollisionBuilt;
    }

    public const float CollisionRadius = 2;      // chunks
    public const float DetailRadius = 3;         // chunks (markings, parked cars visible)
    public const int MaxLampLights = 26;

    private ChunkScheduler _scheduler;
    private MaterialLib _materials;
    private readonly Dictionary<(long, long), ChunkNode> _chunks = new(256);
    private readonly List<ChunkRequest> _requests = new(512);
    private int _viewRadius = 5;
    private int _farRadius = 7;
    private long _lastPlayerCx = long.MaxValue, _lastPlayerCz = long.MaxValue;

    // stats
    public double LastIntegrationMs { get; private set; }
    public double AvgIntegrationMs { get; private set; } = 1.0;
    public int LoadedChunks => _chunks.Count;
    public int CollisionChunks { get; private set; }
    public ChunkScheduler Scheduler => _scheduler;

    public void Setup(WorldStructure structure, WorldMaps maps, MaterialLib materials, AppSettings settings)
    {
        _materials = materials;
        _viewRadius = settings.ViewDistanceForPreset;
        _farRadius = _viewRadius + 2;
        int workers = Math.Clamp(System.Environment.ProcessorCount - 1, 2, 6);
        _scheduler?.Dispose();
        _scheduler = new ChunkScheduler(structure, maps, workers);
    }

    public bool HasChunk(long cx, long cz) => _chunks.ContainsKey((cx, cz));

    public void SetViewDistance(int radius)
    {
        radius = Math.Clamp(radius, 2, 8);
        if (radius == _viewRadius) return;
        _viewRadius = radius;
        _farRadius = radius + 2;
        _lastPlayerCx = long.MaxValue; // force request refresh
    }

    public void DisposeScheduler()
    {
        _scheduler?.Dispose();
        _scheduler = null;
    }

    // ------------------------------------------------------------------
    // Per-frame update
    // ------------------------------------------------------------------

    private double _originX, _originZ; // floating origin offset (global -> local)
    public double OriginX => _originX;
    public double OriginZ => _originZ;

    /// <summary>Player position in GLOBAL world coordinates (unshifted).</summary>
    public Vector3 PlayerGlobal { get; private set; }

    public void Update(double globalX, double globalZ, Vector3 velocity)
    {
        PlayerGlobal = new Vector3((float)globalX, 0, (float)globalZ);

        // Floating origin: keep rendered coordinates small.
        if (Math.Abs(globalX - _originX) > 4096 || Math.Abs(globalZ - _originZ) > 4096)
        {
            _originX = globalX;
            _originZ = globalZ;
            foreach (var kv in _chunks) RepositionChunk(kv.Value);
        }

        long pcx = (long)Math.Floor(globalX / WorldStructure.ChunkSize);
        long pcz = (long)Math.Floor(globalZ / WorldStructure.ChunkSize);

        if (pcx != _lastPlayerCx || pcz != _lastPlayerCz)
        {
            _lastPlayerCx = pcx;
            _lastPlayerCz = pcz;
            RebuildRequests(pcx, pcz, velocity);
            UnloadFar(pcx, pcz);
        }
    }

    private void RebuildRequests(long pcx, long pcz, Vector3 velocity)
    {
        _requests.Clear();
        var vDir = new Vector2(velocity.X, velocity.Z);
        bool moving = vDir.LengthSquared() > 1f;
        vDir = moving ? vDir.Normalized() : Vector2.Zero;

        for (long dx = -_farRadius; dx <= _farRadius; dx++)
        {
            for (long dz = -_farRadius; dz <= _farRadius; dz++)
            {
                int d = (int)Math.Max(Math.Abs(dx), Math.Abs(dz));
                long cx = pcx + dx, cz = pcz + dz;
                int lod = d <= _viewRadius ? 0 : 2;

                var key = (cx, cz);
                if (_chunks.TryGetValue(key, out var existing) && existing.Lod == lod) continue;

                double dist = Math.Sqrt(dx * dx + dz * dz);
                double priority = 1000 - dist;
                if (moving) // direction-of-travel bias
                {
                    double dirDot = (dx * vDir.X + dz * vDir.Y) / Math.Max(1, dist);
                    priority += 350 * dirDot;
                }
                _requests.Add(new ChunkRequest(cx, cz, lod, priority));
            }
        }
        _scheduler.SetDesired(_requests);
    }

    private void UnloadFar(long pcx, long pcz)
    {
        var toRemove = new List<(long, long)>();
        foreach (var kv in _chunks)
        {
            long d = Math.Max(Math.Abs(kv.Key.Item1 - pcx), Math.Abs(kv.Key.Item2 - pcz));
            if (d > (long)_farRadius) toRemove.Add(kv.Key);
        }
        foreach (var key in toRemove)
        {
            DestroyCollision(_chunks[key]);
            _chunks[key].Root.QueueFree();
            _chunks.Remove(key);
        }
    }

    // ------------------------------------------------------------------
    // Integration of completed results (time-budgeted)
    // ------------------------------------------------------------------

    /// <summary>Poll and integrate results. Returns number integrated.</summary>
    public int IntegrateResults(double budgetMs, bool unlimited = false)
    {
        var sw = Stopwatch.StartNew();
        int count = 0;
        double total = 0;
        while (_scheduler.HasCompleted)
        {
            ChunkResult r = _scheduler.PollResult();
            if (r == null) break;
            long d = Math.Max(Math.Abs(r.Cx - _lastPlayerCx), Math.Abs(r.Cz - _lastPlayerCz));
            if (d > (long)_farRadius)
            {
                CanceledByDistance++;
                continue; // stale
            }
            var swInt = Stopwatch.StartNew();
            Integrate(r);
            total += swInt.Elapsed.TotalMilliseconds;
            count++;
            if (!unlimited && sw.Elapsed.TotalMilliseconds > budgetMs) break;
        }
        if (count > 0)
        {
            LastIntegrationMs = total / count;
            AvgIntegrationMs = AvgIntegrationMs * 0.9 + LastIntegrationMs * 0.1;
        }
        return count;
    }

    public int CanceledByDistance { get; private set; }

    private void Integrate(ChunkResult r)
    {
        var key = (r.Cx, r.Cz);
        if (_chunks.TryGetValue(key, out var old))
        {
            DestroyCollision(old);
            old.Root.QueueFree();
            _chunks.Remove(key);
        }

        var node = new ChunkNode { Cx = r.Cx, Cz = r.Cz, Lod = r.Lod, CollisionFaces = r.CollisionFaces, CollisionBoxes = r.CollisionBoxes };
        var root = new Node3D { Name = $"Chunk_{r.Cx}_{r.Cz}" };
        node.Root = root;
        RepositionChunk(node);

        ArrayMesh surfaces = MeshFactory.FromMeshData(r.Lod == 0 ? r.Surfaces : r.Impostors);
        if (surfaces != null)
        {
            var mi = new MeshInstance3D { Mesh = surfaces, MaterialOverride = r.Lod == 0 ? _materials.Surface : _materials.Impostor, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
            node.Surfaces = mi;
            root.AddChild(mi);
        }
        if (r.Lod == 0)
        {
            ArrayMesh markings = MeshFactory.FromMeshData(r.Markings);
            if (markings != null)
            {
                var mi = new MeshInstance3D { Mesh = markings, MaterialOverride = _materials.Markings, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                node.Markings = mi;
                root.AddChild(mi);
            }
        }
        ArrayMesh water = MeshFactory.FromMeshData(r.Water);
        if (water != null)
        {
            var mi = new MeshInstance3D { Mesh = water, MaterialOverride = _materials.Water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            node.Water = mi;
            root.AddChild(mi);
        }

        if (r.Lod == 0)
        {
            node.Buildings = MeshFactory.CreateInstances(MeshFactory.UnitBox(), r.Buildings, _materials.Building);
            node.RoofProps = MeshFactory.CreateInstances(MeshFactory.UnitBox(), r.RoofProps, _materials.BasicTint);
            node.RoofCyls = MeshFactory.CreateInstances(MeshFactory.UnitCylinder(), r.RoofCyls, _materials.BasicTint);
            node.Trees = MeshFactory.CreateInstances(MeshFactory.Tree(), r.Trees, _materials.Foliage);
            node.Lamps = MeshFactory.CreateInstances(MeshFactory.Lamp(), r.Lamps, _materials.Lamp);
            node.Emissives = MeshFactory.CreateInstances(MeshFactory.UnitBox(), r.Emissives, _materials.Emissive);
            node.ParkedCars = MeshFactory.CreateInstances(MeshFactory.Car(), r.ParkedCars, _materials.Vehicle);
            foreach (var mm in new[] { node.Buildings, node.RoofProps, node.RoofCyls, node.Trees, node.Lamps, node.Emissives, node.ParkedCars })
                if (mm != null) root.AddChild(mm);
            node.LampLights.AddRange(r.LampLights);
        }

        _chunks[key] = node;
        AddChild(root);
        ApplyLodTo(node);
    }

    private void RepositionChunk(ChunkNode node)
    {
        node.Root.Position = new Vector3(
            (float)(node.Cx * WorldStructure.ChunkSize - _originX), 0,
            (float)(node.Cz * WorldStructure.ChunkSize - _originZ));
    }

    // ------------------------------------------------------------------
    // LOD toggles + collision (budgeted)
    // ------------------------------------------------------------------

    private double _lodTimer;

    public void ApplyLods(double delta, int maxCollisionBuilds = 1)
    {
        _lodTimer -= delta;
        if (_lodTimer > 0) return;
        _lodTimer = 0.25;

        long pcx = _lastPlayerCx, pcz = _lastPlayerCz;
        foreach (var kv in _chunks)
            ApplyLodTo(kv.Value, kv.Key.Item1, kv.Key.Item2, pcx, pcz);

        // A limited number of collision builds per LOD pass keeps frame spikes bounded.
        var candidates = new List<ChunkNode>();
        foreach (var kv in _chunks)
        {
            long d = Math.Max(Math.Abs(kv.Key.Item1 - pcx), Math.Abs(kv.Key.Item2 - pcz));
            if (d <= (long)CollisionRadius && !kv.Value.CollisionBuilt) candidates.Add(kv.Value);
        }
        foreach (var c in candidates.Take(maxCollisionBuilds)) BuildCollision(c);
    }

    private void ApplyLodTo(ChunkNode node)
    {
        ApplyLodTo(node, node.Cx, node.Cz, _lastPlayerCx, _lastPlayerCz);
    }

    private void ApplyLodTo(ChunkNode node, long cx, long cz, long pcx, long pcz)
    {
        long d = Math.Max(Math.Abs(cx - pcx), Math.Abs(cz - pcz));
        bool detail = d <= DetailRadius;
        if (node.Markings != null) node.Markings.Visible = detail;
        if (node.ParkedCars != null) node.ParkedCars.Visible = detail;
        if (d > CollisionRadius + 1 && node.CollisionBuilt) DestroyCollision(node);
    }

    private void BuildCollision(ChunkNode node)
    {
        if (node.Lod != 0) return;
        var body = new StaticBody3D();
        var shape = new ConcavePolygonShape3D();
        int faceCount = node.CollisionFaces.Count + node.CollisionBoxes.Count * 36;
        var verts = new Vector3[faceCount];
        int vi = 0;
        foreach (var v in node.CollisionFaces) verts[vi++] = v;
        foreach (var box in node.CollisionBoxes)
        {
            Vector3 mn = box.Position, mx = box.Position + box.Size;
            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                verts[vi++] = a; verts[vi++] = b; verts[vi++] = c;
            }
            Vector3 p000 = new(mn.X, mn.Y, mn.Z), p001 = new(mn.X, mn.Y, mx.Z), p010 = new(mn.X, mx.Y, mn.Z), p011 = new(mn.X, mx.Y, mx.Z);
            Vector3 p100 = new(mx.X, mn.Y, mn.Z), p101 = new(mx.X, mn.Y, mx.Z), p110 = new(mx.X, mx.Y, mn.Z), p111 = new(mx.X, mx.Y, mx.Z);
            Face(p000, p001, p101); Face(p000, p101, p100);
            Face(p010, p110, p111); Face(p010, p111, p011);
            Face(p000, p010, p011); Face(p000, p011, p001);
            Face(p100, p101, p111); Face(p100, p111, p110);
            Face(p000, p100, p110); Face(p000, p110, p010);
            Face(p001, p011, p111); Face(p001, p111, p101);
        }
        shape.SetFaces(verts);
        var cs = new CollisionShape3D { Shape = shape };
        body.AddChild(cs);
        node.Collision = body;
        node.CollisionBuilt = true;
        node.Root.AddChild(body);
        CollisionChunks++;
    }

    private void DestroyCollision(ChunkNode node)
    {
        if (!node.CollisionBuilt) return;
        node.Collision.QueueFree();
        node.Collision = null;
        node.CollisionBuilt = false;
        CollisionChunks--;
    }

    // ------------------------------------------------------------------
    // Street lamp light pool (capped real lights near the player)
    // ------------------------------------------------------------------

    private readonly List<OmniLight3D> _lampPool = new();
    private bool _lampPoolBuilt;
    private double _lampTimer;
    public bool LampsOn { get; set; } = true;

    private void BuildLampPool()
    {
        for (int i = 0; i < MaxLampLights; i++)
        {
            var l = new OmniLight3D
            {
                LightColor = new Color(1f, 0.85f, 0.68f),
                LightEnergy = 3.2f,
                OmniRange = 14f,
                OmniAttenuation = 1.6f,
                ShadowEnabled = false,
                LightSpecular = 0.4f
            };
            AddChild(l);
            _lampPool.Add(l);
        }
        _lampPoolBuilt = true;
    }

    private void UpdateLampPool(double delta)
    {
        _lampTimer -= delta;
        if (_lampTimer > 0) return;
        _lampTimer = 0.5;
        if (!_lampPoolBuilt) BuildLampPool();

        // Collect lamp positions from nearby chunks, keep the nearest ones lit.
        var cands = new List<(float dist, Vector3 pos, float warm)>(128);
        foreach (var kv in _chunks)
        {
            long d = Math.Max(Math.Abs(kv.Key.Item1 - _lastPlayerCx), Math.Abs(kv.Key.Item2 - _lastPlayerCz));
            if (d > CollisionRadius + 1) continue;
            foreach (var lamp in kv.Value.LampLights)
            {
                float dx = lamp.Global.X - PlayerGlobal.X;
                float dz = lamp.Global.Z - PlayerGlobal.Z;
                cands.Add((dx * dx + dz * dz, lamp.Global, lamp.Warm));
            }
        }
        cands.Sort((a, b) => a.dist.CompareTo(b.dist));
        for (int i = 0; i < _lampPool.Count; i++)
        {
            var l = _lampPool[i];
            if (i < cands.Count)
            {
                l.Visible = LampsOn;
                l.Position = new Vector3(
                    (float)(cands[i].pos.X - _originX), cands[i].pos.Y, (float)(cands[i].pos.Z - _originZ));
                float w = cands[i].warm;
                l.LightColor = new Color(1f, 0.78f + 0.14f * w, 0.55f + 0.3f * w);
            }
            else
            {
                l.Visible = false;
            }
        }
    }

    public void TickLamps(double delta)
    {
        // UpdateLampPool builds the pool on its first call, so this must not be
        // gated on _lampPoolBuilt (otherwise the pool would never be created).
        UpdateLampPool(delta);
    }

    // ------------------------------------------------------------------
    // Queries
    // ------------------------------------------------------------------

    public DistrictType DistrictAtGlobal(double x, double z, WorldMaps maps)
    {
        return maps.DistrictAt(x, z);
    }
}
