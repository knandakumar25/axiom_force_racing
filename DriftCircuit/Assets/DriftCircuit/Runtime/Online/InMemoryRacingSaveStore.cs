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
}
