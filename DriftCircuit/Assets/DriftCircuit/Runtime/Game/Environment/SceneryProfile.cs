using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>
    /// The scenery choices of each circuit, keyed by circuit id so that every layout of a circuit is
    /// dressed alike. Placements are in course coordinates; those that would cover a road are dropped
    /// by the track builder.
    /// </summary>
    internal sealed class SceneryProfile
    {
        /// <summary>Which families of planting and distant buildings surround the circuit.</summary>
        internal bool City, Industrial, Upland;
        /// <summary>For city circuits: the tree row's z, and how far behind it the pavement runs.</summary>
        internal int StreetZ, PavementOffset;
        /// <summary>Model of the industrial skyline.</summary>
        internal string Skyline = "foundry-wall";
        /// <summary>Scatter rocks among the plants.</summary>
        internal bool Rocky;
        /// <summary>A patched yard instead of scattered plants.</summary>
        internal bool PavedYard;
        /// <summary>Keeps the strip with the market stalls free of plants.</summary>
        internal bool MarketStrip;
        /// <summary>Props placed beside the road.</summary>
        internal TrialScenery.Placement[] Dressing = System.Array.Empty<TrialScenery.Placement>();

        private static readonly SceneryProfile Plain = new();

        private static readonly Dictionary<string, SceneryProfile> ById = BuildTable();

        /// <summary>The scenery choices for a circuit; plain countryside for an unknown one.</summary>
        internal static SceneryProfile For(CourseDefinition circuit)
        {
            if (ById.TryGetValue(circuit.Id, out SceneryProfile profile)) return profile;
            if (!WorldCircuits.TryGet(circuit.Id, out WorldCircuitSpec world)) return Plain;
            return ById[circuit.Id] = OfStyle(world.Style);
        }

        /// <summary>
        /// Scenery of a World Tour circuit, by the style of its road. Props are listed in course
        /// coordinates but the roadside placer only reads their model and size, so the positions are zero.
        /// </summary>
        private static SceneryProfile OfStyle(RouteStyle style)
        {
            TrialScenery.Placement[] Props(params (string Model, float X, float Y, float Z)[] items) =>
                System.Array.ConvertAll(items, item => new TrialScenery.Placement(item.Model, 0, 0, item.X, item.Y, item.Z));
            return style switch
            {
                RouteStyle.Harbour => new() { PavedYard = true, Dressing = Props(("freight", 12, 6, 7), ("pallet", 5, 1.4f, 5), ("freight", 9, 4, 5)) },
                RouteStyle.Coastal => new() { Upland = true, Rocky = true, Dressing = Props(("rock", 6, 4, 6), ("retaining-wall", 12, 4, 3)) },
                RouteStyle.Canal => new() { City = true, StreetZ = 30, PavementOffset = 5, Dressing = Props(("shop", 6, 4, 6), ("office", 9, 10, 8)) },
                RouteStyle.Riverside => new() { City = true, StreetZ = 30, PavementOffset = 5, Dressing = Props(("office", 9, 14, 8), ("shop", 6, 4, 6)) },
                RouteStyle.Island => new() { Upland = true, Dressing = Props(("rock", 7, 5, 7), ("scrub", 4, 2, 4)) },
                RouteStyle.Hillside => new() { Upland = true, Dressing = Props(("shop", 6, 4, 6), ("retaining-wall", 12, 4, 3)) },
                RouteStyle.Mountain => new() { Upland = true, Rocky = true, Dressing = Props(("rock", 8, 6, 8), ("retaining-wall", 14, 5, 3)) },
                RouteStyle.Desert => new() { Rocky = true, Dressing = Props(("rock", 7, 4, 7), ("shop", 6, 4, 6)) },
                RouteStyle.DenseGrid => new() { City = true, StreetZ = 40, PavementOffset = 4, Dressing = Props(("office", 9, 18, 8), ("office", 8, 12, 8)) },
                _ => new() { Upland = true, Rocky = true, Dressing = Props(("rock", 8, 5, 8), ("castle-wall", 14, 8, 4)) }
            };
        }

        /// <summary>One entry per circuit.</summary>
        private static Dictionary<string, SceneryProfile> BuildTable() =>
            new()
            {
                [CircuitIdentity.Tokyo.Id] = new()
                {
                    City = true, StreetZ = 30, PavementOffset = 5, MarketStrip = true
                },
                [CircuitIdentity.Viaduct.Id] = new()
                {
                    City = true, StreetZ = 40, PavementOffset = 4
                },
                [CircuitIdentity.Docks.Id] = new()
                {
                    PavedYard = true,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("pallet", 59, -45, 6, 1.4f, 5, 15),
                        new("freight", 27, -48, 9, 4, 4, 90),
                        new("freight", 13, 31, 12, 7, 7),
                        new("freight", 27, 32, 12, 6, 7),
                        new("freight", 41, 34, 12, 5, 7),
                        new("freight", -76, -10, 4.4f, 5.5f, 9),
                        new("freight", -76, -20, 4.4f, 4f, 9),
                        new("pallet", -76, -4, 3.1f, 1f, 3.8f)
                    }
                },
                [CircuitIdentity.Rustrail.Id] = new()
                {
                    Industrial = true,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("pipe", 22, -55, 14, 9, 6, 90),
                        new("vent", 66, -28, 8, 7, 10),
                        new("freight", 65, 24, 8, 5, 9, 90),
                        new("pipe", 28, 57, 18, 10, 7),
                        new("vent", -102, 1, 6, 6, 10),
                        new("freight", -103, -28, 5, 6, 12),
                        new("vent", -25, -11, 9, 7, 14)
                    }
                },
                [CircuitIdentity.Foundry.Id] = new()
                {
                    Industrial = true,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("foundry-wall", 22, -51, 15, 13, 5),
                        new("foundry-wall", 48, -38, 17, 16, 8, 20),
                        new("foundry-wall", 57, 0, 8, 18, 24, 90),
                        new("foundry-wall", 29, 41, 17, 16, 7, 180),
                        new("pipe", -12, 41, 20, 11, 8, 180),
                        new("vent", -101, 0, 5, 7, 10),
                        new("pipe", -102, -28, 5, 5, 12, 90)
                    }
                },
                [CircuitIdentity.CyberGrave.Id] = new()
                {
                    Industrial = true, Skyline = "salvage", Rocky = true,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("salvage", 20, -48, 13, 7, 5, 15),
                        new("scrap-bin", 58, -27, 9, 8, 8, 30),
                        new("salvage", 58, 9, 10, 6, 8, 160),
                        new("scrap-bin", 28, 37, 12, 8, 10),
                        new("salvage", -21, 35, 12, 7, 6, 135),
                        new("scrap-bin", -87, -2, 6, 7, 11),
                        new("salvage", -87, -23, 5, 6, 9, 90)
                    }
                },
                [CircuitIdentity.SpireHull.Id] = new()
                {
                    City = true, StreetZ = 40, PavementOffset = 4,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("spire", 19, -42, 8, 24, 8),
                        new("spire", 41, -38, 10, 32, 9),
                        new("spire", 57, 6, 8, 36, 10),
                        new("spire", 29, 37, 10, 27, 10),
                        new("spire", -13, 38, 11, 33, 11),
                        new("spire", -34, -4, 9, 20, 10),
                        new("spire", -101, -12, 7, 18, 8)
                    }
                },
                [CircuitIdentity.ApexDescent.Id] = new()
                {
                    Upland = true, Rocky = true,
                    Dressing = new TrialScenery.Placement[]
                    {
                        new("keep", 20, -45, 10, 19, 9),
                        new("castle-wall", 36, -44, 15, 12, 4),
                        new("keep", 58, 5, 9, 22, 9),
                        new("castle-wall", 24, 43, 18, 12, 5),
                        new("keep", -12, 42, 9, 18, 8),
                        new("castle-wall", -99, -6, 6, 11, 21, 90),
                        new("keep", -41, -11, 7, 14, 7)
                    }
                }
            };
    }
}
