using System;
using System.Collections.Generic;
using System.Globalization;
using Catan.AI;
using Catan.Core;
using Outbreak.AI;
using Outbreak.Core;
using CAT = Catan.Core;
using OB = Outbreak.Core;

namespace CatanOutbreak
{
    /// <summary>
    /// How a combined AI weighs its own CATAN interests against the shared fight against the disease
    /// (docs/combined/AI.md). Every number is a plain setting; the four presets are the cooperation tendencies.
    /// </summary>
    public sealed class Tendency
    {
        public string Name = "pragmatic";
        /// <summary>Multiplier on the Outbreak team evaluation (cures, disease danger, hospitals) at no danger…</summary>
        public double TeamBase = 0.9;
        /// <summary>…plus this much more at full danger (outbreaks near the limit, cubes or cards running out).</summary>
        public double TeamPerDanger = 0.6;
        /// <summary>Outbreak value of keeping the districts of my own buildings free of disease (per expected resource a round).</summary>
        public double OwnDistricts = 5;
        /// <summary>The same for other players' buildings (the leader's use <see cref="LeaderDistricts"/>).</summary>
        public double OtherDistricts = 2;
        public double LeaderDistricts = 2;
        /// <summary>Withhold the last required cure while a rival is close to winning and I am not (unless danger is high).</summary>
        public bool WithholdLastCure;
        public double WithholdMaxDanger = 0.55;
        /// <summary>What playing a Knight as the robber is worth, compared with the medical Knight's value.</summary>
        public double RobberValue = 2.5;
        /// <summary>Play a medical Knight unprompted when it is worth at least this much.</summary>
        public double MedicalThreshold = 3.0;
        /// <summary>How strongly CATAN placements avoid infected or threatened districts (0 = ignore).</summary>
        public double PlacementCaution = 0.7;
        /// <summary>The CATAN style (balanced, expansionist, development) and the Outbreak style (containment, …).</summary>
        public string CatanStyle = "balanced", OutbreakStyle = "containment";

        public static readonly string[] Names = { "altruistic", "self-interested", "pragmatic", "opportunistic" };

        public static Tendency Preset(string name)
        {
            switch (name)
            {
                case "altruistic":
                    return new Tendency { Name = name, TeamBase = 1.2, TeamPerDanger = 0.4, OwnDistricts = 4, OtherDistricts = 4, LeaderDistricts = 4,
                                          RobberValue = 1.0, MedicalThreshold = 2.0, PlacementCaution = 0.5 };
                case "self-interested":
                    return new Tendency { Name = name, TeamBase = 0.6, TeamPerDanger = 0.4, OwnDistricts = 8, OtherDistricts = 0, LeaderDistricts = 0,
                                          RobberValue = 4.0, MedicalThreshold = 4.0, PlacementCaution = 1.0 };
                case "pragmatic":
                    return new Tendency { Name = name };
                case "opportunistic":
                    return new Tendency { Name = name, TeamBase = 0.8, TeamPerDanger = 0.7, OwnDistricts = 6, OtherDistricts = 1, LeaderDistricts = -1,
                                          WithholdLastCure = true, RobberValue = 3.0, MedicalThreshold = 3.5, PlacementCaution = 0.7 };
                default: return null;
            }
        }

        /// <summary>"pragmatic", "pragmatic/development", "pragmatic/development/research" or with settings
        /// "pragmatic:OwnDistricts=8;RobberValue=1".</summary>
        public static Tendency Parse(string spec)
        {
            string head = spec, settings = null;
            int colon = spec.IndexOf(':');
            if (colon > 0) { head = spec.Substring(0, colon); settings = spec.Substring(colon + 1); }
            var parts = head.Split('/');
            var t = Preset(parts[0]);
            if (t == null) return null;
            if (parts.Length > 1) t.CatanStyle = parts[1];
            if (parts.Length > 2) t.OutbreakStyle = parts[2];
            if (settings != null)
                foreach (var kv in settings.Split(';'))
                {
                    int eq = kv.IndexOf('=');
                    if (eq <= 0) continue;
                    var f = typeof(Tendency).GetField(kv.Substring(0, eq).Trim()) ?? throw new ArgumentException("Unknown tendency setting " + kv);
                    f.SetValue(t, Convert.ChangeType(kv.Substring(eq + 1).Trim(), f.FieldType, CultureInfo.InvariantCulture));
                }
            t.Name = spec;
            return t;
        }
    }

