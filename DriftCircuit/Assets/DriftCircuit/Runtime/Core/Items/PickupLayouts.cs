using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Where each circuit's item pickup planes are and what each one grants.</summary>
    internal static class PickupLayouts
    {
        internal static readonly Checkpoint[] Gates =
        {
            new("RELAY BOOST", new(20, 0, -64), Vector3.right, 7.7f),
            new("RELAY BOOST", new(20, 0, 62), Vector3.left, 7.7f),
            new("PULSE SHIELD", new(60, 0, 62), Vector3.left, 7.7f),
            new("FLUX RIBBON", new(-20, 0, 62), Vector3.left, 7.7f),
            new("SIGNAL TAP", new(-20, 0, -64), Vector3.right, 7.7f),
            new("SLIPSTREAM LINK", new(50, 0, -64), Vector3.right, 7.7f)
        };

        internal static readonly RaceItem[] Items =
        {
            RaceItem.RelayBoost, RaceItem.RelayBoost, RaceItem.PulseShield,
            RaceItem.FluxRibbon, RaceItem.SignalTap, RaceItem.SlipstreamLink
        };

        internal static readonly Checkpoint[] TokyoGates =
        {
            new("ITEM GATE", new(15, 0, -38), Vector3.right, 5.2f),
            new("ITEM GATE", new(-10, 0, 49), Vector3.left, 7.0f),
            new("ITEM GATE", new(-60, 0, 0), Vector3.back, 5.2f)
        };

        internal static readonly Checkpoint[] ViaductGates =
        {
            new("ITEM GATE", new(18, 0, -40), Vector3.right, 6.4f),
            new("ITEM GATE", new(-10, 0, 64), Vector3.left, 7.4f),
            new("ITEM GATE", new(-65, 0, -5), Vector3.back, 6.4f)
        };

        internal static readonly Checkpoint[] CyberGraveGates =
        {
            new("ITEM GATE", new(24, 0, -62), Vector3.right, 6.6f),
            new("ITEM GATE", new(-10, 0, 54), Vector3.left, 6.8f)
        };

        internal static readonly Checkpoint[] SpireHullGates =
        {
            new("ITEM GATE", new(22, 0.3f, -60), Vector3.right, 6.8f),
            new("ITEM GATE", new(-10, 4.6f, 58), Vector3.left, 7.0f)
        };

        internal static readonly Checkpoint[] ApexDescentGates =
        {
            new("ITEM GATE", new(22, 0.5f, -64), Vector3.right, 7.0f),
            new("ITEM GATE", new(-10, 3.4f, 60), Vector3.left, 7.2f)
        };

        internal static readonly RaceItem[] RandomThree = { RaceItem.None, RaceItem.None, RaceItem.None };
        internal static readonly RaceItem[] RandomTwo = { RaceItem.None, RaceItem.None };

        /// <summary>Returns the pickup planes for a circuit; empty when it has no items.</summary>
        internal static Checkpoint[] GatesFor(CourseDefinition circuit) => CircuitProfile.For(circuit).Pickups;

        /// <summary>Returns the item each plane grants, in gate order; None means a random draw.</summary>
        internal static RaceItem[] ItemsFor(CourseDefinition circuit) => CircuitProfile.For(circuit).PickupItems;
    }
}
