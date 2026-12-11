"""
Generates the Outbreak world network from real geography (no game board is copied).

Cities: 48 large world cities, 12 per region, chosen from population and air-traffic prominence.
Links: the spherical Gabriel graph of the cities -- two cities are linked when no third city lies inside the
sphere whose diameter is the straight line between them. That keeps natural neighbour links, gives a few long
ocean crossings where nothing lies in between, and is fully determined by the coordinates.
Air routes: each of 12 major hub airports is also linked to its two nearest other hubs.\nPruning: Gabriel links longer than MAX_KM are dropped, then any graph that falls apart is reconnected with the shortest
missing link. Output: outbreak/world_network.json and a measured report.

Run: python tools/outbreak_network.py   (from the catan/ folder; standard library only)
"""
import json, math, os, sys

# name, latitude, longitude, region (0 Americas/green, 1 Europe/violet, 2 Africa & Middle East/amber, 3 Asia-Pacific/teal)
CITIES = [
    ("Vancouver", 49.28, -123.12, 0), ("Los Angeles", 34.05, -118.24, 0), ("Mexico City", 19.43, -99.13, 0),
    ("Houston", 29.76, -95.37, 0), ("Chicago", 41.88, -87.63, 0), ("Toronto", 43.65, -79.38, 0),
    ("New York", 40.71, -74.01, 0), ("Havana", 23.11, -82.37, 0), ("Bogota", 4.71, -74.07, 0),
    ("Lima", -12.05, -77.04, 0), ("Sao Paulo", -23.55, -46.63, 0), ("Buenos Aires", -34.60, -58.38, 0),

    ("Dublin", 53.35, -6.26, 1), ("Lisbon", 38.72, -9.14, 1), ("Amsterdam", 52.37, 4.90, 1),
    ("Berlin", 52.52, 13.40, 1), ("Stockholm", 59.33, 18.07, 1), ("Warsaw", 52.23, 21.01, 1),
    ("Vienna", 48.21, 16.37, 1), ("Rome", 41.90, 12.50, 1), ("Athens", 37.98, 23.73, 1),
    ("Kyiv", 50.45, 30.52, 1), ("Moscow", 55.76, 37.62, 1), ("Istanbul", 41.01, 28.98, 1),

    ("Casablanca", 33.57, -7.59, 2), ("Dakar", 14.72, -17.47, 2), ("Lagos", 6.52, 3.38, 2),
    ("Kinshasa", -4.44, 15.27, 2), ("Nairobi", -1.29, 36.82, 2), ("Johannesburg", -26.20, 28.05, 2),
    ("Cairo", 30.04, 31.24, 2), ("Khartoum", 15.50, 32.56, 2), ("Addis Ababa", 9.03, 38.74, 2),
    ("Riyadh", 24.71, 46.68, 2), ("Tehran", 35.69, 51.39, 2), ("Dubai", 25.20, 55.27, 2),

    ("Karachi", 24.86, 67.01, 3), ("Delhi", 28.61, 77.21, 3), ("Mumbai", 19.08, 72.88, 3),
    ("Dhaka", 23.81, 90.41, 3), ("Bangkok", 13.76, 100.50, 3), ("Singapore", 1.35, 103.82, 3),
    ("Jakarta", -6.21, 106.85, 3), ("Beijing", 39.90, 116.40, 3), ("Shanghai", 31.23, 121.47, 3),
    ("Seoul", 37.57, 126.98, 3), ("Tokyo", 35.68, 139.69, 3), ("Sydney", -33.87, 151.21, 3),
]
REGIONS = ["Green", "Violet", "Amber", "Teal"]
# Major international air hubs among these cities (busy international airports). Each is linked to its two
# nearest other hubs, adding the long-haul routes that make some cities far better connected than others.
AIR_HUBS = ["New York", "Los Angeles", "Sao Paulo", "Amsterdam", "Istanbul", "Moscow", "Cairo", "Johannesburg",
            "Dubai", "Delhi", "Singapore", "Tokyo"]
EARTH_KM = 6371.0
MAX_KM = 9500.0          # longer Gabriel links (e.g. Sydney-Buenos Aires) are not plausible routes
OCEAN_KM = 4000.0        # links at least this long are reported as ocean crossings / long-haul


def xyz(lat, lon):
    la, lo = math.radians(lat), math.radians(lon)
    return (math.cos(la) * math.cos(lo), math.cos(la) * math.sin(lo), math.sin(la))


def km(a, b):
    pa, pb = xyz(*a[1:3]), xyz(*b[1:3])
    dot = max(-1.0, min(1.0, sum(x * y for x, y in zip(pa, pb))))
    return EARTH_KM * math.acos(dot)


def chord2(p, q):
    return sum((x - y) ** 2 for x, y in zip(p, q))


def build():
    n = len(CITIES)
    pts = [xyz(c[1], c[2]) for c in CITIES]
    edges = set()
    for i in range(n):
        for j in range(i + 1, n):
            d = chord2(pts[i], pts[j])
            if all(chord2(pts[i], pts[k]) + chord2(pts[j], pts[k]) >= d for k in range(n) if k not in (i, j)):
                if km(CITIES[i], CITIES[j]) <= MAX_KM:
                    edges.add((i, j))
    # Air-route layer: each hub to its two nearest other hubs.
    idx = {c[0]: i for i, c in enumerate(CITIES)}
    hubs = [idx[h] for h in AIR_HUBS]
    for h in hubs:
        near = sorted((km(CITIES[h], CITIES[o]), o) for o in hubs if o != h)[:2]
        for _, o in near:
            edges.add((min(h, o), max(h, o)))
    # Reconnect if pruning split the graph: shortest link between components, repeatedly.
    while True:
        comp = components(n, edges)
        if len(set(comp)) == 1:
            break
        best = min(((km(CITIES[i], CITIES[j]), i, j) for i in range(n) for j in range(i + 1, n) if comp[i] != comp[j]))
        edges.add((best[1], best[2]))
    return sorted(edges)


