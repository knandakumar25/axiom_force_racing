using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// The signed-in account of the racing API: the browser approval flow, the saved token pair, and
    /// requests sent with it. A request belongs to the account that made it and is dropped if that
    /// account signs out meanwhile.
    /// </summary>
    internal sealed class RacingApiSession : IDisposable
    {
        private readonly HttpClient http;
        private readonly string baseUrl;
        private readonly string tokenPath;
        private readonly SemaphoreSlim refreshLock = new(1, 1);
        private TokenSession session;
        private bool sessionVerified;
        private string pendingSessionId;
        private string pendingSecret;

        /// <summary>The account in use, or null; compared by reference to notice a change of account.</summary>
        internal TokenSession Current => session;

        internal bool IsSignedIn => sessionVerified;

        /// <summary>True when the platform account in use is tied to an account made elsewhere.</summary>
        internal bool PlatformAccountLinked { get; private set; }

        internal bool SignInPending => !string.IsNullOrEmpty(pendingSessionId);

        internal string Username => IsSignedIn ? (session.username ?? "Racer") : "Offline";

        internal string StatusText { get; private set; } = "Offline (local records)";

        /// <summary>Uses the given client, which this session disposes, and token file.</summary>
        internal RacingApiSession(HttpClient http, string baseUrl, string tokenPath)
        {
            this.http = http;
            this.baseUrl = baseUrl;
            this.tokenPath = tokenPath;
        }

        /// <summary>Shows the account with a new prefix, such as after a successful upload.</summary>
        internal void ShowStatus(string prefix) => StatusText = SessionStatus(prefix);

        /// <summary>Cancels outstanding HTTP work and invalidates its session.</summary>
        public void Dispose()
        {
            session = null;
            sessionVerified = false;
            pendingSessionId = pendingSecret = null;
            http.Dispose();
        }

        /// <summary>Verifies a saved session before making it available for cloud writes.</summary>
        internal async Task<bool> TryRestoreSessionAsync()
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
        internal async Task<string> StartBrowserSignInAsync()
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
        internal async Task<bool> PollBrowserSignInAsync()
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
        internal async Task CancelBrowserSignInAsync()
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
            catch
            {
                // Cancelling the browser sign-in is best effort. The server expires the pending session
                // by itself, so a failed request needs no message to the player.
            }
        }

        /// <summary>Signs in with an Epic ID token, creating the racing account the first time.</summary>
        internal async Task<bool> SignInWithEpicAsync(string idToken)
        {
            session = null;
            sessionVerified = false;
            PlatformAccountLinked = false;
            pendingSessionId = pendingSecret = null;
            try
            {
                using HttpResponseMessage response = await PostEpicAsync("/api/auth/epic/", new EpicRequest { id_token = idToken });
                // A sign-in that finished meanwhile is left alone.
                if (session == null && response.IsSuccessStatusCode
                    && UseEpicReply(await response.Content.ReadAsStringAsync()))
                    return true;
                if (session == null)
                    StatusText = "Epic sign-in failed (local records)";
                return false;
            }
            catch
            {
                if (session == null)
                    StatusText = "API offline (local records)";
                return false;
            }
        }

        /// <summary>Ties the Epic account to the signed-in account and continues as that account.</summary>
        internal async Task<bool> LinkEpicAsync(string idToken)
        {
            TokenSession account = session;
            if (!IsSignedIn || account == null)
                return false;
            try
            {
                using HttpResponseMessage response = await SendAuthorizedAsync(account, HttpMethod.Post,
                    "/api/auth/epic/link/", JsonUtility.ToJson(new EpicRequest { id_token = idToken }));
                if (session != account || !response.IsSuccessStatusCode
                    || !UseEpicReply(await response.Content.ReadAsStringAsync()))
                    return false;
                // The browser sign-in that proved ownership is not kept: Epic signs in from now on.
                if (File.Exists(tokenPath)) File.Delete(tokenPath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Deletes the account that Epic sign-in made, then signs out.</summary>
        internal async Task<bool> DeleteEpicAccountAsync(string idToken)
        {
            try
            {
                using HttpResponseMessage response = await PostEpicAsync("/api/auth/epic/delete/",
                    new EpicRequest { id_token = idToken, confirmation = "DELETE" });
                if (!response.IsSuccessStatusCode)
                    return false;
                // Only the memory-only Epic session is dropped; a saved browser sign-in is not ours.
                session = null;
                sessionVerified = false;
                StatusText = "Account deleted (local records)";
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Posts to an Epic route that needs no Bearer token.</summary>
        private async Task<HttpResponseMessage> PostEpicAsync(string path, EpicRequest body)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + path)
            {
                Content = new StringContent(JsonUtility.ToJson(body), Encoding.UTF8, "application/json")
            };
            return await http.SendAsync(req);
        }

        /// <summary>Adopts the token pair of an Epic reply as a memory-only session.</summary>
        private bool UseEpicReply(string json)
        {
            EpicSessionResponse reply = JsonUtility.FromJson<EpicSessionResponse>(json);
            if (reply == null || string.IsNullOrEmpty(reply.access))
                return false;
            session = new TokenSession
            {
                access = reply.access,
                refresh = reply.refresh,
                username = reply.user?.username ?? "Racer",
                memoryOnly = true
            };
            sessionVerified = true;
            PlatformAccountLinked = reply.linked;
            StatusText = SessionStatus("Epic");
            return true;
        }

        /// <summary>Invalidates the session and removes its saved credentials.</summary>
        internal void SignOut()
        {
            pendingSessionId = pendingSecret = null;
            session = null;
            sessionVerified = false;
            PlatformAccountLinked = false;
            if (File.Exists(tokenPath)) File.Delete(tokenPath);
            StatusText = "Offline (local records)";
        }

        /// <summary>Sends a request for the originating account, retrying a 401 once with rotated credentials.</summary>
        internal async Task<HttpResponseMessage> SendAuthorizedAsync(TokenSession account, HttpMethod method, string path, string jsonBody)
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
            if (account.memoryOnly)
                return true;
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
