using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    /// <summary>
    /// Builds the objects that make up one race's karts: physics body, driver model or primitive
    /// stand-in, shield outline and ghost material. Everything is parented to the race root and
    /// materials are owned by the race, so they are released with it.
    /// </summary>
    internal sealed class KartFactory
    {
        private readonly CourseDefinition circuit;
        private readonly TrackBuilder course;
        private readonly Transform raceRoot;
        private readonly List<Object> owned;
        private readonly TrialVisualCatalog visuals;

        /// <summary>Creates a factory for one race; <paramref name="visuals"/> is null without local art.</summary>
        internal KartFactory(CourseDefinition circuit, TrackBuilder course, Transform raceRoot,
            List<Object> owned, TrialVisualCatalog visuals)
        {
            this.circuit = circuit;
            this.course = course;
            this.raceRoot = raceRoot;
            this.owned = owned;
            this.visuals = visuals;
        }

        /// <summary>Creates the shared kart physics and applies the selected driver's visual model.</summary>
        internal Kart Build(string name, DriverProfile driver, out Material lights)
        {
            driver ??= DriverProfile.Default;
            var obj = new GameObject(name) { layer = 2 };
            obj.transform.SetParent(raceRoot, false);
            var body = obj.AddComponent<Rigidbody>();
            body.mass = 175f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            var collider = obj.AddComponent<BoxCollider>();
            collider.size = new Vector3(1.46f, 0.71f, 2.45f);
            collider.center = new Vector3(0, -0.145f, 0);
            var grip = new PhysicsMaterial("Kart collision")
            {
                dynamicFriction = 0f, staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };
            collider.sharedMaterial = grip;
            owned.Add(grip);

            lights = course.Paint(0xffd47b, true);
            if (visuals && visuals.TryPlace(driver.Chassis.ToString(), obj.transform, new(0, 0.06f, 0),
                new(1.49f, 1.12f, 2.44f), Quaternion.identity, "Driver vehicle", out GameObject model))
            {
                BuildTailLamps(driver, model.transform, lights);
            }
            else
            {
                BuildPrimitiveKart(driver, obj.transform, lights);
            }
            return new Kart(body, collider, driver, circuit.RouteBounds);
        }

        /// <summary>Draws a cyan non-solid outline using the course's existing material shader.</summary>
        internal LineRenderer BuildShield(Kart target)
        {
            var outline = new GameObject("Pulse Shield outline");
            outline.transform.SetParent(target.Body.transform, false);
            var line = outline.AddComponent<LineRenderer>();
            line.sharedMaterial = course.Paint(0x34f4ff, true);
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = 0.065f;
            line.positionCount = 4;
            line.SetPositions(new[] { new Vector3(-0.95f, 0, -1.45f), new Vector3(-0.95f, 0, 1.45f),
                new Vector3(0.95f, 0, 1.45f), new Vector3(0.95f, 0, -1.45f) });
            line.enabled = false;
            return line;
        }

        /// <summary>Makes the see-through material the personal-best ghost is drawn with.</summary>
        internal Material GhostMaterial()
        {
            Material material = course.Paint(0x8ef5ff);
            material.color = new Color(0.56f, 0.96f, 1f, 0.36f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Mode", 2f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        /// <summary>Mounts two tail lamps on the fitted body's rear edge with the driver's accent color.</summary>
        private void BuildTailLamps(DriverProfile driver, Transform model, Material lights)
        {
            Transform kartRoot = model.parent;
            Material accent = course.Paint(driver.AccentColor);
            foreach (string name in new[] { "Left tail lamp mount", "Right tail lamp mount" })
            {
                Transform mount = model.Find(name);
                if (!mount) continue;
                Vector3 point = kartRoot.InverseTransformPoint(mount.position);
                course.Cube("Tail lamp trim", point, new(0.22f, 0.086f, 0.054f),
                    Quaternion.identity, accent, parent: kartRoot);
                course.Cube(name == "Left tail lamp mount" ? "Rear lights" : "Right tail lamp",
                    point - Vector3.forward * 0.026f, new(0.17f, 0.050f, 0.021f),
                    Quaternion.identity, lights, parent: kartRoot);
            }
        }

        /// <summary>Provides the original kart visuals when the local art catalog is absent.</summary>
        private void BuildPrimitiveKart(DriverProfile driver, Transform parent, Material lights)
        {
            Material paint = course.Paint(driver.PrimaryColor);
            Material accent = course.Paint(driver.AccentColor);
            Material rubber = course.Paint(0x121b26);
            course.Cube("Chassis", new(0, -0.12f, 0), new(1.35f, 0.4f, 2.35f), Quaternion.identity, paint, parent: parent);
            course.Cube("Seat", new(0, 0.18f, -0.28f), new(0.78f, 0.42f, 0.84f), Quaternion.identity, rubber, parent: parent);
            course.Cube("Rear lights", new(0, -0.06f, -1.18f), new(1.15f, 0.11f, 0.1f), Quaternion.identity, lights, parent: parent);
            BuildDriverParts(driver.Chassis, parent, accent);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                GameObject tire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tire.name = "Tire";
                tire.transform.SetParent(parent, false);
                tire.transform.SetLocalPositionAndRotation(new Vector3(x * 0.70f, -0.25f, z * 0.79f),
                    Quaternion.Euler(0, 0, 90));
                tire.transform.localScale = new Vector3(0.48f, 0.15f, 0.48f);
                tire.GetComponent<Renderer>().sharedMaterial = rubber;
                tire.GetComponent<Collider>().enabled = false;
            }
        }

        /// <summary>Adds the accent shapes that tell the six primitive chassis styles apart.</summary>
        private void BuildDriverParts(ChassisStyle style, Transform parent, Material accent)
        {
            switch (style)
            {
                case ChassisStyle.KatanaFin:
                    course.Cube("Katana Fin L", new(-0.48f, 0.28f, -0.95f), new(0.08f, 0.34f, 0.45f), Quaternion.Euler(-15, 0, 0), accent, parent: parent);
                    course.Cube("Katana Fin R", new(0.48f, 0.28f, -0.95f), new(0.08f, 0.34f, 0.45f), Quaternion.Euler(-15, 0, 0), accent, parent: parent);
                    break;
                case ChassisStyle.SolarRam:
                    course.Cube("Solar Ram", new(0, -0.10f, 1.24f), new(1.42f, 0.28f, 0.26f), Quaternion.identity, accent, parent: parent);
                    course.Cube("Solar Spine", new(0, 0.14f, 0.55f), new(0.32f, 0.14f, 1.15f), Quaternion.identity, accent, parent: parent);
                    break;
                case ChassisStyle.HydroFoil:
                    course.Cube("Hydro Pod L", new(-0.74f, -0.06f, 0f), new(0.16f, 0.20f, 1.45f), Quaternion.identity, accent, parent: parent);
                    course.Cube("Hydro Pod R", new(0.74f, -0.06f, 0f), new(0.16f, 0.20f, 1.45f), Quaternion.identity, accent, parent: parent);
                    break;
                case ChassisStyle.PhantomDart:
                    course.Cube("Dart Nose", new(0, -0.06f, 1.26f), new(0.55f, 0.22f, 0.48f), Quaternion.identity, accent, parent: parent);
                    course.Cube("Stealth Wing", new(0, 0.26f, -1.04f), new(1.30f, 0.08f, 0.32f), Quaternion.identity, accent, parent: parent);
                    break;
                case ChassisStyle.TitanCoil:
                    course.Cube("EM Bumper", new(0, -0.12f, 1.22f), new(1.48f, 0.34f, 0.28f), Quaternion.identity, accent, parent: parent);
                    course.Cube("Coil Pod L", new(-0.66f, 0.14f, -0.45f), new(0.24f, 0.28f, 0.58f), Quaternion.identity, accent, parent: parent);
                    course.Cube("Coil Pod R", new(0.66f, 0.14f, -0.45f), new(0.24f, 0.28f, 0.58f), Quaternion.identity, accent, parent: parent);
                    break;
                case ChassisStyle.PrismWing:
                    course.Cube("Prism Wing", new(0, 0.44f, -0.96f), new(1.36f, 0.07f, 0.36f), Quaternion.Euler(10, 0, 0), accent, parent: parent);
                    course.Cube("Prism Strut", new(0, 0.22f, -0.96f), new(0.18f, 0.36f, 0.22f), Quaternion.identity, accent, parent: parent);
                    break;
            }
        }
    }
}
