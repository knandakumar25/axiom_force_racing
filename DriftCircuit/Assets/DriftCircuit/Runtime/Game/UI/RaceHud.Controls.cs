using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DriftCircuit
{
    // Keyboard and gamepad focus, and the small widget builders every screen shares.
    internal sealed partial class RaceHud
    {
        public void Navigate(Vector2 direction, bool confirm)
        {
            if (activeButtons == null)
                return;

            Button current = events.currentSelectedGameObject?.GetComponent<Button>();
            if (!Available(current) || Array.IndexOf(activeButtons, current) < 0)
                current = Available(focused) ? focused : Array.Find(activeButtons, Available);

            if (direction != Vector2.zero)
                current = FindNext(current, direction);
            Select(current);
            if (confirm)
                current?.onClick.Invoke();
        }

        public void UpdateFocusMarker()
        {
            Button pointerFocus = events.currentSelectedGameObject?.GetComponent<Button>();
            if (Available(pointerFocus) && activeButtons != null && Array.IndexOf(activeButtons, pointerFocus) >= 0)
                Select(pointerFocus);
        }

        private Button FindNext(Button current, Vector2 direction)
        {
            if (!current)
                return null;

            // All controls on a screen share its coordinate system, including across resolutions.
            Vector2 center = ControlCenter(current);
            Button next = current;
            float best = float.PositiveInfinity;
            foreach (Button candidate in activeButtons)
            {
                if (candidate == current || !Available(candidate))
                    continue;

                Vector2 offset = ControlCenter(candidate) - center;
                float forward = Vector2.Dot(offset, direction);
                if (forward <= 0.5f)
                    continue;

                float sideways = Mathf.Abs(direction.x * offset.y - direction.y * offset.x);
                float score = forward + 2.5f * sideways;
                if (score < best)
                {
                    best = score;
                    next = candidate;
                }
            }
            return next;
        }

        private static Vector2 ControlCenter(Button button)
        {
            var rect = (RectTransform)button.transform;
            return rect.TransformPoint(rect.rect.center);
        }

        private static bool Available(Button button) => button && button.isActiveAndEnabled && button.IsInteractable();

        private void SetButtons(Button[] buttons, Button initial = null)
        {
            activeButtons = buttons;
            Select(Available(initial) ? initial : buttons == null ? null : Array.Find(buttons, Available));
        }

        private void Select(Button button)
        {
            if (focused != button)
            {
                if (focused)
                    focused.transform.Find("Focus marker").gameObject.SetActive(false);
                focused = button;
                if (focused)
                    focused.transform.Find("Focus marker").gameObject.SetActive(true);
            }
            events.SetSelectedGameObject(button ? button.gameObject : null);
        }

        private Button ButtonAt(string title, RectTransform parent, float x, float y, float width, float height,
            Action action)
        {
            var rect = Panel(title, parent, TopLeft, new(x, -y), new(width, height), Color.white);
            var image = rect.GetComponent<Image>();
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            button.colors = new ColorBlock
            {
                normalColor = Surface, highlightedColor = Line, pressedColor = new Color32(32, 102, 116, 255),
                selectedColor = new Color32(19, 78, 93, 255), disabledColor = Background,
                colorMultiplier = 1, fadeDuration = 0.08f
            };
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = Line;
            outline.effectDistance = new Vector2(1, -1);
            Panel("Focus marker", rect, Vector2.zero, new(4, 2), new(width - 8, 2), Aqua).gameObject.SetActive(false);
            Label("Label", rect, Center, Vector2.zero, new(width - 16, height), 18, Color.white, TextAnchor.MiddleCenter, bold: true);
            ButtonLabel(button).text = title;
            button.onClick.AddListener(() =>
            {
                Select(button);
                action();
            });
            return button;
        }

        private static Text ButtonLabel(Button button) => button.GetComponentInChildren<Text>(true);

        private Text TextAt(string name, RectTransform parent, float x, float y, float width, float height,
            int fontSize, Color color, TextAnchor alignment = TextAnchor.MiddleLeft, bool bold = false)
            => Label(name, parent, TopLeft, new(x, -y), new(width, height), fontSize, color, alignment, bold);

        private Text Label(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size,
            int fontSize, Color color, TextAnchor alignment, bool bold = false)
        {
            var label = Place(name, parent, anchor, position, size).gameObject.AddComponent<Text>();
            label.font = bold ? boldFont : regularFont;
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = alignment;
            label.raycastTarget = false;
            return label;
        }

        private static RectTransform Shade(string name, RectTransform parent)
        {
            RectTransform rect = Fill(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0, 0, 0, 0.73f);
            return rect;
        }

        private static RectTransform Fill(string name, RectTransform parent)
        {
            var rect = Place(name, parent, Center, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            return rect;
        }

        private static RectTransform Panel(string name, RectTransform parent, Vector2 anchor, Vector2 position,
            Vector2 size, Color color)
        {
            RectTransform rect = Place(name, parent, anchor, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        private static RectTransform Place(string name, RectTransform parent, Vector2 anchor, Vector2 position, Vector2 size)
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
