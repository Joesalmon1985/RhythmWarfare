using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using Outbreak.Core;
using UnityEngine;
using Terrain = Catan.Core.Terrain;

/// <summary>
/// Builds the static 3D world (W1 geography, docs/world/WORLD_DESIGN.md) from the layout library and the game's
/// board: generated land and sea, resource patches with their props and number stones, camp sites, CATAN trails,
/// Outbreak spirit routes and city names. The pieces of a running game are drawn over it by WorldPiecesView (W2).
/// Reads the game; changes nothing.
/// </summary>
public sealed class WorldBuilder
{
    public readonly WorldLayout L;
    public readonly WorldTerrain T;
    public readonly Board Board;
    public readonly Transform Root;
    public readonly List<TextMesh> Labels = new List<TextMesh>();
    public readonly List<Transform> CityLabels = new List<Transform>();
    public float BuildSeconds;

    // Height grid (for the walking camera and prop placement).
    private Transform _tile;
    private float _minX, _minZ, _cell;
    private int _w, _h;
    private float[] _height;
    private Ground[] _ground;

    private static readonly Network Net = Network.World;
    private readonly Material _lit, _glass;
    /// <summary>The world's materials (lit vertex colour; unlit transparent vertex colour), shared with the pieces.</summary>
    public Material Lit => _lit;
    public Material Glass => _glass;
    private readonly Font _font;

    public static readonly Color[] RegionColour =
    {
        new Color(0.35f, 0.75f, 0.35f), new Color(0.65f, 0.45f, 0.90f), new Color(0.95f, 0.70f, 0.20f), new Color(0.25f, 0.75f, 0.75f)
    };

    public static Color GroundColour(Ground g)
    {
        switch (g)
        {
            case Ground.Sea: return new Color(0.10f, 0.22f, 0.30f);     // deep sea floor
            case Ground.Beach: return new Color(0.86f, 0.80f, 0.60f);
            case Ground.Hills: return new Color(0.70f, 0.40f, 0.26f);       // clay banks
            case Ground.Forest: return new Color(0.20f, 0.40f, 0.18f);
            case Ground.Pasture: return new Color(0.55f, 0.78f, 0.38f);     // grassland herds
            case Ground.Fields: return new Color(0.86f, 0.76f, 0.36f);      // wild grain
            case Ground.Mountains: return new Color(0.50f, 0.50f, 0.52f);   // flint outcrops
            case Ground.Desert: return new Color(0.80f, 0.68f, 0.48f);      // badlands
            case Ground.Tundra: return new Color(0.80f, 0.83f, 0.80f);
            case Ground.Grassland: return new Color(0.42f, 0.62f, 0.30f);
            case Ground.Steppe: return new Color(0.64f, 0.64f, 0.38f);
            case Ground.Jungle: return new Color(0.22f, 0.50f, 0.22f);
            case Ground.Camp: return new Color(0.50f, 0.38f, 0.24f);
            case Ground.Dunes: return new Color(0.88f, 0.74f, 0.48f);       // desert carrying long routes
        }
        return Color.magenta;
    }

    public static string ResourceName(Terrain t)
    {
        switch (t)
        {
            case Terrain.Hills: return "Clay banks (brick)";
            case Terrain.Forest: return "Forest (lumber)";
            case Terrain.Pasture: return "Grassland herds (wool)";
            case Terrain.Fields: return "Wild grain (grain)";
            case Terrain.Mountains: return "Flint outcrop (ore)";
            default: return "Badlands (nothing)";
        }
    }

