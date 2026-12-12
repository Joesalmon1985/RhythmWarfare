using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak.World;
using Outbreak.Core;
using UnityEngine;
using Terrain = Catan.Core.Terrain;

/// <summary>
/// The static island of the watch view (docs/world/WORLD_V2_DESIGN.md, P2-P3), built in code from the geography and
/// the CATAN overlay: sea, beaches, lakes, mountain massifs and canyon country between the trails; districts with
/// their clearings and fields in the terrain of each hex; trails with stone arches over the gorges where two cross;
/// props in the fields, number stones and district names. Reads the plan; holds no game state.
/// </summary>
public sealed class WatchTerrain
{
    public readonly Transform Root;
    public readonly WorldPlan Plan;
    public readonly Geography Geo;
    public readonly Material Lit, Glass;
    public float BuildSeconds;
    private readonly float[] _height;     // per raster cell
    private readonly Color[] _colour;
    private readonly Font _font;

    public const float WaterLevel = 0.9f, DistrictLevel = 1.6f, ClearingLevel = 1.7f, PathLevel = 1.45f, ArchHeight = 6.5f;

    public static readonly Color[] TerrainColour =
    {
        new Color(0.72f, 0.42f, 0.28f),   // hills: clay
        new Color(0.20f, 0.42f, 0.20f),   // forest
        new Color(0.56f, 0.80f, 0.40f),   // pasture
        new Color(0.88f, 0.77f, 0.36f),   // fields
        new Color(0.52f, 0.52f, 0.55f),   // mountains: quarries
        new Color(0.84f, 0.74f, 0.52f),   // desert
    };
    public static readonly Color[] PlayerColour =
    {
        new Color(0.85f, 0.18f, 0.16f), new Color(0.18f, 0.38f, 0.90f), new Color(0.95f, 0.95f, 0.95f),
        new Color(0.95f, 0.55f, 0.10f), new Color(0.20f, 0.70f, 0.25f), new Color(0.50f, 0.28f, 0.14f),
    };
    public static readonly Color[] StrainColour =
    {
        new Color(0.25f, 0.55f, 0.95f), new Color(0.95f, 0.85f, 0.15f), new Color(0.15f, 0.15f, 0.15f), new Color(0.90f, 0.15f, 0.15f),
    };
    public static readonly Color[] ResourceColour = { TerrainColour[0], TerrainColour[1], TerrainColour[2], TerrainColour[3], TerrainColour[4] };

    public WatchTerrain(WorldPlan plan, Transform parent)
    {
        var t0 = Time.realtimeSinceStartup;
        Plan = plan; Geo = plan.Geo;
        Root = new GameObject("Island").transform;
        Root.SetParent(parent, false);
        Lit = new Material(Shader.Find("World/Lit Vertex Colour") ?? Shader.Find("Standard"));
        Glass = new Material(Shader.Find("World/Transparent") ?? Shader.Find("Sprites/Default"));
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _height = new float[Geo.W * Geo.H];
        _colour = new Color[Geo.W * Geo.H];
        ComputeGround();
        BuildLand();
        BuildWater();
        BuildArches();
        BuildProps();
        BuildLabels();
        BuildSeconds = Time.realtimeSinceStartup - t0;
    }

    public static Vector3 V(P2 p, float y) => new Vector3((float)p.X, y, (float)p.Z);

    /// <summary>Height of the ground at a point (metres).</summary>
    public float HeightAt(P2 p)
    {
        var (x, z) = Geo.CellOf(p);
        x = Mathf.Clamp(x, 0, Geo.W - 1); z = Mathf.Clamp(z, 0, Geo.H - 1);
        return _height[Geo.Index(x, z)];
    }

    public Vector3 Ground(P2 p, float lift = 0) => V(p, HeightAt(p) + lift);

    private static float Noise(float x, float z, float scale) => Mathf.PerlinNoise(x / scale + 31.7f, z / scale + 11.3f);

