using System;
using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>The light and weather of a generated circuit.</summary>
    internal enum WorldMood { Day, Golden, Dusk, Night, Overcast }

    /// <summary>
    /// Sky, light and ground colours of a circuit. Core cannot name the Game assembly's look type, so
    /// this plain copy carries the numbers across.
    /// </summary>
    internal readonly struct WorldLook
    {
        public readonly uint Sky, Horizon, Sun, Ground;
        public readonly float Pitch, Yaw, Intensity, Haze, Relief;

        internal WorldLook(uint sky, uint horizon, uint sun, uint ground, float pitch, float yaw,
            float intensity, float haze, float relief)
        {
            Sky = sky; Horizon = horizon; Sun = sun; Ground = ground;
            Pitch = pitch; Yaw = yaw; Intensity = intensity; Haze = haze; Relief = relief;
        }
    }

    /// <summary>
    /// One World Tour circuit as data: where it is, what it looks like and the seed its road grows
    /// from. Everything else (road, gates, structures, items, look) follows from these fields.
    /// </summary>
    internal sealed class WorldCircuitSpec
    {
        internal readonly string Id, Name, City;
        internal readonly CourseDefinition.Cup Cup;
        internal readonly RouteStyle Style;
        internal readonly WorldMood Mood;
        internal readonly ulong Seed;
        internal readonly float LengthMeters;
        internal readonly CircuitIdentity Identity;

        /// <param name="id">Stable id for record files, account documents and rooms; never changes.</param>
        /// <param name="name">Name shown in menus.</param>
        /// <param name="city">The real-world city the circuit takes its look from.</param>
        /// <param name="cup">The regional cup it belongs to.</param>
        /// <param name="style">The shape family of the road.</param>
        /// <param name="mood">Time of day and weather.</param>
        /// <param name="seed">Seed of the route. Changing it, or the generator, needs a new revision.</param>
        internal WorldCircuitSpec(string id, string name, string city, CourseDefinition.Cup cup,
            RouteStyle style, WorldMood mood, ulong seed)
        {
            Id = id;
            Name = name;
            City = city;
            Cup = cup;
            Style = style;
            Mood = mood;
            Seed = seed;
            // 1240 to 1510 m: the existing circuits run 1335 m, and the shortest lap stays a real lap.
            LengthMeters = 1240f + (seed % 7UL) * 45f;
            Identity = new CircuitIdentity(id, name, WorldCircuits.Revision, cup);
        }

        /// <summary>Label of the main route in Race Setup.</summary>
        internal string MainName => City + " main road";

        /// <summary>Label of the shortcut in Race Setup.</summary>
        internal string ShortcutName => "Back-street shortcut";

        /// <summary>True for the moods that hide the sun and soften shadows.</summary>
        internal bool Overcast => Mood == WorldMood.Overcast;

        /// <summary>Sky and light of the circuit: the mood sets the sky, the style sets the ground.</summary>
        internal WorldLook Look
        {
            get
            {
                (uint sky, uint horizon, uint sun, float pitch, float intensity, float haze) = Mood switch
                {
                    WorldMood.Golden => (0x7388a4u, 0xe5bd8du, 0xffcd92u, 28f, 1.55f, 0.0048f),
                    WorldMood.Dusk => (0x434767u, 0xd09068u, 0xffad73u, 19f, 1.45f, 0.0065f),
                    WorldMood.Night => (0x303a65u, 0x969db3u, 0xb3c7ffu, 18f, 1.15f, 0.005f),
                    WorldMood.Overcast => (0x818fa0u, 0xc9d1ceu, 0xf1f5ffu, 61f, 0.95f, 0.006f),
                    _ => (0x438fc1u, 0xc9e1dcu, 0xffebbbu, 53f, 1.65f, 0.0039f)
                };
                (uint ground, float relief) = Style switch
                {
                    RouteStyle.Harbour => (0x6b766eu, 9f),
                    RouteStyle.Coastal => (0x7c8a6au, 22f),
                    RouteStyle.Canal => (0x66746au, 9f),
                    RouteStyle.Riverside => (0x62784fu, 12f),
                    RouteStyle.Island => (0x6f8f5au, 20f),
                    RouteStyle.Hillside => (0x5f7a52u, 30f),
                    RouteStyle.Mountain => (0x777a7au, 45f),
                    RouteStyle.Desert => (0xb09a6au, 14f),
                    RouteStyle.DenseGrid => (0x696f61u, 12f),
                    _ => (0x8a7d62u, 18f)
                };
                // Spread the sun's heading over 120 degrees by seed so neighbours do not share shadows.
                float yaw = -60f + (Seed % 120UL);
                return new WorldLook(sky, horizon, sun, ground, pitch, yaw, intensity, haze, relief);
            }
        }
    }

    /// <summary>
    /// The World Tour: eight regional cups of five generated circuits each. The table below is the
    /// only place a circuit is listed; routes come from <see cref="WorldRouteGenerator"/>.
    /// </summary>
    internal static class WorldCircuits
    {
        /// <summary>
        /// Revision of every World Tour circuit. Raise it, for all circuits, whenever the generator
        /// changes what it produces; records of the old layout then stay under the old revision.
        /// </summary>
        internal const int Revision = 1;

        private static WorldCircuitSpec S(string id, string name, string city, CourseDefinition.Cup cup,
            RouteStyle style, WorldMood mood, ulong seed) => new(id, name, city, cup, style, mood, seed);

        /// <summary>Every World Tour circuit, cup by cup, in menu order.</summary>
        internal static readonly WorldCircuitSpec[] Specs =
        {
            // Europe
            S("monaco-harbour-hairpins", "Monaco Harbour Hairpins", "Monaco", CourseDefinition.Cup.Europe, RouteStyle.Harbour, WorldMood.Day, 1011),
            S("amalfi-coast-road", "Amalfi Coast Road", "Amalfi", CourseDefinition.Cup.Europe, RouteStyle.Coastal, WorldMood.Golden, 1012),
            S("eifel-forest-ring", "Eifel Forest Ring", "Eifel", CourseDefinition.Cup.Europe, RouteStyle.Mountain, WorldMood.Overcast, 1013),
            S("lisbon-tram-hills", "Lisbon Tram Hills", "Lisbon", CourseDefinition.Cup.Europe, RouteStyle.Hillside, WorldMood.Golden, 1014),
            S("edinburgh-old-town-run", "Edinburgh Old Town Run", "Edinburgh", CourseDefinition.Cup.Europe, RouteStyle.Hillside, WorldMood.Overcast, 1015),
            // North America
            S("new-york-avenue-grid", "New York Avenue Grid", "New York", CourseDefinition.Cup.NorthAmerica, RouteStyle.DenseGrid, WorldMood.Day, 1021),
            S("pacific-coast-highway", "Pacific Coast Highway", "Big Sur", CourseDefinition.Cup.NorthAmerica, RouteStyle.Coastal, WorldMood.Dusk, 1022),
            S("mexico-city-zocalo", "Mexico City Zocalo", "Mexico City", CourseDefinition.Cup.NorthAmerica, RouteStyle.DenseGrid, WorldMood.Golden, 1023),
            S("vancouver-seawall", "Vancouver Seawall", "Vancouver", CourseDefinition.Cup.NorthAmerica, RouteStyle.Harbour, WorldMood.Overcast, 1024),
            S("chicago-riverwalk", "Chicago Riverwalk", "Chicago", CourseDefinition.Cup.NorthAmerica, RouteStyle.Riverside, WorldMood.Day, 1025),
            // South America
            S("rio-corcovado-descent", "Rio Corcovado Descent", "Rio de Janeiro", CourseDefinition.Cup.SouthAmerica, RouteStyle.Hillside, WorldMood.Day, 1031),
            S("buenos-aires-costanera", "Buenos Aires Costanera", "Buenos Aires", CourseDefinition.Cup.SouthAmerica, RouteStyle.Riverside, WorldMood.Dusk, 1032),
            S("cartagena-walled-city", "Cartagena Walled City", "Cartagena", CourseDefinition.Cup.SouthAmerica, RouteStyle.Coastal, WorldMood.Golden, 1033),
            S("lima-cliff-road", "Lima Cliff Road", "Lima", CourseDefinition.Cup.SouthAmerica, RouteStyle.Coastal, WorldMood.Overcast, 1034),
            S("santiago-andes-pass", "Santiago Andes Pass", "Santiago", CourseDefinition.Cup.SouthAmerica, RouteStyle.Mountain, WorldMood.Day, 1035),
            // Africa
            S("cairo-pyramid-road", "Cairo Pyramid Road", "Cairo", CourseDefinition.Cup.Africa, RouteStyle.Desert, WorldMood.Golden, 1041),
            S("cape-town-chapmans-drive", "Cape Town Chapman's Drive", "Cape Town", CourseDefinition.Cup.Africa, RouteStyle.Coastal, WorldMood.Day, 1042),
            S("marrakech-medina-loop", "Marrakech Medina Loop", "Marrakech", CourseDefinition.Cup.Africa, RouteStyle.Desert, WorldMood.Dusk, 1043),
            S("lagos-lagoon-bridges", "Lagos Lagoon Bridges", "Lagos", CourseDefinition.Cup.Africa, RouteStyle.Canal, WorldMood.Day, 1044),
            S("nairobi-savanna-run", "Nairobi Savanna Run", "Nairobi", CourseDefinition.Cup.Africa, RouteStyle.Plateau, WorldMood.Golden, 1045),
            // Middle East and Central Asia
            S("dubai-marina-night", "Dubai Marina Night", "Dubai", CourseDefinition.Cup.MiddleEast, RouteStyle.DenseGrid, WorldMood.Night, 1051),
            S("istanbul-bosphorus-dash", "Istanbul Bosphorus Dash", "Istanbul", CourseDefinition.Cup.MiddleEast, RouteStyle.Canal, WorldMood.Dusk, 1052),
            S("doha-corniche", "Doha Corniche", "Doha", CourseDefinition.Cup.MiddleEast, RouteStyle.Harbour, WorldMood.Golden, 1053),
            S("petra-canyon-run", "Petra Canyon Run", "Petra", CourseDefinition.Cup.MiddleEast, RouteStyle.Desert, WorldMood.Day, 1054),
            S("tashkent-silk-road", "Tashkent Silk Road", "Tashkent", CourseDefinition.Cup.MiddleEast, RouteStyle.Plateau, WorldMood.Day, 1055),
            // South Asia
            S("mumbai-marine-drive", "Mumbai Marine Drive", "Mumbai", CourseDefinition.Cup.SouthAsia, RouteStyle.Coastal, WorldMood.Overcast, 1061),
            S("delhi-lutyens-circuit", "Delhi Lutyens Circuit", "Delhi", CourseDefinition.Cup.SouthAsia, RouteStyle.DenseGrid, WorldMood.Overcast, 1062),
            S("colombo-galle-face", "Colombo Galle Face", "Colombo", CourseDefinition.Cup.SouthAsia, RouteStyle.Harbour, WorldMood.Golden, 1063),
            S("kathmandu-valley-climb", "Kathmandu Valley Climb", "Kathmandu", CourseDefinition.Cup.SouthAsia, RouteStyle.Mountain, WorldMood.Day, 1064),
            S("dhaka-river-ghats", "Dhaka River Ghats", "Dhaka", CourseDefinition.Cup.SouthAsia, RouteStyle.Riverside, WorldMood.Overcast, 1065),
            // East and Southeast Asia
            S("singapore-marina-bay", "Singapore Marina Bay", "Singapore", CourseDefinition.Cup.EastAsia, RouteStyle.Harbour, WorldMood.Night, 1071),
            S("seoul-han-river", "Seoul Han River", "Seoul", CourseDefinition.Cup.EastAsia, RouteStyle.Riverside, WorldMood.Dusk, 1072),
            S("shanghai-bund-night", "Shanghai Bund Night", "Shanghai", CourseDefinition.Cup.EastAsia, RouteStyle.DenseGrid, WorldMood.Night, 1073),
            S("bangkok-canal-rush", "Bangkok Canal Rush", "Bangkok", CourseDefinition.Cup.EastAsia, RouteStyle.Canal, WorldMood.Golden, 1074),
            S("hanoi-lake-loop", "Hanoi Lake Loop", "Hanoi", CourseDefinition.Cup.EastAsia, RouteStyle.Canal, WorldMood.Day, 1075),
            // Oceania, polar and islands
            S("sydney-harbour-bridge", "Sydney Harbour Bridge", "Sydney", CourseDefinition.Cup.Oceania, RouteStyle.Harbour, WorldMood.Day, 1081),
            S("auckland-volcano-rim", "Auckland Volcano Rim", "Auckland", CourseDefinition.Cup.Oceania, RouteStyle.Island, WorldMood.Day, 1082),
            S("reykjavik-lava-fields", "Reykjavik Lava Fields", "Reykjavik", CourseDefinition.Cup.Oceania, RouteStyle.Plateau, WorldMood.Overcast, 1083),
            S("honolulu-diamond-head", "Honolulu Diamond Head", "Honolulu", CourseDefinition.Cup.Oceania, RouteStyle.Island, WorldMood.Golden, 1084),
            S("hobart-mount-wellington", "Hobart Mount Wellington", "Hobart", CourseDefinition.Cup.Oceania, RouteStyle.Mountain, WorldMood.Dusk, 1085)
        };

        private static CourseDefinition[] courses;

        /// <summary>
        /// The playable course of each spec, built once, in <see cref="Specs"/> order. Building a course
        /// touches <see cref="CourseDefinition"/>, whose own setup reads this list, so the course class
        /// is initialised first. Either class can be the first one used and both get the same objects.
        /// </summary>
        internal static CourseDefinition[] Courses
        {
            get
            {
                if (courses == null)
                {
                    System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CourseDefinition).TypeHandle);
                    courses ??= Array.ConvertAll(Specs, WorldRouteGenerator.Build);
                }
                return courses;
            }
        }

        private static readonly Dictionary<string, WorldCircuitSpec> ById = BuildIndex();

        private static Dictionary<string, WorldCircuitSpec> BuildIndex()
        {
            var index = new Dictionary<string, WorldCircuitSpec>(Specs.Length);
            foreach (WorldCircuitSpec spec in Specs) index[spec.Id] = spec;
            return index;
        }

        /// <summary>The spec of a World Tour circuit; false for the Axiom Force circuits.</summary>
        internal static bool TryGet(string id, out WorldCircuitSpec spec) => ById.TryGetValue(id, out spec);

        /// <summary>The circuits of a World Tour cup in menu order; empty for City and Skyline.</summary>
        internal static CourseDefinition[] ForCup(CourseDefinition.Cup cup) =>
            Array.FindAll(Courses, course => course.CircuitCup == cup);
    }
}