    public WorldBuilder(bool extended, Board board, Transform parent)
    {
        var t0 = DateTime.Now;
        Board = board;
        L = WorldLayout.For(extended);
        T = new WorldTerrain(L, board.HexTerrain);
        Root = new GameObject(extended ? "World (5-6 players)" : "World (3-4 players)").transform;
        Root.SetParent(parent, false);
        _lit = new Material(Shader.Find("World/Lit Vertex Colour") ?? Shader.Find("Standard"));
        _glass = new Material(Shader.Find("World/Transparent") ?? Shader.Find("Sprites/Default"));
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        _tile = Child("World tile");
        SampleGrid();
        BuildTerrain();
        BuildSea();
        BuildPatches();
        BuildCamps();
        BuildTrails();
        BuildSpiritRoutes();
        BuildCityNames();
        BuildWildProps();
        // The world wraps east-west: copies one world-width east and west make the seam invisible (shared meshes).
        foreach (float dx in new[] { -(float)L.Span, (float)L.Span })
        {
            var copy = UnityEngine.Object.Instantiate(_tile.gameObject, Root).transform;
            copy.name = dx < 0 ? "World tile (west copy)" : "World tile (east copy)";
            copy.localPosition = new Vector3(dx, 0, 0);
            foreach (var tm in copy.GetComponentsInChildren<TextMesh>())
            {
                Labels.Add(tm);
                if (tm.gameObject.name.StartsWith("city ")) CityLabels.Add(tm.transform);
            }
        }
        BuildSeconds = (float)(DateTime.Now - t0).TotalSeconds;
    }

    public static Vector3 V(P2 p, float y = 0) => new Vector3((float)p.X, y, (float)p.Z);

    // ------------------------------------------------------------------ height grid

    private void SampleGrid()
    {
        // One period of the wrapping world in x (column _w - 1 repeats column 0), cities plus a margin in z.
        int columns = Mathf.RoundToInt((float)L.Span / 2.5f);
        _cell = (float)L.Span / columns;
        float margin = 140;
        _minX = (float)L.SeamX; _minZ = (float)L.City.Min(c => c.Z) - margin;
        float maxZ = (float)L.City.Max(c => c.Z) + margin;
        _w = columns + 1; _h = Mathf.CeilToInt((maxZ - _minZ) / _cell) + 1;
        _height = new float[_w * _h]; _ground = new Ground[_w * _h];
        var t = T; float minX = _minX, minZ = _minZ, cell = _cell; int w = _w;
        var hgt = _height; var gr = _ground;
        System.Threading.Tasks.Parallel.For(0, _h, z =>
        {
            for (int x = 0; x < w; x++)
            {
                t.Sample(new P2(minX + x * cell, minZ + z * cell), out var g, out var hh);
                hgt[z * w + x] = (float)hh; gr[z * w + x] = g;
            }
        });
    }

    /// <summary>Ground height at a world position (bilinear on the sampled grid; sea floor outside it).</summary>
    public float HeightAt(float x, float z)
    {
        x = WrapX(x);
        float fx = (x - _minX) / _cell, fz = (z - _minZ) / _cell;
        int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
        if (ix < 0 || iz < 0 || ix >= _w - 1 || iz >= _h - 1) return -6.3f;
        float ax = fx - ix, az = fz - iz;
        float a = _height[iz * _w + ix], b = _height[iz * _w + ix + 1], c = _height[(iz + 1) * _w + ix], d = _height[(iz + 1) * _w + ix + 1];
        return Mathf.Lerp(Mathf.Lerp(a, b, ax), Mathf.Lerp(c, d, ax), az);
    }

    public Ground GroundAt(float x, float z)
    {
        x = WrapX(x);
        int ix = Mathf.RoundToInt((x - _minX) / _cell), iz = Mathf.RoundToInt((z - _minZ) / _cell);
        if (ix < 0 || iz < 0 || ix >= _w || iz >= _h) return Ground.Sea;
        return _ground[iz * _w + ix];
    }

    public Vector3 OnGround(P2 p, float lift = 0) => new Vector3((float)p.X, HeightAt((float)p.X, (float)p.Z) + lift, (float)p.Z);
    public Vector3 OnGround(float x, float z, float lift = 0) => new Vector3(x, HeightAt(x, z) + lift, z);

    /// <summary>An x position brought into the world's one period.</summary>
    public float WrapX(float x) => (float)L.WrapX(x);

    public Bounds WorldBounds => new Bounds(new Vector3(_minX + _w * _cell / 2, 0, _minZ + _h * _cell / 2), new Vector3(_w * _cell, 10, _h * _cell));

    // ------------------------------------------------------------------ terrain