    private void ComputeGround()
    {
        var o = Geo.Options;
        var dist = Geo.DistToWalk;
        // which field each district cell lies in
        var fieldOf = new int[Geo.W * Geo.H];
        for (int k = 0; k < fieldOf.Length; k++) fieldOf[k] = -1;
        for (int c = 0; c < Geo.N; c++)
            foreach (int pi in Plan.PatchesOfDistrict[c])
            {
                var p = Plan.Patches[pi];
                var centre = Geo.Centre[c];
                var (x0, z0) = Geo.CellOf(new P2(centre.X - p.R1, centre.Z - p.R1));
                var (x1, z1) = Geo.CellOf(new P2(centre.X + p.R1, centre.Z + p.R1));
                for (int z = Math.Max(0, z0); z <= Math.Min(Geo.H - 1, z1); z++)
                    for (int x = Math.Max(0, x0); x <= Math.Min(Geo.W - 1, x1); x++)
                    {
                        var q = Geo.CellCentre(x, z);
                        double r = P2.Distance(q, centre);
                        if (r < p.R0 - 1 || r > p.R1 + 2) continue;
                        double a = Math.Atan2(q.Z - centre.Z, q.X - centre.X);
                        while (a < p.A0) a += 2 * Math.PI;
                        while (a > p.A0 + 2 * Math.PI) a -= 2 * Math.PI;
                        if (a <= p.A1) fieldOf[Geo.Index(x, z)] = pi;
                    }
            }
        // over-paths ramp up to their arches
        var rampOf = new Dictionary<int, List<PathCrossing>>();
        foreach (var x in Geo.PathCrossings) { if (!rampOf.TryGetValue(x.Over, out var l)) rampOf[x.Over] = l = new List<PathCrossing>(); l.Add(x); }
        for (int z = 0; z < Geo.H; z++)
            for (int x = 0; x < Geo.W; x++)
            {
                int k = Geo.Index(x, z);
                var q = Geo.CellCentre(x, z);
                float fx = (float)q.X, fz = (float)q.Z;
                float n1 = Noise(fx, fz, 23f), n2 = Noise(fx, fz, 7f);
                float d = dist != null ? dist[k] * (float)Geo.Cell : 0;
                float h; Color col;
                switch (Geo.Map[k])
                {
                    case GeoGround.Ocean:
                        h = -6f - Mathf.Min(14f, d * 0.05f); col = new Color(0.10f, 0.20f, 0.28f); break;
                    case GeoGround.Coast:
                        h = 1.1f + 0.3f * n2; col = Color.Lerp(new Color(0.86f, 0.80f, 0.60f), new Color(0.78f, 0.72f, 0.54f), n1); break;
                    case GeoGround.Clearing:
                        h = ClearingLevel; col = Color.Lerp(new Color(0.62f, 0.52f, 0.38f), new Color(0.56f, 0.47f, 0.34f), n2); break;
                    case GeoGround.District:
                    {
                        h = DistrictLevel + 0.15f * n1;
                        int pi = fieldOf[k];
                        var basic = new Color(0.42f, 0.58f, 0.30f);
                        col = pi >= 0 ? Color.Lerp(TerrainColour[(int)Plan.Board.HexTerrain[Plan.Patches[pi].Hex]], basic, 0.12f * n2) : basic;
                        break;
                    }
                    case GeoGround.Path:
                    {
                        h = PathLevel; col = Color.Lerp(new Color(0.55f, 0.42f, 0.28f), new Color(0.48f, 0.36f, 0.24f), n2);
                        int li = Geo.Owner[k];
                        if (rampOf.TryGetValue(li, out var xs))
                            foreach (var cr in xs)
                            {
                                double dd = P2.Distance(q, cr.At);
                                double r0 = o.CrossingRadius, r1 = o.CrossingRadius + 14;
                                if (dd < r1) h = Mathf.Max(h, PathLevel + (ArchHeight - PathLevel) * (float)Math.Min(1, (r1 - dd) / (r1 - r0)));
                            }
                        break;
                    }
                    default:
                    {
                        var region = Geo.Owner[k] >= 0 && Geo.Owner[k] < Geo.Regions.Count ? Geo.Regions[Geo.Owner[k]] : RegionKind.Mountains;
                        switch (region)
                        {
                            case RegionKind.Lake:
                                h = WaterLevel - 0.6f - Mathf.Min(6f, d * 0.25f); col = new Color(0.30f, 0.36f, 0.30f); break;
                            case RegionKind.Canyon:
                            {
                                // red mesa country: steep rims, dry gorges cut by the noise
                                float rim = Mathf.Clamp01((d - 2f) / 6f);
                                float cut = Mathf.Abs(n1 - 0.5f) < 0.06f ? 0.25f : 1f;
                                h = 2f + rim * (14f + 6f * n2) * cut;
                                col = Color.Lerp(new Color(0.70f, 0.36f, 0.22f), new Color(0.82f, 0.52f, 0.32f), n2 * rim);
                                break;
                            }
                            case RegionKind.Ocean:
                                h = -4f; col = new Color(0.12f, 0.22f, 0.30f); break;
                            default:
                            {
                                float rise = Mathf.Min(75f, 3f + d * 0.85f) * (0.75f + 0.5f * n1) + 6f * n2;
                                h = 2f + rise;
                                col = h > 48f ? Color.Lerp(new Color(0.85f, 0.86f, 0.88f), Color.white, n2)
                                    : h > 18f ? Color.Lerp(new Color(0.46f, 0.45f, 0.44f), new Color(0.56f, 0.55f, 0.52f), n2)
                                    : Color.Lerp(new Color(0.28f, 0.40f, 0.22f), new Color(0.42f, 0.42f, 0.36f), n1);
                                break;
                            }
                        }
                        break;
                    }
                }
                _height[k] = h; _colour[k] = col;
            }
    }

