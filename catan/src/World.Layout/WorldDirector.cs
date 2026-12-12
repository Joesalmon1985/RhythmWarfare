using System;
using System.Collections.Generic;
using System.Linq;
using Catan.Core;
using Trio;

namespace CatanOutbreak.World
{
    /// <summary>What the director wants the camera to show: look at Target from Distance metres, Pitch degrees down.</summary>
    public readonly struct Shot
    {
        public readonly P2 Target;
        public readonly double Distance, Pitch, Hold;
        public readonly int Priority;
        public readonly string Caption;
        public Shot(P2 target, double distance, double pitch, double hold, int priority, string caption)
        { Target = target; Distance = distance; Pitch = pitch; Hold = hold; Priority = priority; Caption = caption; }
        public override string ToString() => $"[{Priority}] {Caption} @ {Target} d{Distance:0}";
    }

    /// <summary>
    /// The watch view's director (WORLD_V2_DESIGN.md, P7): from each step's moments it chooses what the camera shows.
    /// A shot is held for its time unless something more important happens; when nothing is worth a shot the camera
    /// drifts back to an overview. Deterministic: the same moments and times give the same shots.
    /// </summary>
    public sealed class WorldDirector
    {
        private readonly WorldPlan _plan;
        private Shot _current;
        private double _since;
        public Shot Current => _current;

        public WorldDirector(WorldPlan plan)
        {
            _plan = plan;
            _current = Overview();
        }

        /// <summary>The whole island.</summary>
        public Shot Overview()
        {
            var geo = _plan.Geo;
            var mid = new P2(geo.Centre.Average(c => c.X), geo.Centre.Average(c => c.Z));
            double span = geo.Centre.Max(c => P2.Distance(c, mid));
            return new Shot(mid, span * 1.9, 55, 0, 0, "the island");
        }

        /// <summary>How much a moment deserves the camera (0: never on its own).</summary>
        public static int Priority(Moment m)
        {
            switch (m.Kind)
            {
                case MomentKind.Reset: return 100;
                case MomentKind.EraDawn: return 95;
                case MomentKind.Cleansing: return 92;
                case MomentKind.CureRitual: return 90;
                case MomentKind.OutbreakBurst: return 85;
                case MomentKind.InvasionWave: return 80;
                case MomentKind.MilitaryClash: return 75;
                case MomentKind.Construct:
                    if (m.Text == nameof(ObjectKind.Palace) || m.Text == nameof(ObjectKind.Monument)) return 72;
                    if (m.Text == nameof(ObjectKind.CityHall) || m.Text == nameof(ObjectKind.Sanctuary) || m.Text == nameof(ObjectKind.CitySanctuary)) return 65;
                    if (m.Text == nameof(ObjectKind.Hall) || m.Text == nameof(ObjectKind.LeaderStatue)) return 55;
                    if (m.Text == nameof(ObjectKind.CradleBuilding)) return 40;
                    return 30;   // a road
                case MomentKind.Breakthrough: return 60;
                case MomentKind.Teleport: return 50;
                case MomentKind.Caravan: return 45;
                case MomentKind.Banish: return 42;
                case MomentKind.Robber: return 38;
                case MomentKind.Invasion: return 35;
                case MomentKind.EventRite: return 34;
                case MomentKind.ShamanWalk: return 25;
                case MomentKind.Ship: return 22;
                case MomentKind.WardGlow: return 20;
                default: return 0;   // porters, harvests, spoilage, industry carts, scrolls: seen in passing
            }
        }

        private Shot ShotOf(Moment m)
        {
            int pr = Priority(m);
            string who = m.Player >= 0 ? $"P{m.Player + 1} " : "";
            switch (m.Kind)
            {
                case MomentKind.Reset: return new Shot(Overview().Target, Overview().Distance, 55, 6, pr, "a new CATAN game begins");
                case MomentKind.EraDawn: return new Shot(Overview().Target, Overview().Distance * 0.8, 40, 5, pr, $"Cradle era {m.Variant} dawns");
                case MomentKind.Cleansing: return new Shot(Overview().Target, Overview().Distance * 0.9, 50, 5, pr, "a strain is eradicated");
                case MomentKind.MilitaryClash: return Framing(m.Line, 4.5, pr, $"P{m.Player + 1} and P{m.ToPlayer + 1} clash");
                case MomentKind.OutbreakBurst:
                    return Framing(m.Lines?.SelectMany(l => l).ToList(), 4.5, pr, "an outbreak");
                case MomentKind.Caravan: return Framing(m.Line, 3.5, pr, $"{who}trades with P{m.ToPlayer + 1}");
                case MomentKind.Teleport: return Framing(m.Line, 3.5, pr, $"{who}is carried by a rite");
                case MomentKind.ShamanWalk: return Framing(m.Line, 3, pr, $"{who}walks");
                default:
                    double d = m.Kind == MomentKind.Construct && m.Text == nameof(ObjectKind.Road) ? 90 : 60;
                    return new Shot(m.At, d, 42, 3, pr, (who + Describe(m)).Trim());
            }
        }

        private static string Describe(Moment m)
        {
            switch (m.Kind)
            {
                case MomentKind.Construct: return "builds a " + m.Text.ToLowerInvariant();
                case MomentKind.CureRitual: return "finds a cure";
                case MomentKind.InvasionWave: return "a great wave of demons";
                case MomentKind.Breakthrough: return "makes a science breakthrough";
                case MomentKind.Banish: return "banishes demons";
                case MomentKind.Robber: return "sends the robber";
                case MomentKind.Invasion: return "demons arrive";
                case MomentKind.EventRite: return "performs a rite";
                case MomentKind.Ship: return "ships goods";
                case MomentKind.WardGlow: return "a ward holds";
                default: return m.Kind.ToString();
            }
        }

        private Shot Framing(List<P2> pts, double hold, int pr, string caption)
        {
            if (pts == null || pts.Count == 0) return Overview();
            double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), z0 = pts.Min(p => p.Z), z1 = pts.Max(p => p.Z);
            var mid = new P2((x0 + x1) / 2, (z0 + z1) / 2);
            double span = Math.Max(x1 - x0, z1 - z0);
            return new Shot(mid, Math.Max(60, span * 1.3), 50, hold, pr, caption);
        }

        /// <summary>Takes a step's moments at time <paramref name="now"/> (seconds) and returns the shot to show.</summary>
        public Shot Direct(IEnumerable<Moment> moments, double now)
        {
            Moment best = null; int bp = 0;
            foreach (var m in moments) { int p = Priority(m); if (p > bp) { bp = p; best = m; } }
            bool expired = now - _since >= _current.Hold;
            if (best != null && (expired || bp > _current.Priority))
            {
                _current = ShotOf(best);
                _since = now;
            }
            else if (expired && _current.Priority > 0 && now - _since >= _current.Hold + 8)
            {
                _current = Overview();   // quiet for a while: back to the whole island
                _since = now;
            }
            return _current;
        }
    }
}
