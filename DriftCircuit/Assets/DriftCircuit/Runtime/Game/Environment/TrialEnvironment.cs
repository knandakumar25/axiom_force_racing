using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    /// <summary>Owns a circuit's palette, render-only ground, road finish and props.</summary>
    internal sealed partial class TrialEnvironment
    {
        private readonly CourseDefinition circuit;

        private readonly TrackBuilder course;

        private readonly TrialVisualCatalog catalog;

        private readonly List<Object> owned;

        private readonly Look look;

        private readonly Dictionary<string, Material> fallback = new();

        private List<Station> main, branch;

        private List<float> terrainAxis;

        private Vector3[,] terrainPoints;

        /// <summary>The race's sky, fog and lights.</summary>
        internal CircuitAtmosphere Atmosphere { get; }

        /// <summary>Limits camera effects to the horizontal footprint of a localized water surface.</summary>
        internal Bounds? WaterRegion { get; private set; }

        /// <summary>Groups the horizon, light, haze, and ground colors authored for a circuit.</summary>
        internal readonly struct Look
        {
            public readonly uint Sky, Horizon, Sun, Ground;
            public readonly float Pitch, Yaw, Intensity, Haze, Relief;
            public readonly bool Concrete;

            public Look(uint sky, uint horizon, uint sun, uint ground, float pitch, float yaw,
                float intensity, float haze, float relief, bool concrete = false)
            {
                Sky = sky; Horizon = horizon; Sun = sun; Ground = ground;
                Pitch = pitch; Yaw = yaw; Intensity = intensity; Haze = haze; Relief = relief;
                Concrete = concrete;
            }
        }

        public TrialEnvironment(CourseDefinition circuit, TrackBuilder course, TrialVisualCatalog catalog, List<Object> owned)
        {
            this.circuit = circuit;
            this.course = course;
            this.catalog = catalog;
            this.owned = owned;
            look = circuit.Id switch
            {
                "little-tokyo-skyport" => new(0x408aca, 0xd1e1df, 0xffedca, 0x657267, 48, -36, 1.65f, 0.004f, 15),
                "concrete-wards-viaduct" => new(0x818fa0, 0xc9d1ce, 0xf1f5ff, 0x696f61, 61, -20, 0.95f, 0.006f, 17, true),
                "stratos-docks" => new(0x5899b4, 0xc9dedb, 0xffefd8, 0x6b766e, 48, 42, 1.43f, 0.0065f, 9, true),
                "rustrail-junction" => new(0x7388a4, 0xe5bd8d, 0xffcd92, 0x827560, 28, -70, 1.55f, 0.0048f, 17),
                "foundry-forge" => new(0x434767, 0xd09068, 0xffad73, 0x61584f, 19, -55, 1.45f, 0.0065f, 15, true),
                "cyber-grave-circuit" => new(0x303a65, 0x969db3, 0xb3c7ff, 0x5e5864, 18, 37, 1.15f, 0.005f, 25),
                "spire-outer-hull" => new(0x4684b9, 0xd1dfdf, 0xffdba9, 0x627c70, 30, 55, 1.5f, 0.0046f, 16, true),
                _ => WorldCircuits.TryGet(circuit.Id, out WorldCircuitSpec world)
                    ? LookOf(world)
                    : new(0x438fc1, 0xc9e1dc, 0xffebbb, 0x658450, 53, -45, 1.65f, 0.0039f, 43)
            };
            Atmosphere = new CircuitAtmosphere(circuit, course, look, owned);
        }

        /// <summary>Copies a World Tour circuit's colours and light into this assembly's look type.</summary>
        private static Look LookOf(WorldCircuitSpec spec)
        {
            WorldLook l = spec.Look;
            return new Look(l.Sky, l.Horizon, l.Sun, l.Ground, l.Pitch, l.Yaw, l.Intensity, l.Haze, l.Relief,
                concrete: spec.Style == RouteStyle.DenseGrid);
        }

        /// <summary>Places the local render-only model or uses simple pieces made from project materials.</summary>
        internal void Place(string key, Vector3 center, Vector3 size, Quaternion rotation)
        {
            if (catalog && catalog.TryPlace(key, course.Root, center, size, rotation, key + " scenery", out GameObject visual))
            {
                if (key is "grass" or "scrub" or "road-patch" || center.sqrMagnitude > 125 * 125)
                    foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>())
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                return;
            }

            if (!fallback.TryGetValue(key, out Material material))
            {
                uint color = key switch
                {
                    "street-tree" or "pine" or "upland-tree" or "grass" or "scrub" or "mound" => 0x536b43,
                    "rock" or "retaining-wall" or "keep" or "castle-wall" => 0x807e73,
                    "freight" or "pipe" or "salvage" => 0x926851,
                    "sidewalk" or "gutter" or "quay" => 0x96998e,
                    _ => 0x68767d
                };
                fallback[key] = material = course.Paint(color);
            }
            if (key is "street-tree" or "pine" or "upland-tree")
            {
                if (!fallback.TryGetValue("trunk", out Material trunk))
                    fallback["trunk"] = trunk = course.Paint(0x5f5141);
                course.Cube("Tree trunk", center - Vector3.up * size.y * 0.26f,
                    new(size.x * 0.14f, size.y * 0.48f, size.z * 0.14f), rotation, trunk);
                center.y += size.y * 0.17f;
                size.y *= 0.66f;
            }
            if (key is "street-tree" or "pine" or "upland-tree" or "scrub" or "mound" or "rock" or "grass")
            {
                var facets = new RoadMesh();
                Vector3 top = center + Vector3.up * size.y * 0.5f;
                float ringHeight = center.y - size.y * 0.5f;
                for (int i = 0; i < 7; i++)
                {
                    float angle = i * Mathf.PI * 2 / 7;
                    float next = (i + 1) * Mathf.PI * 2 / 7;
                    Vector3 a = new(center.x + Mathf.Cos(angle) * size.x / 2, ringHeight, center.z + Mathf.Sin(angle) * size.z / 2);
                    Vector3 b = new(center.x + Mathf.Cos(next) * size.x / 2, ringHeight, center.z + Mathf.Sin(next) * size.z / 2);
                    facets.Triangle(a, top, b, 0);
                }
                Publish(Child(course.Root, key + " scenery"), facets, material);
            }
            else course.Cube(key + " scenery", center, size, rotation, material);
        }

        /// <summary>Creates a render object's transform in circuit coordinates.</summary>
        internal static GameObject Child(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }

        /// <summary>Converts an authored RGB value into a Unity color.</summary>
        internal static Color Rgb(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
