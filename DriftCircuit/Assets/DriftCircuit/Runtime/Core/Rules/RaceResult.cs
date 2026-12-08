using System;
using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>What one racer had achieved when the race ended.</summary>
    internal readonly struct RaceEntry
    {
        public readonly string Name;
        /// <summary>Finish time on the shared fixed-step clock; null while still racing.</summary>
        public readonly double? Time;
        /// <summary>Gates passed over all laps.</summary>
        public readonly int GatesPassed;
        /// <summary>Metres to the next gate, which separates racers with equal gate counts.</summary>
        public readonly float ToNextGate;

        /// <summary>Records one racer's finish time or progress.</summary>
        public RaceEntry(string name, double? time, int gatesPassed, float toNextGate)
        {
            Name = name;
            Time = time;
            GatesPassed = gatesPassed;
            ToNextGate = toNextGate;
        }
    }

    /// <summary>One row of the finishing order.</summary>
    internal readonly struct RaceStanding
    {
        public readonly string Name;
        public readonly int Place;
        public readonly double? Time;

        /// <summary>Creates a row.</summary>
        public RaceStanding(string name, int place, double? time)
        {
            Name = name;
            Place = place;
            Time = time;
        }
    }

    /// <summary>The finishing order of every local player and computer racer.</summary>
    internal readonly struct RaceResult
    {
        /// <summary>Rows from first to last.</summary>
        public readonly RaceStanding[] Standings;

        /// <summary>True when two or more racers finished first on the same step.</summary>
        public bool SharedFirst => Standings.Length > 1 && Standings[1].Place == 1;

        private RaceResult(RaceStanding[] standings) => Standings = standings;

        /// <summary>
        /// Orders finishers by time, then the others by gates passed and distance to the next gate.
        /// Equal finish times share a place. Otherwise equal racers keep the order they were given in.
        /// </summary>
        public static RaceResult Rank(IReadOnlyList<RaceEntry> field)
        {
            var order = new int[field.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) =>
            {
                RaceEntry left = field[a], right = field[b];
                int compared = left.Time.HasValue != right.Time.HasValue ? (left.Time.HasValue ? -1 : 1)
                    : left.Time.HasValue ? left.Time.Value.CompareTo(right.Time.Value)
                    : left.GatesPassed != right.GatesPassed ? right.GatesPassed.CompareTo(left.GatesPassed)
                    : left.ToNextGate.CompareTo(right.ToNextGate);
                return compared != 0 ? compared : a.CompareTo(b);
            });

            var standings = new RaceStanding[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                RaceEntry entry = field[order[i]];
                bool tied = i > 0 && entry.Time.HasValue && standings[i - 1].Time == entry.Time;
                standings[i] = new RaceStanding(entry.Name, tied ? standings[i - 1].Place : i + 1, entry.Time);
            }
            return new RaceResult(standings);
        }
    }
}
