using System;
using System.Collections.Generic;
using Godot;
using InfiniteCity.Gen;

namespace InfiniteCity.Render;

/// <summary>
/// Builds engine meshes from generation data and constructs shared procedural
/// asset meshes (unit box, cylinder, tree, lamp, vehicle). All assets are
/// generated in code - the project contains no external art.
/// </summary>
public static class MeshFactory
{
    // ------------------------------------------------------------------
    // MeshData -> ArrayMesh
    // ------------------------------------------------------------------

    public static ArrayMesh FromMeshData(MeshData md)
    {
        if (md == null || md.IsEmpty) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = md.Pos.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = md.Norm.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = md.Col.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = md.Uv2.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = md.Idx.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>MultiMesh instance node from generation instance lists (or null when empty).</summary>
    public static MultiMeshInstance3D CreateInstances(ArrayMesh mesh, List<MMInstance> list, Material material)
    {
        if (list == null || list.Count == 0 || mesh == null) return null;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = mesh,
            // UseColors/UseCustomData must be configured while InstanceCount is still 0.
            UseColors = true,
            UseCustomData = true,
            InstanceCount = list.Count
        };
        for (int i = 0; i < list.Count; i++)
        {
            mm.SetInstanceTransform(i, list[i].Xf);
            mm.SetInstanceColor(i, list[i].Color);
            mm.SetInstanceCustomData(i, list[i].Custom);
        }
        return new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.On, MaterialOverride = material };
    }

    // ------------------------------------------------------------------
    // Shared assets
    // ------------------------------------------------------------------

    private static ArrayMesh _unitBox;
    public static ArrayMesh UnitBox()
    {
        if (_unitBox != null) return _unitBox;
        var md = new MeshData();
        md.Box(-0.5, -0.5, -0.5, 0.5, 0.5, 0.5, Colors.White);
        _unitBox = FromMeshData(md);
        return _unitBox;
    }

    private static ArrayMesh _unitCylinder;
    public static ArrayMesh UnitCylinder()
    {
        if (_unitCylinder != null) return _unitCylinder;
        var md = new MeshData();
        // Diameter 1, height 1, centered at origin, 10 sides.
        const int sides = 10;
        const double r = 0.5;
        for (int i = 0; i < sides; i++)
        {
            double a0 = i * 2 * Math.PI / sides, a1 = (i + 1) * 2 * Math.PI / sides;
            double am = (a0 + a1) * 0.5;
            double x0 = Math.Cos(a0) * r, z0 = Math.Sin(a0) * r;
            double x1 = Math.Cos(a1) * r, z1 = Math.Sin(a1) * r;
            md.Wall(x0, z0, x1, z1, -0.5, 0.5, Math.Cos(am), Math.Sin(am), Colors.White);
        }
        // caps
        for (int i = 0; i < sides; i++)
        {
            double a0 = i * 2 * Math.PI / sides, a1 = (i + 1) * 2 * Math.PI / sides;
            double x0 = Math.Cos(a0) * r, z0 = Math.Sin(a0) * r;
            double x1 = Math.Cos(a1) * r, z1 = Math.Sin(a1) * r;
            md.Quad(new Vector3(0, 0.5f, 0), new Vector3((float)x1, 0.5f, (float)z1),
                    new Vector3((float)x0, 0.5f, (float)z0), new Vector3(0, 0.5f, 0),
                    Vector3.Up, Colors.White);
            md.Quad(new Vector3(0, -0.5f, 0), new Vector3((float)x0, -0.5f, (float)z0),
                    new Vector3((float)x1, -0.5f, (float)z1), new Vector3(0, -0.5f, 0),
                    Vector3.Down, Colors.White);
        }
        _unitCylinder = FromMeshData(md);
        return _unitCylinder;
    }

    private static ArrayMesh _tree;
    /// <summary>Low-poly tree ~6m tall, base at y=0. uv2.x = 1 marks foliage (sway + tint).</summary>
    public static ArrayMesh Tree()
    {
        if (_tree != null) return _tree;
        var md = new MeshData();
        // Trunk: tapered box column (2.6m)
        md.Box(-0.16, 0, -0.16, 0.16, 2.6, 0.16, new Color(0.28f, 0.20f, 0.13f), 0);
        // Foliage: three stacked spheres (icosphere-ish via lat/long)
        AddSphere(md, 0, 2.6, 0, 2.0, new Color(1, 1, 1), uv2: 1);
        AddSphere(md, 0.7, 3.6, 0.3, 1.5, new Color(1, 1, 1), uv2: 1);
        AddSphere(md, -0.6, 3.4, -0.4, 1.3, new Color(1, 1, 1), uv2: 1);
        _tree = FromMeshData(md);
        return _tree;
    }

    private static void AddSphere(MeshData md, double cx, double cy, double cz, double r, in Color col, float uv2)
    {
        const int lat = 4, lon = 6;
        for (int i = 0; i < lat; i++)
        {
            for (int j = 0; j < lon; j++)
            {
                double p0 = Math.PI * i / lat - Math.PI * 0.5, p1 = Math.PI * (i + 1) / lat - Math.PI * 0.5;
                double t0 = 2 * Math.PI * j / lon, t1 = 2 * Math.PI * (j + 1) / lon;
                Vector3 V(double p, double t) => new(
                    (float)(cx + Math.Cos(p) * Math.Sin(t) * r),
                    (float)(cy + Math.Sin(p) * r),
                    (float)(cz + Math.Cos(p) * Math.Cos(t) * r));
                Vector3 a = V(p0, t0), b = V(p0, t1), c = V(p1, t1), d = V(p1, t0);
                Vector3 n = (a - new Vector3((float)cx, (float)cy, (float)cz)).Normalized();
                md.Quad(a, b, c, d, n, col, uv2);
            }
        }
    }

    private static ArrayMesh _lamp;
    /// <summary>Street lamp ~5.6m. Arm extends along +Z; head faces +Z. uv2.x = 1 on the emissive head.</summary>
    public static ArrayMesh Lamp()
    {
        if (_lamp != null) return _lamp;
        var md = new MeshData();
        var dark = new Color(0.13f, 0.14f, 0.16f);
        md.Box(-0.09, 0, -0.09, 0.09, 5.4, 0.09, dark, 0);          // pole
        md.Box(-0.06, 5.3, -0.09, 0.06, 5.46, 0.75, dark, 0);        // arm along +Z
        md.Box(-0.24, 5.16, 0.72, 0.24, 5.42, 1.06, dark, 0);        // head housing
        md.Box(-0.19, 5.20, 1.00, 0.19, 5.30, 1.05, Colors.White, 1); // emissive lens
        _lamp = FromMeshData(md);
        return _lamp;
    }

    private static ArrayMesh _car;
    /// <summary>
    /// Simple sedan ~4.4m long, forward = +Z, base at y=0.
    /// uv2 codes: 0 = paint (instance color), 1 = headlight emissive, 2 = taillight emissive.
    /// </summary>
    public static ArrayMesh Car()
    {
        if (_car != null) return _car;
        var md = new MeshData();
        var glass = new Color(0.06f, 0.08f, 0.10f);
        var dark = new Color(0.05f, 0.05f, 0.05f);
        // Wheels (boxes; cheap and reads fine)
        md.Box(-0.85, 0.06, -1.45, -0.50, 0.66, -0.85, dark, 0);
        md.Box(0.50, 0.06, -1.45, 0.85, 0.66, -0.85, dark, 0);
        md.Box(-0.85, 0.06, 0.95, -0.50, 0.66, 1.55, dark, 0);
        md.Box(0.50, 0.06, 0.95, 0.85, 0.66, 1.55, dark, 0);
        // Body
        md.Box(-0.90, 0.28, -2.20, 0.90, 1.00, 2.20, Colors.White, 0);
        // Cabin (slightly inset, dark glass band)
        md.Box(-0.78, 1.00, -1.20, 0.78, 1.48, 0.95, glass, 0);
        md.Box(-0.82, 0.98, -1.24, 0.82, 1.02, 0.99, glass, 0);
        // Headlights / taillights
        md.Box(-0.78, 0.52, 2.18, -0.28, 0.78, 2.24, Colors.White, 1);
        md.Box(0.28, 0.52, 2.18, 0.78, 0.78, 2.24, Colors.White, 1);
        md.Box(-0.78, 0.52, -2.24, -0.30, 0.80, -2.18, new Color(1f, 0.05f, 0.03f), 2);
        md.Box(0.30, 0.52, -2.24, 0.78, 0.80, -2.18, new Color(1f, 0.05f, 0.03f), 2);
        _car = FromMeshData(md);
        return _car;
    }

    private static ArrayMesh _dot;
    /// <summary>Tiny box used for traffic-light active lamp dots (per-instance color = state).</summary>
    public static ArrayMesh Dot()
    {
        if (_dot != null) return _dot;
        var md = new MeshData();
        md.Box(-0.09, -0.09, -0.09, 0.09, 0.09, 0.09, Colors.White);
        _dot = FromMeshData(md);
        return _dot;
    }
}