    private void BuildTerrain()
    {
        const int chunk = 64;
        var parent = Child("Land");
        for (int cz = 0; cz < _h - 1; cz += chunk)
            for (int cx = 0; cx < _w - 1; cx += chunk)
            {
                int nx = Mathf.Min(chunk, _w - 1 - cx), nz = Mathf.Min(chunk, _h - 1 - cz);
                bool any = false;
                for (int z = 0; z <= nz && !any; z++)
                    for (int x = 0; x <= nx; x++) if (_height[(cz + z) * _w + cx + x] > -6f) { any = true; break; }
                if (!any) continue;
                var verts = new Vector3[(nx + 1) * (nz + 1)];
                var cols = new Color[verts.Length];
                var norms = new Vector3[verts.Length];
                for (int z = 0; z <= nz; z++)
                    for (int x = 0; x <= nx; x++)
                    {
                        int gx = cx + x, gz = cz + z, i = z * (nx + 1) + x;
                        float hh = _height[gz * _w + gx];
                        verts[i] = new Vector3(_minX + gx * _cell, hh, _minZ + gz * _cell);
                        var g = _ground[gz * _w + gx];
                        var col = GroundColour(g);
                        float n = (float)Noise.Value(gx * 0.37, gz * 0.37, 21) * 0.05f;
                        if (g == Ground.Sea) col = Color.Lerp(GroundColour(Ground.Beach), col, Mathf.Clamp01(-hh / 2f));
                        cols[i] = new Color(col.r + n, col.g + n, col.b + n);
                        float hl = _height[gz * _w + Mathf.Max(0, gx - 1)], hr = _height[gz * _w + Mathf.Min(_w - 1, gx + 1)];
                        float hd = _height[Mathf.Max(0, gz - 1) * _w + gx], hu = _height[Mathf.Min(_h - 1, gz + 1) * _w + gx];
                        norms[i] = new Vector3(hl - hr, 2 * _cell, hd - hu).normalized;
                    }
                var tris = new int[nx * nz * 6];
                int k = 0;
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                    {
                        int a = z * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                        tris[k++] = a; tris[k++] = c; tris[k++] = b;
                        tris[k++] = b; tris[k++] = c; tris[k++] = d;
                    }
                var mesh = new Mesh { name = $"land {cx},{cz}" };
                mesh.vertices = verts; mesh.colors = cols; mesh.normals = norms; mesh.triangles = tris;
                mesh.RecalculateBounds();
                AddMesh(parent, mesh.name, mesh, _lit);
            }
    }

    private void BuildSea()
    {
        var b = WorldBounds;
        var k = new MeshKit();
        float pad = (float)L.Span + 800;   // beyond the east and west copies
        Vector3 a = new Vector3(b.min.x - pad, 0, b.min.z - pad), c = new Vector3(b.max.x + pad, 0, b.max.z + pad);
        k.Quad(a, new Vector3(a.x, 0, c.z), c, new Vector3(c.x, 0, a.z), Color.white);
        var floor = new MeshKit();
        var deep = GroundColour(Ground.Sea);
        floor.Quad(a + Vector3.down * 6.35f, new Vector3(a.x, -6.35f, c.z), c + Vector3.down * 6.35f, new Vector3(c.x, -6.35f, a.z), deep);
        AddMesh(Root, "Sea floor", floor.Build("sea floor"), _lit);   // sea and floor extend past the copies
        var mat = new Material(_glass) { color = new Color(0.14f, 0.33f, 0.50f, 0.86f) };
        mat.renderQueue = 3000;
        AddMesh(Root, "Sea", k.Build("sea"), mat);
    }

    // ------------------------------------------------------------------ resource patches

