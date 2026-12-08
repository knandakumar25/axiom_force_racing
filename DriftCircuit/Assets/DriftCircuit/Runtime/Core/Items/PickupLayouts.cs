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

        private static readonly Checkpoint[] TokyoGates =
        {
            new("ITEM GATE", new(15, 0, -38), Vector3.right, 5.2f),
            new("ITEM GATE", new(-10, 0, 49), Vector3.left, 7.0f),
            new("ITEM GATE", new(-60, 0, 0), Vector3.back, 5.2f)
        };

        private static readonly Checkpoint[] ViaductGates =
        {
            new("ITEM GATE", new(18, 0, -40), Vector3.right, 6.4f),
            new("ITEM GATE", new(-10, 0, 64), Vector3.left, 7.4f),
            new("ITEM GATE", new(-65, 0, -5), Vector3.back, 6.4f)
        };

        private static readonly Checkpoint[] CyberGraveGates =
        {
            new("ITEM GATE", new(24, 0, -62), Vector3.right, 6.6f),
            new("ITEM GATE", new(-10, 0, 54), Vector3.left, 6.8f)
        };

        private static readonly Checkpoint[] SpireHullGates =
        {
            new("ITEM GATE", new(22, 0.3f, -60), Vector3.right, 6.8f),
            new("ITEM GATE", new(-10, 4.6f, 58), Vector3.left, 7.0f)
        };

        private static readonly Checkpoint[] ApexDescentGates =
        {
            new("ITEM GATE", new(22, 0.5f, -64), Vector3.right, 7.0f),
            new("ITEM GATE", new(-10, 3.4f, 60), Vector3.left, 7.2f)
        };

        private static readonly RaceItem[] RandomThree = { RaceItem.None, RaceItem.None, RaceItem.None };
        private static readonly RaceItem[] RandomTwo = { RaceItem.None, RaceItem.None };

        /// <summary>Returns the pickup planes for a circuit; empty when it has no items.</summary>
        internal static Checkpoint[] GatesFor(CourseDefinition circuit)
        {
            if (circuit == CourseDefinition.RedesignedDocks) return HarborRoute.Pickups;
            if (circuit.Design != null) return circuit.Design.Pickups;
            if (circuit == CourseDefinition.Tokyo) return TokyoGates;
            if (circuit == CourseDefinition.Viaduct) return ViaductGates;
            if (circuit == CourseDefinition.CyberGrave) return CyberGraveGates;
            if (circuit == CourseDefinition.SpireHull) return SpireHullGates;
            if (circuit == CourseDefinition.ApexDescent) return ApexDescentGates;
            if (circuit == CourseDefinition.Rustrail || circuit == CourseDefinition.Foundry)
                return System.Array.Empty<Checkpoint>();
            return Gates;
        }

        /// <summary>Returns the item each plane grants, in gate order; None means a random draw.</summary>
        internal static RaceItem[] ItemsFor(CourseDefinition circuit)
        {
            if (circuit.Design != null) return new RaceItem[circuit.Design.Pickups.Length];
            if (circuit == CourseDefinition.Tokyo || circuit == CourseDefinition.Viaduct) return RandomThree;
            if (circuit == CourseDefinition.CyberGrave || circuit == CourseDefinition.SpireHull ||
                circuit == CourseDefinition.ApexDescent) return RandomTwo;
            if (circuit == CourseDefinition.Rustrail || circuit == CourseDefinition.Foundry)
                return System.Array.Empty<RaceItem>();
            return Items;
        }
    }
}
