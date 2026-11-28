using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DriftCircuit
{
    internal sealed partial class TrialHud
    {
        private static readonly Color Background = new Color32(12, 15, 20, 255);
        private static readonly Color Ink = new Color32(21, 26, 33, 245);
        private static readonly Color Surface = new Color32(34, 42, 52, 255);
        private static readonly Color Line = new Color32(58, 72, 86, 255);
        private static readonly Color Aqua = new Color32(95, 239, 252, 255);
        private static readonly Color Gold = new Color32(255, 195, 103, 255);
        private static readonly Color Muted = new Color32(177, 193, 208, 255);
        private static readonly Vector2 TopLeft = new(0, 1);
        private static readonly Vector2 TopRight = Vector2.one;
        private static readonly Vector2 Center = Vector2.one * 0.5f;

        private readonly Font regularFont = Resources.Load<Font>("Fonts/ChakraPetch-Regular");
        private readonly Font boldFont = Resources.Load<Font>("Fonts/ChakraPetch-Bold");
        private readonly EventSystem events;
        private readonly RectTransform raceHud;
        private readonly PlayerHud[] playerHuds = new PlayerHud[4];
        private readonly GameObject modal;
        private readonly Text modalTitle, modalBody, modalTimes, recordStatus;
        private readonly Button resume, retry, trackSelect;
        private Button[] activeButtons;
        private Button focused;
        private TrialPhase previousPhase = (TrialPhase)(-1);
        private string raceTypeName, raceCircuitName;

        public TrialHud(Transform parent, Action onResume, Action onRetry, Action onTrackSelect, TimeTrial trial)
        {
            var screen = new GameObject("Drift Circuit UI", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            screen.transform.SetParent(parent, false);
            screen.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = screen.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var eventObject = new GameObject("Drift Circuit input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventObject.transform.SetParent(parent, false);
            events = eventObject.GetComponent<EventSystem>();
            var module = eventObject.GetComponent<InputSystemUIInputModule>();
            // TrialInput dispatches directional, confirm and cancel actions. uGUI dispatches pointer events.
            module.submit = null;
            module.cancel = null;
            module.move = null;
            module.deselectOnBackgroundClick = false;

            var canvas = (RectTransform)screen.transform;
            raceHud = Fill("Race HUD", canvas);
            for (int i = 0; i < playerHuds.Length; i++)
                playerHuds[i] = BuildPlayerHud(i);

            RectTransform shade = Shade("Pause and results", raceHud);
            modal = shade.gameObject;
            RectTransform card = Panel("Race overlay card", shade, Center, Vector2.zero, new(640, 382), Ink);
            Panel("Accent", card, TopLeft, new(0, 0), new(640, 3), Aqua);
            modalTitle = TextAt("Title", card, 32, 26, 576, 52, 38, Color.white, bold: true);
            modalBody = TextAt("Details", card, 32, 100, 576, 148, 24, Color.white, TextAnchor.UpperLeft);
            modalTimes = TextAt("Lap times", card, 158, 100, 450, 148, 24, Color.white, TextAnchor.UpperLeft, true);
            recordStatus = TextAt("Record status", card, 32, 257, 576, 31, 18, Gold, bold: true);
            resume = ButtonAt("Resume", card, 32, 308, 176, 48, onResume);
            retry = ButtonAt("Retry", card, 224, 308, 176, 48, onRetry);
            trackSelect = ButtonAt("Track Select", card, 416, 308, 192, 48, onTrackSelect);
            modal.SetActive(false);
            BuildSetup(canvas, trial);
        }

        private sealed class PlayerHud
        {
            public RectTransform Root;
            public Text Lap, Timer, Checkpoint, Delta, Speed, Boost, Item, Effects, Banner, ItemBinding;
            public RectTransform Timing, Inventory;
            public Image StatusMarker;
        }

        private PlayerHud BuildPlayerHud(int index)
        {
            RectTransform root = Fill($"P{index + 1} HUD", raceHud);
            RectTransform timing = Panel("Timing panel", root, TopLeft, new(16, -16), new(284, 138), Ink);
            Panel("Timing accent", timing, TopLeft, Vector2.zero, new(284, 3), Aqua);
            RectTransform handling = Panel("Handling panel", root, TopRight, new(-16, -16), new(244, 76), Ink);
            RectTransform inventory = Panel("Inventory panel", root, TopRight, new(-16, -100), new(244, 53), Ink);
            var banner = Label("Countdown", root, Center, new(0, 18), new(170, 72), 52, Aqua,
                TextAnchor.MiddleCenter, bold: true);
            var shadow = banner.gameObject.AddComponent<Shadow>();
            shadow.effectColor = Color.black;
            shadow.effectDistance = new Vector2(2, -2);

            return new PlayerHud
            {
                Root = root,
                Lap = TextAt("Lap", timing, 14, 8, 256, 24, 18, Aqua, bold: true),
                Timer = TextAt("Race time", timing, 14, 28, 256, 52, 38, Color.white, bold: true),
                Checkpoint = TextAt("Next checkpoint", timing, 14, 81, 256, 23, 17, Color.white),
                Delta = TextAt("Checkpoint delta", timing, 14, 106, 256, 23, 17, Aqua),
                Speed = TextAt("Speed", handling, 14, 5, 216, 37, 27, Color.white, bold: true),
                Boost = TextAt("Boost", handling, 14, 43, 216, 24, 16, Aqua),
                Item = TextAt("Item", inventory, 14, 6, 216, 22, 16, Gold, bold: true),
                ItemBinding = TextAt("Item binding", inventory, 14, 29, 216, 20, 15, Muted),
                Effects = TextAt("Item effects", inventory, 14, 52, 216, 153, 16, Color.white, TextAnchor.UpperLeft),
                Timing = timing,
                Inventory = inventory,
                StatusMarker = Panel("Handling status marker", handling, TopLeft, new(0, 0), new(3, 76), Aqua)
                    .GetComponent<Image>(),
                Banner = banner
            };
        }

        public void ShowCircuit(string circuitName, bool quickRace, Rect[] viewports, bool hasItems, bool online)
        {
            while (CloseSetupDialog()) { }
            setup.SetActive(false);
            raceHud.gameObject.SetActive(true);
            bool split = viewports.Length > 1;
            raceTypeName = online ? "Online Race" : split ? "Local Split" : quickRace ? "Quick Race" : "Time Trial";
            raceCircuitName = circuitName;
            for (int i = 0; i < playerHuds.Length; i++)
            {
                PlayerHud player = playerHuds[i];
                player.Root.gameObject.SetActive(i < viewports.Length);
                if (i >= viewports.Length)
                    continue;

                // Overlay anchors use the same normalized rectangle as the chase camera.
                player.Root.anchorMin = viewports[i].min;
                player.Root.anchorMax = viewports[i].max;
                player.Root.offsetMin = player.Root.offsetMax = Vector2.zero;
                player.Inventory.gameObject.SetActive(hasItems);
                player.ItemBinding.text = i switch
                {
                    0 => "Use  E / X (Square)",
                    1 => "Use  /",
                    2 => "Use  O",
                    _ => "Use  Numpad Enter"
                };
                player.Lap.color = split ? Aqua : Color.white;
                player.Timer.fontSize = split ? 32 : 38;
                player.Timer.rectTransform.sizeDelta = new Vector2(256, split ? 47 : 52);
                player.Timing.sizeDelta = new Vector2(284, split ? 112 : 138);
                player.Checkpoint.rectTransform.anchoredPosition = new(14, split ? -77 : -81);
                player.Delta.gameObject.SetActive(!split);
            }
            previousPhase = (TrialPhase)(-1);
        }

        public void RefreshPlayer(int index, TrialRules rules, TrialKart kart, bool go, double? delta,
            bool incomingRibbon, bool incomingPulse, bool drafting)
        {
            PlayerHud ui = playerHuds[index];
            string player = playerHuds[1].Root.gameObject.activeSelf ? $"P{index + 1}  /  " : "";
            ui.Lap.text = $"{player}LAP {Math.Min(rules.Laps + 1, TrialRules.LapCount)} / {TrialRules.LapCount}";
            ui.Timer.text = Format(rules.Elapsed);
            ui.Checkpoint.text = rules.Phase == TrialPhase.Finished ? "FINISHED" : "NEXT  " + rules.ExpectedGate.Name;
            ui.Delta.text = delta.HasValue ? $"PB  {(delta < 0 ? "−" : "+")}{Math.Abs(delta.Value):0.000}s" : "";
            ui.Delta.color = delta > 0 ? Gold : Aqua;
            ui.Speed.text = $"{Mathf.RoundToInt(Mathf.Abs(kart.ForwardSpeed) * 3.6f)} km/h";
            bool racing = rules.Phase == TrialPhase.Racing || rules.Phase == TrialPhase.Paused;
            bool active = racing && kart.BoostActive;
            bool ready = racing && kart.BoostReady;
            ui.Boost.text = active ? "BOOST ACTIVE" : ready ? "BOOST READY" : "DRIFT TO CHARGE";
            ui.Boost.color = active || ready ? Gold : Aqua;
            ui.StatusMarker.color = active || ready ? Gold : Aqua;
            if (ui.Inventory.gameObject.activeSelf)
            {
                if (incomingRibbon || incomingPulse)
                    ui.Effects.color = Gold;
                else
                    ui.Effects.color = Color.white;

                ui.Item.text = kart.HeldItem switch
                {
                    RaceItem.RelayBoost => "RELAY BOOST READY",
                    RaceItem.FluxRibbon => "FLUX RIBBON READY",
                    RaceItem.PulseShield => "PULSE SHIELD READY",
                    RaceItem.SignalTap => "SIGNAL TAP READY",
                    RaceItem.SlipstreamLink => "SLIPSTREAM LINK READY",
                    RaceItem.RouteBeacon => "ROUTE BEACON READY",
                    _ => "ITEM SLOT EMPTY"
                };
                string status = ((incomingRibbon ? "INCOMING RIBBON\n" : "") +
                    (incomingPulse ? "INCOMING PULSE\n" : "") +
                    (kart.ShieldActive ? $"SHIELD {kart.ShieldRemaining:0.0}s\n" : "") +
                    (kart.GripLossRemaining > 0.0000001d ? $"GRIP LOSS {kart.GripLossRemaining:0.0}s\n" : "") +
                    (kart.AccelTapped ? $"TAP -ACCEL {kart.AccelTapRemaining:0.0}s\n" : "") +
                    (kart.SlipstreamActive ? $"SLIPSTREAM {(drafting ? "DRAFT " : "")}{kart.SlipstreamRemaining:0.0}s\n" : "") +
                    (kart.BeaconActive ? $"BEACON {kart.BeaconRemaining:0.0}s\n" : "") +
                    (kart.DisruptionImmune ? $"IMMUNITY {kart.ImmunityRemaining:0.0}s\n" : "")).TrimEnd('\n');
                if (ui.Effects.text != status)
                {
                    ui.Effects.text = status;
                    float height = status.Length == 0 ? 0 : Mathf.Ceil(ui.Effects.preferredHeight) + 2;
                    ui.Effects.rectTransform.sizeDelta = new Vector2(216, height);
                    ui.Inventory.sizeDelta = new Vector2(244, 53 + height);
                }
            }
            ui.Banner.text = rules.Phase == TrialPhase.Countdown ? Math.Ceiling(rules.Countdown).ToString()
                : rules.Phase == TrialPhase.Racing && go ? "GO" : "";
        }

        public void RefreshRaceOverlay(TrialRules rules, RecordResult result, QuickRaceResult? places, bool split)
        {
            if (rules.Phase == previousPhase)
                return;

            previousPhase = rules.Phase;
            bool paused = rules.Phase == TrialPhase.Paused;
            bool finished = rules.Phase == TrialPhase.Finished;
            modal.SetActive(paused || finished);
            if (!paused && !finished)
            {
                SetButtons(null);
                return;
            }

            resume.gameObject.SetActive(paused);
            retry.GetComponent<RectTransform>().anchoredPosition = new(paused ? 224 : 32, -308);
            trackSelect.GetComponent<RectTransform>().anchoredPosition = new(paused ? 416 : 224, -308);
            SetButtons(paused ? new[] { resume, retry, trackSelect } : new[] { retry, trackSelect });
            modalTitle.text = paused ? "Race paused" : raceTypeName + " results";
            modalBody.text = paused ? $"{raceCircuitName}\n{raceTypeName}\n\nEsc / B / Start   Resume"
                : places.HasValue ? FormatPlaces(places.Value, split)
                : "Total\nLap 1\nLap 2\nLap 3";
            modalTimes.text = paused || places.HasValue ? ""
                : $"{Format(rules.Elapsed)}\n{Format(rules.LapSplit(0))}\n{Format(rules.LapSplit(1))}\n{Format(rules.LapSplit(2))}";
            recordStatus.text = paused || places.HasValue ? "" : result switch
            {
                RecordResult.SaveFailed => "Personal best could not be saved",
                RecordResult.Lap | RecordResult.Total => "NEW BEST LAP  /  NEW BEST TOTAL",
                RecordResult.Lap => "NEW BEST LAP",
                RecordResult.Total => "NEW BEST TOTAL",
                _ => "NO NEW PERSONAL BEST"
            };
        }

        private static string FormatPlaces(QuickRaceResult result, bool split)
        {
            string player = $"{result.PlayerPlace}    {(split ? "P1" : "Player")}     {Format(result.PlayerTime)}";
            string opponent = $"{result.RivalPlace}    {(split ? "P2" : "Rival")}     " +
                (result.RivalTime.HasValue ? Format(result.RivalTime.Value) : "Still racing");
            string rows = result.PlayerPlace == 2 ? $"{opponent}\n{player}" : $"{player}\n{opponent}";
            return result.PlayerPlace == 1 && result.RivalPlace == 1 ? $"{rows}\nShared first" : rows;
        }

        private static string FormatBest(double? seconds) => seconds.HasValue ? Format(seconds.Value) : "—";

        private static string Format(double seconds)
        {
            long ms = (long)Math.Round(seconds * 1000);
            return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
        }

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