    private void BuildPatches()
    {
        var parent = Child("Resource patches");
        var props = new MeshKit();
        var stones = new MeshKit();
        var rng = new System.Random(12345);
        for (int i = 0; i < L.Patches.Count; i++)
        {
            var pa = L.Patches[i];
            var terrain = Board.HexTerrain[pa.Hex];
            float r = (float)pa.Radius;
            int count = terrain == Terrain.Forest ? 26 : terrain == Terrain.Desert ? 6 : 16;
            for (int n = 0, tries = 0; n < count && tries < count * 6; tries++)
            {
                double ang = rng.NextDouble() * Math.PI * 2, rad = Math.Sqrt(rng.NextDouble()) * r * 0.9;
                var p = new P2(pa.Centre.X + Math.Cos(ang) * rad, pa.Centre.Z + Math.Sin(ang) * rad);
                if (T.PatchAt(p) != i || T.NearCamp(p, 4) || P2.Distance(p, pa.Centre) < 1.8) continue;
                if (T.Land(p) < 2) continue;
                n++;
                Prop(props, terrain, OnGround(p), (float)rng.NextDouble(), rng);
            }
            // Number stone (carved standing stone) at the patch centre: the hex's dice number.
            int num = Board.HexNumber[pa.Hex];
            var at = OnGround(pa.Centre);
            if (num > 0)
            {
                stones.Box(MeshKit.At(at, (float)(rng.NextDouble() * 360)), new Vector3(0.9f, 1.8f, 0.45f), new Color(0.58f, 0.56f, 0.52f));
                var lbl = Label(parent, num.ToString(), at + Vector3.up * 2.5f, num == 6 || num == 8 ? new Color(0.85f, 0.15f, 0.1f) : Color.white, 0.18f, true);
                lbl.fontStyle = FontStyle.Bold;
            }
        }
        AddMesh(parent, "Patch props", props.Build("patch props"), _lit);
        AddMesh(parent, "Number stones", stones.Build("number stones"), _lit);
    }

