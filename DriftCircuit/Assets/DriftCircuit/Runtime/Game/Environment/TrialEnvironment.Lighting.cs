using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // Sky, fog and lights, including restoring what the scene had before.
    internal sealed partial class TrialEnvironment
    {
        /// <summary>Captures the handful of scene settings temporarily overridden by a race.</summary>
        private sealed class SceneLighting
        {
            public readonly AmbientMode Ambient;
            public readonly Color Sky, Equator, Ground, FogColor;
            public readonly bool Fog;
            public readonly FogMode FogMode;
            public readonly float Density;
            public readonly Light Sun;
            public readonly Material Skybox;

            public SceneLighting()
            {
                Ambient = RenderSettings.ambientMode;
                Sky = RenderSettings.ambientSkyColor;
                Equator = RenderSettings.ambientEquatorColor;
                Ground = RenderSettings.ambientGroundColor;
                Skybox = RenderSettings.skybox;
                Fog = RenderSettings.fog;
                FogColor = RenderSettings.fogColor;
                FogMode = RenderSettings.fogMode;
                Density = RenderSettings.fogDensity;
                Sun = RenderSettings.sun;
            }

            /// <summary>Returns the menu or next scene to its original lighting settings.</summary>
            public void Restore()
            {
                RenderSettings.ambientMode = Ambient;
                RenderSettings.ambientSkyColor = Sky;
                RenderSettings.ambientEquatorColor = Equator;
                RenderSettings.ambientGroundColor = Ground;
                RenderSettings.skybox = Skybox;
                RenderSettings.fog = Fog;
                RenderSettings.fogColor = FogColor;
                RenderSettings.fogMode = FogMode;
                RenderSettings.fogDensity = Density;
                RenderSettings.sun = Sun;
            }
        }

        /// <summary>Shares one sky, sun, and fog profile across the race cameras.</summary>
        internal void ApplyLighting()
        {
            previous = new SceneLighting();
            var sun = new GameObject("Circuit light");
            sun.transform.SetParent(course.Root, false);
            sun.transform.rotation = Quaternion.Euler(look.Pitch, look.Yaw, 0);
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Rgb(look.Sun);
            light.intensity = look.Intensity;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = circuit.Id == CourseDefinition.Viaduct.Id ? 0.35f : 0.78f;

            Material sky = Resources.Load<Shader>("CircuitSky") is Shader shader ? new Material(shader) : null;
            if (sky)
            {
                owned.Add(sky);
                sky.SetColor("_Zenith", Rgb(look.Sky));
                sky.SetColor("_Horizon", Rgb(look.Horizon));
                sky.SetColor("_SunColor", Rgb(look.Sun));
                Vector3 direction = -sun.transform.forward;
                sky.SetVector("_SunDirection", direction);
                sky.SetFloat("_SunStrength", circuit.Id == CourseDefinition.Viaduct.Id ? 0f : 1f);
                RenderSettings.skybox = sky;
            }
            RenderSettings.sun = light;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(Rgb(look.Sky), Color.white, 0.48f);
            RenderSettings.ambientEquatorColor = Color.Lerp(Rgb(look.Horizon), Color.gray, 0.52f);
            RenderSettings.ambientGroundColor = Rgb(look.Ground) * 0.55f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Rgb(look.Horizon);
            RenderSettings.fogDensity = look.Haze;
        }

        /// <summary>Restores render settings before the race materials are released.</summary>
        internal void RestoreLighting()
        {
            previous?.Restore();
            previous = null;
        }

        /// <summary>Lights the service lane beneath its existing roof without changing physics.</summary>
        internal void LightServiceTunnel()
        {
            Material fixture = course.Paint(0xffd795, true);
            for (int n = 0; n < 3; n++)
            {
                Vector3 p = new(-53.5f + n * 0.8f, 4.21f, -1 - n * 5f);
                GameObject panel = course.Cube("Service tunnel fixture", p, new(4.1f, 0.08f, 0.22f),
                    Quaternion.Euler(0, -10, 0), fixture);
                var bulb = Child(course.Root, "Service tunnel light").AddComponent<Light>();
                bulb.transform.localPosition = panel.transform.localPosition + Vector3.down * 0.16f;
                bulb.type = LightType.Point;
                bulb.color = Rgb(0xffd795);
                bulb.intensity = 2.2f;
                bulb.range = 8f;
            }
        }
    }
}
