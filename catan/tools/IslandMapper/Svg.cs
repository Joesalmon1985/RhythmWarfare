using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Outbreak.Core;

namespace IslandMapper
{
    /// <summary>Hand-written SVG diagram of one island layout.</summary>
    public static class Svg
    {
        public static readonly string[] RegionFill = { "#2e9e44", "#8a4fc7", "#e09a12", "#13959a" };
        public static readonly string[] RegionText = { "#1d6b2d", "#5d2f91", "#8a5a00", "#0b5e62" };

        static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        public static string Render(Layout L, Metrics m, string title, IList<string> notes)
        {
            var b = L.B; var net = Network.World; var t = b.T;
            const double S = 100;           // pixels per board unit (hex edge = 1)
            const double sea = 0.9;         // sea margin in board units
            const double panel = 470;
            double boardW = (b.MaxX - b.MinX + 2 * sea) * S, boardH = (b.MaxY - b.MinY + 2 * sea) * S;
            double W = boardW + panel, H = Math.Max(boardH, 760) + 40;
            double ox = -b.MinX + sea, oy = -b.MinY + sea;
            double Px(double x) => (x + ox) * S;
            double Py(double y) => (y + oy) * S + 40;

            var sb = new StringBuilder();
            sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(W)}\" height=\"{F(H)}\" viewBox=\"0 0 {F(W)} {F(H)}\" font-family=\"Arial, Helvetica, sans-serif\">\n");
            sb.Append($"<rect x=\"0\" y=\"0\" width=\"{F(W)}\" height=\"{F(H)}\" fill=\"#ffffff\"/>\n");
            sb.Append($"<rect x=\"0\" y=\"40\" width=\"{F(boardW)}\" height=\"{F(boardH)}\" fill=\"#bcdaf0\"/>\n");
            sb.Append($"<text x=\"12\" y=\"26\" font-size=\"18\" font-weight=\"bold\">{Esc(title)}</text>\n");

            // Hexes.
            sb.Append("<g fill=\"#f4ead0\" stroke=\"#cdbb8c\" stroke-width=\"1.2\">\n");
            for (int h = 0; h < t.HexCount; h++)
            {
                sb.Append("<polygon points=\"");
                foreach (int v in t.HexVertices[h]) sb.Append($"{F(Px(b.X[v]))},{F(Py(b.Y[v]))} ");
                sb.Append("\"/>\n");
            }
            sb.Append("</g>\n");

