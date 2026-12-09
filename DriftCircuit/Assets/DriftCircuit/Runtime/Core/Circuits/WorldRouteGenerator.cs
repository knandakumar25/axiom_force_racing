using System;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// A random number generator whose sequence this project owns. The same seed gives the same numbers
    /// on every platform and Unity version, so a generated circuit never changes under a player's
    /// saved records. (Neither <c>System.Random</c> nor <c>UnityEngine.Random</c> promises that.)
    /// </summary>
    internal sealed class SplitMix64
    {
        private ulong state;

        /// <summary>Starts a sequence from a seed.</summary>
        internal SplitMix64(ulong seed) { state = seed; }

        /// <summary>The next 64 random bits.</summary>
        internal ulong NextU64()
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>A number from 0 (included) up to 1 (excluded), using 24 bits so a float holds it exactly.</summary>
        internal float NextFloat() => (NextU64() >> 40) / (float)(1 << 24);

        /// <summary>A number between <paramref name="min"/> and <paramref name="max"/>.</summary>
        internal float Range(float min, float max) => min + (max - min) * NextFloat();
    }

    /// <summary>
    /// The shape of a generated circuit. Each style sets how curvy the lap is, how much it climbs and
    /// which structures line it, so circuits with different seeds still read as a harbour, a mountain
    /// pass or a street grid.
    /// </summary>
    internal enum RouteStyle { Harbour, Coastal, Canal, Riverside, Island, Hillside, Mountain, Desert, DenseGrid, Plateau }

    /// <summary>The route a generator produced, in the form <see cref="CityRouteDesigns.Create"/> takes.</summary>
    internal sealed class GeneratedRoute
    {
        internal Vector3[] Sketch;
        internal int Fork, Rejoin;
        internal Vector3[] Spur;
        internal (string Name, int Segment, float Along)[] Gates;
        internal RouteSection[] Sections;
        internal (int Segment, float Along)[] ItemZones;
        internal float? WaterHeight;
    }

    /// <summary>
    /// Turns a style and a seed into a closed lap with a shortcut, gates, structures and item planes.
    /// The same spec always gives the same route (the generator owns its random numbers), so the
    /// circuit's id and revision can name its records. Change anything here and every circuit it
    /// serves needs a new revision.
    /// </summary>
    internal static class WorldRouteGenerator
    {
        /// <summary>Stations on the lap. The gate, fork and section indices below assume this count.</summary>
        internal const int Stations = 28;

        /// <summary>Gate segments. All of them lie outside the span the shortcut skips.</summary>
        private static readonly int[] GateSegments = { 2, 6, 10, 25 };

        /// <summary>How a style shapes the lap: harmonic bumps in the outline, climb, and water.</summary>
        private readonly struct StyleShape
        {
            public readonly float A2, A3, A5, Climb;
            public readonly int ClimbWaves;
            public readonly bool Water;

            public StyleShape(float a2, float a3, float a5, float climb, int waves, bool water)
            {
                A2 = a2; A3 = a3; A5 = a5; Climb = climb; ClimbWaves = waves; Water = water;
            }
        }

        /// <summary>The outline and climb settings of a style.</summary>
        private static StyleShape ShapeOf(RouteStyle style) => style switch
        {
            RouteStyle.Harbour => new(0.24f, 0.10f, 0.05f, 2f, 2, true),
            RouteStyle.Coastal => new(0.20f, 0.14f, 0.05f, 9f, 2, true),
            RouteStyle.Canal => new(0.18f, 0.08f, 0.09f, 1.5f, 3, true),
            RouteStyle.Riverside => new(0.22f, 0.06f, 0.04f, 3f, 2, true),
            RouteStyle.Island => new(0.16f, 0.14f, 0.06f, 7f, 3, true),
            RouteStyle.Hillside => new(0.15f, 0.12f, 0.09f, 14f, 3, false),
            RouteStyle.Mountain => new(0.14f, 0.12f, 0.11f, 22f, 2, false),
            RouteStyle.Desert => new(0.18f, 0.08f, 0.04f, 4f, 2, false),
            RouteStyle.DenseGrid => new(0.10f, 0.04f, 0.12f, 3f, 3, false),
            _ => new(0.16f, 0.06f, 0.05f, 10f, 2, false)
        };

        /// <summary>The structures that line each style, as (kind, name, first station, last station).</summary>
        private static RouteSection[] SectionsOf(RouteStyle style) => style switch
        {
            RouteStyle.Harbour => new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Harbour bridge", 3, 8), new(RouteSectionKind.WaterLane, "Waterfront", 16, 19),
                new(RouteSectionKind.Landmark, "Container yards", 22, 26)
            },
            RouteStyle.Coastal => new RouteSection[]
            {
                new(RouteSectionKind.WaterLane, "Sea wall", 3, 7), new(RouteSectionKind.Landmark, "Cliff cut", 16, 19),
                new(RouteSectionKind.Landmark, "Waterfront terraces", 22, 26)
            },
            RouteStyle.Canal => new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "Canal bridge", 3, 8), new(RouteSectionKind.WaterLane, "Canal bank", 16, 19),
                new(RouteSectionKind.Landmark, "Old quarter", 22, 26)
            },
            RouteStyle.Riverside => new RouteSection[]
            {
                new(RouteSectionKind.Bridge, "River bridge", 3, 8), new(RouteSectionKind.WaterLane, "Riverside", 16, 19),
                new(RouteSectionKind.Landmark, "Tower blocks", 22, 26)
            },
            RouteStyle.Island => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Boulder field", 3, 8), new(RouteSectionKind.WaterLane, "Lagoon", 16, 19),
                new(RouteSectionKind.Landmark, "Cliff cut", 22, 26)
            },
            RouteStyle.Hillside => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Old quarter", 3, 8), new(RouteSectionKind.Bridge, "Hill viaduct", 16, 19),
                new(RouteSectionKind.Landmark, "Stone walls", 22, 26)
            },
            RouteStyle.Mountain => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Boulder field", 3, 8), new(RouteSectionKind.Tunnel, "Mountain tunnel", 16, 19),
                new(RouteSectionKind.Landmark, "Cliff cut", 22, 26)
            },
            RouteStyle.Desert => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Boulder field", 3, 8), new(RouteSectionKind.Landmark, "Market lanes", 16, 19),
                new(RouteSectionKind.Landmark, "Stone walls", 22, 26)
            },
            RouteStyle.DenseGrid => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Tower blocks", 3, 8), new(RouteSectionKind.Tunnel, "Underpass", 16, 19),
                new(RouteSectionKind.Landmark, "Market lanes", 22, 26)
            },
            _ => new RouteSection[]
            {
                new(RouteSectionKind.Landmark, "Stone walls", 3, 8), new(RouteSectionKind.Bridge, "Gorge bridge", 16, 19),
                new(RouteSectionKind.Landmark, "Boulder field", 22, 26)
            }
        };

        /// <summary>The four timed gate names of a style, in lap order.</summary>
        private static string[] GateNamesOf(RouteStyle style) => style switch
        {
            RouteStyle.Harbour => new[] { "Pier", "Quay", "Bridge Approach", "Cargo Exit" },
            RouteStyle.Coastal => new[] { "Headland", "Sea Wall", "Cliff Bend", "Bay Exit" },
            RouteStyle.Canal => new[] { "Lock", "Canal Bridge", "Old Quarter", "Water Gate" },
            RouteStyle.Riverside => new[] { "Embankment", "River Bridge", "Promenade", "Weir Exit" },
            RouteStyle.Island => new[] { "Beach Road", "Lagoon", "Crater Rim", "Reef Exit" },
            RouteStyle.Hillside => new[] { "Lower Hairpin", "Terraces", "Summit", "Descent Exit" },
            RouteStyle.Mountain => new[] { "Foothills", "Pass", "Ridge", "Valley Exit" },
            RouteStyle.Desert => new[] { "Dunes", "Bazaar", "Ruins", "Oasis Exit" },
            RouteStyle.DenseGrid => new[] { "Avenue", "Plaza", "Underpass", "Skyline Exit" },
            _ => new[] { "Steppe", "Gorge", "Mesa", "Canyon Exit" }
        };

        /// <summary>
        /// Builds the route for a spec. The outline is a closed curve around the origin whose radius is
        /// shaped by three seeded harmonics, so it cannot cross itself; it is pinned to a circle at the
        /// start line so every circuit starts on a straight facing +x like the hand-built ones.
        /// </summary>
        internal static GeneratedRoute Generate(WorldCircuitSpec spec)
        {
            StyleShape shape = ShapeOf(spec.Style);
            var rng = new SplitMix64(spec.Seed);
            float p2 = rng.Range(0f, 6.2832f), p3 = rng.Range(0f, 6.2832f), p5 = rng.Range(0f, 6.2832f);
            float k = rng.Range(0.7f, 1.3f);
            float sx = rng.Range(0.85f, 1.25f), sz = rng.Range(0.85f, 1.25f);
            float climbPhase = rng.Range(0f, 6.2832f);
            // Spread the strengths 60-140 % of the style value so two circuits of one style differ.
            float a2 = shape.A2 * rng.Range(0.6f, 1.4f) * k, a3 = shape.A3 * rng.Range(0.6f, 1.4f), a5 = shape.A5 * rng.Range(0.6f, 1.4f);
            int fork = 13 + (int)(rng.NextU64() % 3UL);

            var sketch = new Vector3[Stations];
            const float radius = 200f;
            for (int i = 0; i < Stations; i++)
            {
                double phi = 2.0 * Math.PI * i / Stations;
                double theta = phi - Math.PI / 2.0;
                // The window is 0 at the start line and 1 opposite it, so the start stays a plain circle.
                double window = Math.Sin(phi / 2.0) * Math.Sin(phi / 2.0);
                double bump = a2 * Math.Cos(2 * phi + p2) + a3 * Math.Cos(3 * phi + p3) + a5 * Math.Cos(5 * phi + p5);
                double r = radius * (1.0 + window * bump);
                double climb = shape.Climb * window * (0.5 + 0.5 * Math.Sin(shape.ClimbWaves * phi + climbPhase));
                sketch[i] = new Vector3((float)(r * Math.Cos(theta) * sx), (float)climb, (float)(r * Math.Sin(theta) * sz));
            }

            // Try the fork positions and spans that keep every gate off the skipped stretch, and keep the
            // one where the shortcut saves the most. A bulging outline can leave a plain chord no shorter
            // than the road it replaces. The random draw above still picks where the search starts, so
            // that equal-length ties do not all fall on the same station.
            int baseFork = fork, rejoin = fork + 7;
            Vector3[] spur = null;
            float bestRatio = float.MaxValue;
            for (int offset = 0; offset < 3; offset++)
                for (int span = 6; span <= 9; span++)
                {
                    int f = 13 + (baseFork - 13 + offset) % 3, r = f + span;
                    if (r + 1 >= GateSegments[3]) continue;
                    Vector3 from = sketch[f], to = sketch[r];
                    var candidate = new[] { Clear(Vector3.Lerp(from, to, 1f / 3f), sketch), Clear(Vector3.Lerp(from, to, 2f / 3f), sketch) };
                    float shortcut = Vector3.Distance(from, candidate[0]) + Vector3.Distance(candidate[0], candidate[1]) + Vector3.Distance(candidate[1], to);
                    float skipped = 0f;
                    for (int i = f; i < r; i++) skipped += Vector3.Distance(sketch[i], sketch[i + 1]);
                    if (shortcut / skipped < bestRatio - 1e-4f)
                    {
                        bestRatio = shortcut / skipped;
                        spur = candidate;
                        fork = f;
                        rejoin = r;
                    }
                }

            string[] names = GateNamesOf(spec.Style);
            var gates = new (string, int, float)[GateSegments.Length];
            for (int i = 0; i < gates.Length; i++)
                gates[i] = (names[i], GateSegments[i], 0.5f);

            return new GeneratedRoute
            {
                Sketch = sketch, Fork = fork, Rejoin = rejoin, Spur = spur, Gates = gates,
                Sections = SectionsOf(spec.Style),
                ItemZones = new (int, float)[] { (4, 0.45f), (8, 0.55f), (24, 0.5f) },
                // Water sits just under the road so the lane sections read as bridges and embankments.
                WaterHeight = shape.Water ? -0.35f : null
            };
        }

        /// <summary>Gap, in sketch units, kept between a shortcut point and the main road.</summary>
        private const float ShortcutClearance = 34f;

        /// <summary>
        /// Moves a shortcut point toward the lap's centre, 5 % at a time, until it is at least
        /// <see cref="ShortcutClearance"/> from every main-road segment. The outline is star-shaped around
        /// the centre, so the point moves into open ground and cannot end up on the far side of the road.
        /// </summary>
        private static Vector3 Clear(Vector3 point, Vector3[] loop)
        {
            for (int step = 0; step < 40 && DistanceToLoop(point, loop) < ShortcutClearance; step++)
                point = new Vector3(point.x * 0.95f, point.y, point.z * 0.95f);
            return point;
        }

        /// <summary>Flat distance from a point to the closed polyline of the main road.</summary>
        private static float DistanceToLoop(Vector3 point, Vector3[] loop)
        {
            float best = float.MaxValue;
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 a = new(loop[i].x, loop[i].z), b = new(loop[(i + 1) % loop.Length].x, loop[(i + 1) % loop.Length].z);
                Vector2 p = new(point.x, point.z), ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        /// <summary>Builds the playable course for a spec through the shared route-design path.</summary>
        internal static CourseDefinition Build(WorldCircuitSpec spec)
        {
            GeneratedRoute route = Generate(spec);
            return CityRouteDesigns.Create(spec.Identity, spec.MainName, spec.ShortcutName, route.Sketch, route.Fork,
                route.Rejoin, route.Spur, route.Gates, route.Sections, route.ItemZones, route.WaterHeight,
                crossing: false, targetDistance: spec.LengthMeters);
        }
    }
}
