using System.Collections.Generic;
using CatanOutbreak;
using CatanOutbreak.World;
using UnityEngine;

/// <summary>
/// Draws the pieces of a running CATAN + Outbreak game in the 3D world (W2, docs/world/WORLD_DESIGN.md section 2):
/// camps and villages in their tribe's colour, trails marked with coloured stones, the cave bear, shamans, evil
/// spirits, stone circles, shrines, warding totems and the cure stones. Sync() asks WorldPieces for the current
/// pieces and keeps one GameObject per piece, named by its key: a piece whose key is unchanged stays, a new key is
/// built, a vanished key is destroyed. Reads the game; never changes it.
/// </summary>
public sealed class WorldPiecesView
{
    public readonly Transform Root;
    private readonly WorldBuilder _w;
    private readonly Dictionary<string, GameObject> _live = new Dictionary<string, GameObject>();
    private readonly List<Transform> _spirits = new List<Transform>();
    private readonly Material _glow;
    public int Built, Destroyed;

    public static readonly Color[] TribeColours =
    {
        new Color(0.86f, 0.13f, 0.13f), new Color(0.16f, 0.38f, 0.95f), new Color(1.00f, 0.55f, 0.05f),
        new Color(0.97f, 0.97f, 0.97f), new Color(0.10f, 0.85f, 0.75f), new Color(0.62f, 0.22f, 0.85f),
    };   // the flat viewer's player colours
    public static readonly Color[] SpiritColours =
    {
        new Color(0.25f, 0.95f, 0.35f), new Color(0.72f, 0.42f, 1.00f), new Color(1.00f, 0.72f, 0.15f), new Color(0.15f, 0.85f, 0.95f),
    };   // forest wraiths, night shades, fever sprites, drowned spirits
    public static readonly Color[] RoleColours =
    {
        new Color(0.95f, 0.30f, 0.30f), new Color(0.35f, 0.85f, 0.45f), new Color(1f, 0.85f, 0.25f), new Color(0.45f, 0.65f, 1f),
        new Color(0.85f, 0.55f, 0.25f), new Color(0.95f, 0.95f, 0.95f), new Color(0.95f, 0.45f, 0.85f),
    };   // the Outbreak viewer's role colours

    private static readonly Color Hide = new Color(0.78f, 0.66f, 0.48f), Wood = new Color(0.45f, 0.30f, 0.17f),
        Thatch = new Color(0.72f, 0.60f, 0.34f), Stone = new Color(0.60f, 0.59f, 0.56f), Fire = new Color(1f, 0.55f, 0.12f);

    public WorldPiecesView(WorldBuilder w)
    {
        _w = w;
        Root = new GameObject("Pieces").transform;
        Root.SetParent(w.Root, false);
        _glow = new Material(w.Glass) { color = new Color(1, 1, 1, 0.82f) };
        _glow.renderQueue = 3100;
        BuildSacredSite();
    }

    /// <summary>The keys of the pieces now in the scene (for the self-test's check against the engine).</summary>
    public IEnumerable<string> Keys
    {
        get { foreach (Transform t in Root) if (t.gameObject.activeSelf && t.name != "Sacred site") yield return t.name; }
    }

    public void Sync(CombinedGame g)
    {
        var pieces = WorldPieces.From(g, _w.L);
        var want = new HashSet<string>();
        foreach (var p in pieces)
        {
            want.Add(p.Key);
            if (_live.ContainsKey(p.Key)) continue;
            var go = Make(p);
            go.name = p.Key;
            go.transform.SetParent(Root, true);
            _live[p.Key] = go;
            Built++;
        }
        var gone = new List<string>();
        foreach (var k in _live.Keys) if (!want.Contains(k)) gone.Add(k);
        foreach (var k in gone)
        {
            var go = _live[k];
            _live.Remove(k);
            _spirits.Remove(go.transform);
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
            Destroyed++;
        }
    }

    /// <summary>Spirits hover, bob and turn (purely visual).</summary>
    public void Animate(float time)
    {
        foreach (var t in _spirits)
        {
            float ph = t.GetInstanceID() * 0.37f;
            t.localRotation = Quaternion.Euler(0, time * 60 + ph * 57, 0);
            var c = t.GetChild(0);
            c.localPosition = new Vector3(0, Mathf.Sin(time * 2.2f + ph) * 0.35f, 0);
        }
    }

    // ------------------------------------------------------------------ pieces