    /// <summary>One prop for a resource patch, in the prehistoric theme.</summary>
    private static void Prop(MeshKit k, Terrain terrain, Vector3 at, float u, System.Random rng)
    {
        float yaw = u * 360;
        switch (terrain)
        {
            case Terrain.Forest: Tree(k, at, 0.9f + u * 0.6f, u > 0.5f); break;
            case Terrain.Hills:   // clay banks: reddish mounds and dug pits
                k.Frustum(MeshKit.At(at - Vector3.up * 0.2f, yaw), 6, 1.2f + u, 0.5f, 0.8f + u * 0.5f, new Color(0.72f, 0.38f, 0.22f));
                break;
            case Terrain.Pasture: // grazing herd animals: little bodies on legs
            {
                var m = MeshKit.At(at, yaw);
                var hide = new Color(0.55f + u * 0.3f, 0.45f + u * 0.2f, 0.32f);
                k.Box(m * Matrix4x4.Translate(new Vector3(0, 0.45f, 0)), new Vector3(0.5f, 0.45f, 1.0f), hide);
                k.Box(m * Matrix4x4.Translate(new Vector3(0, 0.75f, 0.6f)), new Vector3(0.3f, 0.3f, 0.35f), hide * 0.9f);
                k.Box(m * Matrix4x4.Translate(new Vector3(0, 0, 0)), new Vector3(0.4f, 0.5f, 0.8f), hide * 0.7f);
                break;
            }
            case Terrain.Fields:  // wild grain tufts
                for (int j = 0; j < 4; j++)
                {
                    var o = new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f) * 1.2f;
                    k.Frustum(MeshKit.At(at + o, yaw), 4, 0.12f, 0f, 0.9f + u * 0.4f, new Color(0.92f, 0.80f, 0.35f));
                }
                break;
            case Terrain.Mountains: k.Rock(MeshKit.At(at, yaw), 0.5f + u * 0.8f, new Color(0.45f, 0.45f, 0.5f), rng); break;
            default: k.Frustum(MeshKit.At(at, yaw), 5, 0.4f, 0.05f, 0.6f, new Color(0.55f, 0.45f, 0.30f)); break;   // dry scrub
        }
    }

    private static void Tree(MeshKit k, Vector3 at, float s, bool pine)
    {
        k.Frustum(MeshKit.At(at, 0, s), 5, 0.18f, 0.12f, 1.2f, new Color(0.40f, 0.28f, 0.16f));
        if (pine)
        {
            k.Frustum(MeshKit.At(at + Vector3.up * 0.9f * s, 0, s), 7, 1.1f, 0f, 2.2f, new Color(0.14f, 0.35f, 0.18f));
            k.Frustum(MeshKit.At(at + Vector3.up * 2.0f * s, 20, s), 7, 0.8f, 0f, 1.7f, new Color(0.17f, 0.40f, 0.20f));
        }
        else k.Rock(MeshKit.At(at + Vector3.up * 1.6f * s, 0, s), 1.2f, new Color(0.25f, 0.48f, 0.20f), new System.Random((int)(at.x * 13 + at.z * 7)));
    }

    // ------------------------------------------------------------------ camps, trails, spirit routes, names

    private void BuildCamps()
    {
        var k = new MeshKit();
        var rng = new System.Random(77);
        for (int v = 0; v < L.Spot.Length; v++)
        {
            var c = OnGround(L.Spot[v]);
            // An empty camp site: a ring of stones around a cold fire pit (camps and longhouses come in W2).
            for (int j = 0; j < 8; j++)
            {
                float a = j * Mathf.PI * 2 / 8;
                k.Rock(MeshKit.At(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.7f), 0.28f, new Color(0.55f, 0.53f, 0.5f), rng);
            }
            k.Disc(MeshKit.At(c + Vector3.up * 0.03f), 8, 0.7f, new Color(0.2f, 0.17f, 0.15f));
            if (Board.VertexHarbour[v] >= 0) k.Box(MeshKit.At(c + new Vector3(2.4f, 0, 0), 30), new Vector3(0.5f, 0.3f, 2.2f), new Color(0.45f, 0.30f, 0.18f));   // canoe
        }
        AddMesh(Child("Camp sites"), "Camp sites", k.Build("camp sites"), _lit);
    }

    private void BuildTrails()
    {
        var path = new MeshKit();
        var col = new Color(0.60f, 0.48f, 0.32f);
        foreach (var t in L.Trails.Where(t => t.InsideDistrict)) Path(path, L.Spot[t.SpotA], L.Spot[t.SpotB], 0.55f, 0, col);
        foreach (var r in L.Routes.Where(r => !r.Link)) Path(path, r.A, r.B, 0.55f, 0, col);
        AddMesh(Child("Trails"), "Footpaths", path.Build("footpaths"), _lit);
    }

    /// <summary>A path strip on the ground (every route is on land), optionally shifted sideways.</summary>
    private void Path(MeshKit path, P2 a, P2 b, float half, float shift, Color col)
    {
        float len = (float)P2.Distance(a, b);
        int n = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
        var dir = (b - a) * (1.0 / len);
        var sideDir = new Vector3(-(float)dir.Z, 0, (float)dir.X);
        var side = sideDir * half;
        for (int i = 0; i < n; i++)
        {
            var p = a + (b - a) * ((double)i / n); var q = a + (b - a) * ((double)(i + 1) / n);
            Vector3 P = V(p) + sideDir * shift, Q = V(q) + sideDir * shift;
            P.y = HeightAt(P.x, P.z) + 0.06f; Q.y = HeightAt(Q.x, Q.z) + 0.06f;
            path.Quad(P - side, P + side, Q + side, Q - side, col);
        }
    }

    /// <summary>
    /// Outbreak links as spirit paths on the ground: a pale trodden path beside the footpaths with a small pale cairn
    /// every 20 m, the way a shaman walks between cities. Dashed where the link is a transport link (no CATAN trail).
    /// </summary>
    private void BuildSpiritRoutes()
    {
        var path = new MeshKit();
        var cairns = new MeshKit();
        var realised = new HashSet<(int, int)>(L.Map.Realised.Select(x => (Math.Min(x.A, x.B), Math.Max(x.A, x.B))));
        var pale = new Color(0.66f, 0.62f, 0.72f);   // dusty, ghostly: not a painted line
        var rng = new System.Random(5);
        foreach (var r in L.Routes.Where(r => r.Link))
        {
            bool solid = realised.Contains((Math.Min(r.From, r.To), Math.Max(r.From, r.To)));
            float len = (float)r.Length;
            int segs = Mathf.Max(1, Mathf.CeilToInt(len / 6f));
            for (int i = 0; i < segs; i++)
            {
                if (!solid && i % 2 == 1) continue;
                Path(path, r.A + (r.B - r.A) * ((double)i / segs), r.A + (r.B - r.A) * ((double)(i + 1) / segs), 0.22f, 1.6f, pale);
            }
            var dir = (r.B - r.A) * (1.0 / len);
            var side = new P2(-dir.Z, dir.X) * 2.6;
            for (float d = 30; d < len - 30; d += 20)
            {
                var p = r.A + (r.B - r.A) * (d / len) + side;
                var at = OnGround(p);
                cairns.Rock(MeshKit.At(at), 0.35f, pale, rng);
                cairns.Rock(MeshKit.At(at + Vector3.up * 0.3f, 40), 0.22f, pale * 1.05f, rng);
            }
        }
        var parent = Child("Spirit routes");
        AddMesh(parent, "Spirit paths", path.Build("spirit paths"), _lit);
        AddMesh(parent, "Spirit cairns", cairns.Build("spirit cairns"), _lit);
    }

    private void BuildCityNames()
    {
        var parent = Child("City names");
        var poles = new MeshKit();
        for (int c = 0; c < L.City.Length; c++)
        {
            var centre = L.City[c];
            var pole = new P2(centre.X + 2.6, centre.Z + 2.6);
            var at = OnGround(pole);
            var col = RegionColour[Net.Region[c]];
            poles.Frustum(MeshKit.At(at), 5, 0.12f, 0.1f, 4.2f, new Color(0.45f, 0.32f, 0.2f));
            poles.Box(MeshKit.At(at + new Vector3(0.6f, 3.2f, 0)), new Vector3(1.1f, 0.8f, 0.06f), col);
            var lbl = Label(parent, Net.Names[c], OnGround(centre, 7f), col, 0.25f, true);
            lbl.gameObject.name = "city " + Net.Names[c];
            lbl.fontStyle = FontStyle.Bold;
            CityLabels.Add(lbl.transform);
        }
        AddMesh(parent, "Name poles", poles.Build("name poles"), _lit);
    }

    /// <summary>Sparse wild vegetation outside the patches: trees in jungle, grassland and tundra, scrub on steppe.</summary>
    private void BuildWildProps()
    {
        var k = new MeshKit();
        var rng = new System.Random(99);
        for (float z = _minZ; z < _minZ + _h * _cell; z += 9)
            for (float x = _minX; x < _minX + _w * _cell; x += 9)
            {
                float jx = x + (float)rng.NextDouble() * 8, jz = z + (float)rng.NextDouble() * 8;
                var g = GroundAt(jx, jz);
                double chance = g == Ground.Jungle ? 0.55 : g == Ground.Grassland ? 0.12 : g == Ground.Tundra ? 0.10 : g == Ground.Steppe ? 0.06 : g == Ground.Dunes ? 0.025 : 0;
                if (chance == 0 || rng.NextDouble() > chance) continue;
                var p = new P2(jx, jz);
                if (T.NearCamp(p, 6)) continue;
                var at = OnGround(jx, jz);
                float s = 0.8f + (float)rng.NextDouble() * 0.7f;
                if (g == Ground.Steppe) k.Frustum(MeshKit.At(at), 5, 0.5f * s, 0.05f, 0.7f * s, new Color(0.55f, 0.55f, 0.3f));
                else if (g == Ground.Dunes)
                {
                    if (rng.NextDouble() < 0.5) k.Rock(MeshKit.At(at, (float)rng.NextDouble() * 360), 0.9f * s, new Color(0.72f, 0.55f, 0.38f), rng);   // sandstone
                    else k.Frustum(MeshKit.At(at), 5, 0.35f * s, 0.04f, 0.5f * s, new Color(0.55f, 0.48f, 0.30f));                                     // dry scrub
                }
                else Tree(k, at, s * (g == Ground.Jungle ? 1.3f : 1f), g == Ground.Tundra || (g == Ground.Grassland && rng.NextDouble() < 0.4));
            }
        AddMesh(Child("Wild land"), "Wild vegetation", k.Build("wild vegetation"), _lit);
    }

    // ------------------------------------------------------------------ helpers

    private Transform Child(string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(_tile != null ? _tile : Root, false);
        return t;
    }

    private static void AddMesh(Transform parent, string name, Mesh mesh, Material mat)
    {
        if (mesh.vertexCount == 0) return;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
    }

    private TextMesh Label(Transform parent, string text, Vector3 at, Color col, float size, bool billboard)
    {
        var go = new GameObject("label " + text);
        go.transform.SetParent(parent, false);
        go.transform.position = at;
        var tm = go.AddComponent<TextMesh>();
        tm.font = _font; tm.text = text; tm.color = col; tm.characterSize = size; tm.fontSize = 64;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        go.GetComponent<MeshRenderer>().sharedMaterial = _font.material;
        if (billboard) Labels.Add(tm);
        return tm;
    }
}
