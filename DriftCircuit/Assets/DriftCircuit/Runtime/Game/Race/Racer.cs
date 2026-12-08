using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// One competitor and everything the race tracks for it. Players have no <see cref="Ai"/>;
    /// computer racers do. Remote online karts are not racers: they have no rules here.
    /// </summary>
    internal sealed class Racer
    {
        internal readonly Kart Kart;
        internal readonly TrialRules Rules;
        internal readonly AiDriver Ai;

        // Null when the race has no items. KNOWN BUG 1: players two to four never get one.
        internal ItemPickups Pickups;
        internal LineRenderer Shield;

        // Button edges latched by Update for exactly one physics step (players only).
        internal bool ResetRequested;
        internal bool ItemRequested;

        // Recomputed every physics step.
        internal bool OutOfBounds;
        internal bool Ready;

        /// <summary>Creates a player.</summary>
        internal Racer(Kart kart, TrialRules rules)
        {
            Kart = kart;
            Rules = rules;
        }

        /// <summary>Creates a computer racer, which keeps its own rules.</summary>
        internal Racer(AiDriver ai)
        {
            Ai = ai;
            Kart = ai.Kart;
            Rules = ai.Rules;
        }

        /// <summary>Laps and gates passed, for comparing who is ahead.</summary>
        internal int Progress => Rules.Laps * 10 + Rules.NextGate;

        /// <summary>Drops any latched buttons.</summary>
        internal void ClearRequests()
        {
            ResetRequested = false;
            ItemRequested = false;
        }
    }
}
