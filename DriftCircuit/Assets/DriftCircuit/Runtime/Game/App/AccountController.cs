using System;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Drives the account controls on Race Setup: platform sign-in (or, without a platform,
    /// the browser sign-in and its polling) and the leaderboard. Replies that arrive after the app has gone
    /// away are dropped.
    /// </summary>
    internal sealed class AccountController
    {
        private readonly IRacingSaveStore store;
        private readonly RaceHud hud;
        private readonly Func<bool> alive;
        private readonly Func<bool> inMenu;
        private readonly IPlatformServices platform;
        private readonly Action<string> openUrl;
        private readonly Action platformSignedIn;
        private float pollTimer;
        private bool pollBusy;
        private bool confirmingDelete;
        private bool platformBusy;
        /// <summary>What the last platform action has to tell the player, or null.</summary>
        private string notice;

        /// <summary>Creates the controller.</summary>
        /// <param name="alive">False once the owning component is destroyed or disabled.</param>
        /// <param name="inMenu">True while no race is running.</param>
        /// <param name="platform">The online platform that signs the player in, or null.</param>
        /// <param name="openUrl">Opens the browser; tests replace it.</param>
        /// <param name="platformSignedIn">Runs each time the platform signs the player in.</param>
        internal AccountController(IRacingSaveStore store, RaceHud hud, Func<bool> alive, Func<bool> inMenu,
            IPlatformServices platform = null, Action<string> openUrl = null, Action platformSignedIn = null)
        {
            this.platform = platform;
            this.openUrl = openUrl ?? Application.OpenURL;
            this.platformSignedIn = platformSignedIn;
            this.store = store;
            this.hud = hud;
            this.alive = alive;
            this.inMenu = inMenu;
        }

        /// <summary>Writes the current account state to the menu.</summary>
        internal void RefreshStatus()
        {
            hud.ShowAccountStatus(store.StatusText, store.IsSignedIn, store.SignInPending);
            if (platform != null)
                hud.ShowPlatformAccount(platform.Player, platformBusy, confirmingDelete, notice);
        }

        /// <summary>Updates the visible account controls once the saved session has been checked.</summary>
        internal async Task RestoreSessionAsync()
        {
            // A platform decides who is playing, so a session saved by the browser sign-in is not used.
            // Nothing remembered is normal, so a failure here says nothing.
            if (platform != null)
                await RunPlatformAsync(() => SignInAsync(PlatformSignIn.Remembered, null));
            else
                await store.TryRestoreSessionAsync();
            if (alive() && inMenu())
                RefreshStatus();
        }

        /// <summary>The sign-in button: signs out, cancels a pending sign-in, or opens the browser.</summary>
        internal async void ToggleAuth()
        {
            if (platform != null)
            {
                confirmingDelete = false;
                RefreshStatus();
                hud.OpenPlatformAccount();
                return;
            }
            if (store.IsSignedIn)
            {
                store.SignOut();
            }
            else if (store.SignInPending)
            {
                await store.CancelBrowserSignInAsync();
            }
            else
            {
                string authUrl = await store.StartBrowserSignInAsync();
                if (alive() && !string.IsNullOrEmpty(authUrl))
                    openUrl(authUrl);
            }
            if (alive())
                RefreshStatus();
        }

        /// <summary>The Epic button: signs in when signed out, or adds Epic to a guest.</summary>
        internal async void PlatformEpic()
        {
            if (platform == null)
                return;
            if (platform.Player == null)
                await RunPlatformAsync(() => SignInAsync(PlatformSignIn.Epic,
                    "Epic sign-in did not work. Try again, or play as a guest."));
            else if (platform.Player.IsGuest)
                await RunPlatformAsync(async () =>
                {
                    PlatformLink result = await platform.LinkEpicAsync();
                    notice = result == PlatformLink.Failed ? "The Epic account could not be linked."
                        : result == PlatformLink.SwitchedToExisting
                            ? "That Epic account already had progress, so you are using it now." : null;
                    if (result != PlatformLink.Failed && alive())
                        platformSignedIn?.Invoke();
                });
        }

        /// <summary>The second button: plays as a guest when signed out, otherwise signs out.</summary>
        internal async void PlatformGuestOrSignOut()
        {
            if (platform == null)
                return;
            if (platform.Player == null)
                await RunPlatformAsync(() => SignInAsync(PlatformSignIn.Guest,
                    "Guest sign-in did not work. Check your connection."));
            else
                await RunPlatformAsync(() => platform.SignOutAsync());
        }

        /// <summary>The delete button: the first press asks for a second one, which deletes.</summary>
        internal async void PlatformDelete()
        {
            if (platform == null || platformBusy || platform.Player == null)
                return;
            if (!confirmingDelete)
            {
                confirmingDelete = true;
                notice = null;
                RefreshStatus();
                return;
            }
            await RunPlatformAsync(async () => notice = await platform.DeleteDataAsync()
                ? "Your cloud data was deleted." : "Your data could not be deleted. Try again later.");
        }

        /// <summary>Signs in and, when it works, sends what is waiting; sets the notice when it does not.</summary>
        private async Task SignInAsync(PlatformSignIn how, string failure)
        {
            if (!await platform.SignInAsync(how))
                notice = failure;
            else if (alive())
                platformSignedIn?.Invoke();
        }

        /// <summary>Runs one platform action at a time, redrawing the dialog before and after.</summary>
        private async Task RunPlatformAsync(Func<Task> action)
        {
            if (platformBusy)
                return;
            platformBusy = true;
            confirmingDelete = false;
            notice = null;
            try
            {
                if (alive() && inMenu())
                    RefreshStatus();
                await action();
            }
            finally
            {
                platformBusy = false;
                if (alive() && inMenu())
                    RefreshStatus();
            }
        }

        /// <summary>Opens the leaderboard dialog on a circuit and fills it when the reply arrives.</summary>
        internal void ShowLeaderboard(CourseDefinition circuit)
        {
            boardCircuit = circuit;
            FillLeaderboard(hud.OpenLeaderboard(circuit.Name));
        }

        /// <summary>Moves the open leaderboard to the previous or next circuit.</summary>
        internal void TurnLeaderboardTrack(int direction)
        {
            CourseDefinition[] circuits = CourseDefinition.AllCircuits;
            int index = System.Array.IndexOf(circuits, boardCircuit);
            boardCircuit = circuits[(index + direction + circuits.Length) % circuits.Length];
            FillLeaderboard(hud.ShowBoardTrack(boardCircuit.Name));
        }

        /// <summary>Fetches the current circuit's times; the HUD drops replies to older requests.</summary>
        private async void FillLeaderboard(int request)
        {
            LeaderboardEntry[] entries = await store.FetchLeaderboardAsync(boardCircuit);
            if (alive() && inMenu())
                hud.UpdateLeaderboard(request, entries,
                    platform != null && platform.Player == null ? "Sign in to see the leaderboard" : null);
        }

        private CourseDefinition boardCircuit;

        /// <summary>While a browser sign-in is pending, asks about it every two unscaled seconds.</summary>
        internal void Poll(float unscaledDelta)
        {
            if (store.SignInPending && !pollBusy && (pollTimer += unscaledDelta) >= 2f)
            {
                pollTimer = 0f;
                _ = PollOnceAsync();
            }
        }

        /// <summary>One poll request; only one is in flight at a time.</summary>
        private async Task PollOnceAsync()
        {
            pollBusy = true;
            try
            {
                if (await store.PollBrowserSignInAsync() && alive())
                {
                    RefreshStatus();
                }
            }
            finally { pollBusy = false; }
        }
    }
}
