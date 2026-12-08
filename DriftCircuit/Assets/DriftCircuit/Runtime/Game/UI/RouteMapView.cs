using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    /// <summary>The small route drawing on Race Setup.</summary>
    internal sealed class RouteMapView
    {
        private readonly RectTransform routeMap;
        private readonly List<RectTransform> routeLines = new();
        private CourseDefinition drawnCircuit;

        /// <param name="panel">The panel the route is drawn in; its color fills the gap under a bridge.</param>
        internal RouteMapView(RectTransform panel) => routeMap = panel;

        /// <summary>Draws a circuit's two routes, replacing the previous drawing.</summary>
        internal void Show(CourseDefinition circuit)
        {
            if (drawnCircuit == circuit)
                return;
            foreach (RectTransform line in routeLines)
                UnityEngine.Object.Destroy(line.gameObject);
            routeLines.Clear();
            drawnCircuit = circuit;

            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Station[] route in new[] { circuit.Main, circuit.Shortcut })
            foreach (Station point in route)
            {
                Vector2 position = new(point.Center.x, point.Center.z);
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
            }
            Vector2 extent = max - min;
            Vector2 center = (max + min) / 2;
            float scale = Mathf.Min(344 / Mathf.Max(1, extent.x), 144 / Mathf.Max(1, extent.y));
            DrawRoute(circuit.Main, center, scale, Aqua, true);
            int branchSegments = circuit.RouteBounds.HasValue ? circuit.ShortcutRejoin : circuit.Shortcut.Length - 1;
            DrawRoute(circuit.Shortcut, center, scale, Gold, false, branchSegments);
            if (circuit.RouteBounds.HasValue)
                DrawOverpasses(circuit, center, scale);
        }

        /// <summary>Masks the lower route where roads cross in plan, then draws the upper deck over the gap.</summary>
        private void DrawOverpasses(CourseDefinition circuit, Vector2 center, float scale)
        {
            Station[][] routes = { circuit.Main, circuit.Shortcut };
            Color[] colors = { Aqua, Gold };
            for (int a = 0; a < routes.Length; a++)
            for (int b = a; b < routes.Length; b++)
            {
                int countA = a == 0 ? circuit.Main.Length : circuit.ShortcutRejoin;
                int countB = b == 0 ? circuit.Main.Length : circuit.ShortcutRejoin;
                for (int i = 0; i < countA; i++)
                for (int j = a == b ? i + 2 : 0; j < countB; j++)
                {
                    Vector3 from = routes[a][i].Center, to = routes[a][(i + 1) % routes[a].Length].Center;
                    Vector3 otherFrom = routes[b][j].Center, otherTo = routes[b][(j + 1) % routes[b].Length].Center;
                    Vector2 edge = new(to.x - from.x, to.z - from.z);
                    Vector2 otherEdge = new(otherTo.x - otherFrom.x, otherTo.z - otherFrom.z);
                    Vector2 delta = new(otherFrom.x - from.x, otherFrom.z - from.z);
                    float determinant = Cross(edge, otherEdge);
                    if (Mathf.Abs(determinant) < 0.01f) continue;
                    float along = Cross(delta, otherEdge) / determinant;
                    float across = Cross(delta, edge) / determinant;
                    if (along < 0f || along >= 1f || across < 0f || across >= 1f) continue;
                    Vector3 hit = Vector3.Lerp(from, to, along);
                    float heightDelta = hit.y - Mathf.Lerp(otherFrom.y, otherTo.y, across);
                    if (Mathf.Abs(heightDelta) < 3f) continue;
                    Vector2 point = (new Vector2(hit.x, hit.z) - center) * scale;
                    bool firstAbove = heightDelta > 0;
                    Vector2 above = firstAbove ? edge : otherEdge;
                    float angle = Mathf.Atan2(above.y, above.x) * Mathf.Rad2Deg;
                    RectTransform gap = Panel("Lower deck gap", routeMap, Center, point, new(20, 11), routeMap.GetComponent<Image>().color);
                    RectTransform deck = Panel("Upper deck", routeMap, Center, point, new(23, 4), colors[firstAbove ? a : b]);
                    gap.localRotation = deck.localRotation = Quaternion.Euler(0, 0, angle);
                    routeLines.Add(gap);
                    routeLines.Add(deck);
                }
            }
        }

        /// <summary>Returns the signed area of the parallelogram spanned by two map vectors.</summary>
        private static float Cross(Vector2 first, Vector2 second) => first.x * second.y - first.y * second.x;

        /// <summary>Draws each authored map segment up to the end of the selected ribbon.</summary>
        private void DrawRoute(Station[] route, Vector2 center, float scale, Color color, bool closed, int segmentCount = 0)
        {
            int segments = closed ? route.Length : segmentCount;
            for (int i = 0; i < segments; i++)
            {
                Vector3 from = route[i].Center;
                Vector3 to = route[(i + 1) % route.Length].Center;
                Vector2 startPoint = (new Vector2(from.x, from.z) - center) * scale;
                Vector2 endPoint = (new Vector2(to.x, to.z) - center) * scale;
                Vector2 edge = endPoint - startPoint;
                if (edge.sqrMagnitude < 0.01f)
                    continue;

                RectTransform line = Panel("Route segment", routeMap, Center, (startPoint + endPoint) / 2,
                    new(edge.magnitude + 2, 4), color);
                line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg);
                routeLines.Add(line);
            }
        }
    }
}
