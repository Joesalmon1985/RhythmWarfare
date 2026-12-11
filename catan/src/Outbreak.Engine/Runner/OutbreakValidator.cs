using System;
using System.Collections.Generic;
using Rng = Catan.Core.Rng;
using Outbreak.Core;

namespace Outbreak.Runner
{
    /// <summary>Counts of what random validation games exercised, so a clean run also shows the rules were reached.</summary>
    public sealed class Coverage
    {
        public long Games, Actions, InvariantChecks, IllegalProbes, Won, Truncated, Surges, Outbreaks, Eradications, Cures, EventsPlayed,
                    Discards, Prevented, HospitalsMoved;
        public readonly long[] Defeats = new long[4];
        public readonly long[] ActionsByType = new long[Enum.GetValues(typeof(ActionType)).Length];

        public void Add(Coverage o)
        {
            Games += o.Games; Actions += o.Actions; InvariantChecks += o.InvariantChecks; IllegalProbes += o.IllegalProbes; Won += o.Won;
            Truncated += o.Truncated; Surges += o.Surges; Outbreaks += o.Outbreaks; Eradications += o.Eradications; Cures += o.Cures;
            EventsPlayed += o.EventsPlayed; Discards += o.Discards; Prevented += o.Prevented; HospitalsMoved += o.HospitalsMoved;
            for (int i = 0; i < Defeats.Length; i++) Defeats[i] += o.Defeats[i];
            for (int i = 0; i < ActionsByType.Length; i++) ActionsByType[i] += o.ActionsByType[i];
        }

        public override string ToString()
        {
            var by = new List<string>();
            for (int i = 0; i < ActionsByType.Length; i++) by.Add($"{(ActionType)i} {ActionsByType[i]}");
            return $"games {Games}, actions {Actions}, invariant checks {InvariantChecks}, illegal probes {IllegalProbes}\n" +
                   $"won {Won}, lost to outbreaks {Defeats[(int)Defeat.Outbreaks]}, to cubes {Defeats[(int)Defeat.Cubes]}, " +
                   $"to the player deck {Defeats[(int)Defeat.PlayerDeck]}, truncated {Truncated}\n" +
                   $"surges {Surges}, outbreaks {Outbreaks}, cures {Cures}, eradications {Eradications}, events played {EventsPlayed}, " +
                   $"placements prevented {Prevented}, hospitals moved {HospitalsMoved}\n" +
                   "actions by type: " + string.Join(", ", by);
        }
    }

    /// <summary>
    /// Plays games with random legal actions and checks the rules engine as it goes. Two random players are used:
    /// "uniform" picks any legal action; "eager" always cures when it can and often treats, builds or shares (so wins and
    /// eradications are reached). Neither is a strategy; both exist only to exercise the rules.
    /// </summary>
    public static class OutbreakValidator
    {
        /// <summary>Plays one game. Returns null if every check held, else a description of the first failure.</summary>
        public static string PlayOne(OutbreakConfig cfg, bool eager, Coverage cov, int probeEvery = 5)
        {
            var g = new OutbreakGame(cfg);
            var rng = new Rng(Rng.Mix(cfg.Seed, 0xA11CEUL));
            var legal = new List<OAction>(256);
            var taken = new List<OAction>(2048);
            string fail = OutbreakInvariants.Check(g);
            int step = 0;
            while (fail == null && !g.IsOver)
            {
                g.GetLegalActions(legal);
                OAction a = legal[rng.Next(legal.Count)];
                if (eager) a = EagerChoice(legal, rng, a);
                if (!g.Apply(a)) return $"a listed legal action was refused: {a}";
                taken.Add(a);
                cov.Actions++;
                cov.ActionsByType[(int)a.Type]++;
                fail = OutbreakInvariants.Check(g);
                cov.InvariantChecks++;
                if (fail == null && ++step % probeEvery == 0 && !g.IsOver) { fail = ProbeIllegal(g, rng); cov.IllegalProbes++; }
            }
            if (fail != null) return $"after {taken.Count} actions (turn {g.Turn}): {fail}";

            // Determinism: the same seed and actions rebuild the same final state.
            var again = new OutbreakGame(cfg);
            foreach (var a in taken) if (!again.Apply(a)) return $"replay refused {a}";
            if (again.StateHash() != g.StateHash()) return "replay reached a different state";

            cov.Games++;
            if (g.Won) cov.Won++;
            if (g.Truncated) cov.Truncated++;
            cov.Defeats[(int)g.Defeat]++;
            cov.Surges += g.SurgesDrawn;
            cov.Outbreaks += g.Outbreaks;
            cov.Cures += g.CuresDiscovered;
            cov.EventsPlayed += g.EventsPlayed;
            cov.Prevented += g.CubesPrevented;
            foreach (var e in g.Log)
            {
                if (e.Type == OEventType.Eradicated) cov.Eradications++;
                if (e.Type == OEventType.Discarded) cov.Discards++;
                if (e.Type == OEventType.HospitalBuilt && e.B >= 0) cov.HospitalsMoved++;
            }
            return null;
        }

