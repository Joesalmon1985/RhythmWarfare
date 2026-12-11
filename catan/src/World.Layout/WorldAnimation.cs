using System;
using System.Collections.Generic;
using System.Linq;
using Outbreak.Core;

namespace CatanOutbreak.World
{
    public enum ClipKind
    {
        Walk,       // a shaman walks the spirit routes from its old city to its new one
        Shift,      // a piece keeps its identity but its spot moves a little (shamans making room, spirits re-forming their ring)
        Rise,       // a new piece is built: it rises out of the ground
        Sink,       // a piece is removed: it sinks into the ground
        Descend,    // a new spirit (infection) comes down from the sky
        Burst,      // a new spirit flies in from a neighbouring city that had an outbreak
        Dissolve,   // a spirit is banished (treated) and dissolves upwards
        Swap,       // a piece only changes its look (a camp dimmed by spirits): no movement
    }

    /// <summary>
    /// One animation between two consecutive game states (W3). From is the piece before (absent for new pieces), To the
    /// piece after (absent for removed pieces). Path, for Walk / Shift / Burst, runs from the start to To.At (unwrapped).
    /// </summary>
    public sealed class Clip
    {
        public ClipKind Kind;
        public Piece From, To;
        public bool HasFrom, HasTo;
        public P2[] Path;
        public double Duration;     // seconds at normal speed
        public int Source = -1;     // Burst: the city whose outbreak sent the spirit
        public override string ToString() => $"{Kind} {(HasFrom ? From.Key : "")} -> {(HasTo ? To.Key : "")} {Duration:0.00}s";
    }

    /// <summary>
    /// Plans the animations from one game state to the next, from the two piece lists and the Outbreak events of the
    /// step. Pure: it reads, never changes a game. Every piece added in the step is the To of exactly one clip, every
    /// piece removed is the From of exactly one clip, and a piece that only moved gets a Shift; once every clip has
    /// finished, the picture is the plain picture of the new state (animations are decoration only).
    /// </summary>
    public static class WorldAnimation
    {
        public const double WalkPerHop = 0.55, WalkBase = 0.3, WalkMax = 2.5, ShiftTime = 0.4, RiseTime = 0.6, SinkTime = 0.45,
                            DescendTime = 0.8, BurstTime = 0.9, DissolveTime = 0.7;

