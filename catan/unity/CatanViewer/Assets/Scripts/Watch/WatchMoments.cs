using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak.World;
using UnityEngine;

/// <summary>
/// Plays the temporary moments of the watch view (WorldStory): porters and carts along the trails, caravans between
/// players, ships, demons arriving and overflowing along every trail, shamans walking or carried by a rite, banishing
/// sparks, cures, clashes between capitals, breakthroughs, era dawns, construction dust. Also draws the goods lying in
/// each camp (plain sacks unless revealed). Nothing here is game state.
/// </summary>
public sealed class WatchMoments
{
    private sealed class Clip
    {
        public Moment M;
        public float Start, Length;
        public readonly List<GameObject> Props = new List<GameObject>();
        public string Held;          // object key moved by this clip (a walking shaman)
        public Vector3 HeldEnd;
    }

    private readonly WatchTerrain _t;
    private readonly WatchObjects _objects;
    public readonly Transform Root;
    private readonly List<Clip> _clips = new List<Clip>();
    private readonly Mesh _sack, _cart, _cube, _person, _pillar, _spark, _ship, _banner;
    private readonly Material _glow;
    private readonly List<GameObject> _stash = new List<GameObject>();
    public bool Reveal;
    public int Active => _clips.Count;

    public WatchMoments(WatchTerrain t, WatchObjects objects, Transform parent)
    {
        _t = t; _objects = objects;
        Root = new GameObject("Moments").transform;
        Root.SetParent(parent, false);
        var k = new MeshKit(); k.Box(Matrix4x4.identity, new Vector3(0.7f, 0.6f, 0.5f), Color.white); _sack = k.Build("sack");
        k = new MeshKit(); k.Box(Matrix4x4.Translate(new Vector3(0, 0.5f, 0)), new Vector3(1.4f, 0.8f, 2.2f), new Color(0.55f, 0.38f, 0.22f));
        k.Frustum(Matrix4x4.TRS(new Vector3(0.75f, 0.45f, 0.6f), Quaternion.Euler(0, 0, 90), Vector3.one), 8, 0.45f, 0.45f, 0.1f, new Color(0.3f, 0.2f, 0.1f));
        k.Frustum(Matrix4x4.TRS(new Vector3(-0.85f, 0.45f, 0.6f), Quaternion.Euler(0, 0, 90), Vector3.one), 8, 0.45f, 0.45f, 0.1f, new Color(0.3f, 0.2f, 0.1f)); _cart = k.Build("cart");
        k = new MeshKit(); k.Box(Matrix4x4.identity, new Vector3(1f, 1f, 1f), Color.white); _cube = k.Build("cube");
        k = new MeshKit(); k.Frustum(Matrix4x4.identity, 6, 0.35f, 0.2f, 1.2f, Color.white); k.Frustum(Matrix4x4.Translate(new Vector3(0, 1.2f, 0)), 6, 0.2f, 0.2f, 0.3f, new Color(0.85f, 0.7f, 0.55f)); _person = k.Build("person");
        k = new MeshKit(); k.Frustum(Matrix4x4.identity, 12, 2.5f, 1.5f, 40f, Color.white, cap: false); _pillar = k.Build("pillar");
        k = new MeshKit(); k.Box(Matrix4x4.identity, new Vector3(0.3f, 0.3f, 0.3f), Color.white); _spark = k.Build("spark");
        k = new MeshKit(); k.Box(Matrix4x4.identity, new Vector3(2f, 0.8f, 5f), new Color(0.45f, 0.30f, 0.18f)); k.Frustum(Matrix4x4.Translate(new Vector3(0, 0.8f, 0)), 4, 0.1f, 0.1f, 4f, new Color(0.4f, 0.3f, 0.2f));
        k.Box(Matrix4x4.Translate(new Vector3(0, 2f, 0.1f)), new Vector3(2.6f, 2.2f, 0.05f), Color.white); _ship = k.Build("ship");
        k = new MeshKit(); k.Frustum(Matrix4x4.identity, 4, 0.08f, 0.08f, 3.2f, new Color(0.4f, 0.3f, 0.2f)); k.Box(Matrix4x4.Translate(new Vector3(0.5f, 2.4f, 0)), new Vector3(1f, 0.7f, 0.05f), Color.white); _banner = k.Build("banner");
        _glow = new Material(t.Glass) { color = new Color(1, 1, 1, 0.55f) };
    }

