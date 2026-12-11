using System;
using Outbreak.Core;
using UnityEngine;

/// <summary>
/// Draws the Outbreak world map with IMGUI: an equirectangular projection of the 48 cities (links that cross the
/// Pacific are drawn off both edges), region-coloured cities, cubes by strain, hospitals, quarantines and pawns.
/// Simple original art: circles, squares and lines only.
/// </summary>
public sealed class OutbreakMap : IDisposable
{
    private readonly Texture2D _dot, _white;
    private readonly double _latMin, _latMax;

    public OutbreakMap()
    {
        _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply();
        const int n = 64;
        _dot = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f));
                _dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(n / 2f - d)));
            }
        _dot.Apply();
        var w = Network.World;
        _latMin = double.MaxValue; _latMax = double.MinValue;
        for (int c = 0; c < w.CityCount; c++) { _latMin = Math.Min(_latMin, Merc(w.Lat[c])); _latMax = Math.Max(_latMax, Merc(w.Lat[c])); }
        double pad = (_latMax - _latMin) * 0.05;
        _latMin -= pad; _latMax += pad;
    }

    /// <summary>Mercator latitude: spreads the crowded northern cities (Europe) apart.</summary>
    private static double Merc(double lat) => Math.Log(Math.Tan(Math.PI / 4 + lat * Math.PI / 360));

    public void Dispose() { UnityEngine.Object.Destroy(_dot); UnityEngine.Object.Destroy(_white); }

    public Vector2 Pos(Rect r, int c)
    {
        var w = Network.World;
        float x = (float)((w.Lon[c] + 180) / 360.0);
        float y = (float)((_latMax - Merc(w.Lat[c])) / (_latMax - _latMin));
        return new Vector2(r.x + 20 + x * (r.width - 40), r.y + 10 + y * (r.height - 30));
    }

    private void Line(Vector2 a, Vector2 b, float width, Color c)
    {
        var old = GUI.matrix; var oc = GUI.color;
        float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
        GUIUtility.RotateAroundPivot(ang, a);
        GUI.color = c;
        GUI.DrawTexture(new Rect(a.x, a.y - width / 2, Vector2.Distance(a, b), width), _white);
        GUI.matrix = old; GUI.color = oc;
    }

    private void Dot(Vector2 p, float radius, Color c)
    {
        var oc = GUI.color; GUI.color = c;
        GUI.DrawTexture(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), _dot);
        GUI.color = oc;
    }

    private void Box(Rect r, Color c) { var oc = GUI.color; GUI.color = c; GUI.DrawTexture(r, _white); GUI.color = oc; }

    /// <param name="clicked">-2 when nothing was clicked, -1 for empty sea, otherwise the clicked city.</param>
    public void Draw(Rect r, OutbreakGame g, int selected, OAction? advice, ViewerStyles st, out int clicked)
    {
        clicked = -2;
        float ui = st.Ui;
        var w = Network.World;
        Box(r, new Color(0.10f, 0.16f, 0.24f));
        // Links.
        for (int k = 0; k < w.LinkCount; k++)
        {
            int a = w.LinkA[k], b = w.LinkB[k];
            Vector2 pa = Pos(r, a), pb = Pos(r, b);
            var col = new Color(0.75f, 0.8f, 0.9f, 0.35f);
            if (Mathf.Abs(pa.x - pb.x) > r.width / 2)
            {
                // Wraps round the Pacific: draw to each edge.
                var (west, east) = pa.x < pb.x ? (pa, pb) : (pb, pa);
                float span = (west.x - r.x) + (r.xMax - east.x);
                float t = (west.x - r.x) / Mathf.Max(1, span);
                float yEdge = west.y + (east.y - west.y) * t;
                Line(west, new Vector2(r.x, yEdge), 1.5f * ui, col);
                Line(east, new Vector2(r.xMax, yEdge), 1.5f * ui, col);
            }
            else Line(pa, pb, 1.5f * ui, col);
        }
        float rad = 8 * ui;
        if (advice.HasValue)
        {
            int t = AdviceTarget(advice.Value);
            if (t >= 0) Dot(Pos(r, t), rad * 2.4f, new Color(1f, 0.85f, 0.3f, 0.45f));
        }
        // Cities.
        for (int c = 0; c < w.CityCount; c++)
        {
            var p = Pos(r, c);
            if (c == selected) Dot(p, rad * 2f, new Color(1, 1, 1, 0.35f));
            if (g.Quarantined[c]) Dot(p, rad * 1.6f, new Color(1f, 0.55f, 0.1f, 0.8f));
            int cubes = g.CubesOn(c);
            if (cubes > 0) Dot(p, rad * (1.25f + 0.12f * Mathf.Min(cubes, 6)), new Color(0.9f, 0.15f, 0.1f, 0.25f + 0.08f * Mathf.Min(cubes, 6)));
            Dot(p, rad, OutbreakViewer.StrainColours[w.Region[c]]);
            if (g.Hospital[c])
            {
                var hb = new Rect(p.x - rad * 0.6f, p.y - rad * 0.6f, rad * 1.2f, rad * 1.2f);
                Box(hb, Color.white);
                Box(new Rect(hb.center.x - rad * 0.12f, hb.y + rad * 0.15f, rad * 0.24f, rad * 0.9f), new Color(0.85f, 0.1f, 0.1f));
                Box(new Rect(hb.x + rad * 0.15f, hb.center.y - rad * 0.12f, rad * 0.9f, rad * 0.24f), new Color(0.85f, 0.1f, 0.1f));
            }
            // Cubes: one row per strain, to the right.
            float cs = 6 * ui, row = 0;
            for (int s = 0; s < Strain.Count; s++)
            {
                int k = g.Cubes[c, s];
                if (k == 0) continue;
                for (int i = 0; i < k; i++)
                {
                    var cr = new Rect(p.x + rad + 2 * ui + i * (cs + 1.5f * ui), p.y - rad + row * (cs + 1.5f * ui), cs, cs);
                    Box(new Rect(cr.x - 1, cr.y - 1, cr.width + 2, cr.height + 2), Color.black);
                    Box(cr, OutbreakViewer.StrainColours[s]);
                }
                row++;
            }
            GUI.Label(new Rect(p.x - 60 * ui, p.y + rad - 1, 120 * ui, 16 * ui), w.Names[c], st.Tiny);
        }
        // Pawns above their city.
        for (int c = 0; c < w.CityCount; c++)
        {
            int k = 0;
            for (int pl = 0; pl < g.N; pl++)
            {
                if (g.Location[pl] != c) continue;
                var p = Pos(r, c) + new Vector2(-rad + k * 15 * ui, -rad - 12 * ui);
                bool deciding = !g.IsOver && g.CurrentPlayer == pl;
                if (deciding) Dot(p, 11 * ui, new Color(1f, 0.85f, 0.3f));
                Dot(p, 8.5f * ui, Color.black);
                Dot(p, 7 * ui, OutbreakViewer.RoleColours[g.Role[pl]]);
                GUI.Label(new Rect(p.x - 8 * ui, p.y - 8 * ui, 16 * ui, 16 * ui), "<color=#000>" + (pl + 1) + "</color>", st.Tiny);
                k++;
            }
        }
        // Legend.
        GUI.Label(new Rect(r.x + 8, r.yMax - 20 * ui, r.width, 18 * ui),
            "<color=#9fa>●</color> Green (Americas)  <color=#c9f>●</color> Violet (Europe)  <color=#fc6>●</color> Amber (Africa & Middle East)  <color=#6dd>●</color> Teal (Asia-Pacific)   ■ cubes · white + hospital · orange ring quarantine · numbered dots players",
            st.TinyText);
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
        {
            int best = -1; float bd = (rad * 2.2f) * (rad * 2.2f);
            for (int c = 0; c < w.CityCount; c++) { float d = (Pos(r, c) - e.mousePosition).sqrMagnitude; if (d < bd) { bd = d; best = c; } }
            clicked = best;
            e.Use();
        }
    }

    private static int AdviceTarget(OAction a)
    {
        switch (a.Type)
        {
            case ActionType.Move: case ActionType.DirectFlight: case ActionType.OpenFlight: case ActionType.HospitalHop: return a.Arg;
            case ActionType.CoordinatorMove: return a.Arg2;
            case ActionType.PlayEvent: return a.Arg == Cards.EmergencyFlight ? a.Arg3 : a.Arg == Cards.Lockdown ? -1 : a.Arg2;
        }
        return -1;
    }
}
