using System;
using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>What lies under and around a circuit's road.</summary>
    internal enum GroundKind { Landscape, Quay, OpenHarbor }

    /// <summary>A straight road section of an earlier layout where a Flux Ribbon may be dropped.</summary>
    internal readonly struct RibbonStraight
    {
        private readonly float z, halfWidth;
        private readonly float? height;
        private readonly Vector2[] spans;

        /// <summary>Height at which a patch dropped here is laid.</summary>
        internal readonly float PatchHeight;

        /// <param name="z">The straight's centre line.</param>
        /// <param name="halfWidth">How far from the centre line still counts.</param>
        /// <param name="spans">Allowed ranges along x, each as (from, to).</param>
        /// <param name="height">Road height a kart must be within 1.4 m of; null for any height.</param>
        internal RibbonStraight(float z, float halfWidth, Vector2[] spans, float? height = null, float patchHeight = 0f)
        {
            this.z = z;
            this.halfWidth = halfWidth;
            this.spans = spans;
            this.height = height;
            PatchHeight = patchHeight;
        }

        /// <summary>True when a kart at this position is on the straight.</summary>
        internal bool Holds(Vector3 position)
        {
            if (spans == null || Mathf.Abs(position.z - z) > halfWidth ||
                (height.HasValue && Mathf.Abs(position.y - height.Value) >= 1.4f))
                return false;
            foreach (Vector2 span in spans)
                if (position.x >= span.x && position.x <= span.y) return true;
            return false;
        }
    }

    /// <summary>
    /// The settings that differ from one circuit layout to another, so that game code asks what a
    /// layout needs instead of which layout it is. The table lists the layouts built by hand; every
    /// designed (served) layout takes its settings from its own route design.
    /// </summary>
    internal sealed class CircuitProfile
    {
        /// <summary>Item pickup planes; empty when the circuit has no items.</summary>
        internal Checkpoint[] Pickups = PickupLayouts.Gates;
        /// <summary>The item each plane grants, in plane order; None means a random draw.</summary>
        internal RaceItem[] PickupItems = PickupLayouts.Items;
        /// <summary>Pickups draw from a random pool. Stratos Docks grants fixed items instead.</summary>
        internal bool RandomItems = true;
        /// <summary>Straights for ribbons on the hand-built layouts; designed layouts search their own road.</summary>
        internal RibbonStraight EastRibbon, WestRibbon;
        /// <summary>Where the timed rail crossing sits; null when there is none.</summary>
        internal Vector3? CrossingShift;
        /// <summary>Computer racers weigh taking the crossing against going round.</summary>
        internal bool AiChoosesCrossing;
        /// <summary>Computer racers hold more speed along the south waterfront.</summary>
        internal bool AiRunsWaterfront;
        /// <summary>Height of water the chase camera can go under; null when there is none.</summary>
        internal float? WaterHeight;
        internal GroundKind Ground = GroundKind.Landscape;
        /// <summary>No visible sun and soft shadows.</summary>
        internal bool Overcast;
        /// <summary>The service tunnel gets its own lamps.</summary>
        internal bool LightsServiceTunnel;
        /// <summary>The outer guard opens early where the ridge branch peels away.</summary>
        internal bool RidgeEntry;
        /// <summary>The road markings show where the outer descent merges back.</summary>
        internal bool MarksOuterMerge;

        private static readonly Dictionary<CourseDefinition, CircuitProfile> Profiles = BuildTable();

        /// <summary>The settings of one layout.</summary>
        internal static CircuitProfile For(CourseDefinition circuit)
        {
            if (!Profiles.TryGetValue(circuit, out CircuitProfile profile))
                Profiles[circuit] = profile = FromDesign(circuit);
            return profile;
        }

        /// <summary>Settings a designed layout states in its own route design.</summary>
        private static CircuitProfile FromDesign(CourseDefinition circuit)
        {
            RouteDesign design = circuit.Design
                ?? throw new InvalidOperationException($"No profile for the hand-built layout {circuit.Name}.");
            return new CircuitProfile
            {
                Pickups = design.Pickups,
                PickupItems = new RaceItem[design.Pickups.Length],
                CrossingShift = design.CrossingShift,
                AiChoosesCrossing = design.CrossingShift.HasValue,
                WaterHeight = design.WaterHeight,
                RandomItems = circuit.Id != CircuitIdentity.Docks.Id,
                // A World Tour circuit states its own weather; the Viaduct is the one overcast Axiom Force circuit.
                Overcast = WorldCircuits.TryGet(circuit.Id, out WorldCircuitSpec world)
                    ? world.Overcast : circuit.Id == CircuitIdentity.Viaduct.Id
            };
        }

        /// <summary>Shorthand for one allowed range along x.</summary>
        private static Vector2[] Span(float from, float to) => new[] { new Vector2(from, to) };

        /// <summary>Shorthand for two allowed ranges along x.</summary>
        private static Vector2[] Spans(float a, float b, float c, float d) =>
            new[] { new Vector2(a, b), new Vector2(c, d) };

        /// <summary>Settings of the layouts that were built by hand.</summary>
        private static Dictionary<CourseDefinition, CircuitProfile> BuildTable()
        {
            Checkpoint[] none = Array.Empty<Checkpoint>();
            RaceItem[] nothing = Array.Empty<RaceItem>();
            RibbonStraight docksEast = new(-64f, 4.5f, Spans(-50f, -20f, 20f, 50f));
            RibbonStraight docksWest = new(62f, 4.5f, Span(-40f, 30f));
            Vector3 grid = HarborRoute.Main[0].Center, bridge = HarborRoute.Main[9].Center;
            return new Dictionary<CourseDefinition, CircuitProfile>
            {
                [CourseDefinition.Tokyo] = new()
                {
                    Pickups = PickupLayouts.TokyoGates, PickupItems = PickupLayouts.RandomThree,
                    EastRibbon = new(-38f, 3.5f, Spans(-45f, -18f, 8f, 22f)),
                    WestRibbon = new(49f, 4f, Span(-42f, 26f))
                },
                [CourseDefinition.Viaduct] = new()
                {
                    Pickups = PickupLayouts.ViaductGates, PickupItems = PickupLayouts.RandomThree,
                    EastRibbon = new(-40f, 4f, Spans(-48f, -18f, 8f, 30f)),
                    WestRibbon = new(64f, 4.2f, Span(-40f, 28f)),
                    Overcast = true, LightsServiceTunnel = true
                },
                [CourseDefinition.Docks] = new()
                {
                    RandomItems = false, EastRibbon = docksEast, WestRibbon = docksWest,
                    Ground = GroundKind.Quay, AiRunsWaterfront = true
                },
                [CourseDefinition.RedesignedDocks] = new()
                {
                    Pickups = HarborRoute.Pickups, RandomItems = false,
                    EastRibbon = new(grid.z, 4.5f, Spans(-95f, -24f, 24f, 75f), grid.y),
                    WestRibbon = new(bridge.z, 4.5f, Span(-128f, 125f), bridge.y, bridge.y),
                    WaterHeight = HarborRoute.WaterHeight, Ground = GroundKind.OpenHarbor
                },
                [CourseDefinition.Rustrail] = new()
                {
                    Pickups = none, PickupItems = nothing, EastRibbon = docksEast, WestRibbon = docksWest,
                    CrossingShift = Vector3.zero, AiChoosesCrossing = true
                },
                [CourseDefinition.Foundry] = new()
                {
                    Pickups = none, PickupItems = nothing, EastRibbon = docksEast, WestRibbon = docksWest,
                    CrossingShift = Vector3.zero
                },
                [CourseDefinition.CyberGrave] = new()
                {
                    Pickups = PickupLayouts.CyberGraveGates, PickupItems = PickupLayouts.RandomTwo,
                    EastRibbon = new(-62f, 4f, Spans(-42f, -18f, 18f, 46f)),
                    WestRibbon = new(54f, 4.2f, Span(-38f, 40f)),
                    RidgeEntry = true
                },
                [CourseDefinition.SpireHull] = new()
                {
                    Pickups = PickupLayouts.SpireHullGates, PickupItems = PickupLayouts.RandomTwo,
                    EastRibbon = new(-60f, 4f, Spans(-42f, -18f, 18f, 44f)),
                    WestRibbon = new(58f, 4.2f, Span(-38f, 38f))
                },
                [CourseDefinition.ApexDescent] = new()
                {
                    Pickups = PickupLayouts.ApexDescentGates, PickupItems = PickupLayouts.RandomTwo,
                    EastRibbon = new(-64f, 4f, Spans(-42f, -18f, 18f, 44f)),
                    WestRibbon = new(60f, 4.2f, Span(-38f, 38f)),
                    MarksOuterMerge = true
                }
            };
        }
    }
}
