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
            ButtonLabel(account).text = LocaleService.T("btn.account");
            accountStatus.text = !signedIn
                ? LocaleService.T("account.not_signed_in")
                : guest ? LocaleService.T("account.guest")
                : LocaleService.T("account.signed_in_as", ("name", player.Name));
            platformStatus.text = busy ? LocaleService.T("account.please_wait") : accountStatus.text;
            platformNote.text = confirmingDelete
                    ? LocaleService.T("account.note_delete")
                : notice ?? (guest ? LocaleService.T("account.note_guest")
                    : signedIn ? LocaleService.T("account.note_signed_in")
                    : LocaleService.T("account.note_signed_out"));
            ButtonLabel(platformEpic).text = LocaleService.T(guest ? "account.link_epic" : "account.sign_in_epic");
            platformEpic.gameObject.SetActive(!busy && (!signedIn || guest));
            ButtonLabel(platformSecond).text = LocaleService.T(signedIn ? "btn.sign_out" : "account.play_guest");
            platformSecond.gameObject.SetActive(!busy);
            ButtonLabel(platformDelete).text = LocaleService.T(confirmingDelete ? "account.confirm_delete" : "account.delete_data");
            platformDelete.gameObject.SetActive(!busy && signedIn);
            ButtonLabel(platformClose).text = LocaleService.T("btn.close");
            // A hidden button cannot keep focus, or a gamepad would be stuck.
            if (currentDialog == platformDialog && !MenuFocus.Available(focus.Focused))
                focus.Select(MenuFocus.Available(platformEpic) ? platformEpic
                    : MenuFocus.Available(platformSecond) ? platformSecond : platformClose);
        }
    }
}
