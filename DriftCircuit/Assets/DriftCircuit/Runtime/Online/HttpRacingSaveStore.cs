using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Talks to the racing Django API (`/api/auth/` and `/api/game/`), which persists
    /// accounts, slots, documents, and leaderboards in PostgreSQL. Never opens PostgreSQL directly.
    /// </summary>
    internal sealed partial class HttpRacingSaveStore : IRacingSaveStore, IDisposable
    {
        private const string RacingSlot = "drift_circuit";

        private const int MaxDocumentBytes = 256 * 1024;

        private readonly HttpClient http;

        private readonly string baseUrl;

        private readonly RacingApiSession auth;

        private Task<bool> pendingSettings = Task.FromResult(false);

        public bool IsSignedIn => auth.IsSignedIn;

        public bool SignInPending => auth.SignInPending;

        public string Username => auth.Username;

        public string StatusText => auth.StatusText;

        /// <summary>Creates a store using the configured API and local credential path.</summary>
        internal HttpRacingSaveStore(string baseUrlOverride = null, string tokenPathOverride = null,
            HttpMessageHandler handler = null)
        {
            // The development API listens on IPv4 loopback. Some Unity hosts resolve localhost to IPv6 first, so the default is 127.0.0.1.
            baseUrl = (baseUrlOverride ?? Environment.GetEnvironmentVariable("AXIOM_RACING_API_URL") ?? "http://127.0.0.1:8001").TrimEnd('/');
            string tokenPath = tokenPathOverride ?? Path.Combine(Application.persistentDataPath, "racing-auth.json");
            http = handler == null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(5);
            auth = new RacingApiSession(http, baseUrl, tokenPath);
        }

        /// <summary>Cancels outstanding HTTP work and invalidates its session.</summary>
        public void Dispose() => auth.Dispose();

        /// <summary>Verifies a saved session before making it available for cloud writes.</summary>
        public Task<bool> TryRestoreSessionAsync() => auth.TryRestoreSessionAsync();

        /// <summary>Starts the browser approval flow and returns its URL.</summary>
        public Task<string> StartBrowserSignInAsync() => auth.StartBrowserSignInAsync();

        /// <summary>Completes the current browser challenge and persists the approved credentials.</summary>
        public Task<bool> PollBrowserSignInAsync() => auth.PollBrowserSignInAsync();

        /// <summary>Clears the local challenge and requests cancellation from the API.</summary>
        public Task CancelBrowserSignInAsync() => auth.CancelBrowserSignInAsync();

        /// <summary>Invalidates the session and removes its saved credentials.</summary>
        public void SignOut() => auth.SignOut();

        public bool PlatformAccountLinked => auth.PlatformAccountLinked;

        /// <summary>Signs in with an Epic ID token.</summary>
        public Task<bool> SignInWithEpicAsync(string idToken) => auth.SignInWithEpicAsync(idToken);

        /// <summary>Ties the Epic account to the signed-in account.</summary>
        public Task<bool> LinkEpicAsync(string idToken) => auth.LinkEpicAsync(idToken);

        /// <summary>Deletes the account that Epic sign-in made.</summary>
        public Task<bool> DeleteEpicAccountAsync(string idToken) => auth.DeleteEpicAccountAsync(idToken);
    }
}