    private void BuildLand()
    {
        const int step = 2;           // raster cells per mesh cell (4 m)
        const int chunk = 64;         // mesh cells per chunk side
        int gw = Geo.W / step, gh = Geo.H / step;
        for (int cz = 0; cz < gh; cz += chunk)
            for (int cx = 0; cx < gw; cx += chunk)
            {
                var k = new MeshKit();
                int ex = Math.Min(gw - 1, cx + chunk), ez = Math.Min(gh - 1, cz + chunk);
                for (int z = cz; z < ez; z++)
                    for (int x = cx; x < ex; x++)
                    {
                        Vector3 a = Corner(x, z, step), b = Corner(x + 1, z, step), c = Corner(x + 1, z + 1, step), d = Corner(x, z + 1, step);
                        Color ca = Col(x, z, step), cb = Col(x + 1, z, step), cc = Col(x + 1, z + 1, step), cd = Col(x, z + 1, step);
                        var n = Vector3.Cross(c - a, b - a).normalized; if (n.y < 0) n = -n;
                        k.SmoothTriangle(a, c, b, n, n, n, ca, cc, cb);
                        k.SmoothTriangle(a, d, c, n, n, n, ca, cd, cc);
                    }
                Add("land " + cx + "," + cz, k.Build("land"), Lit);
            }
    }

    private Vector3 Corner(int x, int z, int step)
    {
        int rx = Math.Min(Geo.W - 1, x * step), rz = Math.Min(Geo.H - 1, z * step);
        var p = Geo.CellCentre(rx, rz);
        return V(p, _height[Geo.Index(rx, rz)]);
    }

    private Color Col(int x, int z, int step)
    {
        int rx = Math.Min(Geo.W - 1, x * step), rz = Math.Min(Geo.H - 1, z * step);
        return _colour[Geo.Index(rx, rz)];
    }

    private void BuildWater()
    {
        var k = new MeshKit();
        float x0 = (float)Geo.X0 - 2000, z0 = (float)Geo.Z0 - 2000, x1 = (float)(Geo.X0 + Geo.W * Geo.Cell) + 2000, z1 = (float)(Geo.Z0 + Geo.H * Geo.Cell) + 2000;
        k.Quad(new Vector3(x0, WaterLevel, z0), new Vector3(x0, WaterLevel, z1), new Vector3(x1, WaterLevel, z1), new Vector3(x1, WaterLevel, z0), Color.white);
        var mat = new Material(Glass) { color = new Color(0.16f, 0.38f, 0.55f, 0.82f) };
        Add("water", k.Build("water"), mat);
    }

