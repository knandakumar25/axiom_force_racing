using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Talks to the racing Express API (`/api/auth/` and `/api/game/`), which persists
    /// accounts, slots, documents, and leaderboards in PostgreSQL. Never opens PostgreSQL directly.
    /// </summary>
    internal sealed partial class HttpRacingSaveStore : IRacingSaveStore, IDisposable
    {
        private const string RacingSlot = "drift_circuit";

        private const int MaxDocumentBytes = 256 * 1024;

        private readonly HttpClient http;

        private readonly string baseUrl;

        private readonly string tokenPath;

        private readonly SemaphoreSlim refreshLock = new(1, 1);

        private Task<bool> pendingSettings = Task.FromResult(false);

        private TokenSession session;

        private bool sessionVerified;

        private string pendingSessionId;

        private string pendingSecret;

        public bool IsSignedIn => sessionVerified;

        public bool SignInPending => !string.IsNullOrEmpty(pendingSessionId);

        public string Username => IsSignedIn ? (session.username ?? "Racer") : "Offline";

        public string StatusText { get; private set; } = "Offline (local records)";

        /// <summary>Creates a store using the configured API and local credential path.</summary>
        internal HttpRacingSaveStore(string baseUrlOverride = null, string tokenPathOverride = null,
            HttpMessageHandler handler = null)
        {
            // Compose binds the development API to IPv4 loopback. Some Unity hosts resolve localhost to IPv6 first.
            baseUrl = (baseUrlOverride ?? Environment.GetEnvironmentVariable("AXIOM_RACING_API_URL") ?? "http://127.0.0.1:8001").TrimEnd('/');
            tokenPath = tokenPathOverride ?? Path.Combine(Application.persistentDataPath, "racing-auth.json");
            http = handler == null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(5);
        }

        /// <summary>Cancels outstanding HTTP work and invalidates its session.</summary>
        public void Dispose()
        {
            session = null;
            sessionVerified = false;
            pendingSessionId = pendingSecret = null;
            http.Dispose();
        }

        /// <summary>Verifies a saved session before making it available for cloud writes.</summary>
        public async Task<bool> TryRestoreSessionAsync()
        {
            if (session != null)
                return IsSignedIn;
            TokenSession candidate = null;
            try
            {
                if (!File.Exists(tokenPath))
                {
                    StatusText = "Offline (local records)";
                    return false;
                }
                candidate = JsonUtility.FromJson<TokenSession>(File.ReadAllText(tokenPath));
                if (candidate == null || string.IsNullOrEmpty(candidate.access))
                {
                    StatusText = "Offline (local records)";
                    return false;
                }
                session = candidate;
                using HttpResponseMessage response = await SendAuthorizedAsync(candidate, HttpMethod.Get, "/api/auth/profile/", null);
                if (session != candidate)
                    return false;
                if (!response.IsSuccessStatusCode)
                {
                    session = null;
                    StatusText = response.StatusCode == HttpStatusCode.Unauthorized
                        ? "Session expired (local records)" : "API offline (local records)";
                    return false;
                }
                var profile = JsonUtility.FromJson<ProfileResponse>(await response.Content.ReadAsStringAsync());
                if (session != candidate)
                    return false;
                if (string.IsNullOrEmpty(profile?.username))
                {
                    session = null;
                    StatusText = "API offline (local records)";
                    return false;
                }
                candidate.username = profile.username;
                sessionVerified = true;
                StatusText = SessionStatus("API");
                return true;
            }
            catch
            {
                if (session == candidate)
                {
                    session = null;
                    StatusText = "API offline (local records)";
                }
                return false;
            }
        }

        /// <summary>Starts the browser approval flow and returns its URL.</summary>
        public async Task<string> StartBrowserSignInAsync()
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/browser-start/")
                {
                    Content = new StringContent("{}", Encoding.UTF8, "application/json")
                };
                using HttpResponseMessage res = await http.SendAsync(req);
                if (!res.IsSuccessStatusCode)
                {
                    StatusText = "Sign-in unavailable";
                    return null;
                }
                BrowserStartResponse started = JsonUtility.FromJson<BrowserStartResponse>(await res.Content.ReadAsStringAsync());
                if (IsSignedIn || started == null || string.IsNullOrEmpty(started.session_id) || string.IsNullOrEmpty(started.auth_url))
                    return null;
                // Starting interactive approval supersedes a saved profile check that is still pending.
                session = null;
                pendingSessionId = started.session_id;
                pendingSecret = started.secret;
                StatusText = "Waiting for browser sign-in...";
                return started.auth_url;
            }
            catch
            {
                StatusText = "API offline (local records)";
                return null;
            }
        }

        /// <summary>Completes the current browser challenge and persists the approved credentials.</summary>
        public async Task<bool> PollBrowserSignInAsync()
        {
            if (string.IsNullOrEmpty(pendingSessionId) || string.IsNullOrEmpty(pendingSecret))
                return IsSignedIn;
            try
            {
                string sid = pendingSessionId;
                string body = $"{{\"session_id\":\"{sid}\",\"secret\":\"{pendingSecret}\"}}";
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/browser-poll/")
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                using HttpResponseMessage res = await http.SendAsync(req);
                if (!res.IsSuccessStatusCode)
                    return false;
                BrowserPollResponse polled = JsonUtility.FromJson<BrowserPollResponse>(await res.Content.ReadAsStringAsync());
                if (pendingSessionId != sid || polled == null || string.IsNullOrEmpty(polled.access))
                    return false;
                var approved = new TokenSession
                {
                    access = polled.access,
                    refresh = polled.refresh,
                    username = polled.user?.username ?? "Racer"
                };
                session = approved;
                sessionVerified = true;
                pendingSessionId = pendingSecret = null;
                approved.persistenceFailed = !TryPersistSession(approved);
                StatusText = SessionStatus("API");
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Clears the local challenge and requests cancellation from the API.</summary>
        public async Task CancelBrowserSignInAsync()
        {
            if (string.IsNullOrEmpty(pendingSessionId))
                return;
            string sid = pendingSessionId;
            pendingSessionId = pendingSecret = null;
            StatusText = IsSignedIn ? SessionStatus("API") : "Offline (local records)";
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/browser-cancel/")
                {
                    Content = new StringContent($"{{\"session_id\":\"{sid}\"}}", Encoding.UTF8, "application/json")
                };
                using HttpResponseMessage response = await http.SendAsync(req);
            }
            catch { }
        }

        /// <summary>Invalidates the session and removes its saved credentials.</summary>
        public void SignOut()
        {
            pendingSessionId = pendingSecret = null;
            session = null;
            sessionVerified = false;
            if (File.Exists(tokenPath)) File.Delete(tokenPath);
            StatusText = "Offline (local records)";
        }

        /// <summary>Sends a request for the originating account, retrying a 401 once with rotated credentials.</summary>
        private async Task<HttpResponseMessage> SendAuthorizedAsync(TokenSession account, HttpMethod method, string path, string jsonBody)
        {
            if (account == null || session != account)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            string sentAccess = account.access;
            HttpResponseMessage response = await SendOnceAsync(sentAccess, method, path, jsonBody);
            if (response.StatusCode != HttpStatusCode.Unauthorized || string.IsNullOrEmpty(account.refresh))
                return response;
            response.Dispose();
            if (!await RefreshSingleFlightAsync(account, sentAccess) || session != account)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            return await SendOnceAsync(account.access, method, path, jsonBody);
        }

        /// <summary>Builds a fresh HTTP request with the specific access token for this attempt.</summary>
        private async Task<HttpResponseMessage> SendOnceAsync(string access, HttpMethod method, string path, string jsonBody)
        {
            using var req = new HttpRequestMessage(method, baseUrl + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            if (jsonBody != null)
                req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            return await http.SendAsync(req);
        }

        /// <summary>Rotates credentials once for requests that failed with the same access token.</summary>
        private async Task<bool> RefreshSingleFlightAsync(TokenSession account, string sentAccess)
        {
            await refreshLock.WaitAsync();
            try
            {
                if (session != account || string.IsNullOrEmpty(account.refresh))
                    return false;
                // The refresh token is single-use. A waiting request can use the pair already rotated.
                if (account.access != sentAccess)
                    return true;
                string body = $"{{\"refresh\":\"{account.refresh}\"}}";
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/auth/token/refresh/")
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                using HttpResponseMessage res = await http.SendAsync(req);
                if (res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.BadRequest)
                    return false;
                res.EnsureSuccessStatusCode();
                TokenSession updated = JsonUtility.FromJson<TokenSession>(await res.Content.ReadAsStringAsync());
                if (session != account || updated == null || string.IsNullOrEmpty(updated.access)
                    || string.IsNullOrEmpty(updated.refresh))
                    return false;
                account.access = updated.access;
                account.refresh = updated.refresh;
                account.persistenceFailed = !TryPersistSession(account);
                if (IsSignedIn)
                    StatusText = SessionStatus("API");
                return true;
            }
            finally
            {
                refreshLock.Release();
            }
        }

        /// <summary>Displays the active account, including when its next launch will need a new sign-in.</summary>
        private string SessionStatus(string prefix) =>
            $"{prefix}: {Username}" + (session.persistenceFailed ? " (session not saved)" : "");

        /// <summary>Replaces the saved token pair together and reports storage errors without discarding live tokens.</summary>
        private bool TryPersistSession(TokenSession account)
        {
            string temporary = tokenPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonUtility.ToJson(account));
                if (File.Exists(tokenPath))
                    File.Replace(temporary, tokenPath, null);
                else
                    File.Move(temporary, tokenPath);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return false;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException) { }
            }
        }
    }
}