    private GameObject Make(Piece p)
    {
        var k = new MeshKit();
        switch (p.Kind)
        {
            case PieceKind.Camp: Camp(k, p); break;
            case PieceKind.Village: Village(k, p); break;
            case PieceKind.Trail: TrailStones(k, p); break;
            case PieceKind.Bear: Bear(k, p); break;
            case PieceKind.Shaman: Shaman(k, p); break;
            case PieceKind.Spirit: return Spirit(p);
            case PieceKind.StoneCircle: StoneCircle(k, p); break;
            case PieceKind.Shrine: Shrine(k, p); break;
            case PieceKind.Totems: Totems(k, p); break;
            case PieceKind.CureStone: CureStone(k, p); break;
        }
        return MakeObject(k, p.Key, _w.Lit);
    }

    private GameObject MakeObject(MeshKit k, string name, Material mat)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = k.Build(name);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    private Vector3 G(P2 p, float lift = 0) => _w.OnGround(p, lift);
    private static Color Dim(Color c, bool dim) => dim ? Color.Lerp(c, new Color(0.35f, 0.35f, 0.38f), 0.6f) : c;

    /// <summary>A camp (settlement): one hide hut with a band and flag in the tribe's colour and a fire.</summary>
    private void Camp(MeshKit k, Piece p)
    {
        bool dim = p.Variant == 1;
        var at = G(p.At);
        var tribe = Dim(TribeColours[p.Owner], dim);
        k.Frustum(MeshKit.At(at), 8, 1.6f, 0.12f, 2.7f, Dim(Color.Lerp(Hide, TribeColours[p.Owner], 0.25f), dim));
        k.Frustum(MeshKit.At(at), 8, 1.66f, 1.5f, 0.45f, tribe);
        k.Frustum(MeshKit.At(at + Vector3.up * 2.5f), 5, 0.05f, 0.05f, 1.0f, Wood);         // smoke-hole poles
        Flag(k, G(p.At + new P2(-1.9, 1.2)), tribe);
        FirePit(k, G(p.At + new P2(2.3, -0.6)), lit: !dim);
    }