        public static List<Clip> Plan(IReadOnlyList<Piece> before, IReadOnlyList<Piece> after, IEnumerable<OEvent> events, WorldLayout w)
        {
            var clips = new List<Clip>();
            var was = before.ToDictionary(p => p.Key);
            var now = after.ToDictionary(p => p.Key);
            var added = after.Where(p => !was.ContainsKey(p.Key)).ToList();
            var removed = before.Where(p => !now.ContainsKey(p.Key)).ToList();
            var usedFrom = new HashSet<string>();
            var outbreaks = events.Where(e => e.Type == OEventType.Outbreak).Select(e => (city: e.A, strain: e.B)).ToList();
            var net = Network.World;

            // Pieces that kept their key but moved.
            foreach (var p in after)
                if (was.TryGetValue(p.Key, out var q) && (P2.Distance(p.At, q.At) > 1e-6 || Math.Abs(p.Lift - q.Lift) > 1e-6))
                    clips.Add(new Clip { Kind = ClipKind.Shift, From = q, To = p, HasFrom = true, HasTo = true, Path = new[] { q.At, w.Unwrap(q.At, p.At) }, Duration = ShiftTime });

            foreach (var p in added)
            {
                var clip = new Clip { To = p, HasTo = true };
                switch (p.Kind)
                {
                    case PieceKind.Shaman:
                    {
                        var q = removed.FirstOrDefault(r => r.Kind == PieceKind.Shaman && r.Owner == p.Owner && !usedFrom.Contains(r.Key));
                        if (q.Key != null)
                        {
                            usedFrom.Add(q.Key);
                            var cities = CityPath(q.Index, p.Index);
                            var path = new List<P2> { q.At };
                            for (int i = 1; i < cities.Count - 1; i++) path.Add(w.Unwrap(path[path.Count - 1], w.City[cities[i]]));
                            path.Add(w.Unwrap(path[path.Count - 1], p.At));
                            clip.Kind = ClipKind.Walk; clip.From = q; clip.HasFrom = true; clip.Path = path.ToArray();
                            clip.Duration = Math.Min(WalkMax, WalkBase + WalkPerHop * (cities.Count - 1));
                        }
                        else { clip.Kind = ClipKind.Rise; clip.Duration = RiseTime; }
                        break;
                    }
                    case PieceKind.Spirit:
                    {
                        int city = p.Index, strain = p.Variant;
                        int source = -1;
                        foreach (var (c, s) in outbreaks)
                            if (s == strain && c != city && net.Neighbours[c].Contains(city)) { source = c; break; }
                        if (source >= 0)
                        {
                            clip.Kind = ClipKind.Burst; clip.Source = source; clip.Duration = BurstTime;
                            var start = w.City[source];
                            clip.Path = new[] { start, w.Unwrap(start, p.At) };
                        }
                        else { clip.Kind = ClipKind.Descend; clip.Duration = DescendTime; }
                        break;
                    }
                    default:
                    {
                        // Same kind and place, new look (a camp dimmed or restored): swap without movement; a cure stone
                        // raised or capped rises.
                        var q = removed.FirstOrDefault(r => r.Kind == p.Kind && r.Index == p.Index && !usedFrom.Contains(r.Key) && p.Kind != PieceKind.Bear && p.Kind != PieceKind.Trail);
                        if (q.Key != null)
                        {
                            usedFrom.Add(q.Key);
                            clip.From = q; clip.HasFrom = true;
                            clip.Kind = p.Kind == PieceKind.CureStone ? ClipKind.Rise : ClipKind.Swap;
                            clip.Duration = clip.Kind == ClipKind.Rise ? RiseTime : 0;
                        }
                        else { clip.Kind = ClipKind.Rise; clip.Duration = RiseTime; }
                        break;
                    }
                }
                clips.Add(clip);
            }
            foreach (var q in removed)
            {
                if (usedFrom.Contains(q.Key)) continue;
                clips.Add(new Clip
                {
                    Kind = q.Kind == PieceKind.Spirit ? ClipKind.Dissolve : ClipKind.Sink, From = q, HasFrom = true,
                    Duration = q.Kind == PieceKind.Spirit ? DissolveTime : SinkTime,
                });
            }
            return clips;
        }

        /// <summary>The shortest chain of linked cities from a to b (both included), by breadth-first search.</summary>
        public static List<int> CityPath(int a, int b)
        {
            var net = Network.World;
            if (a == b) return new List<int> { a };
            var prev = new int[net.CityCount];
            for (int i = 0; i < prev.Length; i++) prev[i] = -1;
            prev[a] = a;
            var q = new Queue<int>(); q.Enqueue(a);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                if (u == b) break;
                foreach (int v in net.Neighbours[u]) if (prev[v] < 0) { prev[v] = u; q.Enqueue(v); }
            }
            var path = new List<int>();
            for (int c = b; c != a; c = prev[c]) path.Add(c);
            path.Add(a);
            path.Reverse();
            return path;
        }

        /// <summary>The point a fraction t (0..1) of the way along a path, by length.</summary>
        public static P2 Along(P2[] path, double t)
        {
            if (path == null || path.Length == 0) return default;
            if (path.Length == 1 || t <= 0) return path[0];
            if (t >= 1) return path[path.Length - 1];
            double total = 0;
            for (int i = 1; i < path.Length; i++) total += P2.Distance(path[i - 1], path[i]);
            double d = t * total;
            for (int i = 1; i < path.Length; i++)
            {
                double seg = P2.Distance(path[i - 1], path[i]);
                if (d <= seg && seg > 0) return path[i - 1] + (path[i] - path[i - 1]) * (d / seg);
                d -= seg;
            }
            return path[path.Length - 1];
        }

        /// <summary>Smooth start and stop.</summary>
        public static double Ease(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);
    }
}
