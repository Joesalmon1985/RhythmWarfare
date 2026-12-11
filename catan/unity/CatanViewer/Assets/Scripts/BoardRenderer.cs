using System.Collections.Generic;
using Catan.Core;
using Catan.Runner;
using UnityEngine;

/// <summary>
/// Draws a GameView with primitive shapes. Read-only: it sees only a copy of the game, never the game itself.
/// World position of an engine point (x, y) is (x, 0, -y); the camera looks straight down.
/// </summary>
public sealed class BoardRenderer
{
    public static readonly Color[] PlayerColours =
    {
        new Color(0.86f, 0.13f, 0.13f),  // Red
        new Color(0.16f, 0.38f, 0.95f),  // Blue
        new Color(1.00f, 0.55f, 0.05f),  // Orange
        new Color(0.97f, 0.97f, 0.97f),  // White
        new Color(0.10f, 0.85f, 0.75f),  // Green (teal-green, so it stands out from forest and pasture)
        new Color(0.62f, 0.22f, 0.85f),  // Purple
    };

    public static readonly Color[] TerrainColours =
    {
        new Color(0.78f, 0.38f, 0.22f),  // Hills (brick)
        new Color(0.12f, 0.42f, 0.16f),  // Forest (wood)
        new Color(0.60f, 0.85f, 0.40f),  // Pasture (wool)
        new Color(0.95f, 0.80f, 0.28f),  // Fields (wheat)
        new Color(0.52f, 0.53f, 0.58f),  // Mountains (ore)
        new Color(0.88f, 0.80f, 0.60f),  // Desert
    };

    public static readonly string[] ResourceShort = { "Brick", "Wood", "Wool", "Wheat", "Ore" };

    private readonly GameObject _root;
    private readonly Board _layout;
    private readonly BoardTopology _topo;
    private readonly GameObject[] _roads, _roadOutlines;
    private readonly GameObject[] _settlements, _cities;
    private readonly GameObject _robber;
    private readonly Dictionary<Color, Material> _materials = new Dictionary<Color, Material>();
    private readonly Shader _shader;
    private GUIStyle _redPips;

    public BoardRenderer(GameView view)
    {
        _layout = view.Board;
        _topo = _layout.Topo;
        _root = new GameObject("Board");
        _shader = Shader.Find("Unlit/Color");
        if (_shader == null) _shader = Shader.Find("Standard");

        var hexMesh = MakeHexMesh(0.96f);
        for (int h = 0; h < _topo.HexCount; h++)
        {
            var go = new GameObject("Hex " + h);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = W(_topo.HexX[h], _topo.HexY[h], 0f);
            go.AddComponent<MeshFilter>().sharedMesh = hexMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat(TerrainColours[(int)_layout.HexTerrain[h]]);
            if (_layout.HexNumber[h] != 0)
                Prim(PrimitiveType.Cylinder, "Token " + h, W(_topo.HexX[h], _topo.HexY[h], 0.02f),
                     new Vector3(0.62f, 0.01f, 0.62f), Quaternion.identity, new Color(0.98f, 0.95f, 0.86f));
        }

        // Harbours: a marker just off the coast with two piers to the harbour's two vertices.
        for (int i = 0; i < _topo.HarbourEdges.Length; i++)
        {
            Vector3 marker = HarbourPosition(i);
            int e = _topo.HarbourEdges[i];
            int kind = _layout.HarbourType[i];
            Color c = kind == Harbour.Generic ? Color.white : TerrainColours[kind];
            Prim(PrimitiveType.Cylinder, "Harbour " + i, marker + Vector3.up * 0.02f, new Vector3(0.42f, 0.01f, 0.42f), Quaternion.identity, c);
            foreach (int v in new[] { _topo.EdgeA[e], _topo.EdgeB[e] })
                Bar("Pier", marker, W(_topo.VertexX[v], _topo.VertexY[v], 0f), 0.01f, 0.06f, new Color(0.45f, 0.32f, 0.18f));
        }

        _roads = new GameObject[_topo.EdgeCount];
        _roadOutlines = new GameObject[_topo.EdgeCount];
        for (int e = 0; e < _topo.EdgeCount; e++)
        {
            Vector3 a = W(_topo.VertexX[_topo.EdgeA[e]], _topo.VertexY[_topo.EdgeA[e]], 0f);
            Vector3 b = W(_topo.VertexX[_topo.EdgeB[e]], _topo.VertexY[_topo.EdgeB[e]], 0f);
            Vector3 a2 = Vector3.Lerp(a, b, 0.14f), b2 = Vector3.Lerp(a, b, 0.86f);
            _roadOutlines[e] = Bar("RoadOutline " + e, a2, b2, 0.06f, 0.20f, Color.black);
            _roads[e] = Bar("Road " + e, a2, b2, 0.08f, 0.13f, Color.grey);
            _roadOutlines[e].SetActive(false); _roads[e].SetActive(false);
        }

        _settlements = new GameObject[_topo.VertexCount];
        _cities = new GameObject[_topo.VertexCount];
        for (int v = 0; v < _topo.VertexCount; v++)
        {
            Vector3 p = W(_topo.VertexX[v], _topo.VertexY[v], 0.15f);
            _settlements[v] = Block("Settlement " + v, p, 0.30f);
            _cities[v] = Block("City " + v, p + Vector3.up * 0.05f, 0.44f);
            // A city is a big block with a smaller "tower" block on top, so it reads differently from above.
            var tower = Block("Tower", Vector3.zero, 0.22f);
            tower.transform.SetParent(_cities[v].transform, false);
            tower.transform.localScale = Vector3.one * 0.6f;
            tower.transform.localPosition = new Vector3(0.18f, 0.7f, 0.18f);
            _settlements[v].SetActive(false); _cities[v].SetActive(false);
        }

        // The robber: a black cone-ish stack, clearly different from every player piece.
        _robber = new GameObject("Robber");
        _robber.transform.SetParent(_root.transform, false);
        var body = Prim(PrimitiveType.Cylinder, "Body", Vector3.zero, new Vector3(0.30f, 0.25f, 0.30f), Quaternion.identity, new Color(0.08f, 0.08f, 0.08f));
        body.transform.SetParent(_robber.transform, false);
        var head = Prim(PrimitiveType.Sphere, "Head", new Vector3(0, 0.35f, 0), Vector3.one * 0.26f, Quaternion.identity, new Color(0.08f, 0.08f, 0.08f));
        head.transform.SetParent(_robber.transform, false);
        var ring = Prim(PrimitiveType.Cylinder, "Ring", new Vector3(0, -0.2f, 0), new Vector3(0.46f, 0.02f, 0.46f), Quaternion.identity, new Color(0.9f, 0.1f, 0.6f));
        ring.transform.SetParent(_robber.transform, false);
        Sync(view);
    }

