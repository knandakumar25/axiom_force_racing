using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    internal enum SetupRaceType { TimeTrial, QuickRace, LocalSplit }

    internal sealed partial class RaceHud
    {
        private const int BoardPageSize = 8;

        private const string RoomCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        private Button worldPrev, worldNext;
        private Text worldCupName;
        private readonly Button[] circuitButtons = new Button[5], driverButtons = new Button[4];

        private readonly Button[] cupButtons = new Button[3], typeButtons = new Button[3], countButtons = new Button[3];

        private readonly Text[] boardRanks = new Text[BoardPageSize];

        private readonly Text[] boardNames = new Text[BoardPageSize];

        private readonly Text[] boardScores = new Text[BoardPageSize];

        private GameObject setup, settingsDialog, boardDialog, onlineDialog, codeDialog, currentDialog;

        private Button[] setupButtons, settingsButtons, boardButtons, onlineButtons, codeButtons;

        private Button account, settings, leaderboard, online, start, closeBoard, join, startOnline, editCode, applyCode;

        private Button closeSettings, hostOnline, closeOnline, earlierTrack, laterTrack, backCode, deleteCode, languageBtn;

        private Button boardPrevious, boardNext;

        private Button dialogOpener;

        private Text accountStatus, circuitName, routes, bestLap, bestTotal, bestDriver, driverStats;

        private Text ghostState, beaconState, languageState, boardStatus, onlineStatus, roomCodeText, startOnlineLabel;

        private Text gameTitleLabel, setupTitleLabel, circuitsHeading, bestLapLabel, bestTotalLabel, raceTypeHeading, controlsHint;

        private Text boardRankHeading, boardDriverHeading, boardScoreHeading, codeHint;

        private GameApp boundTrial;
        private TrialRecordStore boundRecords;
        private bool boundGhost, boundBeacon;

        private RouteMapView routeMap;

        private LeaderboardEntry[] boardEntries = Array.Empty<LeaderboardEntry>();
        private Text boardTrack;

        private int boardPage;

        private int boardRequest;

        private string roomCode = "", draftCode = "";

        internal bool OnlineOpen => currentDialog && currentDialog == onlineDialog;

        internal bool EditingRoomCode => currentDialog && currentDialog == codeDialog;

        private void BuildSetup(RectTransform canvas, GameApp trial)
        {
            RectTransform backdrop = Fill("Race Setup", canvas);
            backdrop.gameObject.AddComponent<Image>().color = Background;
            setup = backdrop.gameObject;
            RectTransform card = Place("Setup layout", backdrop, Center, Vector2.zero, new(1160, 648));
            gameTitleLabel = TextAt("Game title", card, 0, 0, 490, 62, 44, Color.white, bold: true);
            setupTitleLabel = TextAt("Setup title", card, 2, 63, 280, 27, 20, Aqua, bold: true);
            accountStatus = TextAt("API status", card, 520, 4, 640, 27, 17, Muted, TextAnchor.MiddleRight);
            account = ButtonAt("Sign In", card, 506, 42, 156, 43, trial.ToggleAuth);
            online = ButtonAt("Online", card, 674, 42, 124, 43, trial.OpenOnlineModal);
            leaderboard = ButtonAt("Leaderboard", card, 810, 42, 176, 43, trial.ShowLeaderboard);
            settings = ButtonAt("Settings", card, 998, 42, 162, 43, OpenSettings);

            RectTransform list = Section("Circuit list", card, 0, 112, 348, 474);
            circuitsHeading = TextAt("Circuits heading", list, 20, 15, 302, 34, 24, Color.white, bold: true);
            // Three tabs: the two Axiom Force cups and the World Tour, whose eight regional cups are paged below.
            cupButtons[0] = ButtonAt("City Cup", list, 20, 62, 98, 42, () => trial.ChooseCup(CourseDefinition.Cup.City));
            cupButtons[1] = ButtonAt("Skyline Cup", list, 124, 62, 98, 42, () => trial.ChooseCup(CourseDefinition.Cup.Skyline));
            cupButtons[2] = ButtonAt("World Tour", list, 228, 62, 100, 42, trial.ChooseWorldTour);
            foreach (Button tab in cupButtons)
                ButtonLabel(tab).fontSize = 15;
            worldPrev = ButtonAt("Previous Cup", list, 20, 110, 48, 38, () => trial.StepWorldCup(-1));
            worldNext = ButtonAt("Next Cup", list, 280, 110, 48, 38, () => trial.StepWorldCup(1));
            ButtonLabel(worldPrev).text = "<";
            ButtonLabel(worldNext).text = ">";
            worldCupName = TextAt("World cup name", list, 72, 110, 204, 38, 17, Aqua, TextAnchor.MiddleCenter, bold: true);
            for (int i = 0; i < circuitButtons.Length; i++)
            {
                int slot = i;
                circuitButtons[i] = ButtonAt("Circuit", list, 20, 156 + i * 62, 308, 54, () => trial.ChooseCircuit(slot));
                Text label = ButtonLabel(circuitButtons[i]);
                label.fontSize = 20;
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.sizeDelta = new Vector2(274, 54);
            }

            RectTransform preview = Section("Circuit preview", card, 366, 112, 432, 474);
            circuitName = TextAt("Selected circuit", preview, 20, 10, 392, 49, 27, Color.white, bold: true);
            routeMap = new RouteMapView(Panel("Route map", preview, TopLeft, new(20, -70), new(392, 190), Background));
            routes = TextAt("Routes", preview, 20, 270, 392, 52, 17, Muted, TextAnchor.UpperLeft);
            Panel("Records divider", preview, TopLeft, new(20, -333), new(392, 1), Line);
            bestLapLabel = TextAt("Best lap label", preview, 20, 344, 180, 22, 16, Aqua, bold: true);
            bestTotalLabel = TextAt("Best total label", preview, 216, 344, 180, 22, 16, Aqua, bold: true);
            bestLap = TextAt("Best lap", preview, 20, 370, 185, 42, 30, Color.white, bold: true);
            bestTotal = TextAt("Best total", preview, 216, 370, 185, 42, 30, Color.white, bold: true);
            bestDriver = TextAt("Record driver", preview, 20, 428, 392, 25, 17, Muted);

            RectTransform options = Section("Race options", card, 816, 112, 344, 474);
            raceTypeHeading = TextAt("Race type heading", options, 20, 14, 304, 32, 24, Color.white, bold: true);
            for (int i = 0; i < typeButtons.Length; i++)
            {
                var type = (SetupRaceType)i;
                string title = i == 0 ? "Time Trial" : i == 1 ? "Quick Race" : "Local Split";
                typeButtons[i] = ButtonAt(title, options, 20, 56 + i * 42, 304, 36, () => trial.ChooseRaceType(type));
            }
            for (int i = 0; i < countButtons.Length; i++)
            {
                int count = i + 2;
                countButtons[i] = ButtonAt($"{count} Players", options, 20 + i * 103, 185, 98, 35, () => trial.ChoosePlayerCount(count));
                ButtonLabel(countButtons[i]).rectTransform.sizeDelta = new Vector2(88, 35);
            }
            for (int i = 0; i < driverButtons.Length; i++)
            {
                int slot = i;
                driverButtons[i] = ButtonAt($"P{i + 1} Driver", options, 20, 231 + i * 40, 304, 34, () => trial.CycleDriver(slot));
            }
            driverStats = TextAt("Driver stats", options, 20, 394, 304, 74, 16, Muted, TextAnchor.UpperLeft);
            controlsHint = TextAt("Selection controls", card, 0, 602, 775, 44, 18, Muted);
            start = ButtonAt("Start Race", card, 816, 599, 344, 49, trial.StartSelectedRace);
            ColorBlock startColors = start.colors;
            startColors.normalColor = new Color32(19, 78, 93, 255);
            startColors.highlightedColor = new Color32(25, 103, 119, 255);
            startColors.selectedColor = startColors.highlightedColor;
            start.colors = startColors;
            ButtonLabel(start).fontSize = 20;

            var buttons = new List<Button>(circuitButtons);
            buttons.AddRange(cupButtons);
            buttons.AddRange(new[] { worldPrev, worldNext });
            buttons.AddRange(typeButtons);
            buttons.AddRange(countButtons);
            buttons.AddRange(driverButtons);
            buttons.AddRange(new[] { account, online, leaderboard, settings, start });
            setupButtons = buttons.ToArray();

            RectTransform settingsCard = Dialog("Settings", backdrop, 520, 348, out settingsDialog);
            Button ghost = ButtonAt("Ghost", settingsCard, 28, 84, 464, 44, trial.ToggleGhost);
            Button beacon = ButtonAt("Route Beacon", settingsCard, 28, 139, 464, 44, trial.ToggleBeacon);
            languageBtn = ButtonAt("Language", settingsCard, 28, 194, 464, 44, LocaleService.CycleLanguage);
            closeSettings = ButtonAt("Close Settings", settingsCard, 28, 276, 204, 44, () => CloseSetupDialog());
            ghostState = ButtonLabel(ghost);
            beaconState = ButtonLabel(beacon);
            languageState = ButtonLabel(languageBtn);
            settingsButtons = new[] { ghost, beacon, languageBtn, closeSettings };

            RectTransform boardCard = Dialog("Leaderboard", backdrop, 648, 624, out boardDialog);
            earlierTrack = ButtonAt("Previous Track", boardCard, 28, 76, 156, 40, () => trial.TurnLeaderboardTrack(-1));
            boardTrack = TextAt("Board track", boardCard, 192, 76, 264, 40, 19, Color.white, TextAnchor.MiddleCenter, true);
            laterTrack = ButtonAt("Next Track", boardCard, 464, 76, 156, 40, () => trial.TurnLeaderboardTrack(1));
            boardRankHeading = TextAt("Rank heading", boardCard, 28, 133, 80, 26, 17, Aqua, bold: true);
            boardDriverHeading = TextAt("Driver heading", boardCard, 126, 133, 282, 26, 17, Aqua, bold: true);
            boardScoreHeading = TextAt("Score heading", boardCard, 440, 133, 180, 26, 17, Aqua, TextAnchor.MiddleRight, true);
            for (int i = 0; i < BoardPageSize; i++)
            {
                int y = 170 + i * 42;
                Panel("Row background", boardCard, TopLeft, new(28, -y), new(592, 38), i % 2 == 0 ? Surface : Ink);
                boardRanks[i] = TextAt($"Rank {i + 1}", boardCard, 42, y, 68, 38, 20, Muted);
                boardNames[i] = TextAt($"Driver {i + 1}", boardCard, 126, y, 304, 38, 20, Color.white);
                boardScores[i] = TextAt($"Score {i + 1}", boardCard, 440, y, 164, 38, 20, Color.white, TextAnchor.MiddleRight, true);
            }
            boardStatus = TextAt("Board status", boardCard, 28, 514, 592, 29, 17, Muted);
            closeBoard = ButtonAt("Close Leaderboard", boardCard, 28, 555, 208, 44, () => CloseSetupDialog());
            boardPrevious = ButtonAt("Previous", boardCard, 336, 555, 132, 44, () => TurnBoardPage(-1));
            boardNext = ButtonAt("Next", boardCard, 484, 555, 136, 44, () => TurnBoardPage(1));
            boardButtons = new[] { closeBoard, boardPrevious, boardNext, earlierTrack, laterTrack };

            RectTransform onlineCard = Dialog("Online", backdrop, 620, 328, out onlineDialog);
            onlineStatus = TextAt("Online status", onlineCard, 28, 83, 564, 32, 20, Gold);
            editCode = ButtonAt("Room Code", onlineCard, 28, 132, 274, 46, OpenCodePicker);
            join = ButtonAt("Join Room", onlineCard, 318, 132, 274, 46, () => trial.JoinOnlineRoom(roomCode));
            ButtonLabel(online).text = LocaleService.T("btn.online");
            hostOnline = ButtonAt("Host Room", onlineCard, 28, 190, 274, 46, trial.HostOnlineRoom);
            startOnline = ButtonAt("Start Online Race", onlineCard, 318, 190, 274, 46, trial.StartOnlineRace);
            startOnlineLabel = ButtonLabel(startOnline);
            closeOnline = ButtonAt("Close Online", onlineCard, 28, 256, 274, 46, () => CloseSetupDialog());
            onlineButtons = new[] { hostOnline, editCode, join, startOnline, closeOnline };

            RectTransform codeCard = Dialog("Room code", backdrop, 620, 520, out codeDialog);
            roomCodeText = TextAt("Code text", codeCard, 28, 78, 564, 58, 40, Aqua, TextAnchor.MiddleCenter, true);
            codeHint = TextAt("Code entry controls", codeCard, 28, 139, 564, 28, 17, Muted, TextAnchor.MiddleCenter);
            var codeControls = new List<Button>();
            for (int i = 0; i < RoomCharacters.Length; i++)
            {
                char value = RoomCharacters[i];
                codeControls.Add(ButtonAt(value.ToString(), codeCard, 28 + i % 9 * 63, 185 + i / 9 * 57, 58, 48,
                    () => AppendRoomCharacter(value)));
            }
            backCode = ButtonAt("Back", codeCard, 28, 444, 156, 48, () => CloseSetupDialog());
            deleteCode = ButtonAt("Delete", codeCard, 199, 444, 156, 48, DeleteRoomCharacter);
            codeControls.Add(backCode);
            codeControls.Add(deleteCode);
            applyCode = ButtonAt("Use Code", codeCard, 370, 444, 222, 48, ApplyRoomCode);
            codeControls.Add(applyCode);
            codeButtons = codeControls.ToArray();
        }

        public void ShowSetup(GameApp trial, TrialRecordStore records, bool ghost, bool beacon)
        {
            boundTrial = trial;
            boundRecords = records;
            boundGhost = ghost;
            boundBeacon = beacon;
            raceHud.gameObject.SetActive(false);
            setup.SetActive(true);
            UpdateSetup(trial, records);
            ShowGhostPreference(ghost);
            ShowBeaconPreference(beacon);
            ApplyLocalization();
            focus.SetButtons(setupButtons, circuitButtons[trial.SelectedCircuitIndex]);
        }

        private void OnLanguageChanged()
        {
            ApplyLocalization();
            if (boundTrial != null && boundRecords != null)
            {
                UpdateSetup(boundTrial, boundRecords);
                ShowGhostPreference(boundGhost);
                ShowBeaconPreference(boundBeacon);
            }
        }

        private void ApplyLocalization()
        {
            gameTitleLabel.text = LocaleService.T("game.title");
            setupTitleLabel.text = LocaleService.T("setup.title");
            circuitsHeading.text = LocaleService.T("setup.circuits");
            bestLapLabel.text = LocaleService.T("setup.best_lap");
            bestTotalLabel.text = LocaleService.T("setup.best_total");
            raceTypeHeading.text = LocaleService.T("setup.race_type");
            controlsHint.text = LocaleService.T("setup.controls_hint");
            ButtonLabel(online).text = LocaleService.T("btn.online");
            ButtonLabel(leaderboard).text = LocaleService.T("btn.leaderboard");
            ButtonLabel(settings).text = LocaleService.T("btn.settings");
            ButtonLabel(start).text = LocaleService.T("btn.start_race");
            ButtonLabel(closeSettings).text = LocaleService.T("btn.close");
            languageState.text = LocaleService.T("settings.language", ("name", LocaleService.Current.DisplayName));
            ButtonLabel(earlierTrack).text = LocaleService.T("btn.previous");
            ButtonLabel(laterTrack).text = LocaleService.T("btn.next");
            boardRankHeading.text = LocaleService.T("board.rank");
            boardDriverHeading.text = LocaleService.T("board.driver");
            boardScoreHeading.text = LocaleService.T("setup.best_total");
            ButtonLabel(closeBoard).text = LocaleService.T("btn.close");
            ButtonLabel(boardPrevious).text = LocaleService.T("btn.previous");
            ButtonLabel(boardNext).text = LocaleService.T("btn.next");
            ButtonLabel(join).text = LocaleService.T("online.join_room");
            ButtonLabel(hostOnline).text = LocaleService.T("online.host_room");
            ButtonLabel(closeOnline).text = LocaleService.T("btn.close");
            codeHint.text = LocaleService.T("online.code_hint");
            ButtonLabel(backCode).text = LocaleService.T("btn.back");
            ButtonLabel(deleteCode).text = LocaleService.T("btn.delete");
            ButtonLabel(applyCode).text = LocaleService.T("online.use_code");
            ButtonLabel(resume).text = LocaleService.T("overlay.resume");
            ButtonLabel(retry).text = LocaleService.T("overlay.retry");
            ButtonLabel(trackSelect).text = LocaleService.T("overlay.track_select");

            if (setup)
            {
                foreach (Text label in setup.transform.root.GetComponentsInChildren<Text>(true))
                    LocaleService.ApplyFont(label, label.font == BoldFont);
            }
        }

        public void UpdateSetup(GameApp trial, TrialRecordStore records)
        {
            CourseDefinition[] circuits = trial.SetupCircuits;
            CourseDefinition selected = circuits[trial.SelectedCircuitIndex];
            for (int i = 0; i < circuitButtons.Length; i++)
            {
                // City and Skyline hold four circuits; a World Tour cup holds five.
                bool shown = i < circuits.Length;
                circuitButtons[i].gameObject.SetActive(shown);
                if (!shown) continue;
                circuitButtons[i].gameObject.name = circuits[i].Name;
                MarkChoice(circuitButtons[i], i == trial.SelectedCircuitIndex, circuits[i].Name);
            }
            bool world = trial.SetupCup > CourseDefinition.Cup.Skyline;
            MarkChoice(cupButtons[0], trial.SetupCup == CourseDefinition.Cup.City, LocaleService.T("setup.cup_city"));
            MarkChoice(cupButtons[1], trial.SetupCup == CourseDefinition.Cup.Skyline, LocaleService.T("setup.cup_skyline"));
            MarkChoice(cupButtons[2], world, LocaleService.T("setup.cup_world"));
            worldPrev.gameObject.SetActive(world);
            worldNext.gameObject.SetActive(world);
            worldCupName.gameObject.SetActive(world);
            worldCupName.text = CourseDefinition.CupName(trial.SetupCup);
            string[] typeKeys = { "mode.time_trial", "mode.quick_race", "mode.local_split" };
            for (int i = 0; i < typeButtons.Length; i++)
                MarkChoice(typeButtons[i], i == (int)trial.RaceType, LocaleService.T(typeKeys[i]));

            bool split = trial.RaceType == SetupRaceType.LocalSplit;
            for (int i = 0; i < countButtons.Length; i++)
            {
                countButtons[i].gameObject.SetActive(split);
                MarkChoice(countButtons[i], i + 2 == trial.SetupPlayerCount,
                    LocaleService.T("setup.players", ("count", (i + 2).ToString())));
            }
            int driverCount = split ? trial.SetupPlayerCount : trial.RaceType == SetupRaceType.QuickRace ? 2 : 1;
            for (int i = 0; i < driverButtons.Length; i++)
            {
                driverButtons[i].gameObject.SetActive(i < driverCount);
                bool rival = i == 1 && !split;
                DriverProfile profile = rival ? trial.QuickRaceRival : trial.DriverAt(i);
                ButtonLabel(driverButtons[i]).text = $"{(rival ? LocaleService.T("setup.rival") : $"P{i + 1}")}  /  {profile.DisplayName}";
            }
            driverStats.text = $"{trial.P1Driver.Role}\n{trial.P1Driver.StatSummary.Replace("  HDL", "\nHDL")}";
            routeMap.Show(selected);

            circuitName.text = selected.Name;
            routes.text = LocaleService.T("setup.routes", ("main", selected.MainName), ("shortcut", selected.ShortcutName));
            TrialRecord record = records.Load(selected);
            bestLap.text = FormatBest(record?.BestLap);
            bestTotal.text = FormatBest(record?.BestTotal);
            bestDriver.text = string.IsNullOrEmpty(record?.DriverName)
                ? LocaleService.T("setup.driver_credit_none")
                : LocaleService.T("setup.driver_credit", ("name", record.DriverName));
        }

        private static void MarkChoice(Button button, bool selected, string label)
        {
            Text text = ButtonLabel(button);
            text.color = selected ? Aqua : Color.white;
            text.text = label;
            Transform marker = button.transform.Find("Chosen");
            if (!marker)
            {
                var rect = (RectTransform)button.transform;
                marker = Panel("Chosen", rect, TopLeft, new(0, -4), new(3, rect.rect.height - 8), Aqua);
            }
            marker.gameObject.SetActive(selected);
        }

        private static RectTransform Section(string title, RectTransform parent, float x, float y, float width, float height)
        {
            RectTransform section = Panel(title, parent, TopLeft, new(x, -y), new(width, height), Ink);
            Panel("Top rule", section, TopLeft, Vector2.zero, new(width, 2), Line);
            return section;
        }
    }
}
