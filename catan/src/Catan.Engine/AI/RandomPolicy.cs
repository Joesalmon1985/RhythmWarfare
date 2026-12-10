using System.Collections.Generic;
using Catan.Core;

namespace Catan.AI
{
    /// <summary>
    /// Picks legal actions at random, with a light bias so games terminate: it builds when it can,
    /// ends its turn often instead of cycling maritime trades, and only occasionally proposes a 1-for-1 trade.
    /// </summary>
    public sealed class RandomPolicy : IPolicy
    {
        private Rng _rng;
        private readonly List<GameAction> _builds = new List<GameAction>();
        public string Name => "Random";

        public void Reset(int seat, int players, ulong seed) { _rng = new Rng(Rng.Mix(seed, 0x52414E44UL + (ulong)seat)); }

        public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
        {
            explanation = null;
            if (_rng == null) _rng = new Rng(1);
            if (obs.Phase == Phase.Main)
            {
                _builds.Clear();
                foreach (var a in legal)
                    if (a.Type == ActionType.PlaceSettlement || a.Type == ActionType.BuildCity || a.Type == ActionType.PlaceRoad || a.Type == ActionType.BuyDevCard)
                        _builds.Add(a);
                if (_builds.Count > 0 && _rng.NextDouble() < 0.8) return _builds[_rng.Next(_builds.Count)];
                if (obs.CanProposeTrade && _rng.NextDouble() < 0.05)
                {
                    var hand = obs.Hand[obs.Me];
                    int g = _rng.Next(5), w = _rng.Next(5);
                    if (g != w && hand[g] > 0)
                    {
                        var give = new int[5]; var get = new int[5]; give[g] = 1; get[w] = 1;
                        return GameAction.Propose(give, get);
                    }
                }
                if (_rng.NextDouble() < 0.5) return GameAction.Simple(ActionType.EndTurn);
            }
            return legal[_rng.Next(legal.Count)];
        }
    }
}
