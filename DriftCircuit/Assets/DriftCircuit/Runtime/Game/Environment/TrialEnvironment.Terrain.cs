using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // Ground, water and the scenery scattered over the landscape.
    internal sealed partial class TrialEnvironment
    {
        /// <summary>Builds a low-poly landscape or a quay surrounded by a single water surface.</summary>
        internal void BuildGround(List<Station> main, List<Station> branch)
        {
            this.main = main;
            this.branch = branch;
            GroundKind ground = CircuitProfile.For(circuit).Ground;
            if (ground == GroundKind.OpenHarbor)
            {
                Material foundation = course.Paint(0x7b8175);
                course.Cube("Loading yard quay", new(0, -2.4f, circuit.Start.z + 20f), new(305, 4.5f, 86),
                    Quaternion.identity, foundation);
                course.Cube("Harbor seabed", new(0, -15.5f, 0), new(610, 1, 610), Quaternion.identity,
                    course.Paint(0x294850));
                BuildWater(HarborRoute.WaterHeight, 650f, translucent: true);
                return;
            }
            if (ground == GroundKind.Quay)
                BuildHarbor();
            else
                BuildTerrain();
            if (circuit.Design?.WaterHeight is float waterHeight)
            {
                foreach (RouteSection section in circuit.Design.Sections)
                {
                    if (section.Kind != RouteSectionKind.WaterLane) continue;
                    var region = new Bounds(circuit.Main[section.First].Center, Vector3.zero);
                    for (int i = section.First + 1; i <= section.Last; i++)
                        region.Encapsulate(circuit.Main[i].Center);
                    region.Expand(new Vector3(28f, 0f, 28f));
                    WaterRegion = region;
                    BuildWater(waterHeight, 0f, translucent: true, region: region);
                }
            }
            DressLandscape();
            TrialScenery.BuildSetPieces(circuit, course, this);
        }

        /// <summary>Measures the actual ground triangle or quay elevation at a prop's position.</summary>
        internal float GroundHeight(float x, float z)
        {
            if (CircuitProfile.For(circuit).Ground == GroundKind.Quay)
                return x is >= -97 and <= 101 && z is >= -76 and <= 76 ? -0.35f : -2.7f;
            int ix = terrainAxis.BinarySearch(x), iz = terrainAxis.BinarySearch(z);
            ix = Mathf.Clamp(ix >= 0 ? ix : ~ix - 1, 0, terrainAxis.Count - 2);
            iz = Mathf.Clamp(iz >= 0 ? iz : ~iz - 1, 0, terrainAxis.Count - 2);
            float u = Mathf.InverseLerp(terrainAxis[ix], terrainAxis[ix + 1], x);
            float v = Mathf.InverseLerp(terrainAxis[iz], terrainAxis[iz + 1], z);
            float a = terrainPoints[iz, ix].y, b = terrainPoints[iz, ix + 1].y;
            float c = terrainPoints[iz + 1, ix].y, d = terrainPoints[iz + 1, ix + 1].y;
            return u + v <= 1 ? a + (b - a) * u + (c - a) * v :
                d + (c - d) * (1 - u) + (b - d) * (1 - v);
        }

        /// <summary>Computes terrain height while leaving banked edges and service lanes exposed.</summary>
        private float TerrainHeight(float x, float z)
        {
            float distance = Mathf.Max(Mathf.Abs(x) * 0.8f, Mathf.Abs(z));
            float relief = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(62, 166, distance));
            float noise = Mathf.PerlinNoise(x * 0.018f + 7f, z * 0.017f + 19f);
            float height = -0.48f + relief * (noise * look.Relief - 5f);
            height = Mathf.Min(height, Mathf.Min(RoadClearance(x, z, main, true), RoadClearance(x, z, branch, false)));
            return height;
        }

        /// <summary>Caps terrain near sampled road segments, including their downhill bank edges.</summary>
        private static float RoadClearance(float x, float z, List<Station> stations, bool closed)
        {
            var p = new Vector2(x, z);
            float ceiling = float.PositiveInfinity;
            int count = closed ? stations.Count : stations.Count - 1;
            for (int i = 0; i < count; i++)
            {
                Station a = stations[i], b = stations[(i + 1) % stations.Count];
                Vector2 from = new(a.Center.x, a.Center.z), to = new(b.Center.x, b.Center.z);
                Vector2 segment = to - from;
                float t = Mathf.Clamp01(Vector2.Dot(p - from, segment) / segment.sqrMagnitude);
                float distanceSquared = (p - from - segment * t).sqrMagnitude;
                if (distanceSquared > 22 * 22) continue;
                float d = Mathf.Sqrt(distanceSquared);
                Station station = Station.Lerp(a, b, t);
                float bankDrop = Mathf.Abs(Mathf.Sin(station.Bank * Mathf.Deg2Rad)) * station.Width;
                ceiling = Mathf.Min(ceiling, station.Center.y - bankDrop - 0.7f +
                    Mathf.Max(0, d - station.Width - 5f) * 0.72f);
            }
            return ceiling;
        }

        /// <summary>Uses a denser terrain grid near the road and larger facets at the horizon.</summary>
        private void BuildTerrain()
        {
            int fineLimit = circuit.RouteBounds.HasValue
                ? Mathf.Max(116, Mathf.CeilToInt(circuit.RouteBounds.Value.extents.magnitude / 4f) * 4)
                : 116;
            var axis = terrainAxis = new List<float> { -650, -490, -350, -250, -180, -140, -120 };
            if (circuit.RouteBounds.HasValue)
                axis = terrainAxis = new List<float> { -650, -490, -350, -fineLimit - 60, -fineLimit - 20 };
            for (int x = -fineLimit; x <= fineLimit; x += 4) axis.Add(x);
            if (circuit.RouteBounds.HasValue)
                axis.AddRange(new float[] { fineLimit + 20, fineLimit + 60, 350, 490, 650 });
            else
                axis.AddRange(new float[] { 120, 140, 180, 250, 350, 490, 650 });
            int count = axis.Count;
            var points = terrainPoints = new Vector3[count, count];
            for (int z = 0; z < count; z++)
            for (int x = 0; x < count; x++)
                points[z, x] = new Vector3(axis[x], TerrainHeight(axis[x], axis[z]), axis[z]);
            var ground = new RoadMesh();
            var materials = new Material[5];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = course.Paint(look.Ground);
                materials[i].color *= 0.8f + i * 0.088f;
            }
            for (int z = 0; z < count - 1; z++)
            for (int x = 0; x < count - 1; x++)
            {
                Vector3 p = points[z, x];
                int shade = Mathf.Clamp((int)(Mathf.PerlinNoise(p.x * 0.085f + 12, p.z * 0.083f + 8) * 6), 0, 4);
                ground.Quad(p, points[z, x + 1], points[z + 1, x], points[z + 1, x + 1], shade);
            }
            Publish(Child(course.Root, "Terrain to horizon"), ground, materials);
        }

        /// <summary>Builds straight harbor walls around the deck and animated water to the horizon.</summary>
        private void BuildHarbor()
        {
            Material quay = course.Paint(0x7b8175);
            course.Cube("Harbor quay foundation", new(2, -1.55f, 0), new(198, 2.4f, 152), Quaternion.identity, quay);
            for (int i = -6; i <= 6; i++)
                Place("quay", new Vector3(-97.2f, -1.35f, i * 11.5f), new(1.3f, 2.5f, 11.55f), Quaternion.identity);

            BuildWater(-2.15f, 650f);
        }

        /// <summary>Builds a render-only water plane; the sampled road remains the driving surface.</summary>
        private void BuildWater(float height, float extent, bool translucent = false, Bounds? region = null)
        {
            Shader shader = Resources.Load<Shader>("HarborWater");
            Material water = shader ? new Material(shader) : course.Paint(0x447d88);
            if (shader) owned.Add(water);
            if (shader && translucent)
            {
                water.SetFloat("_Opacity", 0.42f);
                water.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                water.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                water.SetFloat("_WriteDepth", 0f);
                water.renderQueue = (int)RenderQueue.Transparent;
            }
            float west = region?.min.x ?? -extent, east = region?.max.x ?? extent;
            float south = region?.min.z ?? -extent, north = region?.max.z ?? extent;
            var surface = new RoadMesh();
            surface.Quad(new(west, height, south), new(east, height, south),
                new(west, height, north), new(east, height, north), 0);
            Publish(Child(course.Root, "Harbor water"), surface, water);
        }

        /// <summary>Places distant clouds and circuit-specific vegetation, masonry, and street furniture.</summary>
        private void DressLandscape()
        {
            if (catalog)
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * Mathf.PI / 4 + 0.3f;
                    Vector3 center = new(Mathf.Cos(angle) * 245, 36 + (i % 3) * 11, Mathf.Sin(angle) * 245);
                    if (catalog.TryPlace("cloud", course.Root, center, new(74 + i * 3, 6 + i % 3, 28),
                        Quaternion.Euler(0, i * 29, 0), "Cloud bank", out GameObject cloud))
                        foreach (Renderer renderer in cloud.GetComponentsInChildren<Renderer>())
                        {
                            renderer.shadowCastingMode = ShadowCastingMode.Off;
                            renderer.receiveShadows = false;
                        }
                }

            foreach (TrialScenery.Placement feature in TrialScenery.Landscape(circuit))
            {
                Quaternion rotation = Quaternion.Euler(0, feature.Yaw, 0);
                if (!TrackBuilder.ClearsRoute(feature, rotation, main, true) ||
                    !TrackBuilder.ClearsRoute(feature, rotation, branch, false))
                    continue;
                Vector3 p = feature.Position;
                p.y = FootingHeight(p, feature.Size, rotation) + feature.Size.y * 0.5f;
                Place(feature.Model, p, feature.Size, rotation);
            }
        }

        /// <summary>Seats large props into the slope so their downhill corners do not float.</summary>
        internal float FootingHeight(Vector3 center, Vector3 size, Quaternion rotation)
        {
            float height = GroundHeight(center.x, center.z);
            if (size.y < 0.5f) return height - 0.015f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = center + rotation * new Vector3(x * size.x * 0.44f, 0, z * size.z * 0.44f);
                height = Mathf.Min(height, GroundHeight(corner.x, corner.z));
            }
            return height - 0.06f;
        }
    }
}