    /// <summary>Starts the moments of one step, each lasting about <paramref name="pace"/> seconds.</summary>
    public void Play(IEnumerable<Moment> moments, float now, float pace)
    {
        int porters = 0;
        foreach (var m in moments)
        {
            if ((m.Kind == MomentKind.Porter || m.Kind == MomentKind.Harvest) && ++porters > 24) continue;   // a busy step: enough carriers
            var c = new Clip { M = m, Start = now, Length = Mathf.Clamp(pace, 0.4f, 4f) * LengthFactor(m.Kind) };
            Begin(c);
            _clips.Add(c);
        }
    }

    private static float LengthFactor(MomentKind k)
    {
        switch (k)
        {
            case MomentKind.Reset: case MomentKind.EraDawn: case MomentKind.Cleansing: return 2.2f;
            case MomentKind.OutbreakBurst: case MomentKind.InvasionWave: case MomentKind.MilitaryClash: case MomentKind.CureRitual: return 1.6f;
            case MomentKind.Harvest: case MomentKind.Spoil: return 0.7f;
            default: return 1f;
        }
    }

    /// <summary>Ends every clip at once (a jump, a rewind): held objects go to their places.</summary>
    public void Finish()
    {
        foreach (var c in _clips) End(c);
        _clips.Clear();
    }

    public void Update(float now)
    {
        for (int i = _clips.Count - 1; i >= 0; i--)
        {
            var c = _clips[i];
            float u = Mathf.Clamp01((now - c.Start) / Mathf.Max(0.05f, c.Length));
            Animate(c, u, now);
            if (u >= 1) { End(c); _clips.RemoveAt(i); }
        }
    }

    // ------------------------------------------------------------------ clips

    private GameObject Prop(Clip c, Mesh mesh, Color col, bool glow = false, float scale = 1)
    {
        var go = new GameObject(c.M.Kind.ToString());
        go.transform.SetParent(Root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = glow ? new Material(_glow) { color = new Color(col.r, col.g, col.b, 0.55f) } : new Material(_t.Lit) { color = col };
        go.transform.localScale = Vector3.one * scale;
        c.Props.Add(go);
        return go;
    }

    private Color Goods(Moment m)
    {
        if (m.Resource < 0 || m.Resource >= 5 || !WorldHud.GoodsKindVisible(m, Reveal)) return new Color(0.85f, 0.78f, 0.62f);   // a plain sack
        return WatchTerrain.ResourceColour[m.Resource];
    }

    private static Color Owner(int p) => p >= 0 ? WatchTerrain.PlayerColour[p % 6] : Color.white;

    private void Begin(Clip c)
    {
        var m = c.M;
        switch (m.Kind)
        {
            case MomentKind.Porter: Prop(c, _person, Owner(m.Player)); Prop(c, _sack, Goods(m)); break;
            case MomentKind.IndustryCart: Prop(c, _cart, Owner(m.Player)); Prop(c, _sack, Goods(m)); break;
            case MomentKind.Caravan: Prop(c, _cart, Owner(m.Player)); Prop(c, _sack, Goods(m)); Prop(c, _person, Owner(m.Player)); break;
            case MomentKind.Ship: Prop(c, _person, Owner(m.Player)); Prop(c, _ship, Owner(m.Player)); break;
            case MomentKind.Harvest: case MomentKind.Spoil: Prop(c, _sack, Goods(m)); break;
            case MomentKind.Invasion: case MomentKind.InvasionWave:
                for (int i = 0; i < Math.Max(1, m.Count) * (m.Kind == MomentKind.InvasionWave ? 3 : 1); i++) Prop(c, _cube, WatchTerrain.StrainColour[Mathf.Clamp(m.Variant, 0, 3)]);
                break;
            case MomentKind.OutbreakBurst:
                if (m.Lines != null) foreach (var _ in m.Lines) Prop(c, _cube, WatchTerrain.StrainColour[Mathf.Clamp(m.Variant, 0, 3)]);
                Prop(c, _pillar, WatchTerrain.StrainColour[Mathf.Clamp(m.Variant, 0, 3)], glow: true, scale: 1.4f);
                break;
            case MomentKind.ShamanWalk:
            {
                c.Held = "shaman p" + m.Player;
                _objects.Hold(c.Held, true);
                break;
            }
            case MomentKind.Teleport:
                Prop(c, _pillar, Owner(m.Player), glow: true); Prop(c, _pillar, Owner(m.Player), glow: true);
                c.Held = "shaman p" + m.Player; _objects.Hold(c.Held, true);
                break;
            case MomentKind.Banish: case MomentKind.Breakthrough: case MomentKind.CureRitual: case MomentKind.WardGlow: case MomentKind.EventRite:
                for (int i = 0; i < 12; i++) Prop(c, _spark, m.Kind == MomentKind.Banish ? Color.white : m.Kind == MomentKind.CureRitual ? WatchTerrain.StrainColour[Mathf.Clamp(m.Variant, 0, 3)] : new Color(1f, 0.9f, 0.5f), glow: true);
                if (m.Kind == MomentKind.CureRitual || m.Kind == MomentKind.Breakthrough) Prop(c, _pillar, new Color(1f, 0.95f, 0.7f), glow: true);
                break;
            case MomentKind.MilitaryClash: Prop(c, _banner, Owner(m.Player)); Prop(c, _banner, Owner(m.ToPlayer)); break;
            case MomentKind.Construct: for (int i = 0; i < 8; i++) Prop(c, _spark, new Color(0.8f, 0.7f, 0.55f), glow: true); break;
            case MomentKind.Robber: Prop(c, _person, new Color(0.15f, 0.12f, 0.12f), scale: 1.3f); break;
            case MomentKind.ScrollGiven: Prop(c, _spark, new Color(0.95f, 0.9f, 0.7f)); break;
            // Reset, EraDawn, Cleansing: the viewer lights the whole sky (see WatchViewer)
        }
    }

    private Vector3 Along(List<P2> line, float u, float lift)
    {
        if (line == null || line.Count == 0) return Vector3.zero;
        if (line.Count == 1) return _t.Ground(line[0], lift);
        double total = 0;
        for (int i = 0; i + 1 < line.Count; i++) total += P2.Distance(line[i], line[i + 1]);
        double want = total * u, run = 0;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            double seg = P2.Distance(line[i], line[i + 1]);
            if (run + seg >= want || i + 2 == line.Count)
            {
                double f = seg > 1e-9 ? (want - run) / seg : 0;
                var p = line[i] + (line[i + 1] - line[i]) * Math.Max(0, Math.Min(1, f));
                return _t.Ground(p, lift);
            }
            run += seg;
        }
        return _t.Ground(line[line.Count - 1], lift);
    }

