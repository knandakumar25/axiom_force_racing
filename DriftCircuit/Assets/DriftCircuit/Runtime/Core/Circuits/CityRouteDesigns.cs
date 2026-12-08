using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Describes geometry anchored to a span of the authored route.</summary>
    internal enum RouteSectionKind { Bridge, Tunnel, Landmark, WaterLane, BranchTunnel }

    /// <summary>Names a main or branch span by its first and last station indices.</summary>
    internal readonly struct RouteSection
    {
        public readonly RouteSectionKind Kind;
        public readonly string Name;
        public readonly int First, Last;

        /// <summary>Defines an inclusive span in travel order.</summary>
        public RouteSection(RouteSectionKind kind, string name, int first, int last)
        {
            Kind = kind;
            Name = name;
            First = first;
            Last = last;
        }
    }

    /// <summary>Stores the scenery, item planes, and water for a re-authored circuit.</summary>
    internal sealed class RouteDesign
    {
        public readonly RouteSection[] Sections;
        public readonly Checkpoint[] Pickups;
        public readonly float? WaterHeight;
        public readonly Vector3? CrossingShift;

        /// <summary>Accepts geometry and race cues derived from the circuit's authored stations.</summary>
        internal RouteDesign(RouteSection[] sections, Checkpoint[] pickups, float? waterHeight, Vector3? crossingShift)
        {
            Sections = sections;
            Pickups = pickups;
            WaterHeight = waterHeight;
            CrossingShift = crossingShift;
        }
    }

    /// <summary>Authored replacements for the second stage of the City Cup rollout.</summary>
    internal static class CityRouteDesigns
    {
        /// <summary>Builds the market, elevated transit bridge, and terminal service routes.</summary>
        internal static CourseDefinition CreateTokyo(CircuitIdentity identity) => Create(
            identity, "Market, transit bridge and baggage tunnel", "Apron service road",
            new Vector3[]
            {
                new(0, 0, -178), new(90, 0, -178), new(131, 0, -151),
                new(131, 0, -112), new(102, 0, -85), new(102, 0, -49),
                new(148, 0, -20), new(166, 1, 30), new(166, 10, 93),
                new(137, 14, 126), new(-132, 14, 126), new(-167, 9, 159),
                new(-167, 2, 218), new(-123, 0, 249), new(-45, 0, 249),
                new(20, 0, 237), new(62, 0, 208), new(62, 0, 169),
                new(23, 0, 153), new(0, 0, 151), new(0, -7, 92),
                new(0, -7, 41), new(-37, -7, 5), new(-117, -7, 5),
                new(-152, -3, -33), new(-152, 0, -76), new(-191, 0, -113),
                new(-191, 0, -146), new(-151, 0, -178), new(-46, 0, -178)
            },
            14, 19, new Vector3[]
            {
                new(-6, 0, 227), new(-20, 0, 203), new(-30, 0, 174),
                new(-19, 0, 153)
            },
            new (string, int, float)[]
            {
                ("Market", 2, 0.55f), ("Transit Bridge", 9, 0.64f),
                ("Terminal", 13, 0.53f), ("Baggage Tunnel", 21, 0.57f),
                ("Market Return", 27, 0.48f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Transit bridge", 7, 11),
                new(RouteSectionKind.Tunnel, "Baggage tunnel", 20, 24),
                new(RouteSectionKind.Landmark, "Market stalls", 1, 5),
                new(RouteSectionKind.Landmark, "Skyport terminal", 12, 17)
            },
            new (int, float)[] { (0, 0.37f), (9, 0.42f), (23, 0.58f) });

        /// <summary>Builds the stacked viaduct, floodway, and covered alternate.</summary>
        internal static CourseDefinition CreateViaduct(CircuitIdentity identity) => Create(
            identity, "Upper viaduct and floodway", "Covered service tunnel",
            new Vector3[]
            {
                new(0, 0, -175), new(112, 0, -175), new(151, 0, -146),
                new(151, 0, -91), new(161, 5, -49), new(161, 14, 22),
                new(122, 17, 51), new(-146, 17, 51), new(-191, 11, 92),
                new(-191, 4, 149), new(-160, 0, 179), new(-98, 0, 179),
                new(-76, 0, 149), new(-115, 0, 119), new(-115, 0, 87),
                new(-78, 0.08f, 65), new(-20, 0.08f, 65), new(20, 0.08f, 39),
                new(57, 0.08f, 13), new(57, 0.08f, -25), new(22, 0.08f, -53),
                new(-87, 0.08f, -53), new(-121, 0, -82), new(-121, 0, -120),
                new(-166, 0, -135), new(-134, 0, -175), new(-48, 0, -175)
            },
            15, 21, new Vector3[]
            {
                new(-30, 0, 82), new(37, 0, 82), new(101, -5, 40),
                new(107, -5, 4), new(107, -5, -55), new(63, -3, -87),
                new(-44, 0.08f, -76)
            },
            new (string, int, float)[]
            {
                ("Ward Approach", 2, 0.47f), ("Upper Viaduct", 6, 0.57f),
                ("Drainage", 13, 0.51f), ("Wards Return", 22, 0.54f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Upper viaduct", 4, 9),
                new(RouteSectionKind.WaterLane, "Floodway", 16, 21),
                new(RouteSectionKind.Landmark, "Drainage pylons", 11, 15),
                new(RouteSectionKind.BranchTunnel, "Service tunnel", 2, 6)
            },
            new (int, float)[] { (0, 0.36f), (6, 0.31f), (25, 0.68f) }, waterHeight: 0);

        /// <summary>Builds the trestle and cutting, placing the timed gate on the branch.</summary>
        internal static CourseDefinition CreateRustrail(CircuitIdentity identity) => Create(
            identity, "Hillside switchbacks and rail cutting", "Timed rail crossing",
            new Vector3[]
            {
                new(0, 0, -185), new(98, 0, -185), new(137, 0, -149),
                new(138, 0, -110), new(105, 3, -89), new(106, 8, -36),
                new(145, 13, -13), new(154, 16, 43), new(120, 17, 85),
                new(-127, 17, 85), new(-154, 13, 105), new(-190, 7, 150),
                new(-224, 1, 122), new(-182, 0, 60), new(-182, 0, 40),
                new(-182, 0, 30), new(-174, 0, 21), new(-150, 0, 25),
                new(-142, 0, 15), new(-150, 0, 1), new(-166, 0, 0),
                new(-170, 0, -10), new(-182, 0, -21), new(-182, 0, -29),
                new(-182, 0, -35), new(-191, 0, -87), new(-191, 0, -145),
                new(-149, 0, -185), new(-42, 0, -185)
            },
            14, 23, new Vector3[]
            {
                new(-188, 0, 27), new(-188, 0, -9)
            },
            new (string, int, float)[]
            {
                ("Rail Yard", 2, 0.49f), ("Trestle", 8, 0.55f),
                ("Crossing Approach", 12, 0.56f), ("Cutting Exit", 25, 0.52f)
            },
            new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Rail trestle", 6, 11),
                new(RouteSectionKind.Landmark, "Rail cutting", 23, 26),
                new(RouteSectionKind.Landmark, "Loading sidings", 0, 4)
            },
            System.Array.Empty<(int, float)>(), crossing: true);

        /// <summary>Scales the sketch to race distance, then derives triggers from the same road stations.</summary>
        internal static CourseDefinition Create(CircuitIdentity identity, string mainName, string alternateName,
            Vector3[] sketch, int fork, int rejoin, Vector3[] spur, (string Name, int Segment, float Along)[] gates,
            RouteSection[] sections, (int Segment, float Along)[] itemZones, float? waterHeight = null,
            bool crossing = false, float targetDistance = 1335f)
        {
            float length = 0f;
            for (int i = 0; i < sketch.Length; i++)
                length += Vector3.Distance(sketch[i], sketch[(i + 1) % sketch.Length]);
            float scale = targetDistance / length;
            float rise = identity == CircuitIdentity.SpireHull ? 0.9f : 1f;

            // Horizontal scaling sets the race distance. Spire's gentler rise leaves clearance at its crossing.
            Station OnRoad(Vector3 point, float width) => new(new Vector3(point.x * scale, point.y * rise, point.z * scale), width);
            var main = System.Array.ConvertAll(sketch, point => OnRoad(point, 8f));
            if (identity == CircuitIdentity.Foundry)
                for (int i = 6; i <= 9; i++)
                    main[i] = new Station(main[i].Center, 9.5f);
            if (identity == CircuitIdentity.SpireHull)
                for (int i = 1; i <= 5; i++)
                    main[i] = new Station(main[i].Center, 9.5f);
            if (identity == CircuitIdentity.CyberGrave)
            {
                for (int i = 2; i <= 6; i++)
                    main[i] = new Station(main[i].Center, 9.5f);
                for (int i = 7; i <= 11; i++)
                    main[i] = new Station(main[i].Center, main[i].Width, 5f);
                for (int i = 17; i <= 23; i++)
                    main[i] = new Station(main[i].Center, 9.5f);
            }
            var branch = new List<Station>(spur.Length + 3) { main[fork] };
            foreach (Vector3 point in spur) branch.Add(OnRoad(point, crossing ? 3.6f : 5.5f));
            branch.Add(main[rejoin]);
            branch.Add(main[rejoin + 1]);

            Checkpoint Gate(string name, int segment, float along)
            {
                Station a = main[segment], b = main[segment + 1];
                Station at = Station.Lerp(a, b, along);
                Vector3 heading = Vector3.ProjectOnPlane(b.Center - a.Center, Vector3.up);
                return new Checkpoint(name, at.Center, heading, at.Width - 0.28f);
            }

            var orderedGates = new List<Checkpoint>(gates.Length + 1);
            foreach (var gate in gates) orderedGates.Add(Gate(gate.Name, gate.Segment, gate.Along));
            orderedGates.Add(Gate("Finish", 0, 0f));
            var pickups = System.Array.ConvertAll(itemZones, zone => Gate("ITEM GATE", zone.Segment, zone.Along));
            Vector3? crossingShift = crossing
                ? (branch[1].Center + branch[2].Center) * 0.5f - (RailBarrier.Center - Vector3.up * 0.65f)
                : null;
            var design = new RouteDesign(sections, pickups, waterHeight, crossingShift);
            return CourseDefinition.Designed(identity, main, branch.ToArray(), orderedGates.ToArray(), mainName, alternateName, design);
        }
    }
}
