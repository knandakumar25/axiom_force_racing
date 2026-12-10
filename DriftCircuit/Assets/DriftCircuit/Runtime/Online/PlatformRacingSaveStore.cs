using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Records, preferences and leaderboards in the platform's cloud. There is one file per circuit
    /// layout. The cloud copy is read and merged before it is written, so a slower run from another
    /// computer does not replace a faster one; two computers writing at the same moment can still
    /// lose one write. Records only go up: nothing is copied back to this computer. Signing in is
    /// the platform's job, so the browser sign-in methods do nothing.
    /// </summary>
    internal sealed class PlatformRacingSaveStore : IRacingSaveStore
    {
        private const string SettingsFile = "settings.json";
        private readonly IPlatformServices platform;
        private readonly IPlatformCloud cloud;
        /// <summary>The last queued write; writes run one at a time so none works from stale data.</summary>
        private Task<bool> pending = Task.FromResult(false);

        internal PlatformRacingSaveStore(IPlatformServices platform, IPlatformCloud cloud)
        {
            this.platform = platform;
            this.cloud = cloud;
        }

        public bool IsSignedIn => platform.Player != null;
        public bool SignInPending => false;
        public string Username => platform.Player?.Name ?? "Offline";
        public string StatusText => IsSignedIn ? "Signed in: " + Username : "Offline (local records)";

        public Task<bool> TryRestoreSessionAsync() => Task.FromResult(IsSignedIn);
        public Task<string> StartBrowserSignInAsync() => Task.FromResult<string>(null);
        public Task<bool> PollBrowserSignInAsync() => Task.FromResult(false);
        public Task CancelBrowserSignInAsync() => Task.CompletedTask;
        public void SignOut() { }

        /// <summary>
        /// Merges a record into the cloud copy and reports its total to the layout's leaderboard.
        /// True when the cloud holds the record, whether or not the leaderboard accepted the time.
        /// </summary>
        public Task<bool> SyncRecordAsync(CourseDefinition circuit, TrialRecord record)
        {
            PlatformPlayer player = platform.Player;
            if (player == null || circuit == null || !TrialRecordStore.IsValid(circuit, record)
                || record.BestTotal < LeaderboardFloors.For(LeaderboardFloors.Key(circuit)))
                return Task.FromResult(false);
            return Queue(() => StoreRecordAsync(player, circuit, record));
        }

        /// <summary>Stores both preferences.</summary>
        public Task<bool> SyncSettingsAsync(bool showGhost, bool showBeacon)
        {
            PlatformPlayer player = platform.Player;
            if (player == null)
                return Task.FromResult(false);
            string json = JsonUtility.ToJson(new SettingsPayload { showGhost = showGhost, showBeacon = showBeacon });
            return Queue(async () => platform.Player == player && await cloud.WriteFileAsync(SettingsFile, json));
        }

        /// <summary>The layout's fastest totals without the impossible ones, or null when unreadable.</summary>
        public async Task<LeaderboardEntry[]> FetchLeaderboardAsync(CourseDefinition circuit)
        {
            if (!IsSignedIn)
                return null;
            string key = LeaderboardFloors.Key(circuit);
            PlatformScore[] scores = await cloud.QueryBoardAsync(key);
            if (scores == null)
                return null;
            var entries = new List<LeaderboardEntry>();
            foreach (PlatformScore score in scores)
            {
                double seconds = score.Value / 1000.0;
                if (seconds >= LeaderboardFloors.For(key))
                    entries.Add(new LeaderboardEntry
                    {
                        rank = entries.Count + 1,
                        username = string.IsNullOrEmpty(score.Name) ? "Racer" : score.Name,
                        time = seconds
                    });
            }
            return entries.ToArray();
        }

        /// <summary>Reads, merges, writes when something improved, then reports the best total.</summary>
        private async Task<bool> StoreRecordAsync(PlatformPlayer player, CourseDefinition circuit, TrialRecord record)
        {
            // A write queued for one player must never land in the next player's cloud.
            if (platform.Player != player)
                return false;
            string key = LeaderboardFloors.Key(circuit);
            PlatformFile file = await cloud.ReadFileAsync(key + ".json");
            if (!file.Ok || platform.Player != player)
                return false;
            TrialRecord stored = Parse(file.Text);
            // A newer game wrote it; this one cannot merge what it does not understand.
            if (stored != null && stored.Version > record.Version)
                return false;
            if (!TrialRecordStore.IsValid(circuit, stored))
                stored = null;
            TrialRecord best = stored == null ? record : TrialRecordStore.Merge(stored, record);
            bool improved = stored == null || best.BestTotal < stored.BestTotal || best.BestLap < stored.BestLap;
            if (improved && !await cloud.WriteFileAsync(key + ".json", JsonUtility.ToJson(best)))
                return false;
            if (platform.Player == player)
                await cloud.SubmitScoreAsync(key, (int)Math.Round(best.BestTotal * 1000.0));
            return true;
        }

        /// <summary>The record in the text, or null when there is none or it is not JSON.</summary>
        private static TrialRecord Parse(string text)
        {
            try { return string.IsNullOrEmpty(text) ? null : JsonUtility.FromJson<TrialRecord>(text); }
            catch (ArgumentException) { return null; }
        }

        /// <summary>Runs the work after everything queued before it; a failure becomes false.</summary>
        private Task<bool> Queue(Func<Task<bool>> work)
        {
            Task<bool> previous = pending;
            return pending = Run();

            async Task<bool> Run()
            {
                await previous;
                try { return await work(); }
                catch (Exception error)
                {
                    Debug.LogWarning("Cloud save failed: " + error.Message);
                    return false;
                }
            }
        }
    }
}
