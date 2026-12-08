using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // How the road looks: surface materials and the generated road view.
    internal sealed partial class TrialEnvironment
    {
        /// <summary>Builds tileable aggregate with enough contrast to read as the kart moves.</summary>
        internal Material RoadSurface(bool alternate)
        {
            uint color = look.Concrete ? (alternate ? 0x656661u : 0x828883u) :
                alternate ? 0x545356u : 0x383d43u;
            Material material = course.Paint(color);
            var texture = new Texture2D(128, 128, TextureFormat.RGBA32, true)
            {
                name = look.Concrete ? "Circuit concrete aggregate" : "Circuit asphalt aggregate",
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8
            };
            var pixels = new Color32[128 * 128];
            var random = new System.Random(713);
            for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                double variation = random.NextDouble() * (look.Concrete ? 33 : 61);
                float aggregate = Mathf.Sin(x * Mathf.PI / 16) * Mathf.Sin(y * Mathf.PI / 32);
                // Concrete expansion joints meet at the texture boundary.
                int joint = look.Concrete && (y < 2 || x < 1) ? 25 : 0;
                byte shade = (byte)(224 - (int)variation - joint + 6 * aggregate);
                pixels[y * 128 + x] = new Color32(shade, shade, shade, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            owned.Add(texture);
            material.mainTexture = texture;
            return material;
        }

        /// <summary>Builds the visual ribbon with an extra UV seam vertex pair on closed loops.</summary>
        internal void BuildRoadView(GameObject road, Vector3[] edges, List<Station> stations, bool[] barrierEdges,
            bool closed, Material surface, Material routeColor, Material rail)
        {
            var trim = new RoadMesh();
            int count = stations.Count;
            int segments = closed ? count : count - 1;
            int rejoin = closed ? segments : RouteSampler.ClosestStation(stations, circuit.Shortcut[circuit.ShortcutRejoin].Center);
            int split = closed ? RouteSampler.ClosestStation(stations, circuit.Shortcut[0].Center) : 0;
            bool descent = closed && CircuitProfile.For(circuit).MarksOuterMerge;
            int outerMerge = descent ? RouteSampler.ClosestStation(stations, circuit.Shortcut[circuit.ShortcutRejoin].Center) : -1;
            var roadVertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[roadVertices.Length];
            var faces = new int[segments * 6];
            System.Array.Copy(edges, roadVertices, edges.Length);
            if (closed)
            {
                roadVertices[^2] = edges[0];
                roadVertices[^1] = edges[1];
            }
            float distance = 0;
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % count;
                Vector3 a = edges[i * 2], b = edges[i * 2 + 1], c = edges[next * 2], d = edges[next * 2 + 1];
                float end = distance + Vector3.Distance(stations[i].Center, stations[next].Center);
                int v = i * 2, face = i * 6;
                uv[v] = new(0, distance / 4);
                uv[v + 1] = new(stations[i].Width / 2f, distance / 4);
                faces[face] = v; faces[face + 1] = v + 2; faces[face + 2] = v + 1;
                faces[face + 3] = v + 1; faces[face + 4] = v + 2; faces[face + 5] = v + 3;
                Vector3 acrossA = (b - a).normalized, acrossB = (d - c).normalized;
                Vector3 up = Vector3.Cross(c - a, acrossA).normalized;
                Vector3 lift = up * 0.046f;
                for (int side = 0; side < 2; side++)
                {
                    Vector3 p = side == 0 ? a : b, q = side == 0 ? c : d;
                    if (!barrierEdges[v + side]) continue;
                    Vector3 middle = (p + q) * 0.5f;
                    Quaternion rotation = Quaternion.LookRotation(q - p);
                    float length = Vector3.Distance(p, q);
                    trim.Box(middle + Vector3.up * 0.38f, rotation, new(0.45f, 0.76f, length + 0.16f), 5);
                    trim.Box(middle + Vector3.up * 0.78f, rotation, new(0.12f, 0.06f, length * 0.78f), 4);
                    Vector3 insideA = side == 0 ? acrossA : -acrossA;
                    Vector3 insideB = side == 0 ? acrossB : -acrossB;
                    trim.Quad(p - insideA * 1.4f - lift, p + insideA * 0.65f - lift,
                        q - insideB * 1.4f - lift, q + insideB * 0.65f - lift, 0, reverse: side == 1);
                    trim.Quad(p + insideA * 0.29f + lift, p + insideA * 0.65f + lift,
                        q + insideB * 0.29f + lift, q + insideB * 0.65f + lift, (i / 2) % 2 == 0 ? 1 : 2, reverse: side == 1);
                    // Suspended decks have a shallow fascia so they leave lower roads and sightlines open.
                    Vector3 outsideP = p - insideA * 1.39f - lift, outsideQ = q - insideB * 1.39f - lift;
                    Vector3 baseP = outsideP, baseQ = outsideQ;
                    if (circuit.RouteBounds.HasValue)
                    {
                        baseP.y -= 0.88f;
                        baseQ.y -= 0.88f;
                    }
                    else
                    {
                        baseP.y = Mathf.Min(outsideP.y - 0.12f, GroundHeight(outsideP.x, outsideP.z) - 0.12f);
                        baseQ.y = Mathf.Min(outsideQ.y - 0.12f, GroundHeight(outsideQ.x, outsideQ.z) - 0.12f);
                    }
                    if (side == 0) trim.Quad(baseP, outsideP, baseQ, outsideQ, 3);
                    else trim.Quad(outsideP, baseP, outsideQ, baseQ, 3);
                }

                Vector3 center = (a + b) * 0.5f, nextCenter = (c + d) * 0.5f;
                Vector3 tangent = (nextCenter - center).normalized;
                if ((!closed && (i == 4 || i == rejoin - 3)) || (closed && i == (split + segments - 8) % segments) ||
                    (descent && (i == split + 8 || i == outerMerge - 4)))
                    trim.Arrow(center + lift, acrossA, tangent, 4);
                if (descent && i >= split - 5 && i <= split - 2)
                    trim.Quad(center - acrossA * 4.6f + lift, center + acrossA * 4.6f + lift,
                        center - acrossA * 4.6f + lift + tangent * 0.22f,
                        center + acrossA * 4.6f + lift + tangent * 0.22f, 4);
                distance = end;
            }
            uv[^2] = new(0, distance / 4);
            uv[^1] = new(stations[closed ? 0 : count - 1].Width / 2f, distance / 4);
            var mesh = new Mesh { name = road.name + " surface", vertices = roadVertices, triangles = faces, uv = uv };
            mesh.RecalculateNormals();
            if (closed)
            {
                Vector3[] normals = mesh.normals;
                normals[0] = normals[^2] = (normals[0] + normals[^2]).normalized;
                normals[1] = normals[^1] = (normals[1] + normals[^1]).normalized;
                mesh.normals = normals;
            }
            owned.Add(mesh);
            road.AddComponent<MeshFilter>().sharedMesh = mesh;
            road.AddComponent<MeshRenderer>().sharedMaterial = surface;
            Publish(Child(road.transform, "Shoulders, curbs, rails and route paint"), trim,
                course.Paint(look.Concrete ? 0x9b9b88u : 0x84776au), course.Paint(0xb9b9ae),
                course.Paint(closed ? 0x4f7e85u : 0x9d5d31u), course.Paint(0x5f6765), routeColor, rail);
        }

        /// <summary>Publishes a mesh owned by this race without adding physics components.</summary>
        private void Publish(GameObject obj, RoadMesh source, params Material[] materials)
        {
            Mesh mesh = source.Finish(obj.name, materials.Length);
            owned.Add(mesh);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        /// <summary>Batches scenery faces by material and keeps repeatable road UVs.</summary>
        private sealed class RoadMesh
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector2> uv = new();
            private readonly List<int>[] faces = { new(), new(), new(), new(), new(), new() };

            /// <summary>Adds a two-triangle face with optional measured UV extents.</summary>
            public void Ribbon(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int material,
                float widthA, float widthB, float start, float end)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                uv.Add(new(0, start)); uv.Add(new(widthA, start)); uv.Add(new(0, end)); uv.Add(new(widthB, end));
                faces[material].Add(i); faces[material].Add(i + 2); faces[material].Add(i + 1);
                faces[material].Add(i + 1); faces[material].Add(i + 2); faces[material].Add(i + 3);
            }

            /// <summary>Adds an untextured two-triangle face.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int material, bool reverse = false)
            {
                if (reverse) Ribbon(b, a, d, c, material, 1, 1, 0, 1);
                else Ribbon(a, b, c, d, material, 1, 1, 0, 1);
            }

            /// <summary>Adds a single flat facet.</summary>
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, int material)
            {
                faces[material].Add(vertices.Count); faces[material].Add(vertices.Count + 1);
                faces[material].Add(vertices.Count + 2);
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                uv.Add(Vector2.zero); uv.Add(Vector2.up); uv.Add(Vector2.one);
            }

            /// <summary>Adds the six faces of a fitted rail or reflector in circuit coordinates.</summary>
            public void Box(Vector3 center, Quaternion rotation, Vector3 size, int material)
            {
                Vector3 r = rotation * Vector3.right * (size.x * 0.5f);
                Vector3 u = rotation * Vector3.up * (size.y * 0.5f);
                Vector3 f = rotation * Vector3.forward * (size.z * 0.5f);
                Vector3 a = center - r - u - f, b = center + r - u - f;
                Vector3 c = center - r + u - f, d = center + r + u - f;
                Vector3 e = center - r - u + f, g = center - r + u + f;
                Vector3 h = center + r + u + f, j = center + r - u + f;
                Quad(a, b, c, d, material);
                Quad(j, e, h, g, material);
                Quad(e, a, g, c, material);
                Quad(b, j, d, h, material);
                Quad(c, d, g, h, material);
                Quad(e, j, a, b, material);
            }

            /// <summary>Draws a direction arrow against the sampled road tangent and bank.</summary>
            public void Arrow(Vector3 p, Vector3 right, Vector3 forward, int material)
            {
                Quad(p - right * 0.15f - forward * 1.6f, p + right * 0.15f - forward * 1.6f,
                    p - right * 0.15f, p + right * 0.15f, material);
                Triangle(p - right * 0.7f, p + forward * 1.25f, p + right * 0.7f, material);
            }

            /// <summary>Builds a Unity mesh with one submesh per material.</summary>
            public Mesh Finish(string name, int materialCount)
            {
                var mesh = new Mesh { name = name, subMeshCount = materialCount };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                for (int i = 0; i < materialCount; i++) mesh.SetTriangles(faces[i], i);
                mesh.RecalculateNormals();
                return mesh;
            }
        }
    }
}