    /// <summary>Natural stone arches: where two trails cross, the lower one keeps its level and the upper one goes over.</summary>
    private void BuildArches()
    {
        var k = new MeshKit();
        var stone = new Color(0.62f, 0.58f, 0.52f);
        var o = Geo.Options;
        foreach (var x in Geo.PathCrossings)
        {
            var line = Geo.PathLine[x.Over];
            // the deck: the over-trail's centre line within the crossing radius
            var pts = line.Where(p => P2.Distance(p, x.At) <= o.CrossingRadius + 2).ToList();
            if (pts.Count < 2) continue;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = V(pts[i], ArchHeight); var b = V(pts[i + 1], ArchHeight);
                var dir = (b - a); dir.y = 0; if (dir.sqrMagnitude < 1e-6f) continue; dir.Normalize();
                var side = new Vector3(-dir.z, 0, dir.x) * (float)(o.PathHalfWidth + 0.8);
                var down = Vector3.down * 1.4f;
                k.Quad(a - side, a + side, b + side, b - side, new Color(0.55f, 0.43f, 0.30f));
                k.Quad(a + side, a + side + down, b + side + down, b + side, stone);
                k.Quad(b - side, b - side + down, a - side + down, a - side, stone);
                k.Quad(a + side + down, a - side + down, b - side + down, b + side + down, stone * 0.8f);
            }
            // two piers where the deck meets the ground
            foreach (var end in new[] { pts[0], pts[pts.Count - 1] })
                k.Frustum(MeshKit.At(V(end, PathLevel - 0.5f)), 6, 2.2f, 1.6f, ArchHeight - PathLevel, stone);
        }
        if (k.VertexCount > 0) Add("arches", k.Build("arches"), Lit);
    }

    /// <summary>Trees in forests, rocks in quarries, crop rows, sheep on pasture, clay pits, dunes; pines on the lower slopes.</summary>
    private void BuildProps()
    {
        var rng = new System.Random(20261212);
        var k = new MeshKit();
        foreach (var p in Plan.Patches)
        {
            var t = Plan.Board.HexTerrain[p.Hex];
            int n = (int)((p.A1 - p.A0) * (p.R1 * p.R1 - p.R0 * p.R0) / 2 / 40);   // one prop per ~40 m2
            for (int i = 0; i < n; i++)
            {
                var at = Plan.PatchPoint(p, rng.NextDouble(), rng.NextDouble());
                if (Geo.At(at) != GeoGround.District) continue;
                var g = Ground(at);
                float s = 0.8f + (float)rng.NextDouble() * 0.5f;
                switch (t)
                {
                    case Terrain.Forest:
                        k.Frustum(MeshKit.At(g), 5, 0.25f * s, 0.2f * s, 1.4f * s, new Color(0.38f, 0.26f, 0.16f));
                        k.Frustum(MeshKit.At(g + Vector3.up * 1.2f * s), 6, 1.6f * s, 0, 4.2f * s, new Color(0.14f, 0.34f + 0.1f * (float)rng.NextDouble(), 0.14f));
                        break;
                    case Terrain.Mountains:
                        k.Rock(MeshKit.At(g, (float)rng.NextDouble() * 360), 0.9f * s, new Color(0.50f, 0.50f, 0.53f), rng); break;
                    case Terrain.Fields:
                        k.Box(MeshKit.At(g, (float)(p.Mid * Mathf.Rad2Deg)), new Vector3(2.4f, 0.6f * s, 0.4f), new Color(0.92f, 0.80f, 0.30f)); break;
                    case Terrain.Pasture:
                        if (i % 3 == 0) { k.Box(MeshKit.At(g, (float)rng.NextDouble() * 360), new Vector3(0.9f, 0.6f, 0.5f), new Color(0.95f, 0.95f, 0.92f)); }
                        break;
                    case Terrain.Hills:
                        if (i % 2 == 0) k.Frustum(MeshKit.At(g + Vector3.down * 0.3f), 6, 1.4f * s, 0.9f * s, 0.4f, new Color(0.60f, 0.32f, 0.20f)); break;
                    case Terrain.Desert:
                        if (i % 3 == 0) k.Frustum(MeshKit.At(g), 7, 2.2f * s, 0.2f, 0.9f * s, new Color(0.86f, 0.76f, 0.54f)); break;
                }
            }
        }
        // pines on the lower mountain slopes
        for (int i = 0; i < 9000; i++)
        {
            int x = rng.Next(Geo.W), z = rng.Next(Geo.H), kk = Geo.Index(x, z);
            if (Geo.Map[kk] != GeoGround.Mountain || _height[kk] > 26 || _height[kk] < 3) continue;
            if (Geo.Owner[kk] >= 0 && Geo.Owner[kk] < Geo.Regions.Count && Geo.Regions[Geo.Owner[kk]] != RegionKind.Mountains) continue;
            var g = V(Geo.CellCentre(x, z), _height[kk]);
            float s = 0.9f + (float)rng.NextDouble() * 0.6f;
            k.Frustum(MeshKit.At(g), 5, 1.3f * s, 0, 4.5f * s, new Color(0.12f, 0.28f, 0.14f));
        }
        Add("props", k.Build("props"), Lit);
    }

    private void BuildLabels()
    {
        var net = Network.World;
        for (int c = 0; c < Geo.N; c++)
            Label(net.Names[c], V(Geo.Centre[c], ClearingLevel + 14f), 2.6f, Color.white);
        // number stones: one per field, at the field's outer middle
        var k = new MeshKit();
        foreach (var p in Plan.Patches)
        {
            int num = Plan.Board.HexNumber[p.Hex];
            if (num <= 0) continue;
            var at = Plan.PatchPoint(p, 0.5, 0.92);
            k.Frustum(MeshKit.At(Ground(at)), 10, 1.5f, 1.4f, 0.5f, new Color(0.93f, 0.89f, 0.78f));
            Label(num.ToString(), Ground(at, 0.9f), 1.2f, num == 6 || num == 8 ? new Color(0.75f, 0.1f, 0.1f) : Color.black, flat: true);
        }
        Add("number stones", k.Build("stones"), Lit);
    }

    public TextMesh Label(string text, Vector3 at, float size, Color col, bool flat = false)
    {
        var go = new GameObject("label " + text);
        go.transform.SetParent(Root, false);
        go.transform.position = at;
        if (flat) go.transform.rotation = Quaternion.Euler(90, 0, 0);
        var tm = go.AddComponent<TextMesh>();
        tm.text = text; tm.font = _font; tm.fontSize = 48; tm.characterSize = size * 0.1f; tm.anchor = TextAnchor.MiddleCenter; tm.color = col;
        go.GetComponent<MeshRenderer>().sharedMaterial = _font.material;
        return tm;
    }

    public GameObject Add(string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(Root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }
}
