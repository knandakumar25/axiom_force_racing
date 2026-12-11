using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    internal sealed partial class RaceHud
    {
        private readonly MenuFocus focus;

        private readonly RectTransform raceHud;

        private readonly PlayerHud[] playerHuds = new PlayerHud[4];

        private readonly GameObject modal;

        private readonly Text modalTitle, modalBody, modalTimes, recordStatus;

        private readonly Button resume, retry, trackSelect;

        private TrialPhase previousPhase = (TrialPhase)(-1);

        private string raceTypeName, raceCircuitName;

        public RaceHud(Transform parent, Action onResume, Action onRetry, Action onTrackSelect, GameApp trial)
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
            focus = new MenuFocus(eventObject.GetComponent<EventSystem>());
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
            ApplyLocalization();
            LocaleService.LanguageChanged += OnLanguageChanged;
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
            raceTypeName = LocaleService.T(online ? "mode.online_race" : split ? "mode.local_split" : quickRace ? "mode.quick_race" : "mode.time_trial");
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

        private const int PlacesPerColumn = 5;

        public void RefreshPlayer(int index, TrialRules rules, Kart kart, bool go, double? delta,
            bool incomingRibbon, bool incomingPulse, bool drafting)
        {
            PlayerHud ui = playerHuds[index];
            string player = playerHuds[1].Root.gameObject.activeSelf ? $"P{index + 1}  /  " : "";
            ui.Lap.text = player + LocaleService.T("hud.lap",
                ("lap", Math.Min(rules.Laps + 1, TrialRules.LapCount).ToString()),
                ("total", TrialRules.LapCount.ToString()));
            ui.Timer.text = Format(rules.Elapsed);
            ui.Checkpoint.text = rules.Phase == TrialPhase.Finished
                ? LocaleService.T("hud.finished")
                : LocaleService.T("hud.next", ("gate", rules.ExpectedGate.Name));
            ui.Delta.text = delta.HasValue ? $"PB  {(delta < 0 ? "−" : "+")}{Math.Abs(delta.Value):0.000}s" : "";
            ui.Delta.color = delta > 0 ? Gold : Aqua;
            ui.Speed.text = $"{Mathf.RoundToInt(Mathf.Abs(kart.ForwardSpeed) * 3.6f)} km/h";
            bool racing = rules.Phase == TrialPhase.Racing || rules.Phase == TrialPhase.Paused;
            bool active = racing && kart.BoostActive;
            bool ready = racing && kart.BoostReady;
            ui.Boost.text = LocaleService.T(active ? "hud.boost_active" : ready ? "hud.boost_ready" : "hud.drift_charge");
            ui.Boost.color = active || ready ? Gold : Aqua;
            ui.StatusMarker.color = active || ready ? Gold : Aqua;
            if (ui.Inventory.gameObject.activeSelf)
            {
                if (incomingRibbon || incomingPulse)
                    ui.Effects.color = Gold;
                else
                    ui.Effects.color = Color.white;

                ui.Item.text = LocaleService.T(kart.HeldItem switch
                {
                    RaceItem.RelayBoost => "hud.item_relay_boost",
                    RaceItem.FluxRibbon => "hud.item_flux_ribbon",
                    RaceItem.PulseShield => "hud.item_pulse_shield",
                    RaceItem.SignalTap => "hud.item_signal_tap",
                    RaceItem.SlipstreamLink => "hud.item_slipstream",
                    RaceItem.RouteBeacon => "hud.item_beacon",
                    _ => "hud.item_empty"
                });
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
                : rules.Phase == TrialPhase.Racing && go ? LocaleService.T("hud.go") : "";
        }

        /// <summary>
        /// Shows or hides the pause and results card when the race phase changes.
        /// <paramref name="rules"/> are player one's and give the time-trial lap times;
        /// <paramref name="places"/> is null for a time trial.
        /// </summary>
        public void RefreshRaceOverlay(TrialPhase phase, TrialRules rules, RecordResult result, RaceResult? places)
        {
            if (phase == previousPhase)
                return;

            previousPhase = phase;
            bool paused = phase == TrialPhase.Paused;
            bool finished = phase == TrialPhase.Finished;
            modal.SetActive(paused || finished);
            if (!paused && !finished)
            {
                focus.SetButtons(null);
                return;
            }

            resume.gameObject.SetActive(paused);
            retry.GetComponent<RectTransform>().anchoredPosition = new(paused ? 224 : 32, -308);
            trackSelect.GetComponent<RectTransform>().anchoredPosition = new(paused ? 416 : 224, -308);
            focus.SetButtons(paused ? new[] { resume, retry, trackSelect } : new[] { retry, trackSelect });
            modalTitle.text = paused ? LocaleService.T("overlay.paused")
                : LocaleService.T("overlay.results", ("mode", raceTypeName));
            bool ranked = finished && places.HasValue;
            LayOutResultColumns(ranked);
            modalBody.text = paused
                ? LocaleService.T("overlay.pause_hint", ("circuit", raceCircuitName), ("mode", raceTypeName))
                : ranked ? FormatPlaces(places.Value, 0)
                : LocaleService.T("overlay.laps_labels");
            modalTimes.text = paused ? ""
                : ranked ? FormatPlaces(places.Value, PlacesPerColumn)
                : $"{Format(rules.Elapsed)}\n{Format(rules.LapSplit(0))}\n{Format(rules.LapSplit(1))}\n{Format(rules.LapSplit(2))}";
            if (ranked)
            {
                recordStatus.text = places.Value.SharedFirst ? LocaleService.T("overlay.shared_first") : "";
                return;
            }
            recordStatus.text = paused ? "" : LocaleService.T(result switch
            {
                RecordResult.SaveFailed => "overlay.save_failed",
                RecordResult.Lap | RecordResult.Total => "overlay.new_best_both",
                RecordResult.Lap => "overlay.new_best_lap",
                RecordResult.Total => "overlay.new_best_total",
                _ => "overlay.no_new_best"
            });
        }

        /// <summary>
        /// A full field of ten needs two columns of five, using the two text boxes of the card.
        /// Pause and time-trial results keep their wider single-column layout.
        /// </summary>
        private void LayOutResultColumns(bool ranked)
        {
            modalBody.rectTransform.sizeDelta = new Vector2(ranked ? 288 : 576, 148);
            modalTimes.rectTransform.anchoredPosition = new Vector2(ranked ? 320 : 158, -100);
            modalTimes.rectTransform.sizeDelta = new Vector2(ranked ? 288 : 450, 148);
            modalBody.fontSize = modalTimes.fontSize = ranked ? 20 : 24;
            modalTimes.font = LocaleService.FontFor(LocaleService.Current, !ranked);
        }

        /// <summary>One column of the finishing order, starting at the given standing.</summary>
        private static string FormatPlaces(RaceResult result, int first)
        {
            var rows = new System.Text.StringBuilder();
            for (int i = first; i < Math.Min(first + PlacesPerColumn, result.Standings.Length); i++)
            {
                RaceStanding standing = result.Standings[i];
                if (rows.Length > 0) rows.Append('\n');
                rows.Append($"{standing.Place}    {standing.Name}     ")
                    .Append(standing.Time.HasValue ? Format(standing.Time.Value) : LocaleService.T("overlay.still_racing"));
            }
            return rows.ToString();
        }

        private static string FormatBest(double? seconds) => seconds.HasValue ? Format(seconds.Value) : "—";

        private static string Format(double seconds)
        {
            long ms = (long)Math.Round(seconds * 1000);
            return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
        }
    }
}
