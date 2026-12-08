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
    // Uploading records and preferences, and reading the leaderboard.
    internal sealed partial class HttpRacingSaveStore
    {
        /// <summary>Commits a circuit record and retries once if another writer advanced the slot.</summary>
        public async Task<bool> SyncRecordAsync(CourseDefinition circuit, TrialRecord record)
        {
            if (!IsSignedIn || circuit == null || record == null)
                return false;
            TokenSession account = auth.Current;
            try
            {
                SlotSummary slot = await EnsureSlotAsync(account);
                if (slot == null)
                    return false;
                string key = TrialKey(circuit);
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
                    using HttpResponseMessage response = await auth.SendAuthorizedAsync(account, HttpMethod.Post, path, body);
                    if (auth.Current != account || (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict))
                        return false;
                    var result = JsonUtility.FromJson<CommitResponse>(await response.Content.ReadAsStringAsync());
                    if (auth.Current != account || result?.slot?.id != slot.id || result.slot.revision <= slot.revision)
                        return false;
                    if (response.IsSuccessStatusCode)
                    {
                        auth.ShowStatus("Synced");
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
            pendingSettings = WriteSettingsAsync(pendingSettings, auth.Current, showGhost, showBeacon);
            return pendingSettings;
        }

        /// <summary>Waits for the previous write so a refresh retry cannot overwrite newer preferences.</summary>
        private async Task<bool> WriteSettingsAsync(Task<bool> previous, TokenSession account, bool showGhost, bool showBeacon)
        {
            await previous;
            if (auth.Current != account)
                return false;
            try
            {
                string json = JsonUtility.ToJson(new SettingsPayload { showGhost = showGhost, showBeacon = showBeacon });
                using HttpResponseMessage res = await auth.SendAuthorizedAsync(account, HttpMethod.Put, "/api/game/account-docs/user_settings/", json);
                return auth.Current == account && res.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>The account document key of a circuit layout, which also names its leaderboard.</summary>
        internal static string TrialKey(CourseDefinition circuit) =>
            FormattableString.Invariant($"trial_{circuit.Id.Replace('-', '_')}_r{circuit.Revision}");

        /// <summary>Reads the public leaderboard of one circuit layout for display.</summary>
        public async Task<LeaderboardEntry[]> FetchLeaderboardAsync(CourseDefinition circuit)
        {
            try
            {
                using HttpResponseMessage res = await http.GetAsync($"{baseUrl}/api/game/leaderboard/?trial={TrialKey(circuit)}");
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

        /// <summary>Reads the dedicated slot and its current revision, creating it if absent.</summary>
        private async Task<SlotSummary> EnsureSlotAsync(TokenSession account)
        {
            using HttpResponseMessage listRes = await auth.SendAuthorizedAsync(account, HttpMethod.Get, "/api/game/slots/", null);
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
            using HttpResponseMessage createRes = await auth.SendAuthorizedAsync(account, HttpMethod.Post, "/api/game/slots/", $"{{\"character\":\"{RacingSlot}\"}}");
            if (!createRes.IsSuccessStatusCode)
                return null;
            var created = JsonUtility.FromJson<SlotSummary>(await createRes.Content.ReadAsStringAsync());
            return created?.character == RacingSlot && created.id > 0 && created.revision >= 0 ? created : null;
        }
    }
}