    /// <summary>
    /// The combined CATAN + Outbreak heuristic AI. It plays CATAN with a CATAN heuristic and Outbreak with an Outbreak
    /// heuristic, and links them through its <see cref="Tendency"/>:
    /// * Outbreak turns: the Outbreak planner's team evaluation is scaled by how much the AI cares about the team now
    ///   (more as danger grows) and an extra term values clearing the districts that hold its own (and others')
    ///   buildings, since infected districts produce nothing. An opportunist may hold back the last cure while a rival
    ///   is closer to winning (cures unlock victory for everyone).
    /// * Knights: each playable Knight is valued as a medical Knight (production it unblocks for itself and others,
    ///   outbreak danger it removes) against the robber; a strong medical Knight is played even unprompted.
    /// * CATAN placement: intersections in infected or threatened districts are worth less.
    /// Uses only <see cref="CombinedObservation"/> (no hidden information).
    /// </summary>
    public sealed class CombinedHeuristic : ICombinedPolicy
    {
        public readonly Tendency T;
        private readonly HeuristicPolicy _catan;
        private readonly OutbreakHeuristic _out;
        private readonly List<GameAction> _c = new List<GameAction>(128);
        private readonly List<OAction> _o = new List<OAction>(256);
        private readonly double[] _own = new double[OB.Cards.Cities], _other = new double[OB.Cards.Cities];
        /// <summary>With OutbreakBlocksHexes: weighted production of every building on the hexes touching each district.</summary>
        private readonly double[] _hex = new double[OB.Cards.Cities];
        private bool _hexRule;
        private CombinedObservation _obs;
        private int _me, _needCures;
        private bool _withhold;
        private static readonly OB.Network Net = OB.Network.World;

        public CombinedHeuristic(Tendency t)
        {
            T = t;
            _catan = new HeuristicPolicy(HeuristicWeights.Preset(t.CatanStyle) ?? throw new ArgumentException("Unknown CATAN style " + t.CatanStyle));
            _out = new OutbreakHeuristic(OWeights.Preset(t.OutbreakStyle) ?? throw new ArgumentException("Unknown Outbreak style " + t.OutbreakStyle));
            _out.Eval.Extra = Extra;
            _catan.VertexFactor = VertexFactor;
        }

        public string Name => T.Name;
        public int MedicalKnightsPlayed { get; private set; }
        public int CuresWithheldDecisions { get; private set; }

        public void Reset(int seat, int players, ulong seed)
        {
            _me = seat;
            _catan.Reset(seat, players, Rng.Mix(seed, 1));
            _out.Reset(seat, players, Rng.Mix(seed, 2));
        }

        public CAction Choose(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            _obs = obs; _me = obs.Me; _needCures = obs.Config.CuresToWin;
            if (obs.Stage == CStage.Outbreak) return OutbreakTurn(obs, legal, out explanation);

            _c.Clear();
            bool knightLegal = false;
            foreach (var a in legal)
                if (a.Kind == CKind.Catan) _c.Add(a.C);
                else if (a.Kind == CKind.MedicalKnight) knightLegal = true;
            var pick = _catan.Choose(obs.Catan, _c, out explanation);
            if (!knightLegal) return CAction.Catan(pick);

            // A Knight can be played: compare the best medical Knight with what the CATAN heuristic wants.
            var best = BestMedicalKnight(obs, legal, out double value, out string why);
            bool wantsKnight = pick.Type == CAT.ActionType.PlayKnight;
            if (wantsKnight && value > T.RobberValue || !wantsKnight && value >= T.MedicalThreshold)
            {
                MedicalKnightsPlayed++;
                explanation = $"[{T.Name}] medical Knight in {Net.Names[best.City]} ({OB.Strain.Names[best.Strain]}): {why}"
                              + (wantsKnight ? $"; worth more than the robber ({value:0.0} > {T.RobberValue:0.0})" : $"; value {value:0.0}");
                return best;
            }
            return CAction.Catan(pick);
        }

        // ------------------------------------------------------------------ Outbreak side

