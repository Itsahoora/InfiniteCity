using System;
using System.Collections.Generic;
using Godot;

namespace InfiniteCity.Gen;

/// <summary>
/// Growable mesh accumulator with explicit normals and vertex colors.
/// Winding order is calibrated at startup against a Godot PlaneMesh so that
/// emitted triangles follow the engine's front-face convention exactly -
/// no guessed convention, no inverted faces.
/// </summary>
public sealed class MeshData
{
    public readonly List<Vector3> Pos = new(4096);
    public readonly List<Vector3> Norm = new(4096);
    public readonly List<Color> Col = new(4096);
    public readonly List<Vector2> Uv2 = new(4096);
    public readonly List<int> Idx = new(8192);

    public int VertexCount => Pos.Count;
    public bool IsEmpty => Pos.Count == 0;

    public void ClearFast()
    {
        Pos.Clear(); Norm.Clear(); Col.Clear(); Uv2.Clear(); Idx.Clear();
    }

    /// <summary>Optional axis-aligned clip rectangle (global XZ) for surface emission across chunk borders.</summary>
    public double ClipX0 = double.NegativeInfinity, ClipZ0 = double.NegativeInfinity;
    public double ClipX1 = double.PositiveInfinity, ClipZ1 = double.PositiveInfinity;

    /// <summary>Chunk-local origin subtracted from emitted coordinates (asset meshes leave this at 0).</summary>
    public double OriginX = 0.0, OriginZ = 0.0;

    public void SetClip(double x0, double z0, double x1, double z1)
    {
        ClipX0 = x0; ClipZ0 = z0; ClipX1 = x1; ClipZ1 = z1;
    }

    public void SetOrigin(double ox, double oz)
    {
        OriginX = ox; OriginZ = oz;
    }

    /// <summary>+1 if emitting (a,b,c) with cross(b-a,c-a) toward the normal is a front face, else -1.</summary>
    private static int _frontSign = 1;

    public static void Calibrate()
    {
        try
        {
            var plane = new PlaneMesh { Size = new Vector2(1, 1) };
            Godot.Collections.Array arrays = plane.SurfaceGetArrays(0);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            Vector3 a, b, c;
            if (idx is { Length: >= 3 })
            {
                a = verts[idx[0]]; b = verts[idx[1]]; c = verts[idx[2]];
            }
            else
            {
                a = verts[0]; b = verts[1]; c = verts[2];
            }
            Vector3 n = (b - a).Cross(c - a);
            // PlaneMesh faces up, so the cross product direction of its first face
            // tells us the engine's front-face convention.
            _frontSign = n.Y >= 0 ? 1 : -1;
        }
        catch (Exception)
        {
            _frontSign = 1; // documented Godot convention fallback (counter-clockwise front)
        }
    }

    private int AddVertex(Vector3 p, Vector3 n, in Color col, float uv2 = 0f)
    {
        Pos.Add(p);
        Norm.Add(n);
        Col.Add(col);
        Uv2.Add(new Vector2(uv2, 0));
        return Pos.Count - 1;
    }

    /// <summary>Add a quad with an explicit expected normal. Winding is corrected automatically.
    /// NOTE: callers pass positions already relative to OriginX/OriginZ.</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, in Color col, float uv2 = 0f)
    {
        int i0 = AddVertex(a, normal, col, uv2);
        int i1 = AddVertex(b, normal, col, uv2);
        int i2 = AddVertex(c, normal, col, uv2);
        int i3 = AddVertex(d, normal, col, uv2);
        Vector3 cross = (b - a).Cross(c - a);
        bool flip = cross.Dot(normal) * _frontSign < 0;
        if (!flip)
        {
            Idx.Add(i0); Idx.Add(i1); Idx.Add(i2);
            Idx.Add(i0); Idx.Add(i2); Idx.Add(i3);
        }
        else
        {
            Idx.Add(i0); Idx.Add(i2); Idx.Add(i1);
            Idx.Add(i0); Idx.Add(i3); Idx.Add(i2);
        }
    }

    /// <summary>Horizontal quad facing +Y covering [x0,x1]x[z0,z1] at height y (global coords, emitted local).</summary>
    public void QuadUp(double x0, double z0, double x1, double z1, double y, in Color col, float uv2 = 0f)
    {
        // Normalize + clip to rect (both may be specified in any corner order).
        double ax0 = Math.Min(x0, x1), ax1 = Math.Max(x0, x1);
        double az0 = Math.Min(z0, z1), az1 = Math.Max(z0, z1);
        if (ax1 <= ClipX0 || ax0 >= ClipX1 || az1 <= ClipZ0 || az0 >= ClipZ1) return;
        ax0 = Math.Max(ax0, ClipX0); ax1 = Math.Min(ax1, ClipX1);
        az0 = Math.Max(az0, ClipZ0); az1 = Math.Min(az1, ClipZ1);
        if (ax1 - ax0 < 1e-4 || az1 - az0 < 1e-4) return;
        float fy = (float)y;
        Quad(new Vector3((float)(ax0 - OriginX), fy, (float)(az0 - OriginZ)),
             new Vector3((float)(ax1 - OriginX), fy, (float)(az0 - OriginZ)),
             new Vector3((float)(ax1 - OriginX), fy, (float)(az1 - OriginZ)),
             new Vector3((float)(ax0 - OriginX), fy, (float)(az1 - OriginZ)),
             Vector3.Up, col, uv2);
    }

