using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DriftCircuit
{
    internal enum SetupRaceType { TimeTrial, QuickRace, LocalSplit }

    internal sealed partial class TrialHud
    {
        private const int BoardPageSize = 8;
        private const string RoomCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        private readonly Button[] circuitButtons = new Button[4], driverButtons = new Button[4];
        private readonly Button[] cupButtons = new Button[2], typeButtons = new Button[3], countButtons = new Button[3];
        private readonly List<RectTransform> routeLines = new();
        private readonly Text[] boardRanks = new Text[BoardPageSize];
        private readonly Text[] boardNames = new Text[BoardPageSize];
        private readonly Text[] boardScores = new Text[BoardPageSize];
        private GameObject setup, settingsDialog, boardDialog, onlineDialog, codeDialog, currentDialog;
        private Button[] setupButtons, settingsButtons, boardButtons, onlineButtons, codeButtons;
        private Button account, settings, leaderboard, online, start, closeBoard, join, startOnline, editCode, applyCode;
        private Button boardPrevious, boardNext;
        private Button dialogOpener;
        private Text accountStatus, circuitName, routes, bestLap, bestTotal, bestDriver, driverStats;
        private Text ghostState, beaconState, boardStatus, onlineStatus, roomCodeText, startOnlineLabel;
        private RectTransform routeMap;
        private CourseDefinition drawnCircuit;
        private LeaderboardEntry[] boardEntries = Array.Empty<LeaderboardEntry>();
        private int boardPage;
        private int boardRequest;
        private string roomCode = "", draftCode = "";
        internal bool OnlineOpen => currentDialog && currentDialog == onlineDialog;
        internal bool EditingRoomCode => currentDialog && currentDialog == codeDialog;

        private void BuildSetup(RectTransform canvas, TimeTrial trial)
        {
            RectTransform backdrop = Fill("Race Setup", canvas);
            backdrop.gameObject.AddComponent<Image>().color = Background;
            setup = backdrop.gameObject;
            RectTransform card = Place("Setup layout", backdrop, Center, Vector2.zero, new(1160, 648));
            TextAt("Game title", card, 0, 0, 490, 62, 44, Color.white, bold: true).text = "DRIFT CIRCUIT";
            TextAt("Setup title", card, 2, 63, 280, 27, 20, Aqua, bold: true).text = "RACE SETUP";
            accountStatus = TextAt("API status", card, 520, 4, 640, 27, 17, Muted, TextAnchor.MiddleRight);
            account = ButtonAt("Sign In", card, 506, 42, 156, 43, trial.ToggleAuth);
            online = ButtonAt("Online", card, 674, 42, 124, 43, trial.OpenOnlineModal);
            leaderboard = ButtonAt("Leaderboard", card, 810, 42, 176, 43, trial.ShowLeaderboard);
            settings = ButtonAt("Settings", card, 998, 42, 162, 43, OpenSettings);

            RectTransform list = Section("Circuit list", card, 0, 112, 348, 474);
            TextAt("Circuits heading", list, 20, 15, 302, 34, 24, Color.white, bold: true).text = "Circuits";
            cupButtons[0] = ButtonAt("City Cup", list, 20, 62, 148, 42, () => trial.ChooseCup(CourseDefinition.Cup.City));
            cupButtons[1] = ButtonAt("Skyline Cup", list, 180, 62, 148, 42, () => trial.ChooseCup(CourseDefinition.Cup.Skyline));
            for (int i = 0; i < circuitButtons.Length; i++)
            {
                int slot = i;
                circuitButtons[i] = ButtonAt("Circuit", list, 20, 126 + i * 78, 308, 64, () => trial.ChooseCircuit(slot));
                Text label = ButtonLabel(circuitButtons[i]);
                label.fontSize = 20;
                label.alignment = TextAnchor.MiddleLeft;
                label.rectTransform.sizeDelta = new Vector2(274, 64);
            }

            RectTransform preview = Section("Circuit preview", card, 366, 112, 432, 474);
            circuitName = TextAt("Selected circuit", preview, 20, 10, 392, 49, 27, Color.white, bold: true);
            routeMap = Panel("Route map", preview, TopLeft, new(20, -70), new(392, 190), Background);
            routes = TextAt("Routes", preview, 20, 270, 392, 52, 17, Muted, TextAnchor.UpperLeft);
            Panel("Records divider", preview, TopLeft, new(20, -333), new(392, 1), Line);
            TextAt("Best lap label", preview, 20, 344, 180, 22, 16, Aqua, bold: true).text = "BEST LAP";
            TextAt("Best total label", preview, 216, 344, 180, 22, 16, Aqua, bold: true).text = "BEST TOTAL";
            bestLap = TextAt("Best lap", preview, 20, 370, 185, 42, 30, Color.white, bold: true);
            bestTotal = TextAt("Best total", preview, 216, 370, 185, 42, 30, Color.white, bold: true);
            bestDriver = TextAt("Record driver", preview, 20, 428, 392, 25, 17, Muted);

            RectTransform options = Section("Race options", card, 816, 112, 344, 474);
            TextAt("Race type heading", options, 20, 14, 304, 32, 24, Color.white, bold: true).text = "Race type";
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
            TextAt("Selection controls", card, 0, 602, 775, 44, 18, Muted).text =
                "Arrow keys / D-pad   Move     •     Enter / A   Confirm     •     Esc / B   Back";
            start = ButtonAt("Start Race", card, 816, 599, 344, 49, trial.StartSelectedRace);
            ColorBlock startColors = start.colors;
            startColors.normalColor = new Color32(19, 78, 93, 255);
            startColors.highlightedColor = new Color32(25, 103, 119, 255);
            startColors.selectedColor = startColors.highlightedColor;
            start.colors = startColors;
            ButtonLabel(start).fontSize = 20;

            var buttons = new List<Button>(circuitButtons);
            buttons.AddRange(cupButtons);
            buttons.AddRange(typeButtons);
            buttons.AddRange(countButtons);
            buttons.AddRange(driverButtons);
            buttons.AddRange(new[] { account, online, leaderboard, settings, start });
            setupButtons = buttons.ToArray();

            RectTransform settingsCard = Dialog("Settings", backdrop, 520, 292, out settingsDialog);
            Button ghost = ButtonAt("Ghost", settingsCard, 28, 84, 464, 44, trial.ToggleGhost);
            Button beacon = ButtonAt("Route Beacon", settingsCard, 28, 139, 464, 44, trial.ToggleBeacon);
            Button closeSettings = ButtonAt("Close Settings", settingsCard, 28, 221, 204, 44, () => CloseSetupDialog());
            ghostState = ButtonLabel(ghost);
            beaconState = ButtonLabel(beacon);
            settingsButtons = new[] { ghost, beacon, closeSettings };

            RectTransform boardCard = Dialog("Leaderboard", backdrop, 648, 572, out boardDialog);
            TextAt("Rank heading", boardCard, 28, 81, 80, 26, 17, Aqua, bold: true).text = "RANK";
            TextAt("Driver heading", boardCard, 126, 81, 282, 26, 17, Aqua, bold: true).text = "DRIVER";
            TextAt("Score heading", boardCard, 440, 81, 180, 26, 17, Aqua, TextAnchor.MiddleRight, true).text = "SCORE";
            for (int i = 0; i < BoardPageSize; i++)
            {
                int y = 118 + i * 42;
                Panel("Row background", boardCard, TopLeft, new(28, -y), new(592, 38), i % 2 == 0 ? Surface : Ink);
                boardRanks[i] = TextAt($"Rank {i + 1}", boardCard, 42, y, 68, 38, 20, Muted);
                boardNames[i] = TextAt($"Driver {i + 1}", boardCard, 126, y, 304, 38, 20, Color.white);
                boardScores[i] = TextAt($"Score {i + 1}", boardCard, 440, y, 164, 38, 20, Color.white, TextAnchor.MiddleRight, true);
            }
            boardStatus = TextAt("Board status", boardCard, 28, 462, 592, 29, 17, Muted);
            closeBoard = ButtonAt("Close Leaderboard", boardCard, 28, 503, 208, 44, () => CloseSetupDialog());
            boardPrevious = ButtonAt("Previous", boardCard, 336, 503, 132, 44, () => TurnBoardPage(-1));
            boardNext = ButtonAt("Next", boardCard, 484, 503, 136, 44, () => TurnBoardPage(1));
            boardButtons = new[] { closeBoard, boardPrevious, boardNext };

            RectTransform onlineCard = Dialog("Online", backdrop, 620, 328, out onlineDialog);
            onlineStatus = TextAt("Online status", onlineCard, 28, 83, 564, 32, 20, Gold);
            editCode = ButtonAt("Room Code", onlineCard, 28, 132, 274, 46, OpenCodePicker);
            join = ButtonAt("Join Room", onlineCard, 318, 132, 274, 46, () => trial.JoinOnlineRoom(roomCode));
            Button host = ButtonAt("Host Room", onlineCard, 28, 190, 274, 46, trial.HostOnlineRoom);
            startOnline = ButtonAt("Start Online Race", onlineCard, 318, 190, 274, 46, trial.StartOnlineRace);
            startOnlineLabel = ButtonLabel(startOnline);
            Button closeOnline = ButtonAt("Close Online", onlineCard, 28, 256, 274, 46, () => CloseSetupDialog());
            onlineButtons = new[] { host, editCode, join, startOnline, closeOnline };

            RectTransform codeCard = Dialog("Room code", backdrop, 620, 520, out codeDialog);
            roomCodeText = TextAt("Code text", codeCard, 28, 78, 564, 58, 40, Aqua, TextAnchor.MiddleCenter, true);
            TextAt("Code entry controls", codeCard, 28, 139, 564, 28, 17, Muted, TextAnchor.MiddleCenter).text =
                "Type the four characters or select them below.";
            var codeControls = new List<Button>();
            for (int i = 0; i < RoomCharacters.Length; i++)
            {
                char value = RoomCharacters[i];
                codeControls.Add(ButtonAt(value.ToString(), codeCard, 28 + i % 9 * 63, 185 + i / 9 * 57, 58, 48,
                    () => AppendRoomCharacter(value)));
            }
            codeControls.Add(ButtonAt("Back", codeCard, 28, 444, 156, 48, () => CloseSetupDialog()));
            codeControls.Add(ButtonAt("Delete", codeCard, 199, 444, 156, 48, DeleteRoomCharacter));
            applyCode = ButtonAt("Use Code", codeCard, 370, 444, 222, 48, ApplyRoomCode);
            codeControls.Add(applyCode);
            codeButtons = codeControls.ToArray();
        }

        public void ShowSetup(TimeTrial trial, TrialRecordStore records, bool ghost, bool beacon)
        {
            raceHud.gameObject.SetActive(false);
            setup.SetActive(true);
            UpdateSetup(trial, records);
            ShowGhostPreference(ghost);
            ShowBeaconPreference(beacon);
            SetButtons(setupButtons, circuitButtons[trial.SelectedCircuitIndex]);
        }

        public void UpdateSetup(TimeTrial trial, TrialRecordStore records)
        {
            CourseDefinition[] circuits = trial.SetupCircuits;
            CourseDefinition selected = circuits[trial.SelectedCircuitIndex];
            for (int i = 0; i < circuits.Length; i++)
            {
                circuitButtons[i].gameObject.name = circuits[i].Name;
                MarkChoice(circuitButtons[i], i == trial.SelectedCircuitIndex, circuits[i].Name);
            }
            for (int i = 0; i < cupButtons.Length; i++)
                MarkChoice(cupButtons[i], i == (int)selected.CircuitCup, i == 0 ? "City Cup" : "Skyline Cup");
            for (int i = 0; i < typeButtons.Length; i++)
                MarkChoice(typeButtons[i], i == (int)trial.RaceType, typeButtons[i].name);

            bool split = trial.RaceType == SetupRaceType.LocalSplit;
            for (int i = 0; i < countButtons.Length; i++)
            {
                countButtons[i].gameObject.SetActive(split);
                MarkChoice(countButtons[i], i + 2 == trial.SetupPlayerCount, countButtons[i].name);
            }
            int driverCount = split ? trial.SetupPlayerCount : trial.RaceType == SetupRaceType.QuickRace ? 2 : 1;
            for (int i = 0; i < driverButtons.Length; i++)
            {
                driverButtons[i].gameObject.SetActive(i < driverCount);
                bool rival = i == 1 && !split;
                DriverProfile profile = rival ? trial.QuickRaceRival : trial.DriverAt(i);
                ButtonLabel(driverButtons[i]).text = $"{(rival ? "Rival" : $"P{i + 1}")}  /  {profile.DisplayName}";
            }
            driverStats.text = $"{trial.P1Driver.Role}\n{trial.P1Driver.StatSummary.Replace("  HDL", "\nHDL")}";
            if (drawnCircuit != selected)
                DrawRouteMap(selected);

            circuitName.text = selected.Name;
            routes.text = $"Main   {selected.MainName}\nShortcut   {selected.ShortcutName}";
            TrialRecord record = records.Load(selected);
            bestLap.text = FormatBest(record?.BestLap);
            bestTotal.text = FormatBest(record?.BestTotal);
            bestDriver.text = string.IsNullOrEmpty(record?.DriverName) ? "Driver credit  —" : $"Driver credit  {record.DriverName}";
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

        private void DrawRouteMap(CourseDefinition circuit)
        {
            foreach (RectTransform line in routeLines)
                UnityEngine.Object.Destroy(line.gameObject);
            routeLines.Clear();
            drawnCircuit = circuit;

            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Station[] route in new[] { circuit.Main, circuit.Shortcut })
            foreach (Station point in route)
            {
                Vector2 position = new(point.Center.x, point.Center.z);
                min = Vector2.Min(min, position);
                max = Vector2.Max(max, position);
            }
            Vector2 extent = max - min;
            Vector2 center = (max + min) / 2;
            float scale = Mathf.Min(344 / Mathf.Max(1, extent.x), 144 / Mathf.Max(1, extent.y));
            DrawRoute(circuit.Main, center, scale, Aqua, true);
            int branchSegments = circuit.RouteBounds.HasValue ? circuit.ShortcutRejoin : circuit.Shortcut.Length - 1;
            DrawRoute(circuit.Shortcut, center, scale, Gold, false, branchSegments);
            if (circuit.RouteBounds.HasValue)
                DrawOverpasses(circuit, center, scale);
        }

        /// <summary>Masks the lower route where roads cross in plan, then draws the upper deck over the gap.</summary>
        private void DrawOverpasses(CourseDefinition circuit, Vector2 center, float scale)
        {
            Station[][] routes = { circuit.Main, circuit.Shortcut };
            Color[] colors = { Aqua, Gold };
            for (int a = 0; a < routes.Length; a++)
            for (int b = a; b < routes.Length; b++)
            {
                int countA = a == 0 ? circuit.Main.Length : circuit.ShortcutRejoin;
                int countB = b == 0 ? circuit.Main.Length : circuit.ShortcutRejoin;
                for (int i = 0; i < countA; i++)
                for (int j = a == b ? i + 2 : 0; j < countB; j++)
                {
                    Vector3 from = routes[a][i].Center, to = routes[a][(i + 1) % routes[a].Length].Center;
                    Vector3 otherFrom = routes[b][j].Center, otherTo = routes[b][(j + 1) % routes[b].Length].Center;
                    Vector2 edge = new(to.x - from.x, to.z - from.z);
                    Vector2 otherEdge = new(otherTo.x - otherFrom.x, otherTo.z - otherFrom.z);
                    Vector2 delta = new(otherFrom.x - from.x, otherFrom.z - from.z);
                    float determinant = Cross(edge, otherEdge);
                    if (Mathf.Abs(determinant) < 0.01f) continue;
                    float along = Cross(delta, otherEdge) / determinant;
                    float across = Cross(delta, edge) / determinant;
                    if (along < 0f || along >= 1f || across < 0f || across >= 1f) continue;
                    Vector3 hit = Vector3.Lerp(from, to, along);
                    float heightDelta = hit.y - Mathf.Lerp(otherFrom.y, otherTo.y, across);
                    if (Mathf.Abs(heightDelta) < 3f) continue;
                    Vector2 point = (new Vector2(hit.x, hit.z) - center) * scale;
                    bool firstAbove = heightDelta > 0;
                    Vector2 above = firstAbove ? edge : otherEdge;
                    float angle = Mathf.Atan2(above.y, above.x) * Mathf.Rad2Deg;
                    RectTransform gap = Panel("Lower deck gap", routeMap, Center, point, new(20, 11), routeMap.GetComponent<Image>().color);
                    RectTransform deck = Panel("Upper deck", routeMap, Center, point, new(23, 4), colors[firstAbove ? a : b]);
                    gap.localRotation = deck.localRotation = Quaternion.Euler(0, 0, angle);
                    routeLines.Add(gap);
                    routeLines.Add(deck);
                }
            }
        }

        /// <summary>Returns the signed area of the parallelogram spanned by two map vectors.</summary>
        private static float Cross(Vector2 first, Vector2 second) => first.x * second.y - first.y * second.x;

        /// <summary>Draws each authored map segment up to the end of the selected ribbon.</summary>
        private void DrawRoute(Station[] route, Vector2 center, float scale, Color color, bool closed, int segmentCount = 0)
        {
            int segments = closed ? route.Length : segmentCount;
            for (int i = 0; i < segments; i++)
            {
                Vector3 from = route[i].Center;
                Vector3 to = route[(i + 1) % route.Length].Center;
                Vector2 startPoint = (new Vector2(from.x, from.z) - center) * scale;
                Vector2 endPoint = (new Vector2(to.x, to.z) - center) * scale;
                Vector2 edge = endPoint - startPoint;
                if (edge.sqrMagnitude < 0.01f)
                    continue;

                RectTransform line = Panel("Route segment", routeMap, Center, (startPoint + endPoint) / 2,
                    new(edge.magnitude + 2, 4), color);
                line.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg);
                routeLines.Add(line);
            }
        }

        public void ShowAccountStatus(string status, bool signedIn, bool pending)
        {
            ButtonLabel(account).text = signedIn ? "Sign Out" : pending ? "Cancel Sign-In" : "Sign In";
            accountStatus.text = status;
        }

        public void ShowGhostPreference(bool enabled) => ghostState.text = enabled ? "Ghost   ON" : "Ghost   OFF";
        public void ShowBeaconPreference(bool enabled) => beaconState.text = enabled ? "Route Beacon   ON" : "Route Beacon   OFF";

        private void OpenSettings() => OpenDialog(settingsDialog, settingsButtons, settings);

        public int OpenLeaderboard()
        {
            boardEntries = Array.Empty<LeaderboardEntry>();
            boardPage = 0;
            PaintBoard("Loading leaderboard…");
            OpenDialog(boardDialog, boardButtons, leaderboard);
            return ++boardRequest;
        }

        public void UpdateLeaderboard(int request, LeaderboardEntry[] entries)
        {
            if (request != boardRequest || currentDialog != boardDialog)
                return;
            boardEntries = entries ?? Array.Empty<LeaderboardEntry>();
            PaintBoard(entries == null ? "Leaderboard offline" : entries.Length == 0 ? "No leaderboard entries" : null);
        }

        private void TurnBoardPage(int direction)
        {
            boardPage += direction;
            PaintBoard(null);
            if (!Available(focused))
                Select(Available(boardNext) ? boardNext : Available(boardPrevious) ? boardPrevious : closeBoard);
        }

        private void PaintBoard(string status)
        {
            int first = boardPage * BoardPageSize;
            for (int i = 0; i < BoardPageSize; i++)
            {
                LeaderboardEntry entry = first + i < boardEntries.Length ? boardEntries[first + i] : null;
                boardRanks[i].text = entry?.rank.ToString() ?? "";
                boardNames[i].text = entry?.username ?? "";
                boardScores[i].text = entry?.score.ToString("N0") ?? "";
            }
            int pages = (boardEntries.Length + BoardPageSize - 1) / BoardPageSize;
            boardStatus.text = status ?? $"Page {boardPage + 1} / {pages}";
            boardPrevious.interactable = boardPage > 0;
            boardNext.interactable = boardPage + 1 < pages;
        }

        public void ShowOnlineModal()
        {
            UpdateCodeButton();
            OpenDialog(onlineDialog, onlineButtons, online);
        }

        public void UpdateOnlineStatus(string status, bool canStart, bool roomStarted)
        {
            onlineStatus.text = status;
            startOnline.interactable = canStart;
            startOnlineLabel.text = roomStarted ? "Enter Online Race" : "Start Online Race";
        }

        private void OpenCodePicker()
        {
            draftCode = roomCode;
            UpdateCodePicker();
            onlineDialog.SetActive(false);
            currentDialog = codeDialog;
            codeDialog.SetActive(true);
            SetButtons(codeButtons);
        }

        public void EnterRoomCharacter(char character)
        {
            AppendRoomCharacter(character);
            if (EditingRoomCode && draftCode.Length == 4)
                Select(applyCode);
        }

        private void AppendRoomCharacter(char character)
        {
            char value = char.ToUpperInvariant(character);
            if (!EditingRoomCode || draftCode.Length == 4 || RoomCharacters.IndexOf(value) < 0)
                return;
            draftCode += value;
            UpdateCodePicker();
        }

        public void DeleteRoomCharacter()
        {
            if (!EditingRoomCode || draftCode.Length == 0)
                return;
            draftCode = draftCode.Substring(0, draftCode.Length - 1);
            UpdateCodePicker();
            if (focused == applyCode)
                Select(codeButtons[0]);
        }

        private void UpdateCodePicker()
        {
            roomCodeText.text = string.Join("   ", draftCode.PadRight(4, '_').ToCharArray());
            applyCode.interactable = draftCode.Length == 4;
        }

        private void ApplyRoomCode()
        {
            roomCode = draftCode;
            UpdateCodeButton();
            CloseSetupDialog();
        }

        private void UpdateCodeButton()
        {
            ButtonLabel(editCode).text = roomCode.Length == 0 ? "Enter Room Code" : $"Room Code  /  {roomCode}";
            join.interactable = roomCode.Length == 4;
        }

        private void OpenDialog(GameObject dialog, Button[] buttons, Button opener)
        {
            dialogOpener = opener;
            currentDialog = dialog;
            dialog.SetActive(true);
            SetButtons(buttons);
        }

        public bool CloseSetupDialog()
        {
            if (!currentDialog)
                return false;

            currentDialog.SetActive(false);
            if (EditingRoomCode)
            {
                currentDialog = onlineDialog;
                onlineDialog.SetActive(true);
                SetButtons(onlineButtons, editCode);
            }
            else
            {
                currentDialog = null;
                SetButtons(setupButtons, dialogOpener);
            }
            return true;
        }

        private RectTransform Dialog(string title, RectTransform parent, float width, float height, out GameObject dialog)
        {
            RectTransform shade = Shade($"{title} dialog", parent);
            dialog = shade.gameObject;
            RectTransform card = Panel($"{title} card", shade, Center, Vector2.zero, new(width, height), Ink);
            Panel("Accent", card, TopLeft, Vector2.zero, new(width, 3), Aqua);
            TextAt("Dialog title", card, 28, 21, width - 56, 48, 31, Color.white, bold: true).text = title;
            dialog.SetActive(false);
            return card;
        }

        private static RectTransform Section(string title, RectTransform parent, float x, float y, float width, float height)
        {
            RectTransform section = Panel(title, parent, TopLeft, new(x, -y), new(width, height), Ink);
            Panel("Top rule", section, TopLeft, Vector2.zero, new(width, 2), Line);
            return section;
        }
    }
}
