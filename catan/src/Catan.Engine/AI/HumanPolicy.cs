using System;
using System.Collections.Generic;
using Catan.Core;

namespace Catan.AI
{
    /// <summary>
    /// Marks a seat played by a person. It never chooses: whoever runs the game (the viewer's PlaybackSession)
    /// waits on this seat and passes the person's action to the engine, which checks it like any other.
    /// </summary>
    public sealed class HumanPolicy : IPolicy
    {
        public string Name => "human";
        public void Reset(int seat, int players, ulong seed) { }
        public GameAction Choose(Observation obs, IReadOnlyList<GameAction> legal, out string explanation)
            => throw new InvalidOperationException("A human seat must be played through PlaybackSession.ApplyHuman.");
    }
}
