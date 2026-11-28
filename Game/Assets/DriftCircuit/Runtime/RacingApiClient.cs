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
    [Serializable]
    internal sealed class LeaderboardEntry
    {
        public int rank;
        public string username;
        public long score;
    }

    /// <summary>Account-linked save and settings contract backed by the Express/PostgreSQL API.</summary>
    internal interface IRacingSaveStore
    {
        bool IsSignedIn { get; }
        bool SignInPending { get; }
        string Username { get; }
        string StatusText { get; }
        Task<bool> TryRestoreSessionAsync();
        Task<string> StartBrowserSignInAsync();
        Task<bool> PollBrowserSignInAsync();
        Task CancelBrowserSignInAsync();
        void SignOut();
        Task<bool> SyncRecordAsync(CourseDefinition circuit, TrialRecord record);
        Task<bool> SyncSettingsAsync(bool showGhost, bool showBeacon);
        Task<LeaderboardEntry[]> FetchLeaderboardAsync();
    }

    /// <summary>In-memory store for deterministic Edit/Play Mode tests without network dependencies.</summary>
    internal sealed class InMemoryRacingSaveStore : IRacingSaveStore
    {
        private readonly Dictionary<string, TrialRecord> syncedRecords = new();
        private readonly List<(string Username, int Score)> board = new();

        public bool IsSignedIn { get; private set; }
        public bool SignInPending { get; private set; }
        public string Username { get; private set; } = "Offline";
        public string StatusText => IsSignedIn ? $"Signed in: {Username}" : SignInPending ? "Waiting for browser sign-in..." : "Offline (local records)";
        internal bool LastGhostSetting { get; private set; }
        internal bool LastBeaconSetting { get; private set; }
        internal IReadOnlyDictionary<string, TrialRecord> SyncedRecords => syncedRecords;

        internal void SignInForTests(string username)
        {
            SignInPending = false;
            IsSignedIn = true;
            Username = string.IsNullOrWhiteSpace(username) ? "TestRacer" : username;
        }

        public Task<string> StartBrowserSignInAsync()
        {
            SignInPending = true;
            return Task.FromResult("http://localhost:5173/en/game-auth");
        }

        public Task<bool> PollBrowserSignInAsync()
        {
            if (!SignInPending) return Task.FromResult(IsSignedIn);
            SignInForTests("BrowserRacer");
            return Task.FromResult(true);
        }

        public Task CancelBrowserSignInAsync()
        {
            SignInPending = false;
            return Task.CompletedTask;
        }

        public void SignOut()
        {
            SignInPending = false;
            IsSignedIn = false;
            Username = "Offline";
        }

        internal void SeedLeaderboard(string username, int score) => board.Add((username, score));

        public Task<bool> TryRestoreSessionAsync() => Task.FromResult(IsSignedIn);

        public Task<bool> SyncRecordAsync(CourseDefinition circuit, TrialRecord record)
        {
            if (!IsSignedIn || circuit == null || record == null)
                return Task.FromResult(false);
            syncedRecords[$"{circuit.Id}-r{circuit.Revision}"] = record;
            return Task.FromResult(true);
        }

        public Task<bool> SyncSettingsAsync(bool showGhost, bool showBeacon)
        {
            LastGhostSetting = showGhost;
            LastBeaconSetting = showBeacon;
            return Task.FromResult(IsSignedIn);
        }

        public Task<LeaderboardEntry[]> FetchLeaderboardAsync()
        {
            var entries = new LeaderboardEntry[board.Count];
            for (int i = 0; i < board.Count; i++)
                entries[i] = new LeaderboardEntry { rank = i + 1, username = board[i].Username, score = board[i].Score };
            return Task.FromResult(entries);
        }
    }

    /// <summary>
    /// Talks to the racing Express API (`/api/auth/` and `/api/game/`), which persists
    /// accounts, slots, documents, and leaderboards in PostgreSQL. Never opens PostgreSQL directly.
    /// </summary>
    internal sealed class HttpRacingSaveStore : IRacingSaveStore, IDisposable
    {
        /// <summary>Persisted credentials and the last known account name.</summary>
        [Serializable]
        private sealed class TokenSession
        {
            public string access;
            public string refresh;
            public string username;
            [NonSerialized] public bool persistenceFailed;
        }

        /// <summary>Wraps the server's slot array for JsonUtility.</summary>
        [Serializable]
        private sealed class SlotListResponse
        {
            public SlotSummary[] slots;
        }

        /// <summary>Identifies a slot and its optimistic concurrency revision.</summary>
        [Serializable]
        private sealed class SlotSummary
        {
            public long id;
            public long revision;
            public string character;
        }

        /// <summary>Reads the slot snapshot shared by commit successes and revision conflicts.</summary>
        [Serializable]
        private sealed class CommitResponse
        {
            public SlotSummary slot;
            public string error;
        }

        /// <summary>The account name returned by profile and browser approval.</summary>
        [Serializable]
        private sealed class ProfileResponse
        {
            public string username;
        }

        /// <summary>Browser approval URL and its pending challenge.</summary>
        [Serializable]
        private sealed class BrowserStartResponse
        {
            public string session_id;
            public string secret;
            public string auth_url;
        }

        /// <summary>Credentials returned once the browser approves the challenge.</summary>
        [Serializable]
        private sealed class BrowserPollResponse
        {
            public string status;
            public string access;
            public string refresh;
            public ProfileResponse user;
        }

        /// <summary>Account-wide Ghost and Route Beacon preferences.</summary>
        [Serializable]
        private sealed class SettingsPayload
        {
            public bool showGhost;
            public bool showBeacon;
        }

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

        /// <summary>Commits a circuit record and retries once if another writer advanced the slot.</summary>
        public async Task<bool> SyncRecordAsync(CourseDefinition circuit, TrialRecord record)
        {
            if (!IsSignedIn || circuit == null || record == null)
                return false;
            TokenSession account = session;
            try
            {
                SlotSummary slot = await EnsureSlotAsync(account);
                if (slot == null)
                    return false;
                string key = FormattableString.Invariant($"trial_{circuit.Id.Replace('-', '_')}_r{circuit.Revision}");
                string token = Guid.NewGuid().ToString("D");
                string json = SerializeUpload(record);
                if (Encoding.UTF8.GetByteCount(json) > MaxDocumentBytes)
                    return false;
                string path = FormattableString.Invariant($"/api/game/slots/{slot.id}/commit/");
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    string body = $"{{\"expectRevision\":{slot.revision.ToString(CultureInfo.InvariantCulture)},\"token\":\"{token}\"," +
                        $"\"receipt\":{{\"kind\":\"trial_record\",\"value\":{{\"key\":\"{key}\"}}}}," +
                        $"\"docs\":[{{\"key\":\"{key}\",\"schemaVersion\":1,\"value\":{json}}}]}}";
                    using HttpResponseMessage response = await SendAuthorizedAsync(account, HttpMethod.Post, path, body);
                    if (session != account || (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict))
                        return false;
                    var result = JsonUtility.FromJson<CommitResponse>(await response.Content.ReadAsStringAsync());
                    if (session != account || result?.slot?.id != slot.id || result.slot.revision <= slot.revision)
                        return false;
                    if (response.IsSuccessStatusCode)
                    {
                        StatusText = SessionStatus("Synced");
                        return true;
                    }
                    if (result.error != "revision_conflict")
                        return false;
                    slot = result.slot;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Serializes the local record, creating a separate pose-free copy if needed.</summary>
        private static string SerializeUpload(TrialRecord record)
        {
            string json = JsonUtility.ToJson(record);
            if (Encoding.UTF8.GetByteCount(json) <= MaxDocumentBytes)
                return json;
            return JsonUtility.ToJson(new TrialRecord
            {
                Version = record.Version, Circuit = record.Circuit, Revision = record.Revision,
                BestLap = record.BestLap, BestTotal = record.BestTotal, DriverId = record.DriverId,
                DriverName = record.DriverName, Checkpoints = record.Checkpoints
            });
        }

        /// <summary>Queues preference snapshots in the order they were made on the Unity thread.</summary>
        public Task<bool> SyncSettingsAsync(bool showGhost, bool showBeacon)
        {
            if (!IsSignedIn)
                return Task.FromResult(false);
            pendingSettings = WriteSettingsAsync(pendingSettings, session, showGhost, showBeacon);
            return pendingSettings;
        }

        /// <summary>Waits for the previous write so a refresh retry cannot overwrite newer preferences.</summary>
        private async Task<bool> WriteSettingsAsync(Task<bool> previous, TokenSession account, bool showGhost, bool showBeacon)
        {
            await previous;
            if (session != account)
                return false;
            try
            {
                string json = JsonUtility.ToJson(new SettingsPayload { showGhost = showGhost, showBeacon = showBeacon });
                using HttpResponseMessage res = await SendAuthorizedAsync(account, HttpMethod.Put, "/api/game/account-docs/user_settings/", json);
                return session == account && res.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Reads the public leaderboard for display.</summary>
        public async Task<LeaderboardEntry[]> FetchLeaderboardAsync()
        {
            try
            {
                using HttpResponseMessage res = await http.GetAsync($"{baseUrl}/api/game/leaderboard/");
                if (!res.IsSuccessStatusCode)
                    return null;
                string json = await res.Content.ReadAsStringAsync();
                return JsonUtility.FromJson<LeaderboardResponse>($"{{\"entries\":{json}}}")?.entries;
            }
            catch
            {
                return null;
            }
        }

        [Serializable]
        private sealed class LeaderboardResponse
        {
            public LeaderboardEntry[] entries;
        }

        /// <summary>Reads the dedicated slot and its current revision, creating it if absent.</summary>
        private async Task<SlotSummary> EnsureSlotAsync(TokenSession account)
        {
            using HttpResponseMessage listRes = await SendAuthorizedAsync(account, HttpMethod.Get, "/api/game/slots/", null);
            if (!listRes.IsSuccessStatusCode)
                return null;
            string listJson = await listRes.Content.ReadAsStringAsync();
            SlotListResponse parsed = JsonUtility.FromJson<SlotListResponse>($"{{\"slots\":{listJson}}}");
            if (parsed?.slots == null)
                return null;
            SlotSummary existing = null;
            foreach (SlotSummary slot in parsed.slots)
            {
                // Match the server's oldest-slot rule for any pre-existing duplicates.
                if (slot?.character == RacingSlot && slot.id > 0 && slot.revision >= 0
                    && (existing == null || slot.id < existing.id))
                    existing = slot;
            }
            if (existing != null)
                return existing;
            using HttpResponseMessage createRes = await SendAuthorizedAsync(account, HttpMethod.Post, "/api/game/slots/", $"{{\"character\":\"{RacingSlot}\"}}");
            if (!createRes.IsSuccessStatusCode)
                return null;
            var created = JsonUtility.FromJson<SlotSummary>(await createRes.Content.ReadAsStringAsync());
            return created?.character == RacingSlot && created.id > 0 && created.revision >= 0 ? created : null;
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
