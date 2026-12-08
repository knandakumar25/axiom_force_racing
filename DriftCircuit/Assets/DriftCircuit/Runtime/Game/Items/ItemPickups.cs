using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Per-kart, per-valid-lap allowances for shared Quick Race pickup planes.</summary>
    internal sealed class ItemPickups
    {
        private readonly Checkpoint[] gates;
        private readonly RaceItem[] items;
        private readonly ItemPool pool;
        private readonly int[] spentLap;
        private Vector3 previous;
        private int placementVersion = -1;

        internal ItemPickups(CourseDefinition circuit = null, ItemPool pool = null)
        {
            gates = PickupLayouts.GatesFor(circuit ?? CourseDefinition.Docks);
            items = PickupLayouts.ItemsFor(circuit ?? CourseDefinition.Docks);
            this.pool = pool;
            spentLap = new int[gates.Length];
            for (int i = 0; i < spentLap.Length; i++) spentLap[i] = -1;
        }

        /// <summary>Retry restores every allowance and discards the prior run's motion segment.</summary>
        internal void Restart()
        {
            for (int i = 0; i < spentLap.Length; i++) spentLap[i] = -1;
            placementVersion = -1;
        }

        /// <summary>Accepts forward swept passages at kart height, including fast crossings.</summary>
        internal static bool Crossed(Checkpoint gate, Vector3 from, Vector3 to)
        {
            if (!gate.Crossed(from, to))
                return false;
            float start = Vector3.Dot(from - gate.Center, gate.Forward);
            float end = Vector3.Dot(to - gate.Center, gate.Forward);
            float height = Mathf.LerpUnclamped(from.y, to.y, -start / (end - start)) - gate.Center.y;
            return height >= 0.15f && height <= 1.3f;
        }

        /// <summary>Samples only racing motion since the last placement; a full slot still spends eligibility.</summary>
        internal void Sample(Kart kart, TrialRules rules, bool isTrailing = false)
        {
            Vector3 current = kart.Body.position;
            if (placementVersion == kart.PlacementVersion && rules.Phase == TrialPhase.Racing && !kart.OutOfBounds)
            {
                for (int i = 0; i < gates.Length; i++)
                {
                    if (spentLap[i] == rules.Laps || !Crossed(gates[i], previous, current))
                        continue;
                    spentLap[i] = rules.Laps;
                    RaceItem granted = items[i] != RaceItem.None ? items[i] : (pool?.Next(isTrailing) ?? RaceItem.RelayBoost);
                    kart.CollectItem(granted);
                }
            }
            previous = current;
            placementVersion = kart.PlacementVersion;
        }
    }
}
