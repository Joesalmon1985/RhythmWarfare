using System.Collections.Generic;
using System.Linq;
using Outbreak.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using UnityEngine;

/// <summary>
/// Draws the pieces of a running CATAN + Outbreak game in the 3D world (W2, docs/world/WORLD_DESIGN.md section 2):
/// camps and villages in their tribe's colour, trails marked with coloured stones, the cave bear, shamans, evil
/// spirits, stone circles, shrines, warding totems and the cure stones. Sync() asks WorldPieces for the current
/// pieces and keeps one GameObject per piece, named by its key, standing at its rest pose (its spot on the ground,
/// scale 1). W3: with animation on, Sync also plans clips (WorldAnimation.Plan) from the previous pieces and plays
/// them in Tick(): shamans walk the spirit routes, buildings rise and sink, spirits come down, burst from a neighbour's
/// outbreak or dissolve when banished. Removed pieces live on as ghosts until their clip ends. Finish() (or a new Sync)
/// puts everything at its rest pose and removes the ghosts, so skipping animations gives the same picture.
/// Reads the game; never changes it.
/// </summary>
public sealed class WorldPiecesView
{
    public readonly Transform Root;
    private readonly WorldBuilder _w;
    private readonly Dictionary<string, GameObject> _live = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, Piece> _piece = new Dictionary<string, Piece>();
    private readonly List<Transform> _spirits = new List<Transform>();
    private readonly Material _glow;
    private List<Piece> _last = new List<Piece>();
    public int Built, Destroyed, ClipsPlayed;

    private sealed class Playing { public Clip Clip; public GameObject Go; public bool Ghost; public double T; }
    private readonly List<Playing> _playing = new List<Playing>();
    public bool Animating => _playing.Count > 0;
    /// <summary>Longest clip of the step now playing (seconds at normal speed).</summary>
    public double StepLength { get; private set; }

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

    public WorldPiecesView(WorldBuilder w, bool sacredSite = true)
    {
        _w = w;
        Root = new GameObject("Pieces").transform;
        Root.SetParent(w.Root, false);
        _glow = new Material(w.Glass) { color = new Color(1, 1, 1, 0.82f) };
        _glow.renderQueue = 3100;
        if (sacredSite) BuildSacredSite();
    }

    /// <summary>The keys of the pieces of the current state now in the scene (ghosts of removed pieces excluded).</summary>
    public IEnumerable<string> Keys => _live.Keys;

    /// <summary>Where a piece rests: on the ground at its spot (spirits hover at their height).</summary>
    public Vector3 Rest(Piece p) => G(p.At, (float)p.Lift);

    /// <summary>Each live piece's position and scale, by key (for comparing two views).</summary>
    public Dictionary<string, (Vector3 pos, Vector3 scale)> Poses()
    {
        var d = new Dictionary<string, (Vector3, Vector3)>();
        foreach (var kv in _live) d[kv.Key] = (kv.Value.transform.position, kv.Value.transform.localScale);
        return d;
    }

    /// <summary>Pieces not at their rest pose, and ghosts still in the scene (both empty once animations finished).</summary>
    public List<string> PoseErrors()
    {
        var errors = new List<string>();
        foreach (var kv in _live)
        {
            var t = kv.Value.transform;
            if ((t.position - Rest(_piece[kv.Key])).sqrMagnitude > 1e-6f) errors.Add($"{kv.Key} not at rest");
            if ((t.localScale - Vector3.one).sqrMagnitude > 1e-6f) errors.Add($"{kv.Key} not at full size");
        }
        foreach (var p in _playing) if (p.Ghost) errors.Add($"ghost {p.Go.name} still shown");
        int objects = 0;
        foreach (Transform t in Root) if (t.gameObject.activeSelf && t.name != "Sacred site") objects++;
        if (objects != _live.Count + _playing.Count(x => x.Ghost)) errors.Add($"{objects} objects for {_live.Count} pieces");
        return errors;
    }

    /// <summary>
    /// Brings the scene to the game's current state. With animate, the changes since the last Sync are played as clips
    /// (events: the Outbreak events since then, for outbreak bursts); without, everything jumps to its rest pose.
    /// </summary>
    public void Sync(CombinedGame g, bool animate, IEnumerable<OEvent> events = null)
    {
        Finish();
        var pieces = WorldPieces.From(g, _w.L);
        var clips = animate ? WorldAnimation.Plan(_last, pieces, events ?? new OEvent[0], _w.L) : null;
        var now = new HashSet<string>();
        foreach (var p in pieces) now.Add(p.Key);
        // Removed pieces: ghosts that sink or dissolve when animating, otherwise gone at once. A walking shaman's old
        // object is dropped: the new one walks.
        var gone = new List<string>();
        foreach (var k in _live.Keys) if (!now.Contains(k)) gone.Add(k);
        var ghostClip = new Dictionary<string, Clip>();
        if (clips != null) foreach (var c in clips) if (c.HasFrom && !c.HasTo) ghostClip[c.From.Key] = c;
        foreach (var k in gone)
        {
            var go = _live[k];
            _live.Remove(k); _piece.Remove(k);
            if (ghostClip.TryGetValue(k, out var c)) { _playing.Add(new Playing { Clip = c, Go = go, Ghost = true }); continue; }
            Drop(go);
        }
        // New and moved pieces.
        foreach (var p in pieces)
        {
            if (_live.TryGetValue(p.Key, out var have))
            {
                var old = _piece[p.Key];
                _piece[p.Key] = p;
                if (P2.Distance(old.At, p.At) < 1e-9 && System.Math.Abs(old.Lift - p.Lift) < 1e-9) continue;
                if (p.Kind == PieceKind.Shaman || p.Kind == PieceKind.Spirit) { have.transform.position = Rest(p); continue; }
                Drop(have); _live.Remove(p.Key);     // other kinds never move; rebuild to be safe
            }
            else _piece[p.Key] = p;
            if (_live.ContainsKey(p.Key)) continue;
            var go = Make(p);
            go.name = p.Key;
            go.transform.SetParent(Root, true);
            _live[p.Key] = go;
            Built++;
        }
        if (clips != null)
        {
            StepLength = 0;
            foreach (var c in clips)
            {
                if (c.Kind == ClipKind.Swap || c.Duration <= 0) continue;
                if (c.HasTo && _live.TryGetValue(c.To.Key, out var go)) _playing.Add(new Playing { Clip = c, Go = go });
                StepLength = System.Math.Max(StepLength, c.Duration);
            }
            ClipsPlayed += clips.Count;
            Tick(0);
        }
        _last = pieces;
    }

