using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Turns authored route stations into the rounded, evenly spaced line the road is built from.</summary>
    internal static class RouteSampler
    {
        /// <summary>Returns the sampled course centerline for the rival and input-driven play tests.</summary>
        internal static Vector3[] DrivingLine(CourseDefinition definition, bool takeShortcut)
        {
            var stations = Sample(definition.Main, true, definition.RouteBounds.HasValue);
            if (takeShortcut)
            {
                int split = ClosestStation(stations, definition.Shortcut[0].Center);
                var branch = Sample(definition.Shortcut, false, definition.RouteBounds.HasValue);
                Vector3 authoredJoin = definition.Shortcut[definition.ShortcutRejoin].Center;
                int rejoin = ClosestStation(stations, authoredJoin);
                int merge;
                if (definition.RouteBounds.HasValue)
                {
                    // Both routes share the next station. Splice on that shared stretch after the bends.
                    Vector3 common = Vector3.Lerp(authoredJoin, definition.Shortcut[definition.ShortcutRejoin + 1].Center, 0.65f);
                    rejoin = ClosestStation(stations, common);
                    merge = ClosestStation(branch, stations[rejoin].Center);
                }
                else
                {
                    Vector3 mergePoint = stations[rejoin].Center;
                    Vector3 forward = (stations[rejoin + 1].Center - mergePoint).normalized;
                    merge = branch.FindIndex(s => Vector3.Dot(s.Center - mergePoint, forward) >= 0f);
                }
                if (merge >= 0)
                    branch.RemoveRange(merge, branch.Count - merge);
                stations.RemoveRange(split, rejoin - split);
                stations.InsertRange(split, branch);
            }
            return stations.ConvertAll(s => s.Center).ToArray();
        }

        /// <summary>Finds a route connection even when corner smoothing moves its sampled center.</summary>
        internal static int ClosestStation(List<Station> stations, Vector3 point)
        {
            int index = 0;
            for (int i = 1; i < stations.Count; i++)
                if ((stations[i].Center - point).sqrMagnitude < (stations[index].Center - point).sqrMagnitude)
                    index = i;
            return index;
        }

        /// <summary>Rounds the authored bends and samples the road for mesh and barrier construction.</summary>
        internal static List<Station> Sample(Station[] route, bool closed, bool relaxedBends)
        {
            var corners = new List<Station>();
            for (int i = 0; i < route.Length; i++)
            {
                Station current = route[i];
                if (!closed && (i == 0 || i == route.Length - 1))
                {
                    corners.Add(current);
                    continue;
                }
                Station previous = route[(i + route.Length - 1) % route.Length];
                Station next = route[(i + 1) % route.Length];
                Vector3 incoming = current.Center - previous.Center;
                Vector3 outgoing = next.Center - current.Center;
                if (Vector3.Dot(incoming.normalized, outgoing.normalized) > 0.999f)
                {
                    corners.Add(current);
                    continue;
                }
                float inset = Mathf.Min(relaxedBends ? 22f : 9f,
                    Mathf.Min(incoming.magnitude, outgoing.magnitude) * 0.44f);
                Station start = Station.Lerp(current, previous, inset / incoming.magnitude);
                Station end = Station.Lerp(current, next, inset / outgoing.magnitude);
                for (int step = 0; step <= 5; step++)
                {
                    float t = step / 5f;
                    corners.Add(Station.Lerp(Station.Lerp(start, current, t), Station.Lerp(current, end, t), t));
                }
            }
            if (closed)
                corners.Add(corners[0]);

            var result = new List<Station>();
            for (int i = 1; i < corners.Count; i++)
            {
                Station a = corners[i - 1], b = corners[i];
                int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a.Center, b.Center) / 2.8f));
                for (int piece = 0; piece < pieces; piece++)
                {
                    float t = (float)piece / pieces;
                    result.Add(i == 1 && route == CourseDefinition.CyberGrave.Shortcut // This ridge branch alone leaves on a ramp.
                        ? RidgeDeparture(a, b, t) : Station.Lerp(a, b, t));
                }
            }
            if (!closed)
                result.Add(corners[^1]);
            return result;
        }

        /// <summary>Starts the ridge from the shared road tangent and rolls in the bank after the split.</summary>
        private static Station RidgeDeparture(Station split, Station next, float t)
        {
            Vector3 offset = next.Center - split.Center;
            Vector3 first = split.Center + Vector3.back * (offset.magnitude / 3f);
            Vector3 second = next.Center - offset / 3f;
            Vector3 a = Vector3.Lerp(split.Center, first, t);
            Vector3 b = Vector3.Lerp(first, second, t);
            Vector3 c = Vector3.Lerp(second, next.Center, t);
            Vector3 center = Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);
            return new Station(center, Mathf.Lerp(split.Width, next.Width, t), Mathf.Lerp(split.Bank, next.Bank, t * t));
        }
    }
}
