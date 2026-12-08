using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriftCircuit
{
    // Gates, item gates and the shared painted-box helpers.
    internal sealed partial class TrackBuilder
    {
        private const float FinishHeaderHeight = 8.2f;

        /// <summary>Places a gantry and a road marking at the rules engine's gate plane.</summary>
        private void BuildGate(int index)
        {
            Checkpoint gate = definition.Gates[index];
            Material marker = gateMaterials[index] = Paint(0x5debdc, true);
            BuildGate(gate, marker, index == definition.Gates.Length - 1);
        }

        /// <summary>Reuses the non-solid checkpoint gantry and existing text presentation for pickups.</summary>
        internal void BuildRelayGates()
        {
            foreach (Checkpoint gate in PickupLayouts.GatesFor(definition))
            {
                Material color = gate.Name == "PULSE SHIELD" ? Paint(0x34f4ff, true) :
                    gate.Name == "FLUX RIBBON" ? Paint(0xf04be8, true) :
                    gate.Name == "SIGNAL TAP" ? Paint(0xff9a3c, true) :
                    gate.Name == "SLIPSTREAM LINK" ? Paint(0x4cff9a, true) :
                    gate.Name == "ITEM GATE" ? cyan : amber;
                BuildGate(gate, color, false);
                var label = new GameObject(gate.Name + " label");
                label.transform.SetParent(root, false);
                label.transform.SetPositionAndRotation(gate.Center + Vector3.up * 3.35f,
                    Quaternion.LookRotation(gate.Forward));
                var text = label.AddComponent<TextMesh>();
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.font = font;
                text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                text.text = gate.Name;
                text.anchor = TextAnchor.MiddleCenter;
                text.characterSize = 0.22f;
                text.fontSize = 48;
                text.color = color.color;
            }
        }

        /// <summary>Builds a non-solid bounded gate, with checkers only at the lap finish.</summary>
        private void BuildGate(Checkpoint gate, Material marker, bool finish)
        {
            Vector3 right = Vector3.Cross(Vector3.up, gate.Forward);
            Quaternion rotation = Quaternion.LookRotation(gate.Forward);
            float width = gate.HalfWidth;
            // The grid lines up just past the finish gate with the chase cameras still behind it. Its
            // header is high enough to stay out of their view; the other gates are lower.
            float header = finish ? FinishHeaderHeight : 3.75f;
            for (int side = -1; side <= 1; side += 2)
                Cube(gate.Name + " pylon", gate.Center + right * width * side + Vector3.up * ((header + 0.05f) / 2f),
                    new(0.34f, header + 0.05f, 0.42f), rotation, marker);
            Cube(gate.Name + " header", gate.Center + Vector3.up * header, new(width * 2, 0.23f, 0.4f), rotation, marker);
            if (finish)
            {
                for (int stripe = 0; stripe < 12; stripe++)
                {
                    float tile = width / 6f;
                    for (int row = 0; row < 2; row++)
                        Cube("Finish checker", gate.Center + right * (-width + (stripe + 0.5f) * tile) +
                            gate.Forward * ((row - 0.5f) * tile) + Vector3.up * 0.028f,
                            new(tile, 0.026f, tile), rotation, (stripe + row) % 2 == 0 ? white : dark);
                }
            }
            else
                Cube(gate.Name + " crossing", gate.Center + Vector3.up * 0.028f,
                    new(width * 2, 0.025f, 0.24f), rotation, marker);
        }

        /// <summary>Creates a tracked material using the active render pipeline's default shader.</summary>
        public Material Paint(uint rgb, bool luminous = false)
        {
            Shader shader = GraphicsSettings.currentRenderPipeline?.defaultMaterial?.shader ?? Shader.Find("Standard");
            Color color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            var material = new Material(shader) { color = color };
            material.SetFloat("_Smoothness", 0.18f);
            if (luminous)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * 0.42f);
            }
            owned.Add(material);
            return material;
        }

        /// <summary>Places a primitive block using a shared material and optional solid collision.</summary>
        public GameObject Cube(string name, Vector3 position, Vector3 scale, Quaternion rotation,
            Material material, bool solid = false, Transform parent = null)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent ? parent : root, false);
            box.transform.SetLocalPositionAndRotation(position, rotation);
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.GetComponent<BoxCollider>().enabled = solid;
            return box;
        }
    }
}
