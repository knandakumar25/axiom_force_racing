using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // Scenery and structures along redesigned routes.
    internal sealed partial class TrackBuilder
    {
        /// <summary>Places purpose-built structures on the sampled spans identified by the route design.</summary>
        private void BuildDesignedSections(List<Station> main, List<Station> branch)
        {
            foreach (RouteSection section in definition.Design.Sections)
            {
                bool useBranch = section.Kind == RouteSectionKind.BranchTunnel;
                Station[] authored = useBranch ? definition.Shortcut : definition.Main;
                List<Station> road = useBranch ? branch : main;
                int start = RouteSampler.ClosestStation(road, authored[section.First].Center);
                int limit = RouteSampler.ClosestStation(road, authored[section.Last].Center);
                for (int i = start; i < limit; i++)
                {
                    Station a = road[i], b = road[i + 1];
                    Vector3 center = (a.Center + b.Center) * 0.5f;
                    Vector3 delta = b.Center - a.Center;
                    Quaternion heading = Quaternion.LookRotation(delta);
                    Vector3 across = heading * Vector3.right;
                    if (section.Kind == RouteSectionKind.Bridge && (i - start) % 6 == 0)
                    {
                        environment.Place("bridge-beam", center - Vector3.up * 0.8f,
                            new(a.Width * 2 + 1.2f, 1.6f, 2.7f), heading);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 foot = center + across * ((a.Width + 1.5f) * side);
                            float ground = Mathf.Min(foot.y - 1f, environment.GroundHeight(foot.x, foot.z));
                            environment.Place("bridge-pillar", new(foot.x, (ground + foot.y) / 2f, foot.z),
                                new(1.6f, foot.y - ground, 1.7f), heading);
                        }
                    }
                    else if (section.Kind is RouteSectionKind.Tunnel or RouteSectionKind.BranchTunnel)
                    {
                        Cube(section.Name + " roof", center + Vector3.up * 5f,
                            new(a.Width * 2 + 2f, 0.6f, delta.magnitude + 0.6f), heading, dark, true);
                        for (int side = -1; side <= 1; side += 2)
                            Cube(section.Name + " wall", center + across * ((a.Width + 0.7f) * side) + Vector3.up * 2.3f,
                                new(0.55f, 5.4f, delta.magnitude + 0.6f), heading, rail);
                        if ((i - start) % 5 == 0)
                        {
                            Cube(section.Name + " ceiling lamps", center + Vector3.up * 4.58f,
                                new(a.Width * 1.9f, 0.16f, 0.3f), heading, i == start ? amber : cyan);
                            var fixture = new GameObject(section.Name + " light");
                            fixture.transform.SetParent(root, false);
                            fixture.transform.position = center + Vector3.up * 4.3f;
                            Light light = fixture.AddComponent<Light>();
                            light.type = LightType.Point;
                            light.range = 18f;
                            light.intensity = 2.6f;
                            light.color = new Color(0.62f, 0.83f, 1f);
                        }
                    }
                    else if (section.Kind == RouteSectionKind.WaterLane && (i - start) % 5 == 0)
                    {
                        for (int side = -1; side <= 1; side += 2)
                            Cube(section.Name + " guide", center + across * ((a.Width - 0.6f) * side) + Vector3.up * 0.75f,
                                new(0.65f, 0.20f, 0.92f), heading, cyan);
                    }
                    else if (section.Kind == RouteSectionKind.Landmark && (i - start) % 5 == 0)
                    {
                        Vector3 position = center + across * (a.Width + 10.5f);
                        string model = section.Name switch
                        {
                            "Market stalls" => "shop",
                            "Skyport terminal" => "office",
                            "Drainage pylons" => "bridge-pillar",
                            "Rail cutting" => "retaining-wall",
                            "Furnace yards" => "vent",
                            "Service cut" => "pipe",
                            "Stacked salvage yards" => "salvage",
                            "Spire terraces" => "office",
                            "Fortress walls" => "castle-wall",
                            "Mountain cut" or "Boulder field" or "Cliff cut" => "rock",
                            "Old quarter" or "Market lanes" => "shop",
                            "Tower blocks" or "Waterfront terraces" => "office",
                            "Stone walls" => "castle-wall",
                            _ => "freight"
                        };
                        Vector3 size = model == "office" ? new(9, 10, 8) : new(6, 4, 6);
                        var placement = new TrialScenery.Placement(model, position.x, position.z, size.x, size.y, size.z);
                        if (ClearsRoute(placement, heading, main, true) && ClearsRoute(placement, heading, branch, false))
                        {
                            position.y = environment.GroundHeight(position.x, position.z) + size.y * 0.5f;
                            environment.Place(model, position, size, heading);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Stands each circuit's own props beside a redesigned road, twice round the lap. The earlier
        /// layouts' prop positions do not fit these routes. A prop that would reach the road or the
        /// rail crossing on one side is tried on the other, and left out if neither side is clear.
        /// </summary>
        private void PlaceRoadsideDressing(List<Station> main, List<Station> branch)
        {
            TrialScenery.Placement[] props = TrialScenery.Dressing(definition);
            int spots = props.Length * 2;
            for (int n = 0; n < spots; n++)
            {
                TrialScenery.Placement prop = props[n % props.Length];
                // Half a spacing in, so that no prop stands on the start grid.
                int index = (2 * n + 1) * main.Count / (2 * spots);
                Station station = main[index];
                Vector3 along = main[(index + 1) % main.Count].Center - station.Center;
                along.y = 0;
                Quaternion rotation = Quaternion.LookRotation(along) * Quaternion.Euler(0, prop.Yaw, 0);
                Vector3 side = Vector3.Cross(Vector3.up, along.normalized);
                float distance = station.Width + new Vector2(prop.Size.x, prop.Size.z).magnitude * 0.5f + 3f;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    float sign = (n + attempt) % 2 == 0 ? 1f : -1f;
                    Vector3 position = station.Center + side * (sign * distance);
                    var placement = new TrialScenery.Placement(prop.Model, position.x, position.z,
                        prop.Size.x, prop.Size.y, prop.Size.z);
                    if (NearCrossing(position) || !ClearsRoute(placement, rotation, main, true) ||
                        !ClearsRoute(placement, rotation, branch, false))
                        continue;
                    PlaceDressing(placement, rotation);
                    break;
                }
            }
        }

        /// <summary>True within the ground the rail crossing and its train use.</summary>
        private bool NearCrossing(Vector3 position)
        {
            if (!(definition.Design.CrossingShift is Vector3 shift))
                return false;
            Vector3 offset = position - (RailBarrier.Center + shift);
            offset.y = 0;
            return offset.magnitude < 30f;
        }

        /// <summary>Builds harbor structure using positions from the same sampled road ribbons as the karts.</summary>
        private void BuildRedesignedHarbor(List<Station> main, List<Station> branch)
        {
            int waterStart = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.WaterStart].Center);
            int waterEnd = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.WaterEnd].Center);
            int bridgeStart = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.BridgeStart].Center);
            int bridgeEnd = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.BridgeEnd].Center);
            int tunnelStart = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.TunnelStart].Center);
            int tunnelEnd = RouteSampler.ClosestStation(main, HarborRoute.Main[HarborRoute.TunnelEnd].Center);

            void BuildPier(Station station, Vector3 direction, float depth, Material marker)
            {
                Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 edge = station.Center + side * (sign * (station.Width + 0.8f));
                    Cube("Harbor piling", edge + Vector3.down * (depth / 2 - 0.6f),
                        new(0.7f, depth, 0.7f), Quaternion.identity, dark);
                    Cube("Harbor lane lamp", edge + Vector3.up * 0.9f,
                        new(0.8f, 0.2f, 0.8f), Quaternion.identity, marker);
                }
            }

            for (int i = waterStart; i < waterEnd; i += 5)
                BuildPier(main[i], main[i + 1].Center - main[i].Center, 4f, cyan);
            for (int i = 5; i < branch.Count - 5; i += 5)
                BuildPier(branch[i], branch[i + 1].Center - branch[i].Center, 5f, amber);
            for (int i = bridgeStart; i < bridgeEnd; i += 10)
            {
                Station station = main[i];
                Vector3 heading = main[i + 1].Center - station.Center;
                BuildPier(station, heading, station.Center.y + 3f, white);
                environment.Place("bridge-beam", station.Center + Vector3.down * 0.85f,
                    new(station.Width * 2 + 1.2f, 1.6f, 2.5f), Quaternion.LookRotation(heading));
            }

            for (int i = tunnelStart; i < tunnelEnd; i++)
            {
                Station a = main[i], b = main[i + 1];
                Vector3 delta = b.Center - a.Center;
                Vector3 center = (a.Center + b.Center) * 0.5f;
                Quaternion rotation = Quaternion.LookRotation(delta);
                Vector3 across = rotation * Vector3.right;
                if (i == tunnelStart)
                {
                    for (int side = -1; side <= 1; side += 2)
                        Cube("Freight tunnel portal guide", a.Center + across * (side * (a.Width - 0.3f)) + Vector3.up * 2.2f,
                            new(0.24f, 4.4f, 0.28f), rotation, amber);
                    Cube("Freight tunnel portal header", a.Center + Vector3.up * 4.45f,
                        new(a.Width * 1.95f, 0.24f, 0.40f), rotation, amber);
                }
                Cube("Freight tunnel roof", center + Vector3.up * 5f,
                    new(a.Width * 2 + 2f, 0.65f, delta.magnitude + 0.6f), rotation, dark, true);
                for (int side = -1; side <= 1; side += 2)
                    Cube("Freight tunnel wall", center + across * (side * (a.Width + 0.8f)) + Vector3.up * 2.3f,
                        new(0.52f, 5.4f, delta.magnitude + 0.55f), rotation, rail);
                if ((i - tunnelStart) % 5 != 0) continue;
                Cube("Freight tunnel ceiling guide", center + Vector3.up * 4.6f,
                    new(a.Width * 1.85f, 0.12f, 0.27f), rotation, i == tunnelStart ? amber : cyan);
                var fixture = new GameObject("Freight tunnel light");
                fixture.transform.SetParent(root, false);
                fixture.transform.position = center + Vector3.up * 4.2f;
                Light light = fixture.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 19f;
                light.intensity = 2.5f;
                light.color = new Color(0.45f, 0.85f, 1f);
            }

            for (int i = 0; i < 16; i++)
            {
                Vector3 center = definition.Start + new Vector3(i * 8.5f - 43f, 0.8f, -17f - (i % 2) * 5f);
                environment.Place(i % 3 == 0 ? "freight" : "pallet", center, new(6f, 2.6f, 3.5f), Quaternion.identity);
            }
        }

        /// <summary>Places a scenery prop or stacks separate facade modules within one cleared footprint.</summary>
        private void PlaceDressing(TrialScenery.Placement placement, Quaternion rotation)
        {
            Vector3 position = placement.Position;
            position.y = environment.FootingHeight(position, placement.Size, rotation) + placement.Size.y * 0.5f;
            if (placement.Model != "spire")
            {
                environment.Place(placement.Model, position, placement.Size, rotation);
                return;
            }

            int floors = Mathf.RoundToInt(placement.Size.y / 4f) - 2;
            float step = placement.Size.y / (floors + 2);
            Vector3 size = new(placement.Size.x, step, placement.Size.z);
            Vector3 center = position - Vector3.up * (placement.Size.y - step) * 0.5f;
            for (int level = 0; level < floors + 2; level++)
            {
                string key = level == 0 ? "spire-base" : level == floors + 1 ? "spire-roof" : "spire-floor";
                environment.Place(key, center + Vector3.up * (step * level), size, rotation);
            }
        }

        /// <summary>Checks the rotated footprint against the road and its edge markers, including elevated routes.</summary>
        internal static bool ClearsRoute(TrialScenery.Placement placement, Quaternion rotation,
            List<Station> route, bool closed)
        {
            Vector3 right = rotation * Vector3.right;
            Vector3 forward = rotation * Vector3.forward;
            int segments = closed ? route.Count : route.Count - 1;
            Vector2 center = new(placement.Position.x, placement.Position.z);
            for (int i = 0; i < segments; i++)
            {
                Station first = route[i], next = route[(i + 1) % route.Count];
                Vector2 start = new(first.Center.x, first.Center.z);
                Vector2 segment = new(next.Center.x - start.x, next.Center.z - start.y);
                float t = segment.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(center - start, segment) / segment.sqrMagnitude) : 0;
                Vector2 offset = center - (start + t * segment);
                float distance = offset.magnitude;
                if (distance < 0.001f) return false;
                Vector3 direction = new(offset.x / distance, 0, offset.y / distance);
                float radius = (placement.Size.x * Mathf.Abs(Vector3.Dot(direction, right)) +
                    placement.Size.z * Mathf.Abs(Vector3.Dot(direction, forward))) * 0.5f;
                if (distance < radius + Mathf.Lerp(first.Width, next.Width, t) + 1f) return false;
            }
            return true;
        }
    }
}
