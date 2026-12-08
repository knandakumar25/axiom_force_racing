using UnityEngine;
using UnityEngine.UI;

namespace DriftCircuit
{
    /// <summary>The colors, fonts and small widget builders every screen shares.</summary>
    internal static class UiKit
    {
        internal static readonly Color Background = new Color32(12, 15, 20, 255);

        internal static readonly Color Ink = new Color32(21, 26, 33, 245);

        internal static readonly Color Surface = new Color32(34, 42, 52, 255);

        internal static readonly Color Line = new Color32(58, 72, 86, 255);

        internal static readonly Color Aqua = new Color32(95, 239, 252, 255);

        internal static readonly Color Gold = new Color32(255, 195, 103, 255);

        internal static readonly Color Muted = new Color32(177, 193, 208, 255);

        internal static readonly Vector2 TopLeft = new(0, 1);

        internal static readonly Vector2 TopRight = Vector2.one;

        internal static readonly Vector2 Center = Vector2.one * 0.5f;

        internal static readonly Font RegularFont = Resources.Load<Font>("Fonts/ChakraPetch-Regular");

        internal static readonly Font BoldFont = Resources.Load<Font>("Fonts/ChakraPetch-Bold");

        /// <summary>The text on a button.</summary>
        internal static Text ButtonLabel(Button button) => button.GetComponentInChildren<Text>(true);

        /// <summary>A label placed from its parent's top-left corner, y downwards.</summary>
        internal static Text TextAt(string name, RectTransform parent, float x, float y, float width, float height,
            int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false)
            => Label(name, parent, TopLeft, new(x, -y), new(width, height), fontSize, color, alignment, bold);

        /// <summary>A text element that ignores the pointer.</summary>
        internal static Text Label(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size,
            int fontSize, Color color, TextAnchor alignment, bool bold = false)
        {
            var label = Place(name, parent, anchor, position, size).gameObject.AddComponent<Text>();
            label.font = bold ? BoldFont : RegularFont;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>A full-screen dimmer behind a dialog.</summary>
        internal static RectTransform Shade(string name, RectTransform parent)
        {
            RectTransform rect = Fill(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0, 0, 0, 0.73f);
            return rect;
        }

        /// <summary>A rectangle that covers its parent.</summary>
        internal static RectTransform Fill(string name, RectTransform parent)
        {
            var rect = Place(name, parent, Center, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            return rect;
        }

        /// <summary>A flat colored rectangle that ignores the pointer.</summary>
        internal static RectTransform Panel(string name, RectTransform parent, Vector2 anchor, Vector2 position,
            Vector2 size, Color color)
        {
            RectTransform rect = Place(name, parent, anchor, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        /// <summary>An empty rectangle anchored and pivoted at one point of its parent.</summary>
        internal static RectTransform Place(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.pivot = rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