        private CAction OutbreakTurn(CombinedObservation obs, IReadOnlyList<CAction> legal, out string explanation)
        {
            var o = obs.Outbreak;
            double danger = Danger(o.Game);
            _out.Eval.TeamScale = T.TeamBase + T.TeamPerDanger * danger;
            ComputeDistrictWeights(obs);
            _withhold = false;
            int leader = Leader(obs, out int leaderVp);
            if (T.WithholdLastCure && danger < T.WithholdMaxDanger && obs.CuredCount < _needCures && leader != _me && leaderVp >= 8
                && leaderVp > obs.MyVictoryPoints)
            {
                _withhold = true;
                CuresWithheldDecisions++;
            }
            _o.Clear(); foreach (var a in legal) _o.Add(a.O);
            var pick = _out.Choose(o, _o, out explanation);
            string note = $"[{T.Name}] team weight {_out.Eval.TeamScale:0.00} (danger {danger:0.00})";
            if (_withhold) note += $", holding back the last cure while P{leader + 1} has {leaderVp} VP";
            explanation = explanation == null ? note : note + "; " + explanation;
            return CAction.Outbreak(pick);
        }

        /// <summary>0 (calm) to 1 (about to lose): outbreaks, cube supply and the cards left.</summary>
        public static double Danger(OutbreakGame g)
        {
            double d = (double)g.Outbreaks / Math.Max(1, g.Config.OutbreakLimit - 1);
            for (int x = 0; x < OB.Strain.Count; x++)
                if (!g.Eradicated[x]) d = Math.Max(d, (10.0 - Math.Min(10, g.Supply[x])) / 10.0);
            int turnsLeft = g.Config.DrawsPerTurn > 0 ? g.PlayerDeck.Count / g.Config.DrawsPerTurn : 99;
            if (turnsLeft < 2 * g.N) d = Math.Max(d, 1.0 - turnsLeft / (2.0 * g.N));
            return Math.Min(1, d);
        }

        private static int Leader(CombinedObservation obs, out int vp)
        {
            int best = -1; vp = -1;
            for (int p = 0; p < obs.N; p++)
            {
                int v = p == obs.Me ? obs.MyVictoryPoints : obs.PublicVictoryPoints(p);
                if (v > vp) { vp = v; best = p; }
            }
            return best;
        }

        /// <summary>Expected resources a round from each district's buildings, mine and others' (leader weighted apart).</summary>
        private void ComputeDistrictWeights(CombinedObservation obs)
        {
            Array.Clear(_own, 0, _own.Length); Array.Clear(_other, 0, _other.Length); Array.Clear(_hex, 0, _hex.Length);
            var c = obs.Catan;
            int leader = -1, lvp = -1;
            for (int p = 0; p < obs.N; p++) if (p != _me && obs.PublicVictoryPoints(p) > lvp) { lvp = obs.PublicVictoryPoints(p); leader = p; }
            _hexRule = obs.Config.OutbreakBlocksHexes;
            if (_hexRule)
                for (int h = 0; h < c.Topo.HexCount; h++)
                {
                    if (Res.Produces(c.Board.HexTerrain[h]) < 0 || h == c.RobberHex) continue;
                    double w = 0, per = Board.Pips(c.Board.HexNumber[h]) / 36.0 * obs.N;
                    foreach (int v in c.Topo.HexVertices[h])
                    {
                        int owner = c.VertexOwner[v];
                        if (owner < 0) continue;
                        w += per * (c.VertexCity[v] ? 2 : 1) * (owner == _me ? T.OwnDistricts : owner == leader ? T.LeaderDistricts : T.OtherDistricts);
                    }
                    if (w == 0) continue;
                    int last = -1;   // a district may touch the hex at two vertices: count it once
                    foreach (int v in c.Topo.HexVertices[h])
                    {
                        int d = obs.Map.DistrictOfVertex[v];
                        if (d == last) continue;
                        bool seen = false;
                        foreach (int u in c.Topo.HexVertices[h]) { if (u == v) break; if (obs.Map.DistrictOfVertex[u] == d) { seen = true; break; } }
                        if (!seen) _hex[d] += w;
                        last = d;
                    }
                }
            for (int v = 0; v < c.Topo.VertexCount; v++)
            {
                int owner = c.VertexOwner[v];
                if (owner < 0) continue;
                double r = Yield(c, v) * obs.N;
                int d = obs.Map.DistrictOfVertex[v];
                if (owner == _me) _own[d] += r * T.OwnDistricts;
                else _other[d] += r * (owner == leader ? T.LeaderDistricts : T.OtherDistricts);
            }
        }

