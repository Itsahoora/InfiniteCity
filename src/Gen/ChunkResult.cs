using System.Collections.Generic;
using Godot;

namespace InfiniteCity.Gen;

/// <summary>One instance for a chunk-local MultiMesh (transform + per-instance color + custom data).</summary>
public readonly struct MMInstance
{
    public readonly Transform3D Xf;
    public readonly Color Color;
    public readonly Color Custom;

    public MMInstance(in Transform3D xf, in Color color, in Color custom)
    {
        Xf = xf; Color = color; Custom = custom;
    }

    public static MMInstance Box(double cx, double cy, double cz, double sx, double sy, double sz, in Color color, in Color custom)
    {
        var xf = new Transform3D(Basis.Identity, new Vector3((float)cx, (float)cy, (float)cz));
        xf = xf.Scaled(new Vector3((float)sx, (float)sy, (float)sz));
        return new MMInstance(xf, color, custom);
    }

    public static MMInstance YawBox(double cx, double cy, double cz, double sx, double sy, double sz, float yawDegrees, in Color color, in Color custom)
    {
        var b = new Basis(Vector3.Up, Mathf.DegToRad(yawDegrees));
        var xf = new Transform3D(b, new Vector3((float)cx, (float)cy, (float)cz));
        xf = xf.ScaledLocal(new Vector3((float)sx, (float)sy, (float)sz));
        return new MMInstance(xf, color, custom);
    }
}

/// <summary>A single emission point for the near-player street lamp light pool.</summary>
public readonly struct LampLightPos
{
    public readonly Vector3 Global;  // world position (doubles not needed; |coord| < 4096 near player)
    public readonly float Warm;     // 0..1 warm vs cool lamp tint
    public LampLightPos(Vector3 global, float warm) { Global = global; Warm = warm; }
}

/// <summary>Immutable generation result for one chunk. Nothing here touches the SceneTree.</summary>
public sealed class ChunkResult
{
    public readonly long Cx, Cz;
    public readonly ulong WorldSeed;
    public readonly int Lod;             // 0 = full detail, 2 = far/impostor
    public readonly double GenMs;

    public readonly MeshData Surfaces;   // ground, roads, sidewalks, curbs, bridges (vertex-colored)
    public readonly MeshData Markings;   // lane paint (own material)
    public readonly MeshData Water;      // water surface
    public readonly MeshData Impostors;  // far-chunk merged geometry incl. building silhouettes

    public readonly List<MMInstance> Buildings;
    public readonly List<MMInstance> RoofProps;   // boxes (AC units, stairwells)
    public readonly List<MMInstance> RoofCyls;   // cylinders (tanks, silos)
    public readonly List<MMInstance> Trees;
    public readonly List<MMInstance> Lamps;
    public readonly List<MMInstance> Props;      // merged-static props already in Surfaces; this list is unused
    public readonly List<MMInstance> Emissives;  // always-on emissive boxes (aviation beacons)
    public readonly List<MMInstance> ParkedCars;

    public readonly List<LampLightPos> LampLights;   // global-space lamp head positions
    public readonly List<Vector3> CollisionFaces;    // triangle soup (ground + curbs + bridge decks)
    public readonly List<Aabb> CollisionBoxes;       // building boxes, chunk-local

    public readonly float MaxBuildingHeight;
    public readonly ulong ContentHash;

    public ChunkResult(long cx, long cz, ulong seed, int lod, double genMs,
        MeshData surfaces, MeshData markings, MeshData water, MeshData impostors,
        List<MMInstance> buildings, List<MMInstance> roofProps, List<MMInstance> roofCyls,
        List<MMInstance> trees, List<MMInstance> lamps, List<MMInstance> emissives, List<MMInstance> parkedCars,
        List<LampLightPos> lampLights, List<Vector3> collisionFaces, List<Aabb> collisionBoxes,
        float maxHeight, ulong contentHash)
    {
        Cx = cx; Cz = cz; WorldSeed = seed; Lod = lod; GenMs = genMs;
        Surfaces = surfaces; Markings = markings; Water = water; Impostors = impostors;
        Buildings = buildings; RoofProps = roofProps; RoofCyls = roofCyls;
        Trees = trees; Lamps = lamps; Emissives = emissives; ParkedCars = parkedCars;
        LampLights = lampLights; CollisionFaces = collisionFaces; CollisionBoxes = collisionBoxes;
        MaxBuildingHeight = maxHeight; ContentHash = contentHash;
    }
}
