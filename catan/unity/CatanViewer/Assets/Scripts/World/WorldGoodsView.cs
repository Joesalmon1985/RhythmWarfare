using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak;
using CatanOutbreak.World;
using UnityEngine;

/// <summary>
/// Goods in the 3D world (W4, docs/world/WORLD_DESIGN.md section 2, "Resources are physical"). WorldGoods (library)
/// keeps the stash ledger from the CATAN event log; this view draws each camp's stash as a pile beside its hut (logs,
/// clay blocks, hides, grain sheaves, flint) and plays the movements: porters in the tribe's colour carry goods to a
/// build site, the elders' fire, a canoe landing or another tribe; new goods drop onto the pile; discarded goods rot.
/// Stashes always show the current ledger; porters and drops are decoration that Finish() removes. Never changes a game.
/// </summary>
public sealed class WorldGoodsView
{
    public readonly Transform Root;
    private readonly WorldBuilder _w;
    private WorldGoods _goods;
    private readonly int _players;
    private readonly Dictionary<int, (GameObject go, string sig)> _piles = new Dictionary<int, (GameObject, string)>();
    private sealed class Playing { public GoodsMove Move; public GameObject Go; public double T, Duration; }
    private readonly List<Playing> _playing = new List<Playing>();
    public int PortersSent, PilesBuilt;
    public double StepLength { get; private set; }
    public bool Animating => _playing.Count > 0;
    public WorldGoods Ledger => _goods;

    public static readonly Color[] GoodsColours =
    {
        new Color(0.70f, 0.30f, 0.18f),   // clay (brick)
        new Color(0.52f, 0.34f, 0.18f),   // logs (lumber)
        new Color(0.90f, 0.84f, 0.70f),   // hides (wool)
        new Color(0.93f, 0.78f, 0.30f),   // grain sheaves (grain)
        new Color(0.42f, 0.44f, 0.50f),   // flint (ore)
    };
    public static readonly string[] GoodsNames = { "clay", "logs", "hides", "grain", "flint" };

    public WorldGoodsView(WorldBuilder w, int players)
    {
        _w = w; _players = players;
        Root = new GameObject("Goods").transform;
        Root.SetParent(w.Root, false);
    }

    /// <summary>Starts a new ledger for this game and reads its whole log (a new game or a Back), without animation.</summary>
    public void Reset(CombinedGame g)
    {
        Finish();
        _goods = new WorldGoods(g.Catan.Board, _players, _w.L);
        _goods.Update(g);
        RedrawPiles();
    }

    /// <summary>Reads the events since the last call; with animate the movements are played.</summary>
    public void Sync(CombinedGame g, bool animate)
    {
        if (_goods == null) { Reset(g); return; }
        Finish();
        var moves = _goods.Update(g);
        RedrawPiles();
        if (!animate) return;
        StepLength = 0;
        foreach (var m in moves)
        {
            var go = MakeMove(m, out double d);
            if (go == null) continue;
            _playing.Add(new Playing { Move = m, Go = go, Duration = d });
            StepLength = System.Math.Max(StepLength, d);
            if (m.Kind == GoodsMoveKind.Carry) PortersSent++;
        }
        Tick(0);
    }

    public void Tick(double dt)
    {
        for (int i = _playing.Count - 1; i >= 0; i--)
        {
            var p = _playing[i];
            p.T += dt;
            double f = p.T / p.Duration;
            if (f >= 1) { Drop(p.Go); _playing.RemoveAt(i); continue; }
            Pose(p, (float)f);
        }
    }

    public void Finish()
    {
        foreach (var p in _playing) Drop(p.Go);
        _playing.Clear();
    }

    /// <summary>Porters and drops still in the scene (empty once finished), and piles that differ from the ledger.</summary>
    public List<string> Errors()
    {
        var e = new List<string>();
        var want = new Dictionary<int, string>();
        foreach (var (p, v, c) in _goods.Stashes()) want[v] = Sig(p, c);
        foreach (var kv in want) if (!_piles.TryGetValue(kv.Key, out var have) || have.sig != kv.Value) e.Add($"stash v{kv.Key} not drawn as {kv.Value}");
        foreach (var v in _piles.Keys) if (!want.ContainsKey(v)) e.Add($"stash v{v} drawn but empty");
        int live = 0;
        foreach (Transform t in Root) if (t.gameObject.activeSelf) live++;
        if (live != _piles.Count + _playing.Count) e.Add($"{live} goods objects for {_piles.Count} piles and {_playing.Count} movements");
        return e;
    }

    /// <summary>A walking porter (for the self-test's photograph).</summary>
    public bool FindPorter(out Transform porter, out P2 from, out P2 to)
    {
        foreach (var p in _playing)
            if (p.Move.Kind == GoodsMoveKind.Carry) { porter = p.Go.transform; from = p.Move.From; to = p.Move.To; return true; }
        porter = null; from = to = default;
        return false;
    }

    // ------------------------------------------------------------------ piles

    private static string Sig(int p, int[] c) => $"P{p + 1} " + string.Join(",", c);

    private void RedrawPiles()
    {
        var want = new Dictionary<int, (int p, int[] c)>();
        foreach (var (p, v, c) in _goods.Stashes()) want[v] = (p, c);
        foreach (var v in _piles.Keys.ToList())
            if (!want.TryGetValue(v, out var x) || Sig(x.p, x.c) != _piles[v].sig) { Drop(_piles[v].go); _piles.Remove(v); }
        foreach (var kv in want)
        {
            if (_piles.ContainsKey(kv.Key)) continue;
            var go = Pile(kv.Key, kv.Value.p, kv.Value.c);
            _piles[kv.Key] = (go, Sig(kv.Value.p, kv.Value.c));
            PilesBuilt++;
        }
    }