    public void Destroy() { Object.Destroy(_root); foreach (var m in _materials.Values) Object.Destroy(m); }

    /// <summary>Half extents of the board in world units (including harbours), for camera fitting.</summary>
    public Vector2 HalfExtents => _topo.Extended ? new Vector2(6.6f, 6.4f) : new Vector2(5.4f, 5.0f);

    /// <summary>Move pieces to match the game state. Cheap enough to call every frame.</summary>
    public void Sync(GameView view)
    {
        for (int e = 0; e < _roads.Length; e++)
        {
            int o = view.EdgeOwner[e];
            bool on = o >= 0;
            if (_roads[e].activeSelf != on) { _roads[e].SetActive(on); _roadOutlines[e].SetActive(on); }
            if (on) SetColour(_roads[e], PlayerColours[o]);
        }
        for (int v = 0; v < _settlements.Length; v++)
        {
            int o = view.VertexOwner[v];
            bool city = o >= 0 && view.VertexCity[v];
            bool settlement = o >= 0 && !city;
            if (_settlements[v].activeSelf != settlement) _settlements[v].SetActive(settlement);
            if (_cities[v].activeSelf != city) _cities[v].SetActive(city);
            if (settlement) SetColour(_settlements[v], PlayerColours[o]);
            if (city) SetColour(_cities[v], PlayerColours[o]);
        }
        int r = view.RobberHex;
        _robber.transform.localPosition = W(_topo.HexX[r], _topo.HexY[r], 0.3f) + new Vector3(0.42f, 0f, 0.1f);
    }

    /// <summary>Draw number tokens and harbour labels. Call from OnGUI.</summary>
    public void DrawLabels(Camera cam, GUIStyle number, GUIStyle redNumber, GUIStyle pips, GUIStyle harbour)
    {
        for (int h = 0; h < _topo.HexCount; h++)
        {
            int n = _layout.HexNumber[h];
            if (n == 0) continue;
            Vector2 s = ToGui(cam, W(_topo.HexX[h], _topo.HexY[h], 0f));
            bool red = n == 6 || n == 8;
            GUI.Label(new Rect(s.x - 40, s.y - 26, 80, 34), n.ToString(), red ? redNumber : number);
            if (red && _redPips == null)
            {
                _redPips = new GUIStyle(pips);
                _redPips.normal.textColor = redNumber.normal.textColor;
            }
            GUI.Label(new Rect(s.x - 40, s.y + 2, 80, 20), new string('•', Board.Pips(n)), red ? _redPips : pips);
        }
        for (int i = 0; i < _topo.HarbourEdges.Length; i++)
        {
            Vector2 s = ToGui(cam, HarbourPosition(i));
            int kind = _layout.HarbourType[i];
            string t = kind == Harbour.Generic ? "3:1\nany" : "2:1\n" + ResourceShort[kind];
            var r = new Rect(s.x - 40, s.y - 18, 80, 36);
            // White text with a dark outline reads on every marker colour and on the sea.
            var old = GUI.contentColor;
            GUI.contentColor = Color.black;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (dx != 0 || dy != 0) GUI.Label(new Rect(r.x + dx, r.y + dy, r.width, r.height), t, harbour);
            GUI.contentColor = old;
            GUI.Label(r, t, harbour);
        }
    }

