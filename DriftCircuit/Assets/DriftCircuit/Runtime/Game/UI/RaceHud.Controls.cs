using System;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    // The HUD's buttons, and its entry points for keyboard and gamepad focus.
    internal sealed partial class RaceHud
    {
        /// <summary>Moves the selection by a direction and presses it on confirm.</summary>
        public void Navigate(Vector2 direction, bool confirm) => focus.Navigate(direction, confirm);

        /// <summary>Follows a selection the pointer made.</summary>
        public void UpdateFocusMarker() => focus.UpdateFocusMarker();

        /// <summary>Adds a button that takes the focus when pressed.</summary>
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
                focus.Select(button);
                action();
            });
            return button;
        }
    }
}
