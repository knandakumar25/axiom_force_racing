using System;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Drives the account controls on Race Setup: session restore, browser sign-in and polling,
    /// the Epic account actions, and the leaderboard. Replies that arrive after the app has gone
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
        private readonly Func<Task> uploadRecords;
        private readonly Action platformSignedIn;
        private float pollTimer;
        private bool pollBusy;
        private bool linking;
        private bool confirmingDelete;
        private bool platformBusy;

        /// <summary>Creates the controller.</summary>
        /// <param name="alive">False once the owning component is destroyed or disabled.</param>
        /// <param name="inMenu">True while no race is running.</param>
        /// <param name="platform">The store platform that signs the player in, or null.</param>
        /// <param name="openUrl">Opens the browser; tests replace it.</param>
        /// <param name="uploadRecords">Uploads every local record to the account now signed in.</param>
        /// <param name="platformSignedIn">Runs each time the platform signs the player in.</param>
        internal AccountController(IRacingSaveStore store, RaceHud hud, Func<bool> alive, Func<bool> inMenu,
            IPlatformServices platform = null, Action<string> openUrl = null, Func<Task> uploadRecords = null,
            Action platformSignedIn = null)
        {
            this.platform = platform;
            this.openUrl = openUrl ?? Application.OpenURL;
            this.uploadRecords = uploadRecords;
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
                hud.ShowPlatformAccount(store.StatusText, store.IsSignedIn, store.PlatformAccountLinked,
                    linking, confirmingDelete);
        }

        /// <summary>Updates the visible account controls once the saved session has been checked.</summary>
        internal async Task RestoreSessionAsync()
        {
            // A platform decides who is playing, so a session saved by another sign-in is not used.
            if (platform != null)
                await PlatformSignInAsync();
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

        /// <summary>Signs in with the platform's token; leaves the player offline when that fails.</summary>
        private async Task PlatformSignInAsync()
        {
            string token = await platform.SignInAsync();
            if (alive() && !string.IsNullOrEmpty(token))
            {
                // Achievements live on the platform, so they do not depend on the racing API.
                platformSignedIn?.Invoke();
                await store.SignInWithEpicAsync(token);
            }
        }

        /// <summary>
        /// The dialog's main button: signs in when offline, cancels a link in progress, or starts
        /// one by opening the browser for the account to link.
        /// </summary>
        internal async void PlatformPrimary()
        {
            if (platform == null || platformBusy)
                return;
            platformBusy = true;
            confirmingDelete = false;
            try
            {
                if (linking)
                {
                    linking = false;
                    await store.CancelBrowserSignInAsync();
                    await PlatformSignInAsync();
                }
                else if (!store.IsSignedIn)
                {
                    await PlatformSignInAsync();
                }
                else if (!store.PlatformAccountLinked)
                {
                    // The browser sign-in proves ownership of the other account.
                    linking = true;
                    store.SignOut();
                    string url = await store.StartBrowserSignInAsync();
                    if (!alive())
                        return;
                    if (string.IsNullOrEmpty(url))
                    {
                        linking = false;
                        await PlatformSignInAsync();
                    }
                    else
                    {
                        openUrl(url);
                    }
                }
            }
            finally
            {
                platformBusy = false;
                if (alive())
                    RefreshStatus();
            }
        }

        /// <summary>The delete button: the first press asks for a second one, which deletes.</summary>
        internal async void PlatformDelete()
        {
            if (platform == null || platformBusy || !store.IsSignedIn || store.PlatformAccountLinked)
                return;
            if (!confirmingDelete)
            {
                confirmingDelete = true;
                RefreshStatus();
                return;
            }
            platformBusy = true;
            confirmingDelete = false;
            try
            {
                string token = await platform.SignInAsync();
                if (alive() && !string.IsNullOrEmpty(token))
                    await store.DeleteEpicAccountAsync(token);
            }
            finally
            {
                platformBusy = false;
                if (alive())
                    RefreshStatus();
            }
        }

        /// <summary>After the browser approved the other account, ties Epic to it and re-uploads records.</summary>
        private async Task FinishLinkAsync()
        {
            linking = false;
            string token = await platform.SignInAsync();
            bool linked = alive() && !string.IsNullOrEmpty(token) && await store.LinkEpicAsync(token);
            if (!alive())
                return;
            if (!linked)
            {
                store.SignOut();
                await PlatformSignInAsync();
            }
            else if (uploadRecords != null)
            {
                await uploadRecords();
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
                hud.UpdateLeaderboard(request, entries);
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
                    if (linking)
                        await FinishLinkAsync();
                    if (alive())
                        RefreshStatus();
                }
            }
            finally { pollBusy = false; }
        }
    }
}
