using System;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    // The account dialog of the online platform. It is built only when a platform is present, so
    // the menus are unchanged everywhere else.
    internal sealed partial class RaceHud
    {
        private GameObject platformDialog;
        private Text platformStatus, platformNote;
        private Button platformEpic, platformSecond, platformDelete, platformClose;

        /// <summary>Builds the dialog and wires its three account actions.</summary>
        internal void AddPlatformAccount(Action epic, Action guestOrSignOut, Action delete)
        {
            RectTransform card = Dialog("Account", (RectTransform)setup.transform, 620, 440, out platformDialog);
            platformStatus = TextAt("Platform status", card, 28, 80, 564, 32, 20, Gold);
            platformNote = TextAt("Platform note", card, 28, 120, 564, 66, 17, Muted, TextAnchor.UpperLeft);
            platformEpic = ButtonAt("Epic Sign In", card, 28, 192, 564, 46, () => epic());
            platformSecond = ButtonAt("Guest Or Sign Out", card, 28, 248, 564, 46, () => guestOrSignOut());
            platformDelete = ButtonAt("Delete My Data", card, 28, 304, 564, 46, () => delete());
            platformClose = ButtonAt("Close Account", card, 28, 368, 274, 46, () => CloseSetupDialog());
        }

        /// <summary>Opens the dialog from the account button.</summary>
        internal void OpenPlatformAccount()
        {
            if (platformDialog)
                OpenDialog(platformDialog, new[] { platformEpic, platformSecond, platformDelete, platformClose },
                    account);
        }

        /// <summary>Labels the account button and the dialog for the current account state.</summary>
        internal void ShowPlatformAccount(PlatformPlayer player, bool busy, bool confirmingDelete, string notice)
        {
            if (!platformDialog)
                return;
            bool signedIn = player != null, guest = signedIn && player.IsGuest;
            ButtonLabel(account).text = "Account";
            accountStatus.text = !signedIn ? "Not signed in" : guest ? "Playing as a guest"
                : "Signed in as " + player.Name;
            platformStatus.text = busy ? "Please wait..." : accountStatus.text;
            platformNote.text = confirmingDelete
                    ? "This removes your cloud saves. Achievements and stats stay with Epic. Records on this computer stay."
                : notice ?? (guest ? "Guest progress stays with this computer. Link an Epic account to keep it."
                    : signedIn ? "Your achievements are saved to this account."
                    : "Records are saved on this computer. Sign in to earn achievements.");
            ButtonLabel(platformEpic).text = guest ? "Link Epic Account" : "Sign In With Epic";
            platformEpic.gameObject.SetActive(!busy && (!signedIn || guest));
            ButtonLabel(platformSecond).text = signedIn ? "Sign Out" : "Play As Guest";
            platformSecond.gameObject.SetActive(!busy);
            ButtonLabel(platformDelete).text = confirmingDelete ? "Press Again To Delete" : "Delete My Data";
            platformDelete.gameObject.SetActive(!busy && signedIn);
            // A hidden button cannot keep focus, or a gamepad would be stuck.
            if (currentDialog == platformDialog && !MenuFocus.Available(focus.Focused))
                focus.Select(MenuFocus.Available(platformEpic) ? platformEpic
                    : MenuFocus.Available(platformSecond) ? platformSecond : platformClose);
        }
    }
}