        /// <summary>Cure whenever possible; otherwise, half the time, a random Treat/Build/Share if any; otherwise the uniform pick.</summary>
        private static OAction EagerChoice(List<OAction> legal, Rng rng, OAction uniform)
        {
            foreach (var x in legal) if (x.Type == ActionType.Cure) return x;
            if (rng.Next(2) == 0) return uniform;
            int n = 0; OAction pick = uniform;
            foreach (var x in legal)
                if (x.Type == ActionType.Treat || x.Type == ActionType.BuildHospital || x.Type == ActionType.Give || x.Type == ActionType.Take)
                    if (rng.Next(++n) == 0) pick = x;
            return pick;
        }

        /// <summary>
        /// A validation-only configuration: standard rules except that outbreaks and cube supplies never end the game,
        /// so games run until a win or the player deck runs out (reaching cures, eradication and hospital moves).
        /// </summary>
        public static OutbreakConfig Endurance(OutbreakConfig c)
        {
            var e = c.Clone();
            e.OutbreakLimit = 1000000;
            e.CubesPerStrain = 1000;
            return e;
        }

        /// <summary>
        /// Builds random actions, mostly near-misses of legal ones, and checks that each one the engine does not list
        /// is refused without changing the state.
        /// </summary>
        public static string ProbeIllegal(OutbreakGame g, Rng rng)
        {
            var legal = new List<OAction>(256);
            g.GetLegalActions(legal);
            var set = new HashSet<OAction>(legal);
            ulong h = g.StateHash();
            int types = Enum.GetValues(typeof(ActionType)).Length;
            for (int i = 0; i < 12; i++)
            {
                OAction a;
                if (legal.Count > 0 && rng.Next(2) == 0)
                {
                    var b = legal[rng.Next(legal.Count)];
                    switch (rng.Next(4))
                    {
                        case 0: a = new OAction(b.Type, rng.Next(56) - 2, b.Arg2, b.Arg3, b.Arg4, b.Mask); break;
                        case 1: a = new OAction(b.Type, b.Arg, rng.Next(56) - 2, b.Arg3, b.Arg4, b.Mask); break;
                        case 2: a = new OAction(b.Type, b.Arg, b.Arg2, rng.Next(52) - 2, b.Arg4, b.Mask); break;
                        default: a = new OAction(b.Type, b.Arg, b.Arg2, b.Arg3, b.Arg4, b.Mask ^ (1UL << rng.Next(48))); break;
                    }
                }
                else a = new OAction((ActionType)rng.Next(types), rng.Next(56) - 2, rng.Next(10) - 2, rng.Next(10) - 2, rng.Next(6) - 2);
                if (set.Contains(a)) continue;
                if (g.Apply(a)) return $"an unlisted action was accepted: {a}";
                if (g.StateHash() != h) return $"a refused action changed the state: {a}";
            }
            return null;
        }
    }
}
