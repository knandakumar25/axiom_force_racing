using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Notices a kart driving a shortcut from one end to the other. It watches only the part of the
    /// branch whose road does not overlap the main road, in order, so using the main road or driving
    /// the branch backwards earns nothing.
    /// </summary>
    internal sealed class ShortcutTracker
    {
        /// <summary>How many points may be missed in one step, for fast corners and jumps.</summary>
        private const int Window = 6;
        /// <summary>Largest height difference between a kart and the branch it is on.</summary>
        private const float Height = 6f;

        private readonly List<Station> points = new();
        private int next;

        /// <summary>The number of branch points that must be passed; zero means it cannot be detected.</summary>
        internal int Length => points.Count;

        /// <summary>Keeps the branch stations that are clear of the main road.</summary>
        /// <param name="main">The main road sampled as a closed loop.</param>
        /// <param name="branch">The sampled shortcut, in driving order.</param>
        internal ShortcutTracker(IReadOnlyList<Station> main, IReadOnlyList<Station> branch)
        {
            foreach (Station station in branch)
                if (ClearOfMain(station, main))
                    points.Add(station);
        }

        /// <summary>Forgets progress, after a restart or a reset to the road.</summary>
        internal void Reset() => next = 0;

        /// <summary>Takes the kart's position for one step; true when it completes the shortcut.</summary>
        internal bool Advance(Vector3 position)
        {
            for (int i = Mathf.Min(next + Window, points.Count - 1); i >= next; i--)
            {
                if (!Near(position, points[i].Center, points[i].Width * 0.5f))
                    continue;
                next = i + 1;
                break;
            }
            if (points.Count == 0 || next < points.Count)
                return false;
            next = 0;
            return true;
        }

        /// <summary>True when no segment of the main road overlaps a road of this width here.</summary>
        private static bool ClearOfMain(Station station, IReadOnlyList<Station> main)
        {
            for (int i = 0; i < main.Count; i++)
            {
                Station from = main[i], to = main[(i + 1) % main.Count];
                Vector3 along = to.Center - from.Center;
                float t = along.sqrMagnitude > 0f
                    ? Mathf.Clamp01(Vector3.Dot(station.Center - from.Center, along) / along.sqrMagnitude) : 0f;
                Station nearest = Station.Lerp(from, to, t);
                if (Near(station.Center, nearest.Center, (station.Width + nearest.Width) * 0.5f))
                    return false;
            }
            return true;
        }

        /// <summary>Within a horizontal distance and a similar height.</summary>
        private static bool Near(Vector3 a, Vector3 b, float distance)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z <= distance * distance && Mathf.Abs(a.y - b.y) <= Height;
        }
    }
}