def components(n, edges):
    parent = list(range(n))
    def f(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]; x = parent[x]
        return x
    for a, b in edges:
        parent[f(a)] = f(b)
    return [f(i) for i in range(n)]


def bridges(n, edges):
    adj = [[] for _ in range(n)]
    for a, b in edges:
        adj[a].append(b); adj[b].append(a)
    out, tin, low, t = [], [-1] * n, [0] * n, [0]
    def dfs(v, p):
        tin[v] = low[v] = t[0]; t[0] += 1
        for w in adj[v]:
            if w == p: continue
            if tin[w] >= 0: low[v] = min(low[v], tin[w])
            else:
                dfs(w, v); low[v] = min(low[v], low[w])
                if low[w] > tin[v]: out.append((min(v, w), max(v, w)))
    sys.setrecursionlimit(10000)
    dfs(0, -1)
    return out


def main():
    edges = build()
    n = len(CITIES)
    deg = [0] * n
    for a, b in edges:
        deg[a] += 1; deg[b] += 1
    cross = [(a, b) for a, b in edges if CITIES[a][3] != CITIES[b][3]]
    longh = [(a, b) for a, b in edges if km(CITIES[a], CITIES[b]) >= OCEAN_KM]
    br = bridges(n, edges)
    # Bottleneck cut between regions: links joining each pair of regions.
    pair = {}
    for a, b in cross:
        k = tuple(sorted((CITIES[a][3], CITIES[b][3])))
        pair[k] = pair.get(k, 0) + 1

    lines = []
    lines.append(f"Cities: {n} ({', '.join(f'{r} {sum(1 for c in CITIES if c[3] == i)}' for i, r in enumerate(REGIONS))})")
    lines.append(f"Links: {len(edges)}  (mean degree {2 * len(edges) / n:.2f}, min {min(deg)}, max {max(deg)})")
    lines.append(f"Cross-region links: {len(cross)}  by region pair: " + ", ".join(f"{REGIONS[a]}-{REGIONS[b]} {c}" for (a, b), c in sorted(pair.items())))
    lines.append(f"Long-haul links (>= {OCEAN_KM:.0f} km): {len(longh)}: " + ", ".join(f"{CITIES[a][0]}-{CITIES[b][0]} ({km(CITIES[a], CITIES[b]):.0f} km)" for a, b in longh))
    lines.append("Hubs (degree >= 6): " + ", ".join(f"{CITIES[i][0]} {deg[i]}" for i in sorted(range(n), key=lambda i: -deg[i]) if deg[i] >= 6))
    lines.append("Bridges (single links whose loss splits the network): " + (", ".join(f"{CITIES[a][0]}-{CITIES[b][0]}" for a, b in br) or "none"))
    lines.append("Degree 2 or less: " + ", ".join(f"{CITIES[i][0]} {deg[i]}" for i in range(n) if deg[i] <= 2))
    report = "\n".join(lines)
    print(report)

    root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "outbreak")
    os.makedirs(root, exist_ok=True)
    data = {
        "generator": "tools/outbreak_network.py (spherical Gabriel graph of real city coordinates)",
        "regions": REGIONS,
        "cities": [{"name": c[0], "lat": c[1], "lon": c[2], "region": c[3]} for c in CITIES],
        "links": [[a, b] for a, b in edges],
    }
    with open(os.path.join(root, "world_network.json"), "w", encoding="utf-8") as f:
        json.dump(data, f, indent=1)
    with open(os.path.join(root, "world_network_report.txt"), "w", encoding="utf-8") as f:
        f.write(report + "\n")
    # The same data as C#, so the engine (which must load in Unity) needs no JSON parser.
    cs = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Outbreak.Engine", "Core", "WorldNetworkData.cs")
    q = lambda t: '"' + t + '"'
    with open(cs, "w", encoding="utf-8") as f:
        f.write("// Generated by tools/outbreak_network.py from real city coordinates. Do not edit by hand.\n")
        f.write("namespace Outbreak.Core\n{\n    internal static class WorldNetworkData\n    {\n")
        f.write("        public static readonly string[] Regions = { " + ", ".join(q(r) for r in REGIONS) + " };\n")
        f.write("        public static readonly string[] Names = {\n" + ",\n".join("            " + q(c[0]) for c in CITIES) + " };\n")
        f.write("        public static readonly int[] Region = { " + ", ".join(str(c[3]) for c in CITIES) + " };\n")
        f.write("        public static readonly double[] Lat = { " + ", ".join(repr(c[1]) for c in CITIES) + " };\n")
        f.write("        public static readonly double[] Lon = { " + ", ".join(repr(c[2]) for c in CITIES) + " };\n")
        f.write("        public static readonly int[] Links = { " + ", ".join(f"{a}, {b}" for a, b in edges) + " };\n")
        f.write("    }\n}\n")


if __name__ == "__main__":
    main()