    private void Drop(GameObject go)
    {
        _spirits.Remove(go.transform);
        go.SetActive(false);
        UnityEngine.Object.Destroy(go);
        Destroyed++;
    }

    /// <summary>A shaman walking now, its route's start and end (for the self-test's photograph).</summary>
    public bool FindWalk(out Transform walker, out P2 from, out P2 to)
    {
        foreach (var p in _playing)
            if (p.Clip.Kind == ClipKind.Walk && !p.Ghost && p.Clip.Path.Length >= 2)
            {
                walker = p.Go.transform; from = p.Clip.Path[0]; to = p.Clip.Path[p.Clip.Path.Length - 1];
                return true;
            }
        walker = null; from = to = default;
        return false;
    }

    /// <summary>How many live pieces are away from their rest pose (mid-animation).</summary>
    public int Moving()
    {
        int n = 0;
        foreach (var p in _playing) if (!p.Ghost && p.Go != null && ((p.Go.transform.position - Rest(_piece[p.Go.name])).sqrMagnitude > 1e-4f || p.Go.transform.localScale != Vector3.one)) n++;
        return n + _playing.Count(x => x.Ghost);
    }

    /// <summary>Advances the clips by dt seconds (normal-speed time); finished clips leave their piece at rest.</summary>
    public void Tick(double dt)
    {
        for (int i = _playing.Count - 1; i >= 0; i--)
        {
            var p = _playing[i];
            p.T += dt;
            double f = p.Clip.Duration <= 0 ? 1 : System.Math.Min(1, p.T / p.Clip.Duration);
            if (f >= 1) { End(p); _playing.RemoveAt(i); continue; }
            Pose(p, f);
        }
    }

    /// <summary>Ends every clip at once: pieces at rest, ghosts removed (the picture without animation).</summary>
    public void Finish()
    {
        foreach (var p in _playing) End(p);
        _playing.Clear();
    }

    private void End(Playing p)
    {
        if (p.Ghost) { Drop(p.Go); return; }
        if (p.Go == null) return;
        var key = p.Go.name;
        if (_piece.TryGetValue(key, out var piece)) p.Go.transform.position = Rest(piece);
        p.Go.transform.localScale = Vector3.one;
    }

    private void Pose(Playing p, double f)
    {
        var t = p.Go.transform;
        var c = p.Clip;
        float e = (float)WorldAnimation.Ease(f);
        switch (c.Kind)
        {
            case ClipKind.Walk:
            case ClipKind.Shift:
            {
                var at = WorldAnimation.Along(c.Path, e);
                float lift = (float)c.To.Lift;
                t.position = G(new P2(_w.WrapX((float)at.X), at.Z), lift) + (c.Kind == ClipKind.Walk ? Vector3.up * Mathf.Abs(Mathf.Sin((float)f * 40f)) * 0.12f : Vector3.zero);
                break;
            }
            case ClipKind.Rise:
                t.position = Rest(c.To);
                t.localScale = new Vector3(1, Mathf.Max(0.02f, e), 1);
                break;
            case ClipKind.Sink:
                t.localScale = new Vector3(1, Mathf.Max(0.02f, 1 - e), 1);
                break;
            case ClipKind.Descend:
                t.position = Rest(c.To) + Vector3.up * (1 - e) * 30f;
                break;
            case ClipKind.Burst:
            {
                var at = WorldAnimation.Along(c.Path, e);
                t.position = G(new P2(_w.WrapX((float)at.X), at.Z), (float)c.To.Lift) + Vector3.up * Mathf.Sin((float)f * Mathf.PI) * 10f;
                break;
            }
            case ClipKind.Dissolve:
                t.position = Rest(c.From) + Vector3.up * e * 4f;
                t.localScale = Vector3.one * Mathf.Max(0.02f, 1 - e);
                break;
        }
    }

    /// <summary>Spirits hover, bob and turn (purely visual; the bob is on the inner body, so rest poses are unchanged).</summary>
    public void Animate(float time)
    {
        foreach (var t in _spirits)
        {
            if (t == null) continue;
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
        return MakeObject(k, p.Key, _w.Lit, Rest(p));
    }

    /// <summary>An object at <paramref name="origin"/> whose mesh (shapes added in world space) is relative to it.</summary>
    private GameObject MakeObject(MeshKit k, string name, Material mat, Vector3 origin)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = k.Build(name, origin);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        go.transform.position = origin;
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
        holder.transform.position = Rest(p);
        var body = MakeObject(k, "wisp", _glow, Vector3.zero);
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
        var go = MakeObject(k, "Sacred site", _w.Lit, G(site));
        go.transform.SetParent(Root, true);
    }
}
