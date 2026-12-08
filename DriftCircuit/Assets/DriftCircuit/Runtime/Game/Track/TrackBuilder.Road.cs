using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // Road surface meshes and barrier colliders.
    internal sealed partial class TrackBuilder
    {
        /// <summary>Builds a continuous road ribbon and spaces barriers along its sampled edges.</summary>
        private void BuildRoad(string name, List<Station> stations, List<Station> other, bool closed,
            Material surface, Material marking)
        {
            int count = stations.Count;
            int segments = closed ? count : count - 1;
            float height = closed ? 0 : 0.018f; // Clears coincident faces where the ribbons overlap.
            var vertices = new Vector3[count * 2];
            var triangles = new int[segments * 6];
            var barrierEdges = new bool[segments * 2];
            for (int i = 0; i < count; i++)
            {
                Station station = stations[i];
                Vector3 before = stations[closed ? (i + count - 1) % count : Mathf.Max(0, i - 1)].Center;
                Vector3 after = stations[closed ? (i + 1) % count : Mathf.Min(count - 1, i + 1)].Center;
                Vector3 tangent = (after - before).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, tangent);
                if (Mathf.Abs(station.Bank) > 0.01f)
                    right = Quaternion.AngleAxis(station.Bank, tangent) * right;
                Vector3 center = station.Center + Vector3.up * height;
                vertices[i * 2] = center - right * station.Width;
                vertices[i * 2 + 1] = center + right * station.Width;
            }
            for (int i = 0; i < segments; i++)
            {
                int a = i * 2, b = (i + 1) % count * 2, start = i * 6;
                triangles[start] = a;
                triangles[start + 1] = b;
                triangles[start + 2] = a + 1;
                triangles[start + 3] = a + 1;
                triangles[start + 4] = b;
                triangles[start + 5] = b + 1;
                barrierEdges[a] = AddEdge(vertices[a], vertices[b], other, !closed);
                barrierEdges[a + 1] = AddEdge(vertices[a + 1], vertices[b + 1], other, !closed);
            }
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            owned.Add(mesh);
            var obj = new GameObject(name);
            obj.transform.SetParent(root, false);
            obj.AddComponent<MeshCollider>().sharedMesh = mesh;
            if (definition.RouteBounds.HasValue)
                BuildRailCollider(obj, vertices, barrierEdges);
            environment.BuildRoadView(obj, vertices, stations, barrierEdges, closed, surface, marking, rail);
        }

        /// <summary>Uses flush inward faces on elevated roads so pitched rail joints cannot catch a kart.</summary>
        private void BuildRailCollider(GameObject road, Vector3[] edges, bool[] barrierEdges)
        {
            var points = new List<Vector3>(barrierEdges.Length * 4);
            var faces = new List<int>(barrierEdges.Length * 6);
            for (int i = 0; i < barrierEdges.Length; i++)
            {
                if (!barrierEdges[i]) continue;
                bool left = i % 2 == 0;
                int next = (i + 2) % edges.Length;
                Vector3 a = left ? edges[i] : edges[next];
                Vector3 b = left ? edges[next] : edges[i];
                int first = points.Count;
                points.Add(a - Vector3.up * 0.20f);
                points.Add(a + Vector3.up * 0.77f);
                points.Add(b - Vector3.up * 0.20f);
                points.Add(b + Vector3.up * 0.77f);
                faces.Add(first);
                faces.Add(first + 1);
                faces.Add(first + 2);
                faces.Add(first + 2);
                faces.Add(first + 1);
                faces.Add(first + 3);
            }
            if (faces.Count == 0) return;
            var railMesh = new Mesh { name = road.name + " collision rails" };
            railMesh.SetVertices(points);
            railMesh.SetTriangles(faces, 0);
            owned.Add(railMesh);
            road.AddComponent<MeshCollider>().sharedMesh = railMesh;
        }

        /// <summary>Leaves open edges at the split and merge so both branches can be driven.</summary>
        private bool AddEdge(Vector3 a, Vector3 b, List<Station> other, bool otherClosed)
        {
            Vector3 middle = (a + b) * 0.5f;
            // Open the outside guard before the ridge peels away. Its narrow deck doesn't
            // reach the main-road edge until after both routes have started passing the split.
            Vector3 split = other[0].Center;
            bool ridgeEntry = !otherClosed && CircuitProfile.For(definition).RidgeEntry &&
                middle.x < split.x - 3f && Mathf.Abs(middle.z - split.z) < 5f;
            if (ridgeEntry || NearRoad(middle, other, otherClosed))
                return false;
            if (definition.RouteBounds.HasValue)
                return true;
            Quaternion rotation = Quaternion.LookRotation(b - a);
            float length = Vector3.Distance(a, b);
            GameObject barrier = Cube("Barrier", middle + Vector3.up * 0.38f,
                new(0.45f, 0.76f, length + 0.16f), rotation, rail, true);
            barrier.GetComponent<Renderer>().enabled = false; // The view batches all rail and reflector faces.
            return true;
        }

        /// <summary>Checks a sampled edge against the width and elevation of the adjacent road.</summary>
        private static bool NearRoad(Vector3 point, List<Station> stations, bool closed)
        {
            int segments = closed ? stations.Count : stations.Count - 1;
            for (int i = 0; i < segments; i++)
            {
                Station a = stations[i], b = stations[(i + 1) % stations.Count];
                Vector3 segment = b.Center - a.Center;
                float t = Mathf.Clamp01(Vector3.Dot(point - a.Center, segment) / segment.sqrMagnitude);
                Station nearest = Station.Lerp(a, b, t);
                float clearance = nearest.Width + 1.1f;
                Vector2 flatDelta = new(point.x - nearest.Center.x, point.z - nearest.Center.z);
                if (Mathf.Abs(point.y - nearest.Center.y) <= 2.5f && flatDelta.sqrMagnitude < clearance * clearance)
                    return true;
            }
            return false;
        }
    }
}