        /// <summary>Expected resources per dice roll from a building on v (cities count twice).</summary>
        private static double Yield(Observation c, int v)
        {
            double pips = 0;
            foreach (int h in c.Topo.VertexHexes[v])
                if (Res.Produces(c.Board.HexTerrain[h]) >= 0 && h != c.RobberHex) pips += Board.Pips(c.Board.HexNumber[h]);
            return pips / 36.0 * (c.VertexCity[v] ? 2 : 1);
        }

        /// <summary>The tendency's own interests, added to the Outbreak planner's evaluation.</summary>
        private double Extra(OutbreakGame s)
        {
            double v = 0;
            for (int city = 0; city < OB.Cards.Cities; city++)
            {
                if (_hexRule && _hex[city] > 0 && s.InOutbreak(city)) v -= _hex[city];   // its hexes produce nothing
                double w = _own[city] + _other[city];
                if (w == 0) continue;
                int k = s.CubesOn(city);
                if (k > 0) v -= w * (1 + 0.25 * k);
            }
            if (_withhold && s.CuredCount >= _needCures) v -= 1.5 * _out.W.Cure * _out.Eval.TeamScale;
            return v;
        }

        // ------------------------------------------------------------------ Knights and placement

        private CAction BestMedicalKnight(CombinedObservation obs, IReadOnlyList<CAction> legal, out double value, out string why)
        {
            ComputeDistrictWeights(obs);
            double teamCare = T.TeamBase + T.TeamPerDanger * Danger(obs.Outbreak.Game);
            CAction best = default; value = double.NegativeInfinity; why = "";
            foreach (var a in legal)
            {
                if (a.Kind != CKind.MedicalKnight) continue;
                int k = obs.Cubes(a.City, a.Strain), total = obs.CubesOn(a.City);
                double v = 0; string w;
                // Production unblocked (only if this strain was the district's only disease).
                if (k == total) v += (_own[a.City] + _other[a.City]) * 1.5;
                // In outbreak: treating it below 3 cubes reopens the hexes around it.
                if (_hexRule && obs.OutbreakStrain(a.City) == a.Strain) v += _hex[a.City] * 1.5;
                // Outbreak danger removed: three cubes can chain; two are one infection away.
                double threat = k >= 3 ? 4.0 : k == 2 ? 1.5 : 0.4;
                int chain = 0;
                foreach (int nb in Net.Neighbours[a.City]) if (obs.Cubes(nb, a.Strain) == 3) chain++;
                v += teamCare * (threat + chain) * (obs.Cured(a.Strain) ? 0.6 : 1.0) * (obs.Hospital(a.City) ? 0.8 : 1.0);
                if (v > value)
                {
                    value = v; best = a;
                    w = k == total && _own[a.City] > 0 ? "frees my production there" : k == total && _other[a.City] > 0 ? "frees other players' production" : "";
                    if (k >= 3) w = (w.Length > 0 ? w + " and " : "") + "removes an outbreak threat";
                    why = w.Length > 0 ? w : $"removes {k} cube(s)";
                }
            }
            return best;
        }

        /// <summary>CATAN placement: intersections in infected or threatened districts are worth less.</summary>
        private double VertexFactor(int v)
        {
            if (_obs == null || T.PlacementCaution <= 0) return 1;
            int d = _obs.Map.DistrictOfVertex[v];
            int k = _obs.CubesOn(d);
            double f = 1;
            if (k > 0) f -= T.PlacementCaution * (0.3 + 0.1 * k);
            for (int x = 0; x < OB.Strain.Count; x++)
            {
                if (_obs.Cured(x)) continue;
                foreach (int nb in Net.Neighbours[d]) if (_obs.Cubes(nb, x) == 3) { f -= T.PlacementCaution * 0.1; break; }
            }
            return Math.Max(0.2, f);
        }
    }
}