    public Vector2 VertexScreen(Camera cam, int v) => ToGui(cam, W(_topo.VertexX[v], _topo.VertexY[v], 0.2f));
    public Vector2 HexScreen(Camera cam, int h) => ToGui(cam, W(_topo.HexX[h], _topo.HexY[h], 0f));
    public Vector2 EdgeScreen(Camera cam, int e)
    {
        int a = _topo.EdgeA[e], b = _topo.EdgeB[e];
        return ToGui(cam, W((_topo.VertexX[a] + _topo.VertexX[b]) / 2, (_topo.VertexY[a] + _topo.VertexY[b]) / 2, 0.2f));
    }

    private static Vector2 ToGui(Camera cam, Vector3 world)
    {
        Vector3 p = cam.WorldToScreenPoint(world);
        return new Vector2(p.x, Screen.height - p.y);
    }

    private Vector3 HarbourPosition(int i)
    {
        int e = _topo.HarbourEdges[i];
        int h = _topo.EdgeHexes[e][0];
        float mx = (float)(_topo.VertexX[_topo.EdgeA[e]] + _topo.VertexX[_topo.EdgeB[e]]) / 2f;
        float my = (float)(_topo.VertexY[_topo.EdgeA[e]] + _topo.VertexY[_topo.EdgeB[e]]) / 2f;
        float dx = mx - (float)_topo.HexX[h], dy = my - (float)_topo.HexY[h];
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        return W(mx + dx / len * 0.55f, my + dy / len * 0.55f, 0f);
    }

    private static Vector3 W(double x, double y, float up) => new Vector3((float)x, up, -(float)y);

    private GameObject Block(string name, Vector3 pos, float size)
    {
        var outline = Prim(PrimitiveType.Cube, name, pos, Vector3.one * (size + 0.07f), Quaternion.identity, Color.black);
        float ratio = size / (size + 0.07f);
        var inner = Prim(PrimitiveType.Cube, "Fill", Vector3.zero, Vector3.one * ratio, Quaternion.identity, Color.grey);
        inner.transform.SetParent(outline.transform, false);
        // Raise the fill so its top sits just above the outline's top: seen from above, a coloured
        // square with a black border.
        inner.transform.localPosition = new Vector3(0, (1f - ratio) / 2f + 0.05f, 0);
        return outline;
    }

    /// <summary>Colour a piece: its parts named "Fill" (blocks), or the object itself (roads).</summary>
    private void SetColour(GameObject go, Color c)
    {
        var m = Mat(c);
        bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            if (r.gameObject.name == "Fill") { any = true; if (r.sharedMaterial != m) r.sharedMaterial = m; }
        if (!any) { var r = go.GetComponent<Renderer>(); if (r.sharedMaterial != m) r.sharedMaterial = m; }
    }

    private GameObject Bar(string name, Vector3 a, Vector3 b, float height, float width, Color c)
    {
        Vector3 d = b - a;
        var go = Prim(PrimitiveType.Cube, name, (a + b) / 2f + Vector3.up * height, new Vector3(width, 0.04f, d.magnitude),
                      Quaternion.LookRotation(d.normalized, Vector3.up), c);
        return go;
    }

    private GameObject Prim(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Quaternion rot, Color c)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
        go.transform.SetParent(_root.transform, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = Mat(c);
        return go;
    }

    private Material Mat(Color c)
    {
        if (!_materials.TryGetValue(c, out var m))
        {
            m = new Material(_shader) { color = c };
            _materials[c] = m;
        }
        return m;
    }

    private static Mesh MakeHexMesh(float radius)
    {
        var verts = new Vector3[7];
        var tris = new int[18];
        verts[0] = Vector3.zero;
        for (int k = 0; k < 6; k++)
        {
            float ang = (60f * k - 30f) * Mathf.Deg2Rad;   // same corner angles as the engine topology
            verts[k + 1] = new Vector3(Mathf.Cos(ang) * radius, 0f, -Mathf.Sin(ang) * radius);
        }
        for (int k = 0; k < 6; k++)
        {
            // Winding chosen so the face points up (+Y) towards the camera.
            tris[k * 3] = 0; tris[k * 3 + 1] = 1 + k; tris[k * 3 + 2] = 1 + (k + 1) % 6;
        }
        var mesh = new Mesh { vertices = verts, triangles = tris };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