    /// <summary>A village (city): a longhouse inside a palisade, banner in the tribe's colour.</summary>
    private void Village(MeshKit k, Piece p)
    {
        bool dim = p.Variant == 1;
        var at = G(p.At);
        var tribe = Dim(TribeColours[p.Owner], dim);
        var m = MeshKit.At(at, 20);
        k.Box(m, new Vector3(2.8f, 1.6f, 5.6f), Dim(Wood, dim));
        // Gabled thatch roof.
        Vector3 P(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
        var mid = P(0, 1.9f, 0);
        Color th = Dim(Thatch, dim);
        k.QuadOut(P(-1.8f, 1.5f, -3.1f), P(0, 3.3f, -3.1f), P(0, 3.3f, 3.1f), P(-1.8f, 1.5f, 3.1f), mid, th);
        k.QuadOut(P(1.8f, 1.5f, -3.1f), P(0, 3.3f, -3.1f), P(0, 3.3f, 3.1f), P(1.8f, 1.5f, 3.1f), mid, th);
        k.TriangleOut(P(-1.8f, 1.5f, -3.1f), P(0, 3.3f, -3.1f), P(1.8f, 1.5f, -3.1f), mid, th);
        k.TriangleOut(P(-1.8f, 1.5f, 3.1f), P(0, 3.3f, 3.1f), P(1.8f, 1.5f, 3.1f), mid, th);
        k.Box(MeshKit.At(P(0, 3.25f, 0), 20), new Vector3(0.25f, 0.18f, 6.3f), tribe);       // ridge in the tribe's colour
        // Palisade of pointed stakes, open towards the south.
        for (int i = 0; i < 26; i++)
        {
            float a = (i + 0.5f) / 26f * Mathf.PI * 2;
            if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, -90)) < 16) continue;
            var q = p.At + new P2(Mathf.Cos(a) * 4.6f, Mathf.Sin(a) * 4.6f);
            var b = G(q, -0.2f);
            k.Frustum(MeshKit.At(b), 5, 0.17f, 0.17f, 1.9f, Dim(Wood * 1.1f, dim));
            k.Frustum(MeshKit.At(b + Vector3.up * 1.9f), 5, 0.17f, 0f, 0.4f, Dim(Wood * 1.1f, dim));
        }
        Flag(k, G(p.At + new P2(-3.3, 2.6)), tribe, 4.2f);
        FirePit(k, G(p.At + new P2(2.6, -2.6)), lit: !dim);
    }

    private static void Flag(MeshKit k, Vector3 at, Color c, float h = 3.2f)
    {
        k.Frustum(MeshKit.At(at), 5, 0.07f, 0.06f, h, Wood);
        k.Box(MeshKit.At(at + new Vector3(0.45f, h - 0.75f, 0)), new Vector3(0.9f, 0.6f, 0.05f), c);
    }

    private static void FirePit(MeshKit k, Vector3 at, bool lit)
    {
        k.Disc(MeshKit.At(at + Vector3.up * 0.04f), 7, 0.55f, new Color(0.18f, 0.15f, 0.13f));
        for (int i = 0; i < 3; i++) k.Box(MeshKit.At(at, i * 60), new Vector3(0.12f, 0.12f, 0.9f), Wood * 0.8f);
        if (lit)
        {
            k.Frustum(MeshKit.At(at + Vector3.up * 0.1f), 5, 0.32f, 0f, 0.75f, Fire);
            k.Frustum(MeshKit.At(at + Vector3.up * 0.1f, 36), 5, 0.18f, 0f, 1.0f, new Color(1f, 0.85f, 0.3f));
        }
    }

    /// <summary>A trail owned by a tribe: marker stones in its colour every few metres along the footpath.</summary>
    private void TrailStones(MeshKit k, Piece p)
    {
        var a = p.At; var b = p.To;
        double len = P2.Distance(a, b);
        if (len < 1e-6) return;
        var dir = (b - a) * (1.0 / len);
        var side = new P2(-dir.Z, dir.X);
        var c = TribeColours[p.Owner];
        var rng = new System.Random(p.Index * 31 + 7);
        int n = Mathf.Max(2, Mathf.RoundToInt((float)(len / 3.5)));
        for (int i = 1; i < n; i++)
        {
            double t = (double)i / n;
            if (len > 30 && t * len > 6 && (1 - t) * len > 6 && i % 2 == 1) continue;   // long trails: sparser
            var q = a + (b - a) * t + side * (i % 2 == 0 ? 0.9 : -0.9);
            k.Rock(MeshKit.At(G(q, 0.05f), (float)rng.NextDouble() * 360), 0.26f, c, rng);
        }
    }

    /// <summary>The robber: a prowling cave bear.</summary>
    private void Bear(MeshKit k, Piece p)
    {
        var at = G(p.At);
        var m = MeshKit.At(at, 35);
        var fur = new Color(0.30f, 0.20f, 0.13f);
        Vector3 L(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
        foreach (var (x, z) in new[] { (-0.42f, -0.7f), (0.42f, -0.7f), (-0.42f, 0.7f), (0.42f, 0.7f) })
            k.Box(MeshKit.At(L(x, 0, z), 35), new Vector3(0.36f, 0.75f, 0.42f), fur * 0.85f);
        k.Box(MeshKit.At(L(0, 0.6f, 0), 35), new Vector3(1.15f, 1.05f, 2.1f), fur);
        k.Box(MeshKit.At(L(0, 1.25f, 0.35f), 35), new Vector3(1.05f, 0.35f, 0.8f), fur * 1.05f);     // shoulder hump
        k.Box(MeshKit.At(L(0, 0.95f, 1.25f), 35), new Vector3(0.75f, 0.68f, 0.62f), fur);
        k.Box(MeshKit.At(L(0, 0.98f, 1.66f), 35), new Vector3(0.36f, 0.32f, 0.34f), new Color(0.42f, 0.30f, 0.2f));
        k.Box(MeshKit.At(L(-0.25f, 1.6f, 1.2f), 35), new Vector3(0.16f, 0.16f, 0.1f), fur * 0.8f);
        k.Box(MeshKit.At(L(0.25f, 1.6f, 1.2f), 35), new Vector3(0.16f, 0.16f, 0.1f), fur * 0.8f);
    }

    /// <summary>A shaman: robe in the tribe's colour, headdress and staff in the role's colour, and the role's mark.</summary>
    private void Shaman(MeshKit k, Piece p)
    {
        var at = G(p.At);
        float yaw = 180;   // faces south, towards the usual camera
        var m = MeshKit.At(at, yaw);
        Vector3 L(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
        var tribe = TribeColours[p.Owner];
        var role = RoleColours[p.Variant];
        var skin = new Color(0.62f, 0.45f, 0.32f);
        k.Frustum(m, 7, 0.5f, 0.24f, 1.35f, tribe);                                   // robe
        k.Frustum(MeshKit.At(L(0, 1.0f, 0), yaw), 7, 0.36f, 0.36f, 0.12f, Hide);         // fur collar
        k.Box(MeshKit.At(L(0, 1.4f, 0), yaw), new Vector3(0.34f, 0.36f, 0.32f), skin);   // head
        for (int i = -2; i <= 2; i++)                                                      // feathered headdress
            k.Frustum(Matrix4x4.TRS(L(i * 0.09f, 1.72f, -0.05f), Quaternion.Euler(-10, yaw, i * 14), Vector3.one), 4, 0.06f, 0f, 0.55f, i == 0 ? Color.white : role);
        var staff = L(0.5f, 0, 0.12f);
        k.Frustum(MeshKit.At(staff), 5, 0.045f, 0.04f, 2.0f, Wood);
        k.Rock(MeshKit.At(staff + Vector3.up * 2.05f), 0.14f, role, new System.Random(p.Variant));
        switch (p.Variant)
        {
            case 0: k.Box(MeshKit.At(L(-0.42f, 0.55f, 0), yaw), new Vector3(0.22f, 0.3f, 0.32f), new Color(0.55f, 0.36f, 0.2f)); break;   // Field Surgeon: healer's satchel
            case 1: for (int i = -1; i <= 1; i++) k.Box(MeshKit.At(L(i * 0.12f, 1.02f, 0.34f), yaw), new Vector3(0.06f, 0.16f, 0.05f), new Color(0.95f, 0.93f, 0.85f)); break; // Geneticist: bone charms
            case 2: k.Box(MeshKit.At(L(-0.15f, 0, 0.18f), yaw), new Vector3(0.18f, 0.08f, 0.32f), role); k.Box(MeshKit.At(L(0.15f, 0, 0.18f), yaw), new Vector3(0.18f, 0.08f, 0.32f), role); break; // Courier: runner's sandals
            case 3: k.Frustum(MeshKit.At(L(-0.5f, 0.45f, 0.05f), yaw), 8, 0.2f, 0.2f, 0.3f, new Color(0.7f, 0.5f, 0.3f)); break;          // Coordinator: drum
            case 4: k.Box(MeshKit.At(L(-0.48f, 0.9f, 0.1f), yaw), new Vector3(0.28f, 0.2f, 0.2f), Stone); k.Frustum(MeshKit.At(L(-0.48f, 0.3f, 0.1f), yaw), 4, 0.03f, 0.03f, 0.62f, Wood); break; // Builder: stone hammer
            case 5: k.Box(MeshKit.At(L(0, 1.32f, 0.18f), yaw), new Vector3(0.42f, 0.42f, 0.06f), role); break;                             // Sentinel: warding mask
            case 6: k.Box(MeshKit.At(staff + Vector3.up * 2.0f), new Vector3(0.5f, 0.08f, 0.08f), new Color(1f, 0.95f, 0.6f));
                    k.Box(MeshKit.At(staff + Vector3.up * 1.82f, 90), new Vector3(0.5f, 0.45f, 0.08f) * 0.6f, new Color(1f, 0.95f, 0.6f)); break; // Navigator: star staff
        }
    }

    /// <summary>An evil spirit: a glowing wisp in its kind's colour, hovering over the district (animated).</summary>
    private GameObject Spirit(Piece p)
    {
        var k = new MeshKit();
        var col = SpiritColours[p.Variant];
        k.Frustum(MeshKit.At(Vector3.zero), 5, 0.42f, 0f, 0.75f, col);
        k.Frustum(Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(180, 0, 0), Vector3.one), 5, 0.42f, 0f, 1.1f, col * 0.8f);
        k.Box(MeshKit.At(new Vector3(-0.15f, 0.12f, 0.36f)), new Vector3(0.1f, 0.12f, 0.05f), Color.black);   // eyes
        k.Box(MeshKit.At(new Vector3(0.15f, 0.12f, 0.36f)), new Vector3(0.1f, 0.12f, 0.05f), Color.black);
        var holder = new GameObject(p.Key);
        holder.transform.position = G(p.At, (float)p.Lift);
        var body = MakeObject(k, "wisp", _glow);
        body.transform.SetParent(holder.transform, false);
        body.transform.localScale = Vector3.one * 1.7f;
        _spirits.Add(holder.transform);
        return holder;
    }

    /// <summary>A hospital: a circle of standing stones.</summary>
    private void StoneCircle(MeshKit k, Piece p)
    {
        for (int i = 0; i < WorldPieces.StoneCount; i++)
        {
            float a = i * Mathf.PI * 2 / WorldPieces.StoneCount;
            var q = p.At + new P2(Mathf.Cos(a) * WorldPieces.StoneRing, Mathf.Sin(a) * WorldPieces.StoneRing);
            k.Box(MeshKit.At(G(q, -0.15f), -a * Mathf.Rad2Deg), new Vector3(0.55f, 1.7f, 0.35f), Stone);
        }
        k.Disc(MeshKit.At(G(p.At, 0.05f)), 9, 0.8f, new Color(0.85f, 0.82f, 0.7f));
    }

    /// <summary>A village counted as a hospital: a small stone shrine with a golden cap.</summary>
    private void Shrine(MeshKit k, Piece p)
    {
        var at = G(p.At);
        k.Box(MeshKit.At(at, 20), new Vector3(1.1f, 1.0f, 1.1f), Stone * 1.1f);
        k.Frustum(MeshKit.At(at + Vector3.up * 1.0f, 65), 4, 0.95f, 0f, 0.8f, Stone * 0.9f);
        k.Rock(MeshKit.At(at + Vector3.up * 1.85f), 0.2f, new Color(1f, 0.82f, 0.3f), new System.Random(p.Index));
    }

    /// <summary>Quarantine: a ring of warding totems around the district.</summary>
    private void Totems(MeshKit k, Piece p)
    {
        var paint = new Color(0.95f, 0.5f, 0.12f);
        for (int i = 0; i < WorldPieces.TotemCount; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2 / WorldPieces.TotemCount;
            var b = G(p.At + new P2(Mathf.Cos(a) * WorldPieces.TotemRing, Mathf.Sin(a) * WorldPieces.TotemRing), -0.2f);
            k.Frustum(MeshKit.At(b), 6, 0.22f, 0.2f, 2.6f, Wood);
            k.Frustum(MeshKit.At(b + Vector3.up * 1.0f), 6, 0.24f, 0.24f, 0.25f, paint);
            k.Frustum(MeshKit.At(b + Vector3.up * 1.7f), 6, 0.24f, 0.24f, 0.25f, paint);
            k.Box(MeshKit.At(b + Vector3.up * 2.55f, -a * Mathf.Rad2Deg + 90), new Vector3(0.5f, 0.5f, 0.4f), paint * 0.9f);   // carved head
        }
    }

    /// <summary>A cure stone at the sacred site: a plinth; the carved stone is raised once its spirit kind is cured,
    /// and capped with gold once eradicated.</summary>
    private void CureStone(MeshKit k, Piece p)
    {
        var at = G(p.At);
        var col = SpiritColours[p.Index];
        k.Box(MeshKit.At(at), new Vector3(1.5f, 0.35f, 1.5f), Stone);
        if (p.Variant == 0) { k.Box(MeshKit.At(at + Vector3.up * 0.35f), new Vector3(0.9f, 0.12f, 0.9f), Color.Lerp(Stone, col, 0.35f)); return; }
        k.Box(MeshKit.At(at + Vector3.up * 0.35f), new Vector3(0.75f, 2.6f, 0.5f), Color.Lerp(Stone, col, 0.55f));
        if (p.Variant == 2) k.Frustum(MeshKit.At(at + Vector3.up * 2.95f), 6, 0.45f, 0.1f, 0.45f, new Color(1f, 0.82f, 0.3f));
    }

    private void BuildSacredSite()
    {
        var k = new MeshKit();
        var site = WorldPieces.SacredSite(_w.L);
        k.Disc(MeshKit.At(G(site, 0.04f)), 14, 6.5f, new Color(0.78f, 0.74f, 0.64f));
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2 / 12;
            k.Rock(MeshKit.At(G(site + new P2(Mathf.Cos(a) * 6.8, Mathf.Sin(a) * 6.8))), 0.35f, Stone, new System.Random(i));
        }
        var go = MakeObject(k, "Sacred site", _w.Lit);
        go.transform.SetParent(Root, true);
    }
}