    private void Animate(Clip c, float u, float now)
    {
        var m = c.M;
        float e = u * u * (3 - 2 * u);
        switch (m.Kind)
        {
            case MomentKind.Porter: case MomentKind.IndustryCart: case MomentKind.Caravan: case MomentKind.Ship:
            {
                var at = Along(m.Line, e, 0);
                var ahead = Along(m.Line, Mathf.Min(1, e + 0.02f), 0);
                var dir = ahead - at; dir.y = 0;
                var rot = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir) : Quaternion.identity;
                for (int i = 0; i < c.Props.Count; i++)
                {
                    c.Props[i].transform.position = at + rot * new Vector3(0, i == 1 ? 1.25f : 0, -i * 1.2f);
                    c.Props[i].transform.rotation = rot;
                }
                break;
            }
            case MomentKind.Harvest: case MomentKind.Spoil:
            {
                var at = _t.Ground(m.At, m.Kind == MomentKind.Harvest ? 3f * (1 - e) : 0);
                c.Props[0].transform.position = at;
                c.Props[0].transform.localScale = Vector3.one * (m.Kind == MomentKind.Spoil ? 1 - e : 1);
                break;
            }
            case MomentKind.Invasion: case MomentKind.InvasionWave:
                for (int i = 0; i < c.Props.Count; i++)
                {
                    float a = i * 2.4f;
                    var ground = _t.Ground(m.At + new P2(Math.Cos(a) * 9, Math.Sin(a) * 9), 0.5f);
                    c.Props[i].transform.position = ground + Vector3.up * 40f * (1 - e);
                    c.Props[i].transform.rotation = Quaternion.Euler(now * 200 + i * 40, now * 150, 0);
                }
                break;
            case MomentKind.OutbreakBurst:
                if (m.Lines != null)
                    for (int i = 0; i < m.Lines.Count && i < c.Props.Count; i++)
                        c.Props[i].transform.position = Along(m.Lines[i], e, 0.6f + Mathf.Sin(u * Mathf.PI * 6) * 0.4f);
                c.Props[c.Props.Count - 1].transform.position = _t.Ground(m.At);
                c.Props[c.Props.Count - 1].transform.localScale = new Vector3(1.4f, 1.4f * (1 - u), 1.4f);
                break;
            case MomentKind.ShamanWalk:
            {
                var tr = _objects.Get(c.Held);
                if (tr != null)
                {
                    var at = Along(m.Line, e, 0); var ahead = Along(m.Line, Mathf.Min(1, e + 0.02f), 0);
                    tr.position = at;
                    var dir = ahead - at; dir.y = 0;
                    if (dir.sqrMagnitude > 1e-6f) tr.rotation = Quaternion.LookRotation(dir);
                }
                break;
            }
            case MomentKind.Teleport:
            {
                var a = _t.Ground(m.Line[0]); var b = _t.Ground(m.Line[m.Line.Count - 1]);
                c.Props[0].transform.position = a; c.Props[1].transform.position = b;
                float pulse = Mathf.Sin(u * Mathf.PI);
                c.Props[0].transform.localScale = new Vector3(1, pulse * (u < 0.5f ? 1 : 0.3f), 1);
                c.Props[1].transform.localScale = new Vector3(1, pulse * (u >= 0.5f ? 1 : 0.3f), 1);
                var tr = _objects.Get(c.Held);
                if (tr != null) tr.position = (u < 0.5f ? a : b) + Vector3.up * (u < 0.5f ? 30f * Mathf.Pow(u * 2, 3) : 30f * Mathf.Pow(2 - u * 2, 3));
                break;
            }
            case MomentKind.Banish: case MomentKind.Breakthrough: case MomentKind.CureRitual: case MomentKind.WardGlow: case MomentKind.EventRite: case MomentKind.Construct:
            {
                var centre = _t.Ground(m.At, 0.5f);
                int sparks = c.Props.Count - ((m.Kind == MomentKind.CureRitual || m.Kind == MomentKind.Breakthrough) ? 1 : 0);
                for (int i = 0; i < sparks; i++)
                {
                    float a = i * Mathf.PI * 2 / Mathf.Max(1, sparks) + now;
                    float r = 2f + 6f * e;
                    c.Props[i].transform.position = centre + new Vector3(Mathf.Cos(a) * r, 1f + 10f * e, Mathf.Sin(a) * r);
                }
                if (sparks < c.Props.Count) { c.Props[sparks].transform.position = _t.Ground(m.At); c.Props[sparks].transform.localScale = new Vector3(1, Mathf.Sin(u * Mathf.PI), 1); }
                break;
            }
            case MomentKind.MilitaryClash:
            {
                var a = Along(m.Line, 0.5f * e, 0); var b = Along(m.Line, 1 - 0.5f * e, 0);
                c.Props[0].transform.position = a; c.Props[1].transform.position = b;
                break;
            }
            case MomentKind.Robber:
                c.Props[0].transform.position = _t.Ground(m.At, 3f * Mathf.Sin(u * Mathf.PI));
                break;
            case MomentKind.ScrollGiven:
                c.Props[0].transform.position = _t.Ground(m.At, 2f + Mathf.Sin(u * Mathf.PI) * 2f);
                break;
        }
    }

    private void End(Clip c)
    {
        foreach (var p in c.Props) { UnityEngine.Object.Destroy(p.GetComponent<MeshRenderer>().sharedMaterial); UnityEngine.Object.Destroy(p); }
        c.Props.Clear();
        if (c.Held != null)
        {
            _objects.Hold(c.Held, false);
            var o = _objects.Shown.FirstOrDefault(x => x.Key == c.Held);
            var tr = _objects.Get(c.Held);
            if (tr != null && o.Key != null) tr.position = _t.Ground(o.At);
        }
    }

    // ------------------------------------------------------------------ goods in the camps

    /// <summary>Draws the goods lying at each camp: one crate per good, coloured by kind only when revealed.</summary>
    public void SyncStashes(WorldGoods goods)
    {
        foreach (var s in _stash) UnityEngine.Object.Destroy(s);
        _stash.Clear();
        if (goods == null) return;
        foreach (var (player, vertex, counts) in goods.Stashes())
        {
            int n = counts.Sum();
            if (n == 0) continue;
            var k = new MeshKit();
            int i = 0;
            for (int r = 0; r < counts.Length; r++)
                for (int j = 0; j < counts[r]; j++, i++)
                {
                    var col = WorldHud.StashKindsVisible(Reveal) && r < 5 ? WatchTerrain.ResourceColour[r] : new Color(0.85f, 0.78f, 0.62f);
                    k.Box(Matrix4x4.Translate(new Vector3((i % 4) * 0.75f, (i / 8) * 0.6f, ((i / 4) % 2) * 0.75f)), new Vector3(0.65f, 0.55f, 0.65f), col);
                }
            var go = new GameObject("stash v" + vertex);
            go.transform.SetParent(Root, false);
            go.AddComponent<MeshFilter>().sharedMesh = k.Build("stash");
            go.AddComponent<MeshRenderer>().sharedMaterial = _t.Lit;
            go.transform.position = _t.Ground(goods.PileAt(vertex));
            _stash.Add(go);
        }
    }
}
