using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    // Settings, leaderboard, online room and room-code dialogs.
    internal sealed partial class RaceHud
    {
        public void ShowAccountStatus(string status, bool signedIn, bool pending)
        {
            ButtonLabel(account).text = LocaleService.T(signedIn ? "btn.sign_out" : pending ? "btn.cancel_sign_in" : "btn.sign_in");
            accountStatus.text = status;
        }

        public void ShowGhostPreference(bool enabled) => ghostState.text = LocaleService.T(enabled ? "settings.ghost_on" : "settings.ghost_off");

        public void ShowBeaconPreference(bool enabled) => beaconState.text = LocaleService.T(enabled ? "settings.beacon_on" : "settings.beacon_off");

        private void OpenSettings() => OpenDialog(settingsDialog, settingsButtons, settings);

        /// <summary>Opens the dialog on a circuit and returns the id its reply must carry.</summary>
        public int OpenLeaderboard(string circuitName)
        {
            int request = ShowBoardTrack(circuitName);
            OpenDialog(boardDialog, boardButtons, leaderboard);
            return request;
        }

        /// <summary>Clears the rows for another circuit; replies to earlier requests are then ignored.</summary>
        public int ShowBoardTrack(string circuitName)
        {
            boardTrack.text = circuitName;
            boardEntries = Array.Empty<LeaderboardEntry>();
            boardPage = 0;
            PaintBoard(LocaleService.T("board.loading"));
            return ++boardRequest;
        }

        public void UpdateLeaderboard(int request, LeaderboardEntry[] entries, string unavailable = null)
        {
            if (request != boardRequest || currentDialog != boardDialog)
                return;
            boardEntries = entries ?? Array.Empty<LeaderboardEntry>();
            PaintBoard(entries == null ? unavailable ?? LocaleService.T("board.offline") : entries.Length == 0 ? LocaleService.T("board.empty") : null);
        }

        private void TurnBoardPage(int direction)
        {
            boardPage += direction;
            PaintBoard(null);
            if (!MenuFocus.Available(focus.Focused))
                focus.Select(MenuFocus.Available(boardNext) ? boardNext : MenuFocus.Available(boardPrevious) ? boardPrevious : closeBoard);
        }

        private void PaintBoard(string status)
        {
            int first = boardPage * BoardPageSize;
            for (int i = 0; i < BoardPageSize; i++)
            {
                LeaderboardEntry entry = first + i < boardEntries.Length ? boardEntries[first + i] : null;
                boardRanks[i].text = entry?.rank.ToString() ?? "";
                boardNames[i].text = entry?.username ?? "";
                boardScores[i].text = entry == null ? "" : Format(entry.time);
            }
            int pages = (boardEntries.Length + BoardPageSize - 1) / BoardPageSize;
            boardStatus.text = status ?? LocaleService.T("board.page", ("page", (boardPage + 1).ToString()), ("pages", pages.ToString()));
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
            startOnlineLabel.text = LocaleService.T(roomStarted ? "online.enter_race" : "online.start_race");
        }

        private void OpenCodePicker()
        {
            draftCode = roomCode;
            UpdateCodePicker();
            onlineDialog.SetActive(false);
            currentDialog = codeDialog;
            codeDialog.SetActive(true);
            focus.SetButtons(codeButtons);
        }

        public void EnterRoomCharacter(char character)
        {
            AppendRoomCharacter(character);
            if (EditingRoomCode && draftCode.Length == 4)
                focus.Select(applyCode);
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
            if (focus.Focused == applyCode)
                focus.Select(codeButtons[0]);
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
            ButtonLabel(editCode).text = roomCode.Length == 0
                ? LocaleService.T("online.enter_code")
                : LocaleService.T("online.room_code", ("code", roomCode));
            join.interactable = roomCode.Length == 4;
        }

        private void OpenDialog(GameObject dialog, Button[] buttons, Button opener)
        {
            dialogOpener = opener;
            currentDialog = dialog;
            dialog.SetActive(true);
            focus.SetButtons(buttons);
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
                focus.SetButtons(onlineButtons, editCode);
            }
            else
            {
                currentDialog = null;
                focus.SetButtons(setupButtons, dialogOpener);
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
    }
}
