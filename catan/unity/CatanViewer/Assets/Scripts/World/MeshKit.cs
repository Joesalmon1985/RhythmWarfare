using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds flat-shaded, vertex-coloured low-poly meshes in code (the 3D world's art: nothing is downloaded).
/// Shapes are added with a transform; Build() returns one mesh, so a whole forest is a single draw call.
/// </summary>
public sealed class MeshKit
{
    private readonly List<Vector3> _v = new List<Vector3>(4096);
    private readonly List<Vector3> _n = new List<Vector3>(4096);
    private readonly List<Color> _c = new List<Color>(4096);
    private readonly List<int> _t = new List<int>(8192);

    public int VertexCount => _v.Count;

    public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        var n = Vector3.Cross(b - a, c - a).normalized;
        int i = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        _n.Add(n); _n.Add(n); _n.Add(n);
        _c.Add(col); _c.Add(col); _c.Add(col);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col) { Triangle(a, b, c, col); Triangle(a, c, d, col); }

    /// <summary>Triangle facing away from <paramref name="inside"/> (winding fixed automatically).</summary>
    public void TriangleOut(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Color col)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3 - inside) < 0) Triangle(a, c, b, col); else Triangle(a, b, c, col);
    }

    public void QuadOut(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Color col) { TriangleOut(a, b, c, inside, col); TriangleOut(a, c, d, inside, col); }

    /// <summary>Smooth-shaded triangle with per-corner colours and normals (terrain).</summary>
    public void SmoothTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc)
    {
        int i = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        _n.Add(na); _n.Add(nb); _n.Add(nc);
        _c.Add(ca); _c.Add(cb); _c.Add(cc);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
    }

    /// <summary>A prism / cone / frustum around the local Y axis: bottom radius r0, top r1 (0 = cone), height h.</summary>
    public void Frustum(Matrix4x4 m, int sides, float r0, float r1, float h, Color col, bool cap = true)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
            Vector3 b0 = P(m, Mathf.Cos(a0) * r0, 0, Mathf.Sin(a0) * r0), b1 = P(m, Mathf.Cos(a1) * r0, 0, Mathf.Sin(a1) * r0);
            Vector3 t0 = P(m, Mathf.Cos(a0) * r1, h, Mathf.Sin(a0) * r1), t1 = P(m, Mathf.Cos(a1) * r1, h, Mathf.Sin(a1) * r1);
            if (r1 <= 0) Triangle(b0, t0, b1, col);
            else Quad(b0, t0, t1, b1, col);
            if (cap && r1 > 0) Triangle(P(m, 0, h, 0), t1, t0, col);
        }
    }

    public void Box(Matrix4x4 m, Vector3 size, Color col)
    {
        Vector3 h = size * 0.5f;
        Vector3 C(float x, float y, float z) => P(m, x * h.x, y * h.y + h.y, z * h.z);   // base on y = 0
        var p = new[] { C(-1, -1, -1), C(1, -1, -1), C(1, 1, -1), C(-1, 1, -1), C(-1, -1, 1), C(1, -1, 1), C(1, 1, 1), C(-1, 1, 1) };
        var mid = P(m, 0, h.y, 0);
        QuadOut(p[0], p[3], p[2], p[1], mid, col); QuadOut(p[4], p[5], p[6], p[7], mid, col);
        QuadOut(p[0], p[4], p[7], p[3], mid, col); QuadOut(p[1], p[2], p[6], p[5], mid, col);
        QuadOut(p[3], p[7], p[6], p[2], mid, col); QuadOut(p[0], p[1], p[5], p[4], mid, col);
    }

    /// <summary>A rough rock: an octahedron-like lump with jittered corners (seeded, so identical every run).</summary>
    public void Rock(Matrix4x4 m, float size, Color col, System.Random rng)
    {
        float J() => 0.75f + (float)rng.NextDouble() * 0.5f;
        Vector3 top = P(m, 0, size * J(), 0), bottom = P(m, 0, -size * 0.6f, 0);
        var ring = new Vector3[5];
        for (int i = 0; i < 5; i++)
        {
            float a = i * Mathf.PI * 2 / 5;
            ring[i] = P(m, Mathf.Cos(a) * size * J(), size * 0.15f * J(), Mathf.Sin(a) * size * J());
        }
        for (int i = 0; i < 5; i++)
        {
            var mid = P(m, 0, size * 0.3f, 0);
            TriangleOut(top, ring[(i + 1) % 5], ring[i], mid, col);
            TriangleOut(bottom, ring[i], ring[(i + 1) % 5], mid, col * 0.85f);
        }
    }

    public void Disc(Matrix4x4 m, int sides, float r, Color col)
    {
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * Mathf.PI * 2 / sides, a1 = (i + 1) * Mathf.PI * 2 / sides;
            Triangle(P(m, 0, 0, 0), P(m, Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r), P(m, Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r), col);
        }
    }

    private static Vector3 P(Matrix4x4 m, float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));

    /// <summary>Builds the mesh with its vertices relative to <paramref name="origin"/> (shapes were added in world space),
    /// so the object placed at origin can be moved, raised or scaled as a whole (W3 animations).</summary>
    public Mesh Build(string name, Vector3 origin)
    {
        for (int i = 0; i < _v.Count; i++) _v[i] -= origin;
        return Build(name);
    }

    public Mesh Build(string name)
    {
        var mesh = new Mesh { name = name, indexFormat = _v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetColors(_c); mesh.SetTriangles(_t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Matrix4x4 At(Vector3 pos, float yawDeg = 0, float scale = 1) => Matrix4x4.TRS(pos, Quaternion.Euler(0, yawDeg, 0), Vector3.one * scale);
}