    /// <summary>A stash: a hide mat with one short row per kind of good, one item per good (at most 7 shown per row,
    /// a taller stack marks more).</summary>
    private GameObject Pile(int v, int p, int[] c)
    {
        var k = new MeshKit();
        var at = _w.OnGround(_goods.PileAt(v), 0.03f);
        k.Box(MeshKit.At(at), new Vector3(2.4f, 0.04f, 1.9f), WorldPiecesView.TribeColours[p] * 0.55f + new Color(0.3f, 0.25f, 0.2f) * 0.45f);
        for (int r = 0; r < Res.Count; r++)
        {
            int shown = Mathf.Min(c[r], 7);
            for (int i = 0; i < shown; i++)
            {
                var pos = at + new Vector3(-0.95f + i * 0.3f, 0.04f, -0.75f + r * 0.37f);
                Item(k, r, pos, 1f);
                if (c[r] > 7 && i == shown - 1) Item(k, r, pos + Vector3.up * 0.22f, 1f);
            }
        }
        var go = Make(k, $"stash v{v}", at);
        return go;
    }

    /// <summary>One good: a log, a clay block, a folded hide, a grain sheaf or a flint nodule.</summary>
    private static void Item(MeshKit k, int r, Vector3 pos, float s)
    {
        var col = GoodsColours[r];
        switch (r)
        {
            case 0: k.Box(MeshKit.At(pos + Vector3.up * 0.09f * s), new Vector3(0.24f, 0.18f, 0.16f) * s, col); break;
            case 1: k.Box(MeshKit.At(pos + Vector3.up * 0.08f * s, 90), new Vector3(0.3f, 0.15f, 0.15f) * s, col); break;
            case 2: k.Box(MeshKit.At(pos + Vector3.up * 0.05f * s), new Vector3(0.26f, 0.1f, 0.22f) * s, col); break;
            case 3: k.Frustum(MeshKit.At(pos), 5, 0.1f * s, 0.03f * s, 0.34f * s, col); break;
            default: k.Rock(MeshKit.At(pos + Vector3.up * 0.06f * s), 0.12f * s, col, new System.Random(7)); break;
        }
    }

    // ------------------------------------------------------------------ movements

    private GameObject MakeMove(GoodsMove m, out double duration)
    {
        var k = new MeshKit();
        switch (m.Kind)
        {
            case GoodsMoveKind.Carry:
            {
                // A porter: a short figure in the tribe's colour with a bundle of the goods on its back.
                var tribe = WorldPiecesView.TribeColours[m.Player];
                var o = Vector3.zero;
                k.Frustum(MeshKit.At(o), 6, 0.32f, 0.18f, 0.95f, tribe);
                k.Box(MeshKit.At(o + Vector3.up * 1.12f), new Vector3(0.26f, 0.28f, 0.26f), new Color(0.62f, 0.45f, 0.32f));
                k.Box(MeshKit.At(o + new Vector3(0, 0.95f, -0.28f)), new Vector3(0.42f, 0.42f, 0.3f), new Color(0.55f, 0.42f, 0.28f));
                for (int i = 0; i < Mathf.Min(m.Count, 3); i++) Item(k, m.Resource, o + new Vector3(-0.12f + i * 0.12f, 1.17f, -0.28f), 0.9f);
                double dist = P2.Distance(m.From, m.To);
                duration = System.Math.Min(2.5, 0.5 + dist / 35.0);
                return Make(k, $"porter P{m.Player + 1} {GoodsNames[m.Resource]} x{m.Count}", Vector3.zero);
            }
            case GoodsMoveKind.Appear:
            {
                for (int i = 0; i < Mathf.Min(m.Count, 3); i++) Item(k, m.Resource, new Vector3(i * 0.3f - 0.3f, 0, 0), 1.3f);
                duration = 0.6;
                return Make(k, $"gathered {GoodsNames[m.Resource]} x{m.Count}", Vector3.zero);
            }
            default:
            {
                Item(k, m.Resource, Vector3.zero, 1.3f);
                duration = 0.9;
                return Make(k, $"rotting {GoodsNames[m.Resource]}", Vector3.zero);
            }
        }
    }

    private void Pose(Playing p, float f)
    {
        var t = p.Go.transform;
        var m = p.Move;
        switch (m.Kind)
        {
            case GoodsMoveKind.Carry:
            {
                float e = (float)WorldAnimation.Ease(f);
                var at = m.From + (m.To - m.From) * e;
                t.position = _w.OnGround(new P2(_w.WrapX((float)at.X), at.Z)) + Vector3.up * Mathf.Abs(Mathf.Sin(f * 50f)) * 0.08f;
                var d = m.To - m.From;
                if (d.Length > 1e-6) t.rotation = Quaternion.Euler(0, Mathf.Atan2((float)d.X, (float)d.Z) * Mathf.Rad2Deg, 0);
                t.localScale = Vector3.one * (m.ToVertex < 0 && f > 0.85f ? Mathf.Max(0.05f, (1 - f) / 0.15f) : 1f);
                break;
            }
            case GoodsMoveKind.Appear:
                t.position = _w.OnGround(m.From, 0.1f) + Vector3.up * (1 - (float)WorldAnimation.Ease(f)) * 3f;
                break;
            default:
                t.position = _w.OnGround(m.From, 0.1f);
                t.localScale = Vector3.one * Mathf.Max(0.05f, 1 - f);
                break;
        }
    }

    private GameObject Make(MeshKit k, string name, Vector3 origin)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = k.Build(name, origin);
        go.AddComponent<MeshRenderer>().sharedMaterial = _w.Lit;
        go.transform.position = origin;
        go.transform.SetParent(Root, true);
        return go;
    }

    private static void Drop(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        Object.Destroy(go);
    }
}
