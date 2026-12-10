using System;
using UnityEngine;
using UnityEngine.UI;
using static DriftCircuit.UiKit;

namespace DriftCircuit
{
    // The account dialog of a store platform. It is built only when a platform is present, so the
    // menus are unchanged everywhere else.
    internal sealed partial class RaceHud
    {
        private GameObject platformDialog;
        private Text platformStatus, platformNote;
        private Button platformPrimary, platformDelete, platformClose;

        /// <summary>Builds the dialog and wires its two account actions.</summary>
        internal void AddPlatformAccount(Action primary, Action delete)
        {
            RectTransform card = Dialog("Epic account", (RectTransform)setup.transform, 620, 380, out platformDialog);
            platformStatus = TextAt("Platform status", card, 28, 80, 564, 32, 20, Gold);
            platformNote = TextAt("Platform note", card, 28, 120, 564, 60, 17, Muted, TextAnchor.UpperLeft);
            platformPrimary = ButtonAt("Link Existing Account", card, 28, 192, 564, 46, () => primary());
            platformDelete = ButtonAt("Delete Account", card, 28, 248, 564, 46, () => delete());
            platformClose = ButtonAt("Close Account", card, 28, 308, 274, 46, () => CloseSetupDialog());
        }

        /// <summary>Opens the dialog from the account button.</summary>
        internal void OpenPlatformAccount()
        {
            if (platformDialog)
                OpenDialog(platformDialog, new[] { platformPrimary, platformDelete, platformClose }, account);
        }

        /// <summary>Labels the account button and the dialog for the current account state.</summary>
        internal void ShowPlatformAccount(string status, bool signedIn, bool linked, bool linking, bool confirmingDelete)
        {
            if (!platformDialog)
                return;
            ButtonLabel(account).text = "Epic Account";
            platformStatus.text = status;
            platformNote.text = linking ? "Approve the sign-in in your browser to link that account."
                : linked ? "Linked to your existing account. Delete it from the website."
                : confirmingDelete ? "This deletes your online records. Records on this computer stay."
                : signedIn ? "Have an Axiom Force racing account already? Link it."
                : "Not signed in. Records are saved on this computer.";
            ButtonLabel(platformPrimary).text = linking ? "Cancel Linking"
                : signedIn ? "Link Existing Account" : "Sign In With Epic";
            platformPrimary.gameObject.SetActive(linking || !linked);
            ButtonLabel(platformDelete).text = confirmingDelete ? "Press Again To Delete" : "Delete Account";
            platformDelete.gameObject.SetActive(signedIn && !linked && !linking);
            // A hidden button cannot keep focus, or a gamepad would be stuck.
            if (currentDialog == platformDialog && !MenuFocus.Available(focus.Focused))
                focus.Select(MenuFocus.Available(platformPrimary) ? platformPrimary : platformClose);
        }
    }
}
