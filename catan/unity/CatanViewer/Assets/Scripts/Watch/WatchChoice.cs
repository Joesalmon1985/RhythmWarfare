using System.Collections.Generic;
using CatanOutbreak.World;
using Trio;
using UnityEngine;

/// <summary>
/// The options of a guided choice (play mode 4) marked in the world: a beam of light and a numbered banner at each
/// option's place (gold for the adviser's pick, the faction's colour for the others). Options at the same place
/// (the capital's draft, a science cure) stand in a small ring around it.
/// </summary>
public sealed class WatchChoice
{
    public readonly Transform Root;
    private readonly WatchTerrain _t;
    private readonly Mesh _beam, _ring;
    private readonly List<(Transform tr, TextMesh label, Material mat, float baseAlpha)> _marks = new List<(Transform, TextMesh, Material, float)>();
    public static readonly Color Gold = new Color(1f, 0.82f, 0.25f);

    public WatchChoice(WatchTerrain t, Transform parent)
    {
        _t = t;
        Root = new GameObject("choice markers").transform;
        Root.SetParent(parent, false);
        var k = new MeshKit(); k.Frustum(Matrix4x4.identity, 16, 1.6f, 0.9f, 60f, Color.white, cap: false); _beam = k.Build("choice beam");
        k = new MeshKit(); k.Frustum(Matrix4x4.identity, 24, 5.5f, 5.5f, 0.6f, Color.white); _ring = k.Build("choice ring");
    }

    public int Count => _marks.Count;

    public void Show(GuideChoice c, IList<P2> places, int seat)
    {
        Clear();
        var used = new List<P2>();
        for (int i = 0; i < places.Count; i++)
        {
            var at = places[i];
            int same = 0; foreach (var u in used) if (P2.Distance(u, at) < 3) same++;
            used.Add(at);
            if (same > 0 || CountNear(places, at) > 1)
            {
                double ang = i * 2 * Mathf.PI / places.Count;
                at = new P2(at.X + 9 * System.Math.Cos(ang), at.Z + 9 * System.Math.Sin(ang));
            }
            var col = i == 0 ? Gold : Color.Lerp(WatchTerrain.PlayerColour[seat % 6], Color.white, 0.25f);
            var go = new GameObject($"option {i + 1}");
            go.transform.SetParent(Root, false);
            go.transform.position = _t.Ground(at);
            var beam = Part(go.transform, _beam, new Color(col.r, col.g, col.b, 0.45f), Vector3.zero);
            Part(go.transform, _ring, new Color(col.r, col.g, col.b, 0.7f), new Vector3(0, 0.1f, 0));
            var label = _t.Label($"{i + 1}", go.transform.position + Vector3.up * 14, 6f, col);
            label.transform.SetParent(go.transform, true);
            label.fontStyle = FontStyle.Bold;
            var text = _t.Label(Short(c.Options[i].Text), go.transform.position + Vector3.up * 8.5f, 1.6f, Color.white);
            text.transform.SetParent(label.transform, true);
            _marks.Add((go.transform, label, beam, 0.45f));
        }
    }

    private static int CountNear(IList<P2> places, P2 at) { int n = 0; foreach (var p in places) if (P2.Distance(p, at) < 3) n++; return n; }

    private static string Short(string s) => s.Length <= 42 ? s : s.Substring(0, 40) + "…";

    private Material Part(Transform parent, Mesh mesh, Color col, Vector3 offset)
    {
        var go = new GameObject("part");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = offset;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mat = new Material(_t.Glass) { color = col };
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return mat;
    }

    /// <summary>Banners face the camera; beams pulse.</summary>
    public void Update(Camera cam, float now)
    {
        foreach (var (tr, label, mat, a) in _marks)
        {
            if (tr == null) continue;
            label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position);
            var c = mat.color; c.a = a * (0.75f + 0.25f * Mathf.Sin(now * 3f)); mat.color = c;
            float d = Vector3.Distance(cam.transform.position, tr.position);
            label.transform.localScale = Vector3.one * Mathf.Clamp(d / 140f, 0.6f, 6f);
        }
    }

    public void Clear()
    {
        foreach (var (tr, _, mat, _) in _marks)
        {
            if (tr == null) continue;
            foreach (var r in tr.GetComponentsInChildren<MeshRenderer>()) if (r.sharedMaterial != null && r.GetComponent<TextMesh>() == null) Object.Destroy(r.sharedMaterial);
            Object.Destroy(tr.gameObject);
        }
        _marks.Clear();
    }
}
