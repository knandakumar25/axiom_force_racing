using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Authored roads for the Skyline Cup's third-stage revisions.</summary>
    internal static class SkylineRouteDesigns
    {
        /// <summary>Builds the revised Foundry roads from authored stations.</summary>
        internal static CourseDefinition CreateFoundry(CourseDefinition previous) => CityRouteDesigns.Create(
            previous, "Casting bridge and machinery tunnel", "Factory bypass",
            new Vector3[]
            {
                new(0, 0, -185), new(105, 0, -185), new(140, 0, -158),
                new(140, 0, -120), new(112, 0, -94), new(112, 0, -50),
                new(157, 0, -17), new(169, 5, 28), new(169, 11, 84),
                new(135, 13, 119), new(19, 13, 119), new(-107, 13, 119),
                new(-139, 16, 155), new(-137, 21, 211), new(-91, 21, 239),
                new(-16, 20, 239), new(48, 12, 207), new(78, 5, 151),
                new(101, 1, 104), new(101, -6, 53), new(73, -6, 23),
                new(-72, -6, 23), new(-112, -6, -7), new(-138, -4, -44),
                new(-138, 0, -97), new(-162, 0, -137), new(-135, 0, -185),
                new(-48, 0, -185)
            },
            24, 26, new Vector3[]
            {
                new(-132, 0, -118), new(-138, 0, -143), new(-145, 0, -162)
            },
            new (string, int, float)[]
            {
                ("Furnace Yard", 2, 0.52f), ("Casting Bridge", 10, 0.5f),
                ("Service Cut", 12, 0.56f), ("Machinery Tunnel", 20, 0.57f),
                ("Foundry Exit", 23, 0.53f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Casting bridge", 8, 12),
                new(RouteSectionKind.Tunnel, "Machinery tunnel", 19, 23),
                new(RouteSectionKind.Landmark, "Furnace yards", 1, 6),
                new(RouteSectionKind.Landmark, "Service cut", 12, 15)
            },
            System.Array.Empty<(int, float)>());

        /// <summary>Builds the revised CyberGrave roads from authored stations.</summary>
        internal static CourseDefinition CreateCyberGrave(CourseDefinition previous) => CityRouteDesigns.Create(
            previous, "Salvage yards, ridge and flooded trench", "Ridge ramp",
            new Vector3[]
            {
                new(0, 0, -176), new(98, 0, -176), new(139, 0, -147),
                new(139, 3, -102), new(112, 6, -76), new(118, 9, -28),
                new(141, 14, -1), new(150, 18, 46), new(119, 21, 86),
                new(19, 21, 86), new(-101, 21, 86), new(-149, 18, 115),
                new(-161, 15, 166), new(-122, 9, 208), new(-63, 4, 208),
                new(-24, 0, 181), new(-24, -5, 139), new(-58, -7, 101),
                new(-78, -8, 57), new(-65, -8, 22), new(-109, -8, -18),
                new(-146, -8, -55), new(-156, -4, -103), new(-157, 0, -137),
                new(-112, 0, -176), new(-44, 0, -176)
            },
            12, 16, new Vector3[]
            {
                new(-161, 14, 181), new(-135, 12, 191), new(-94, 7, 182),
                new(-54, 1, 168), new(-28, -3, 153)
            },
            new (string, int, float)[]
            {
                ("Stacked Salvage", 3, 0.57f), ("Exposed Ridge", 9, 0.55f),
                ("Ridge Split", 10, 0.53f), ("Flooded Trench", 19, 0.51f),
                ("Salvage Return", 22, 0.54f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Exposed ridge", 7, 11),
                new(RouteSectionKind.WaterLane, "Flooded salvage trench", 17, 23),
                new(RouteSectionKind.Landmark, "Stacked salvage yards", 2, 7)
            },
            new (int, float)[] { (0, 0.39f), (9, 0.43f) }, waterHeight: -3.5f);

        /// <summary>Builds the revised SpireHull roads from authored stations.</summary>
        internal static CourseDefinition CreateSpireHull(CourseDefinition previous) => CityRouteDesigns.Create(
            previous, "Alternating ramps and transit bore", "Lower transfer ramp",
            new Vector3[]
            {
                // One broad climbing sweep: a left-right chicane here was too tight to round on a 10–16% grade.
                new(0, 0, -173), new(106, 0, -173), new(138, 2, -152),
                new(150, 6, -115), new(148, 10, -75), new(140, 14, -35),
                new(156, 18, 8), new(156, 21, 49), new(123, 24, 85),
                new(-142, 24, 85), new(-177, 21, 121), new(-177, 17, 167),
                new(-138, 14, 204), new(-74, 11, 204), new(-32, 8, 174),
                new(39, 6, 174), new(75, 3, 136), new(75, 0, 89),
                new(37, -1, 62), new(37, -4, 20), new(6, -6, -12),
                new(-112, -6, -12), new(-150, -4, -45), new(-150, 0, -106),
                new(-174, 0, -140), new(-145, 0, -173), new(-44, 0, -173)
            },
            13, 18, new Vector3[]
            {
                new(-56, 8, 169), new(-31, 5, 153), new(-20, 2, 131),
                new(-13, 0, 94), new(9, -1, 65)
            },
            new (string, int, float)[]
            {
                ("Transfer Rise", 3, 0.5f), ("Open-Air Bridge", 8, 0.56f),
                ("Descent Split", 11, 0.55f), ("Transit Bore", 20, 0.62f),
                ("Spire Return", 23, 0.52f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Open-air transfer bridge", 6, 10),
                new(RouteSectionKind.Tunnel, "Transit bore", 19, 22),
                new(RouteSectionKind.Landmark, "Spire terraces", 1, 7)
            },
            new (int, float)[] { (0, 0.38f), (8, 0.43f) }, targetDistance: 1275f);

        /// <summary>Builds the revised ApexDescent roads from authored stations.</summary>
        internal static CourseDefinition CreateApexDescent(CourseDefinition previous) => CityRouteDesigns.Create(
            previous, "Fortress ridge and sweeping outer descent", "Inner descent",
            new Vector3[]
            {
                new(0, 0, -180), new(102, 0, -180), new(153, 3, -144),
                new(176, 8, -95), new(148, 13, -54), new(148, 17, -7),
                new(176, 21, 28), new(164, 23, 78), new(114, 25, 114),
                new(-67, 25, 114), new(-125, 22, 143), new(-175, 19, 181),
                new(-231, 14, 166), new(-258, 9, 116), new(-254, 5, 68),
                new(-219, 1, 34), new(-185, -4, 3), new(-104, -4, 3),
                new(-70, -4, -29), new(-70, 0, -80), new(-116, 0, -116),
                new(-146, 0, -146), new(-116, 0, -180), new(-45, 0, -180)
            },
            9, 17, new Vector3[]
            {
                new(-93, 23, 119), new(-143, 18, 106), new(-147, 12, 62),
                new(-143, 6, 23), new(-124, -2, 8)
            },
            new (string, int, float)[]
            {
                ("Mountainside", 3, 0.5f), ("Fortress Ridge", 8, 0.56f),
                ("Rock Tunnel", 17, 0.49f), ("Lower Bastion", 20, 0.57f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Fortress ridge", 7, 10),
                new(RouteSectionKind.Tunnel, "Outer rock tunnel", 15, 18),
                new(RouteSectionKind.Landmark, "Fortress walls", 7, 10),
                new(RouteSectionKind.Landmark, "Mountain cut", 11, 15)
            },
            new (int, float)[] { (0, 0.42f), (8, 0.3f) });

    }
}