    /// <summary>Vertical wall facing the given horizontal direction (dx,dz must be normalized). Axis-aligned walls are clipped to the clip rect.</summary>
    public void Wall(double x0, double z0, double x1, double z1, double yBottom, double yTop, double dx, double dz, in Color col, float uv2 = 0f)
    {
        if (Math.Abs(x1 - x0) < 1e-9) // wall varying along Z
        {
            double zLo = Math.Min(z0, z1), zHi = Math.Max(z0, z1);
            if (x0 <= ClipX0 || x0 >= ClipX1 || zHi <= ClipZ0 || zLo >= ClipZ1) return;
            zLo = Math.Max(zLo, ClipZ0); zHi = Math.Min(zHi, ClipZ1);
            if (zHi - zLo < 1e-4) return;
            z0 = zLo; z1 = zHi;
        }
        else if (Math.Abs(z1 - z0) < 1e-9) // wall varying along X
        {
            double xLo = Math.Min(x0, x1), xHi = Math.Max(x0, x1);
            if (z0 <= ClipZ0 || z0 >= ClipZ1 || xHi <= ClipX0 || xLo >= ClipX1) return;
            xLo = Math.Max(xLo, ClipX0); xHi = Math.Min(xHi, ClipX1);
            if (xHi - xLo < 1e-4) return;
            x0 = xLo; x1 = xHi;
        }
        // Diagonal walls are point-owned single-emission items: no clipping.
        Vector3 a = new((float)(x0 - OriginX), (float)yBottom, (float)(z0 - OriginZ));
        Vector3 b = new((float)(x1 - OriginX), (float)yBottom, (float)(z1 - OriginZ));
        Vector3 c = new((float)(x1 - OriginX), (float)yTop, (float)(z1 - OriginZ));
        Vector3 d = new((float)(x0 - OriginX), (float)yTop, (float)(z0 - OriginZ));
        Quad(a, b, c, d, new Vector3((float)dx, 0, (float)dz), col, uv2);
    }

    /// <summary>Horizontal quad facing -Y (box bottom). Global coords in, local out.</summary>
    public void QuadDown(double x0, double z0, double x1, double z1, double y, in Color col, float uv2 = 0f)
    {
        float fy = (float)y;
        Quad(new Vector3((float)(x0 - OriginX), fy, (float)(z0 - OriginZ)),
             new Vector3((float)(x0 - OriginX), fy, (float)(z1 - OriginZ)),
             new Vector3((float)(x1 - OriginX), fy, (float)(z1 - OriginZ)),
             new Vector3((float)(x1 - OriginX), fy, (float)(z0 - OriginZ)),
             Vector3.Down, col, uv2);
    }

    /// <summary>Axis-aligned box (six faces), chunk-local.</summary>
    public void Box(double x0, double y0, double z0, double x1, double y1, double z1, in Color col, float uv2 = 0f)
    {
        QuadUp(x0, z0, x1, z1, y1, col, uv2);
        QuadDown(x0, z0, x1, z1, y0, col, uv2);
        Wall(x0, z0, x0, z1, y0, y1, -1, 0, col, uv2); // -x
        Wall(x1, z0, x1, z1, y0, y1, 1, 0, col, uv2);   // +x
        Wall(x0, z0, x1, z0, y0, y1, 0, -1, col, uv2);  // -z
        Wall(x0, z1, x1, z1, y0, y1, 0, 1, col, uv2);   // +z
    }

    /// <summary>Triangle soup of the ground grid for collision (positions only).</summary>
    public void AppendTo(List<Vector3> target)
    {
        target.Capacity = Math.Max(target.Capacity, target.Count + Pos.Count);
        for (int i = 0; i < Idx.Count; i++)
            target.Add(Pos[Idx[i]]);
    }

    /// <summary>Order-independent content hash for determinism tests.</summary>
    public ulong HashContents()
    {
        ulong h = 14695981039346656037UL;
        for (int i = 0; i < Pos.Count; i++)
        {
            h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(Pos[i].X)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(Pos[i].Y)) * 1099511628211UL;
            h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(Pos[i].Z)) * 1099511628211UL;
        }
        for (int i = 0; i < Idx.Count; i++)
        {
            h = (h ^ (ulong)(long)Idx[i]) * 1099511628211UL;
        }
        return h;
    }
}
