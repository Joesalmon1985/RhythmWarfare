using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using CatanOutbreak.World;
using Trio;
using UnityEngine;

/// <summary>
/// The objects of the watch view: one GameObject per <see cref="WorldObject"/> key (TrioPieces), its mesh built in code
/// from the object's kind, owner, variant and state, rebuilt only when those change. Moments may hold an object (a
/// walking shaman) so a sync does not snap it; everything else jumps to the state at once. Holds no game state.
/// </summary>
public sealed class WatchObjects
{
    private readonly WatchTerrain _t;
    public readonly Transform Root;
    private readonly Dictionary<string, (WorldObject o, GameObject go)> _live = new Dictionary<string, (WorldObject, GameObject)>();
    private readonly HashSet<string> _held = new HashSet<string>();
    private readonly List<GameObject> _robber = new List<GameObject>();
    private int _robberHex = -2;
    public bool Reveal;     // stash goods show their kinds only when revealed (WorldHud.StashKindsVisible)

    public WatchObjects(WatchTerrain t, Transform parent)
    {
        _t = t;
        Root = new GameObject("Objects").transform;
        Root.SetParent(parent, false);
    }

    public int Count => _live.Count;
    public IEnumerable<WorldObject> Shown => _live.Values.Select(v => v.o);
    public Transform Get(string key) => _live.TryGetValue(key, out var v) ? v.go.transform : null;
    public void Hold(string key, bool on) { if (on) _held.Add(key); else _held.Remove(key); }

    /// <summary>Brings the objects to the given list (the state now).</summary>
    public void Sync(IReadOnlyList<WorldObject> objs, TrioGame g)
    {
        var seen = new HashSet<string>();
        foreach (var o in objs)
        {
            seen.Add(o.Key);
            if (_live.TryGetValue(o.Key, out var cur))
            {
                bool same = cur.o.Kind == o.Kind && cur.o.Owner == o.Owner && cur.o.Variant == o.Variant && cur.o.State == o.State && cur.o.Extra == o.Extra;
                if (!same)
                {
                    UnityEngine.Object.Destroy(cur.go);
                    _live[o.Key] = (o, Make(o));
                }
                else
                {
                    _live[o.Key] = (o, cur.go);
                    if (!_held.Contains(o.Key)) Place(cur.go.transform, o);
                }
            }
            else _live[o.Key] = (o, Make(o));
        }
        foreach (var key in _live.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            UnityEngine.Object.Destroy(_live[key].go);
            _live.Remove(key);
            _held.Remove(key);
        }
        SyncRobber(g);
    }

    public void Clear()
    {
        foreach (var v in _live.Values) UnityEngine.Object.Destroy(v.go);
        _live.Clear(); _held.Clear();
        foreach (var r in _robber) UnityEngine.Object.Destroy(r);
        _robber.Clear(); _robberHex = -2;
    }

    private void Place(Transform tr, WorldObject o)
    {
        if (o.Kind == ObjectKind.Road) { tr.position = Vector3.zero; return; }     // a road's mesh is in world coordinates
        tr.position = Lift(o);
        tr.rotation = Quaternion.Euler(0, 90 - (float)(o.Yaw * Mathf.Rad2Deg), 0);
    }

    private Vector3 Lift(WorldObject o) => _t.Ground(o.At, o.Kind == ObjectKind.Corruption || o.Kind == ObjectKind.Ward ? 0.05f : 0);

    // ------------------------------------------------------------------ art

