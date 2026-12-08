using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DriftCircuit
{
    /// <summary>Keyboard and gamepad focus over the buttons of the screen being shown.</summary>
    internal sealed class MenuFocus
    {
        private readonly EventSystem events;
        private Button[] activeButtons;

        /// <summary>The button carrying the focus marker, if any.</summary>
        internal Button Focused { get; private set; }

        /// <summary>Reads and sets the selection through the given event system.</summary>
        internal MenuFocus(EventSystem events) => this.events = events;

        /// <summary>Moves the selection by a direction and presses it on confirm.</summary>
        internal void Navigate(Vector2 direction, bool confirm)
        {
            if (activeButtons == null)
                return;

            Button current = events.currentSelectedGameObject?.GetComponent<Button>();
            if (!Available(current) || Array.IndexOf(activeButtons, current) < 0)
                current = Available(Focused) ? Focused : Array.Find(activeButtons, Available);

            if (direction != Vector2.zero)
                current = FindNext(current, direction);
            Select(current);
            if (confirm)
                current?.onClick.Invoke();
        }

        /// <summary>Follows a selection the pointer made.</summary>
        internal void UpdateFocusMarker()
        {
            Button pointerFocus = events.currentSelectedGameObject?.GetComponent<Button>();
            if (Available(pointerFocus) && activeButtons != null && Array.IndexOf(activeButtons, pointerFocus) >= 0)
                Select(pointerFocus);
        }

        /// <summary>The nearest available button in a direction, preferring ones straight ahead.</summary>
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

        /// <summary>A button's centre on screen.</summary>
        private static Vector2 ControlCenter(Button button)
        {
            var rect = (RectTransform)button.transform;
            return rect.TransformPoint(rect.rect.center);
        }

        /// <summary>True when a button can be selected.</summary>
        internal static bool Available(Button button) => button && button.isActiveAndEnabled && button.IsInteractable();

        /// <summary>Sets which buttons the current screen offers and selects one.</summary>
        internal void SetButtons(Button[] buttons, Button initial = null)
        {
            activeButtons = buttons;
            Select(Available(initial) ? initial : buttons == null ? null : Array.Find(buttons, Available));
        }

        /// <summary>Moves the focus marker to a button.</summary>
        internal void Select(Button button)
        {
            if (Focused != button)
            {
                if (Focused)
                    Focused.transform.Find("Focus marker").gameObject.SetActive(false);
                Focused = button;
                if (Focused)
                    Focused.transform.Find("Focus marker").gameObject.SetActive(true);
            }
            events.SetSelectedGameObject(button ? button.gameObject : null);
        }
    }
}
