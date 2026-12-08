using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    /// <summary>Builds the circuit, render-only surroundings, and visible race cues.</summary>
    internal sealed partial class TrackBuilder
    {
        private readonly CourseDefinition definition;

        private readonly TrialVisualCatalog visuals;

        private readonly Transform root;

        private readonly List<Object> owned;

        private readonly Material road, shortcut, rail, cyan, amber, white, dark;

        private readonly Material[] gateMaterials;

        private readonly TrialEnvironment environment;

        private readonly List<GameObject> beaconViews = new();

        private RailCrossing crossing;

        /// <summary>Parents the crossing labels alongside the generated road and signs.</summary>
        internal Transform Root => root;

        internal RailCrossing Crossing => crossing;

        internal TrialEnvironment Environment => environment;

        /// <summary>Creates shared materials and records them for scene teardown.</summary>
        public TrackBuilder(CourseDefinition definition, Transform root, List<Object> owned,
            TrialVisualCatalog visuals = null)
        {
            this.definition = definition;
            this.root = root;
            this.owned = owned;
            this.visuals = visuals;
            environment = new TrialEnvironment(definition, this, visuals, owned);
            road = environment.RoadSurface(false);
            shortcut = environment.RoadSurface(true);
            rail = Paint(0x203446);
            dark = Paint(0x111b2a);
            cyan = Paint(0x5debdc, true);
            amber = Paint(0xffbc68, true);
            white = Paint(0xf0fcff, true);
            gateMaterials = new Material[definition.Gates.Length];
        }

        /// <summary>Builds driveable surfaces, barriers, gate markers, and primitive landmarks.</summary>
        public void Build()
        {
            List<Station> main = RouteSampler.Sample(definition.Main, true, definition.RouteBounds.HasValue);
            List<Station> branch = RouteSampler.Sample(definition.Shortcut, false, definition.RouteBounds.HasValue);
            environment.BuildGround(main, branch);
            BuildRoad(definition.MainName, main, branch, true, road, cyan);
            BuildRoad(definition.ShortcutName, branch, main, false, shortcut, amber);
            for (int i = 2; i < branch.Count - 2; i += 4)
            {
                Vector3 heading = branch[i + 1].Center - branch[i - 1].Center;
                Cube("Shortcut guide", branch[i].Center + Vector3.up * 0.033f,
                    new(0.19f, 0.018f, 1.6f), Quaternion.LookRotation(heading), amber);
                GameObject beacon = Cube("Route beacon", branch[i].Center + Vector3.up * 1.45f,
                    new(0.55f, 0.55f, 0.55f), Quaternion.LookRotation(heading), cyan, false);
                beacon.SetActive(false);
                beaconViews.Add(beacon);
            }
            for (int i = 0; i < definition.Gates.Length; i++)
                BuildGate(i);

            CircuitProfile profile = CircuitProfile.For(definition);
            if (profile.Ground == GroundKind.OpenHarbor)
            {
                BuildRedesignedHarbor(main, branch);
                return;
            }
            if (definition.Design != null)
            {
                BuildDesignedSections(main, branch);
                PlaceRoadsideDressing(main, branch);
                if (profile.CrossingShift.HasValue)
                    crossing = new RailCrossing(this, dark, rail, profile.CrossingShift.Value);
                return;
            }

            // The first landmark was the render-only foundation. The terrain now covers it.
            for (int i = 1; i < definition.Landmarks.Length; i++)
            {
                var landmark = definition.Landmarks[i];
                if (landmark.Name == "Dock deck") continue; // The new quay already provides this deck.
                Vector3 position = landmark.Position, size = landmark.Scale;
                float ground = environment.GroundHeight(position.x, position.z);
                if (landmark.Name is "Market stall" or "Market awning" or "Loading container" or "Quay bollard")
                    position.y += ground;
                // Keep the beam attachment at its authored height and extend the footing into the terrain.
                if (landmark.Name.EndsWith("support", System.StringComparison.Ordinal) ||
                    landmark.Name is "Gantry west leg" or "Gantry east leg" or "Skyport terminal")
                {
                    float extension = position.y - size.y * 0.5f - ground + 0.1f;
                    size.y += extension;
                    position.y -= extension * 0.5f;
                }
                Material material = landmark.Material switch
                {
                    CourseDefinition.Surface.Cyan => cyan,
                    CourseDefinition.Surface.Amber => amber,
                    CourseDefinition.Surface.Dark => dark,
                    _ => rail
                };
                Quaternion rotation = Quaternion.Euler(0, landmark.Yaw, 0);
                string model = TrialScenery.ModelFor(landmark.Name);
                // Shop fronts face the road west of the market. The quarter turn keeps the authored footprint.
                bool market = model == "shop" || model == "awning";
                Quaternion modelRotation = market ? rotation * Quaternion.Euler(0, 90, 0) : rotation;
                Vector3 modelSize = market ? new Vector3(size.z, size.y, size.x) : size;
                bool replaced = model != null && visuals && visuals.TryPlace(model, root, position,
                    modelSize, modelRotation, landmark.Name + " model", out _);
                if (!replaced || landmark.Solid)
                {
                    GameObject block = Cube(landmark.Name, position, size, rotation, material, landmark.Solid);
                    block.GetComponent<Renderer>().enabled = !replaced;
                }
            }
            if (profile.LightsServiceTunnel)
                environment.Atmosphere.LightServiceTunnel();
            foreach (TrialScenery.Placement placement in TrialScenery.Dressing(definition))
            {
                Quaternion rotation = Quaternion.Euler(0, placement.Yaw, 0);
                if (ClearsRoute(placement, rotation, main, true) && ClearsRoute(placement, rotation, branch, false))
                    PlaceDressing(placement, rotation);
            }
            if (profile.CrossingShift.HasValue)
                crossing = new RailCrossing(this, dark, rail, profile.CrossingShift.Value);
        }

        /// <summary>Applies the timed crossing phase after checking the full active grid for occupancy.</summary>
        internal void UpdateCrossing(double elapsed, IReadOnlyList<Kart> players, IReadOnlyList<AiDriver> rivals)
        {
            if (crossing == null) return;
            bool occupied = false;
            for (int i = 0; i < players.Count && !occupied; i++)
                occupied = HoldsBarrier(players[i]);
            for (int i = 0; i < rivals.Count && !occupied; i++)
                occupied = HoldsBarrier(rivals[i].Kart);
            crossing.Update(elapsed, occupied);

            bool HoldsBarrier(Kart racer) =>
                racer.Body.gameObject.activeInHierarchy && crossing.Occupies(racer.PhysicsBounds);
        }

        /// <summary>Toggles Route Beacon shortcut guidance markers along the branch.</summary>
        internal void ShowRouteBeacon(bool active)
        {
            foreach (GameObject beacon in beaconViews)
                if (beacon) beacon.SetActive(active);
        }

        /// <summary>Lights the next valid gate while leaving the other markers visible.</summary>
        public void ShowExpected(int index)
        {
            for (int i = 0; i < gateMaterials.Length; i++)
            {
                var color = i == index ? new Color(0.35f, 1, 0.81f) : new Color(0.25f, 0.39f, 0.52f);
                if (i == index && i == definition.Gates.Length - 1)
                    color = new Color(1, 0.8f, 0.38f);
                gateMaterials[i].color = color;
                gateMaterials[i].SetColor("_EmissionColor", color * (i == index ? 0.65f : 0.15f));
            }
        }
    }
}