            // CATAN edges: pair line (inside a district), realised link, or blocked pair.
            var realised = new HashSet<(int, int)>(m.RealisedPairs);
            var edgesThin = new StringBuilder(); var edgesReal = new StringBuilder(); var edgesPair = new StringBuilder(); var bars = new StringBuilder();
            for (int e = 0; e < b.E; e++)
            {
                int va = b.EA[e], vb = b.EB[e]; int a = L.Owner[va], c = L.Owner[vb];
                double x1 = Px(b.X[va]), y1 = Py(b.Y[va]), x2 = Px(b.X[vb]), y2 = Py(b.Y[vb]);
                string line = $"<line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\"";
                if (a == c) { edgesPair.Append($"{line} stroke=\"{RegionFill[net.Region[a]]}\"/>\n"); continue; }
                if (realised.Contains((Math.Min(a, c), Math.Max(a, c)))) { edgesReal.Append(line + "/>\n"); continue; }
                edgesThin.Append(line + "/>\n");
                double mx = 0.5 * (x1 + x2), my = 0.5 * (y1 + y2), dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy);
                double nx = -dy / len * 0.13 * S, ny = dx / len * 0.13 * S;
                bars.Append($"<line x1=\"{F(mx - nx)}\" y1=\"{F(my - ny)}\" x2=\"{F(mx + nx)}\" y2=\"{F(my + ny)}\"/>\n");
            }
            sb.Append("<g stroke=\"#a89f8a\" stroke-width=\"1.5\" stroke-dasharray=\"3 3\">\n").Append(edgesThin).Append("</g>\n");
            sb.Append("<g stroke=\"#d62728\" stroke-width=\"4\" stroke-linecap=\"round\">\n").Append(bars).Append("</g>\n");
            sb.Append("<g stroke=\"#262626\" stroke-width=\"3.5\" stroke-linecap=\"round\">\n").Append(edgesReal).Append("</g>\n");
            sb.Append("<g stroke-width=\"10\" stroke-linecap=\"round\" opacity=\"0.85\">\n").Append(edgesPair).Append("</g>\n");

            // Transport connections: dashed curves between district centres, bowed away from the board centre.
            sb.Append("<g fill=\"none\" stroke=\"#1f3b8c\" stroke-width=\"1.8\" stroke-dasharray=\"7 4\" opacity=\"0.6\">\n");
            foreach (var (a, c) in m.TransportLinks)
            {
                double x1 = L.Cx(a), y1 = L.Cy(a), x2 = L.Cx(c), y2 = L.Cy(c);
                double mx = 0.5 * (x1 + x2), my = 0.5 * (y1 + y2), dx = x2 - x1, dy = y2 - y1, len = Math.Sqrt(dx * dx + dy * dy);
                double nx = -dy / len, ny = dx / len;
                if (nx * mx + ny * my < 0) { nx = -nx; ny = -ny; }
                double bow = 0.18 * len;
                double qx = mx + nx * bow, qy = my + ny * bow;
                sb.Append($"<path d=\"M{F(Px(x1))},{F(Py(y1))} Q{F(Px(qx))},{F(Py(qy))} {F(Px(x2))},{F(Py(y2))}\"/>\n");
            }
            sb.Append("</g>\n");

            // Vertices.
            sb.Append("<g stroke=\"#ffffff\" stroke-width=\"1.5\">\n");
            for (int v = 0; v < b.V; v++)
                sb.Append($"<circle cx=\"{F(Px(b.X[v]))}\" cy=\"{F(Py(b.Y[v]))}\" r=\"7\" fill=\"{RegionFill[net.Region[L.Owner[v]]]}\"/>\n");
            sb.Append("</g>\n");

            // City labels: pairs at the pair's midpoint (offset across the pair line), singles above or below the vertex,
            // on the side without a vertical CATAN edge.
            sb.Append("<g font-size=\"11\" font-weight=\"bold\" text-anchor=\"middle\" stroke=\"#ffffff\" stroke-width=\"3\" paint-order=\"stroke\" stroke-linejoin=\"round\">\n");
            for (int c = 0; c < Board.Cities; c++)
            {
                double lx, ly;
                string anchor = "middle";
                if (L.VB[c] >= 0)
                {
                    // Pair: label beside the pair line, on the side facing away from the board centre.
                    int va = L.VA[c], vb = L.VB[c];
                    double mx = 0.5 * (b.X[va] + b.X[vb]), my = 0.5 * (b.Y[va] + b.Y[vb]);
                    double dx = b.X[vb] - b.X[va], dy = b.Y[vb] - b.Y[va], len = Math.Sqrt(dx * dx + dy * dy);
                    double nx = -dy / len, ny = dx / len;
                    if (nx * mx + ny * my < 0) { nx = -nx; ny = -ny; }
                    lx = mx + nx * 0.16; ly = my + ny * (ny > 0 ? 0.3 : 0.2);
                    if (Math.Abs(nx) > 0.8) anchor = nx > 0 ? "start" : "end";
                }
                else
                {
                    int v = L.VA[c];
                    bool vertUp = false, vertDown = false;
                    foreach (int w in b.Nb[v])
                        if (Math.Abs(b.X[w] - b.X[v]) < 1e-6) { if (b.Y[w] < b.Y[v]) vertUp = true; else vertDown = true; }
                    bool below = vertUp || (!vertDown && b.Y[v] >= 0);
                    lx = b.X[v]; ly = b.Y[v] + (below ? 0.34 : -0.2);
                }
                sb.Append($"<text x=\"{F(Px(lx))}\" y=\"{F(Py(ly) + 4)}\" fill=\"{RegionText[net.Region[c]]}\" text-anchor=\"{anchor}\">{Esc(net.Names[c])}</text>\n");
            }
            sb.Append("</g>\n");

            // Side panel: legend and metrics.
            double px = boardW + 18, py = 70;
            sb.Append($"<g font-size=\"13\">\n");
            sb.Append($"<text x=\"{F(px)}\" y=\"{F(py)}\" font-weight=\"bold\" font-size=\"15\">Legend</text>\n"); py += 22;
            for (int r = 0; r < 4; r++)
            {
                sb.Append($"<circle cx=\"{F(px + 8)}\" cy=\"{F(py - 4)}\" r=\"7\" fill=\"{RegionFill[r]}\"/><text x=\"{F(px + 24)}\" y=\"{F(py)}\">{Evaluator.RegionNames[r]} = {Evaluator.RegionLong[r]}</text>\n");
                py += 20;
            }
            sb.Append($"<line x1=\"{F(px)}\" y1=\"{F(py - 4)}\" x2=\"{F(px + 18)}\" y2=\"{F(py - 4)}\" stroke=\"#555\" stroke-width=\"10\" stroke-linecap=\"round\"/><text x=\"{F(px + 30)}\" y=\"{F(py)}\">two-vertex district (one city)</text>\n"); py += 20;
            sb.Append($"<line x1=\"{F(px)}\" y1=\"{F(py - 4)}\" x2=\"{F(px + 18)}\" y2=\"{F(py - 4)}\" stroke=\"#262626\" stroke-width=\"3.5\"/><text x=\"{F(px + 30)}\" y=\"{F(py)}\">network link, realised as CATAN edge</text>\n"); py += 20;
            sb.Append($"<line x1=\"{F(px)}\" y1=\"{F(py - 4)}\" x2=\"{F(px + 18)}\" y2=\"{F(py - 4)}\" stroke=\"#a89f8a\" stroke-width=\"1.5\" stroke-dasharray=\"3 3\"/><line x1=\"{F(px + 9)}\" y1=\"{F(py - 11)}\" x2=\"{F(px + 9)}\" y2=\"{F(py + 3)}\" stroke=\"#d62728\" stroke-width=\"4\"/><text x=\"{F(px + 30)}\" y=\"{F(py)}\">blocked: adjacent, not linked</text>\n"); py += 20;
            sb.Append($"<path d=\"M{F(px)},{F(py - 2)} Q{F(px + 9)},{F(py - 12)} {F(px + 18)},{F(py - 2)}\" fill=\"none\" stroke=\"#1f3b8c\" stroke-width=\"1.8\" stroke-dasharray=\"7 4\"/><text x=\"{F(px + 30)}\" y=\"{F(py)}\">transport connection (link, not adjacent)</text>\n"); py += 30;

            sb.Append($"<text x=\"{F(px)}\" y=\"{F(py)}\" font-weight=\"bold\" font-size=\"15\">Metrics</text>\n"); py += 22;
            var lines = new List<string>
            {
                $"vertices {b.V}, districts 48 ({b.Pairs} pairs + {b.Singles} singles)",
                $"links realised physically: {m.Realised} / 97 ({m.Topology:P1})",
                $"transport connections: {m.Transport}",
                $"  total length {m.TransportLength:0.0}, mean {m.MeanTransportLength:0.00}, max {m.MaxTransportLength:0.00}",
                $"transport crossings: {m.Crossings}",
                $"adjacent district pairs: {m.AdjacentPairs}",
                $"blocked pairs: {m.Blocked}",
                $"region components G/V/A/T: {m.ComponentsPerRegion[0]}/{m.ComponentsPerRegion[1]}/{m.ComponentsPerRegion[2]}/{m.ComponentsPerRegion[3]}",
                $"region placement (W/N/S/E): {(m.PlacementOk ? "OK" : "VIOLATED")}",
                $"E-W order agreement {m.EwAgreement:P1}, N-S {m.NsAgreement:P1}",
                $"worst single city: {net.Names[m.WorstCity]} ({m.WorstCityAgreement:P0} of its relations right)",
                $"distance from projected position: mean {m.GeoMeanDisplacement:0.00}, max {m.GeoMaxDisplacement:0.00} ({net.Names[m.GeoMaxCity]})",
                $"singles on coast: {m.SinglesOnCoast} / {b.Singles}",
                $"CATAN edges between regions: {m.RegionBoundaryEdges}",
                $"selection score: {m.SelectionScore:0.0} (lower is better)",
            };
            if (notes != null) lines.AddRange(notes);
            foreach (var s in lines) { sb.Append($"<text x=\"{F(px)}\" y=\"{F(py)}\">{Esc(s)}</text>\n"); py += 18; }
            sb.Append("</g>\n");

            // Transport list (who connects to whom without a shared border).
            py += 12;
            sb.Append($"<text x=\"{F(px)}\" y=\"{F(py)}\" font-weight=\"bold\" font-size=\"14\">Transport connections</text>\n"); py += 16;
            sb.Append("<g font-size=\"10.5\">\n");
            int col = 0; double colY = py;
            foreach (var (a, c) in m.TransportLinks)
            {
                sb.Append($"<text x=\"{F(px + col * 225)}\" y=\"{F(colY)}\">{Esc(net.Names[a])} – {Esc(net.Names[c])}</text>\n");
                colY += 13;
                if (colY > H - 10) { col++; colY = py; }
            }
            sb.Append("</g>\n");
            sb.Append("</svg>\n");
            return sb.ToString();
        }
    }
}
