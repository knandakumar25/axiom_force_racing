using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// One chase camera per local player, plus the underwater view where a circuit has water.
    /// The first camera is the main camera and carries the audio listener.
    /// </summary>
    internal sealed class RaceCameras
    {
        private readonly Transform[] views;
        private readonly HarborCamera[] harborViews;
        private readonly bool checkSmoothedPath;

        /// <summary>Screen area of each player's camera, in player order.</summary>
        internal Rect[] Viewports { get; }

        /// <summary>Applies the circuit's lighting and creates the cameras under the race root.</summary>
        internal RaceCameras(CourseDefinition circuit, TrackBuilder course, Transform raceRoot,
            List<Object> owned, int players)
        {
            course.Environment.ApplyLighting();
            checkSmoothedPath = circuit.RouteBounds.HasValue;
            views = new Transform[players];
            float? waterHeight = circuit == CourseDefinition.RedesignedDocks ? HarborRoute.WaterHeight : circuit.Design?.WaterHeight;
            int waterMask = waterHeight.HasValue ? HarborCamera.BuildVolume(raceRoot, owned) : 0;
            harborViews = waterHeight.HasValue ? new HarborCamera[players] : null;
            Viewports = SplitScreenLayout.For(players);
            for (int p = 0; p < players; p++)
            {
                var view = new GameObject(p == 0 ? "Chase camera" : $"Chase camera P{p + 1}");
                if (p == 0) view.tag = "MainCamera";
                views[p] = view.transform;
                views[p].SetParent(raceRoot, false);
                Camera cam = view.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.backgroundColor = new Color(0.07f, 0.10f, 0.17f);
                cam.fieldOfView = 68f;
                cam.nearClipPlane = 0.15f;
                cam.farClipPlane = 580f;
                cam.rect = Viewports[p];
                if (waterHeight.HasValue)
                {
                    harborViews[p] = view.AddComponent<HarborCamera>();
                    harborViews[p].Configure(cam, waterMask, waterHeight.Value, course.Environment.WaterRegion);
                }
                if (p == 0)
                    view.AddComponent<AudioListener>();
            }
        }

        /// <summary>Eases every camera toward its kart; call once per frame after bodies have moved.</summary>
        internal void Follow(Kart[] karts, float blend)
        {
            for (int p = 0; p < views.Length && p < karts.Length; p++)
            {
                if (views[p] && karts[p] != null)
                {
                    Move(views[p], karts[p].Body.transform.position, karts[p].Body.transform.forward,
                        blend, checkSmoothedPath);
                    harborViews?[p].SampleWaterHeight();
                }
            }
        }

        /// <summary>Jumps one player's camera behind a kart that has just been placed.</summary>
        internal void Cut(int player, Vector3 position, Vector3 forward)
        {
            if (player < views.Length && views[player])
                Move(views[player], position, forward, 1f, false);
        }

        /// <summary>Eases toward the chase position and draws it in if a barrier blocks the view.</summary>
        private static void Move(Transform cam, Vector3 position, Vector3 forward, float blend, bool checkPath)
        {
            Vector3 focus = position + forward * 3.4f + Vector3.up * 0.6f;
            Vector3 desired = position - forward * 8.8f + Vector3.up * 5.8f;
            desired = Clip(focus, desired);
            Vector3 smoothed = Vector3.Lerp(cam.position, desired, blend);
            // Smoothing can cross a roof even when its two endpoints are clear.
            cam.position = checkPath ? Clip(focus, smoothed) : smoothed;
            cam.rotation = Quaternion.Slerp(cam.rotation,
                Quaternion.LookRotation(focus - cam.position), blend);
        }

        /// <summary>Retracts a chase position before the nearest solid obstruction.</summary>
        private static Vector3 Clip(Vector3 focus, Vector3 desired)
        {
            Vector3 offset = desired - focus;
            if (Physics.SphereCast(focus, 0.28f, offset.normalized, out RaycastHit hit,
                    offset.magnitude, 1 << 0, QueryTriggerInteraction.Ignore))
                return focus + offset.normalized * Mathf.Max(0.65f, hit.distance - 0.25f);
            return desired;
        }
    }
}