    private GameObject Make(WorldObject o)
    {
        var k = new MeshKit();
        var pc = o.Owner >= 0 ? WatchTerrain.PlayerColour[o.Owner % 6] : Color.gray;
        var stone = new Color(0.78f, 0.74f, 0.66f);
        var wood = new Color(0.50f, 0.34f, 0.20f);
        Material mat = _t.Lit;
        var I = Matrix4x4.identity;
        switch (o.Kind)
        {
            case ObjectKind.Hall:
                k.Box(I, new Vector3(5, 2.6f, 4), stone);
                Roof(k, Matrix4x4.Translate(new Vector3(0, 2.6f, 0)), 5.4f, 4.4f, 2.2f, pc);
                break;
            case ObjectKind.CityHall:
                k.Box(I, new Vector3(7, 3.4f, 5.5f), stone);
                k.Box(Matrix4x4.Translate(new Vector3(0, 3.4f, 0)), new Vector3(5, 2.6f, 4), stone * 0.95f);
                Roof(k, Matrix4x4.Translate(new Vector3(0, 6f, 0)), 5.4f, 4.4f, 2.4f, pc);
                k.Frustum(Matrix4x4.Translate(new Vector3(2.6f, 0, 2.0f)), 6, 1.0f, 0.9f, 8f, stone);
                k.Frustum(Matrix4x4.Translate(new Vector3(2.6f, 8f, 2.0f)), 6, 1.2f, 0, 2.2f, pc);
                break;
            case ObjectKind.Production:
            {
                var c = o.Variant >= 0 && o.Variant < 5 ? WatchTerrain.ResourceColour[o.Variant] : Color.gray;
                if (o.State != 0) c = Color.Lerp(c, new Color(0.35f, 0.35f, 0.35f), 0.7f);     // idle: production stopped
                k.Box(I, new Vector3(2.0f, 1.4f, 1.6f), Color.Lerp(stone, c, 0.25f));
                Roof(k, Matrix4x4.Translate(new Vector3(0, 1.4f, 0)), 2.2f, 1.8f, 0.9f, c);
                k.Box(Matrix4x4.Translate(new Vector3(0, 0, 1.1f)), new Vector3(0.6f, 0.9f, 0.2f), pc);   // the owner's door
                break;
            }
            case ObjectKind.Road:
                return RoadObject(o, pc);
            case ObjectKind.Shaman:
            {
                var robe = pc;
                k.Frustum(I, 8, 0.55f, 0.25f, 1.5f, robe);
                k.Frustum(Matrix4x4.Translate(new Vector3(0, 1.5f, 0)), 6, 0.28f, 0.28f, 0.35f, new Color(0.85f, 0.70f, 0.55f));
                RoleHat(k, o.Variant, Matrix4x4.Translate(new Vector3(0, 1.85f, 0)));
                k.Frustum(Matrix4x4.Translate(new Vector3(0.45f, 0, 0)), 4, 0.05f, 0.05f, 2.1f, wood);   // staff
                break;
            }
            case ObjectKind.Demon:
            {
                // every demon is a cube, in its strain's colour, with two glowing eyes
                var c = WatchTerrain.StrainColour[Mathf.Clamp(o.Variant, 0, 3)];
                k.Box(Matrix4x4.Translate(new Vector3(0, 0.15f, 0)), new Vector3(1.1f, 1.1f, 1.1f), c);
                k.Box(Matrix4x4.Translate(new Vector3(0.22f, 0.85f, 0.56f)), new Vector3(0.18f, 0.18f, 0.04f), new Color(1f, 0.95f, 0.5f));
                k.Box(Matrix4x4.Translate(new Vector3(-0.22f, 0.85f, 0.56f)), new Vector3(0.18f, 0.18f, 0.04f), new Color(1f, 0.95f, 0.5f));
                break;
            }
            case ObjectKind.Sanctuary:
                k.Frustum(I, 10, 3.2f, 3.2f, 0.5f, stone);
                for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; k.Frustum(Matrix4x4.Translate(new Vector3(Mathf.Cos(a) * 2.6f, 0.5f, Mathf.Sin(a) * 2.6f)), 6, 0.3f, 0.3f, 3f, Color.white); }
                k.Frustum(Matrix4x4.Translate(new Vector3(0, 3.5f, 0)), 10, 3.2f, 0.4f, 1.6f, new Color(0.35f, 0.75f, 0.55f));
                break;
            case ObjectKind.CitySanctuary:
                k.Frustum(I, 8, 1.4f, 1.4f, 2.4f, Color.white);
                k.Frustum(Matrix4x4.Translate(new Vector3(0, 2.4f, 0)), 8, 1.6f, 0.2f, 1.2f, new Color(0.35f, 0.75f, 0.55f));
                break;
            case ObjectKind.Corruption:
            {
                var c = WatchTerrain.StrainColour[Mathf.Clamp(o.Variant, 0, 3)] * 0.6f;
                float r = 6f + 3.5f * Mathf.Min(4, o.State);
                k.Disc(I, 20, r, new Color(c.r, c.g, c.b, 1f));
                mat = new Material(_t.Glass) { color = new Color(1, 1, 1, 0.18f + 0.1f * o.State) };
                break;
            }
            case ObjectKind.Ward:
                k.Frustum(I, 16, 17f, 10f, 9f, new Color(0.6f, 0.9f, 1f), cap: false);
                mat = new Material(_t.Glass) { color = new Color(1, 1, 1, 0.12f) };
                break;
            case ObjectKind.Palace: Palace(k, o.Variant, pc, stone); break;
            case ObjectKind.Monument: Monument(k, o.State, o.Extra, pc, stone); break;
            case ObjectKind.CradleBuilding: CradleBuilding(k, o.Variant, o.State, pc, stone); break;
            case ObjectKind.LeaderStatue:
                k.Box(I, new Vector3(1.6f, 1.2f, 1.6f), stone);
                k.Frustum(Matrix4x4.Translate(new Vector3(0, 1.2f, 0)), 6, 0.5f, 0.35f, 2.2f, new Color(0.80f, 0.68f, 0.30f));
                k.Frustum(Matrix4x4.Translate(new Vector3(0, 3.4f, 0)), 6, 0.35f, 0.3f, 0.5f, new Color(0.80f, 0.68f, 0.30f));
                break;
            case ObjectKind.Garrison:
            {
                int tents = Mathf.Clamp(o.State, 0, 12);
                k.Frustum(I, 4, 0.08f, 0.08f, 5f, wood);
                k.Box(Matrix4x4.Translate(new Vector3(0.6f, 4.0f, 0)), new Vector3(1.2f, 0.8f, 0.05f), pc);
                for (int i = 0; i < tents; i++) { float a = i * 2.4f; float r = 1.8f + 0.25f * i; k.Frustum(Matrix4x4.Translate(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)), 4, 0.9f, 0, 1.3f, Color.Lerp(pc, Color.white, 0.4f)); }
                for (int i = 0; i < Mathf.Min(6, o.Variant); i++) k.Box(Matrix4x4.Translate(new Vector3(-2.4f, 0, -1.5f + i * 0.6f)), new Vector3(0.3f, 1.0f, 0.3f), new Color(0.85f, 0.7f, 0.2f));   // trophies
                break;
            }
            case ObjectKind.Treasury:
            {
                k.Box(I, new Vector3(3, 1.6f, 2.4f), stone);
                int piles = Mathf.Clamp(o.State / 3, 0, 10);
                for (int i = 0; i < piles; i++) k.Frustum(Matrix4x4.Translate(new Vector3(-1.2f + (i % 5) * 0.6f, 1.6f, -0.4f + (i / 5) * 0.8f)), 6, 0.25f, 0.18f, 0.35f, new Color(0.95f, 0.8f, 0.2f));
                break;
            }
            case ObjectKind.Ruin:
            {
                var grey = new Color(0.45f, 0.43f, 0.40f);
                float s = o.State == 1 ? 1.4f : 1f;
                k.Box(Matrix4x4.Translate(new Vector3(-1.8f * s, 0, 0)), new Vector3(0.6f, 1.6f * s, 3.6f * s), grey);
                k.Box(Matrix4x4.Translate(new Vector3(0, 0, -1.6f * s)), new Vector3(3.2f * s, 0.9f, 0.6f), grey);
                k.Box(Matrix4x4.TRS(new Vector3(0.9f, 0.1f, 0.6f), Quaternion.Euler(0, 30, 70), Vector3.one), new Vector3(0.5f, 2.4f, 0.5f), Color.Lerp(grey, pc, 0.2f));
                break;
            }
        }
        var go = new GameObject(o.Key);
        go.transform.SetParent(Root, false);
        go.AddComponent<MeshFilter>().sharedMesh = k.Build(o.Key);
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        Place(go.transform, o);
        return go;
    }

    private static void Roof(MeshKit k, Matrix4x4 m, float w, float d, float h, Color col)
    {
        Vector3 P(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(x, y, z));
        var a = P(-w / 2, 0, -d / 2); var b = P(w / 2, 0, -d / 2); var c = P(w / 2, 0, d / 2); var e = P(-w / 2, 0, d / 2);
        var r0 = P(-w / 2, h, 0); var r1 = P(w / 2, h, 0);
        var mid = P(0, h * 0.3f, 0);
        k.QuadOut(a, b, r1, r0, mid, col); k.QuadOut(e, r0, r1, c, mid, col * 0.9f);
        k.TriangleOut(a, r0, e, mid, col * 0.8f); k.TriangleOut(b, c, r1, mid, col * 0.8f);
    }

    /// <summary>Each role wears its own regalia (Field Surgeon, Geneticist, Courier, Coordinator, Builder, Sentinel, Navigator).</summary>
    private static void RoleHat(MeshKit k, int role, Matrix4x4 m)
    {
        switch (role)
        {
            case 0: k.Frustum(m, 6, 0.32f, 0.32f, 0.25f, Color.white); k.Box(m * Matrix4x4.Translate(new Vector3(0, 0.25f, 0.3f)), new Vector3(0.3f, 0.1f, 0.05f), Color.red); break;
            case 1: k.Frustum(m, 6, 0.3f, 0.1f, 0.9f, new Color(0.5f, 0.2f, 0.7f)); break;
            case 2: k.Frustum(m, 8, 0.6f, 0.3f, 0.15f, new Color(0.6f, 0.45f, 0.2f)); break;
            case 3: k.Frustum(m, 5, 0.32f, 0.38f, 0.4f, new Color(0.9f, 0.75f, 0.2f)); break;
            case 4: k.Box(m, new Vector3(0.6f, 0.3f, 0.6f), new Color(0.95f, 0.75f, 0.1f)); break;
            case 5: k.Frustum(m, 6, 0.35f, 0.3f, 0.35f, new Color(0.55f, 0.55f, 0.6f)); k.Frustum(m * Matrix4x4.Translate(new Vector3(0, 0.35f, 0)), 4, 0.06f, 0, 0.5f, Color.red); break;
            default: k.Frustum(m, 3, 0.45f, 0.1f, 0.5f, new Color(0.15f, 0.25f, 0.55f)); break;
        }
    }

    /// <summary>The palace in its era's architecture: 1 timber and stone hall, 2 colonnade, 3 domes, 4 golden domes.</summary>
    private static void Palace(MeshKit k, int era, Color pc, Color stone)
    {
        var I = Matrix4x4.identity;
        k.Box(I, new Vector3(12, 1.2f, 10), stone * 0.9f);                     // platform
        var up = Matrix4x4.Translate(new Vector3(0, 1.2f, 0));
        if (era <= 1)
        {
            k.Box(up, new Vector3(9, 4, 7), new Color(0.62f, 0.50f, 0.36f));
            Roof(k, up * Matrix4x4.Translate(new Vector3(0, 4, 0)), 9.6f, 7.6f, 3.2f, pc);
            return;
        }
        k.Box(up, new Vector3(9, 5, 7), stone);
        for (int i = 0; i < 6; i++) k.Frustum(up * Matrix4x4.Translate(new Vector3(-4.2f + i * 1.68f, 0, 4.0f)), 8, 0.35f, 0.3f, 5f, Color.white);
        if (era == 2) { Roof(k, up * Matrix4x4.Translate(new Vector3(0, 5, 0)), 10f, 9f, 2.4f, pc); return; }
        var dome = era >= 4 ? new Color(0.95f, 0.78f, 0.25f) : pc;
        k.Frustum(up * Matrix4x4.Translate(new Vector3(0, 5, 0)), 12, 3.6f, 3.0f, 1.2f, stone);
        k.Frustum(up * Matrix4x4.Translate(new Vector3(0, 6.2f, 0)), 12, 3.0f, 0.4f, 3.4f, dome);
        foreach (var x in new[] { -4.2f, 4.2f })
        {
            k.Frustum(up * Matrix4x4.Translate(new Vector3(x, 0, -3)), 8, 0.9f, 0.8f, 8f, stone);
            k.Frustum(up * Matrix4x4.Translate(new Vector3(x, 8, -3)), 8, 1.0f, 0, 2f, dome);
        }
    }

    /// <summary>A stepped monument: built stages in stone and the owner's colour, stages still to build as scaffolding.</summary>
    private static void Monument(MeshKit k, int built, int stages, Color pc, Color stone)
    {
        stages = Mathf.Max(1, stages);
        for (int s = 0; s < stages; s++)
        {
            float w = 11f - s * (8f / stages), h = 3.2f;
            var m = Matrix4x4.Translate(new Vector3(0, s * h, 0));
            if (s < built) { k.Box(m, new Vector3(w, h, w), Color.Lerp(stone, pc, 0.15f * s)); k.Box(m * Matrix4x4.Translate(new Vector3(0, h - 0.3f, 0)), new Vector3(w + 0.3f, 0.3f, w + 0.3f), pc); }
            else
            {
                var wood = new Color(0.55f, 0.40f, 0.24f);
                foreach (var cx in new[] { -w / 2, w / 2 }) foreach (var cz in new[] { -w / 2, w / 2 }) k.Frustum(m * Matrix4x4.Translate(new Vector3(cx, 0, cz)), 4, 0.12f, 0.12f, h, wood);
                k.Box(m * Matrix4x4.Translate(new Vector3(0, h - 0.15f, 0)), new Vector3(w, 0.15f, 0.2f), wood);
            }
        }
        if (built >= stages) k.Frustum(Matrix4x4.Translate(new Vector3(0, stages * 3.2f, 0)), 4, 1.0f, 0, 2.4f, new Color(0.95f, 0.8f, 0.25f));
    }

    /// <summary>A Cradle card as a building: shape by colour, taller in later eras.</summary>
    private static void CradleBuilding(MeshKit k, int colour, int era, Color pc, Color stone)
    {
        float h = 2.2f + 0.9f * Mathf.Clamp(era, 1, 3);
        var I = Matrix4x4.identity;
        switch (colour)
        {
            case 0: k.Frustum(I, 6, 2.0f, 1.6f, h * 0.6f, new Color(0.55f, 0.42f, 0.30f)); k.Box(Matrix4x4.Translate(new Vector3(0, h * 0.6f, 0)), new Vector3(0.6f, 1.2f, 0.6f), new Color(0.4f, 0.4f, 0.42f)); break;   // raw: mine and pit
            case 1: k.Box(I, new Vector3(3.6f, h, 3), new Color(0.70f, 0.55f, 0.40f)); k.Frustum(Matrix4x4.Translate(new Vector3(1.1f, h, 0.8f)), 6, 0.35f, 0.3f, 1.8f, new Color(0.35f, 0.3f, 0.3f)); break;   // crafted: workshop with chimney
            case 2: k.Box(I, new Vector3(4, h, 3.4f), Color.white); Roof(k, Matrix4x4.Translate(new Vector3(0, h, 0)), 4.4f, 3.8f, 1.2f, new Color(0.30f, 0.45f, 0.85f)); break;   // civic: temple
            case 3: k.Box(I, new Vector3(4, h * 0.7f, 3), new Color(0.90f, 0.75f, 0.35f)); k.Box(Matrix4x4.Translate(new Vector3(0, h * 0.7f, 1.6f)), new Vector3(4.2f, 0.1f, 1.4f), new Color(0.8f, 0.2f, 0.2f)); break;   // commerce: market hall with awning
            case 4: k.Frustum(I, 8, 1.6f, 1.4f, h + 1.5f, new Color(0.62f, 0.32f, 0.26f)); k.Frustum(Matrix4x4.Translate(new Vector3(0, h + 1.5f, 0)), 8, 1.7f, 1.7f, 0.5f, new Color(0.5f, 0.25f, 0.2f)); break;   // military: tower
            case 5: k.Box(I, new Vector3(3.2f, h, 3.2f), new Color(0.40f, 0.65f, 0.40f)); k.Frustum(Matrix4x4.Translate(new Vector3(0, h, 0)), 10, 1.6f, 0.2f, 1.5f, new Color(0.85f, 0.85f, 0.9f)); break;   // science: observatory
            default: k.Box(I, new Vector3(4.2f, h, 3.6f), new Color(0.50f, 0.32f, 0.60f)); Roof(k, Matrix4x4.Translate(new Vector3(0, h, 0)), 4.6f, 4.0f, 1.6f, new Color(0.35f, 0.20f, 0.45f)); break;   // guild hall
        }
        k.Box(Matrix4x4.Translate(new Vector3(0, 0, 1.9f)), new Vector3(0.7f, 0.25f, 0.08f), pc);   // owner's plaque
    }

    /// <summary>A road as a strip along its route: roadworks (rough earth, stakes) until joined, then paved in the owner's colour edging.</summary>
    private GameObject RoadObject(WorldObject o, Color pc)
    {
        var k = new MeshKit();
        var route = _t.Plan.Route(o.Variant);
        bool done = o.State == 1;
        var surface = done ? new Color(0.62f, 0.58f, 0.52f) : new Color(0.52f, 0.40f, 0.26f);
        for (int i = 0; i + 1 < route.Count; i++)
        {
            var a = _t.Ground(route[i], 0.12f); var b = _t.Ground(route[i + 1], 0.12f);
            var dir = b - a; dir.y = 0; if (dir.sqrMagnitude < 1e-6f) continue; dir.Normalize();
            var side = new Vector3(-dir.z, 0, dir.x) * 1.0f;
            k.Quad(a - side, a + side, b + side, b - side, surface);
            if (done)
            {
                var edge = side * 1.25f;
                k.Quad(a + side, a + edge, b + edge, b + side, pc);
                k.Quad(a - edge, a - side, b - side, b - edge, pc);
            }
            else if (i % 3 == 0) k.Frustum(MeshKit.At(a + side * 1.3f), 4, 0.08f, 0.08f, 0.9f, pc);   // surveyors' stakes
        }
        var go = new GameObject(o.Key);
        go.transform.SetParent(Root, false);
        go.AddComponent<MeshFilter>().sharedMesh = k.Build(o.Key);
        go.AddComponent<MeshRenderer>().sharedMaterial = _t.Lit;
        return go;
    }

    /// <summary>The robber's camp in every field of the robber's hex.</summary>
    private void SyncRobber(TrioGame g)
    {
        int h = g.Catan.RobberHex;
        if (h == _robberHex) return;
        foreach (var r in _robber) UnityEngine.Object.Destroy(r);
        _robber.Clear();
        _robberHex = h;
        if (h < 0) return;
        foreach (int pi in _t.Plan.PatchesOfHex[h])
        {
            var k = new MeshKit();
            k.Frustum(Matrix4x4.identity, 5, 1.8f, 0, 2.4f, new Color(0.15f, 0.12f, 0.12f));
            k.Frustum(Matrix4x4.Translate(new Vector3(2.2f, 0, 0)), 6, 0.4f, 0.3f, 1.8f, new Color(0.2f, 0.18f, 0.18f));
            var go = new GameObject("robber " + pi);
            go.transform.SetParent(Root, false);
            go.AddComponent<MeshFilter>().sharedMesh = k.Build("robber");
            go.AddComponent<MeshRenderer>().sharedMaterial = _t.Lit;
            go.transform.position = _t.Ground(_t.Plan.PatchPoint(_t.Plan.Patches[pi], 0.5, 0.55));
            _robber.Add(go);
        }
    }
}
