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
        private readonly List<(string Circuit, string Username, double Time)> board = new();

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

        public bool PlatformAccountLinked { get; private set; }

        /// <summary>Accepts any non-empty token; the name shows whether the account was linked.</summary>
        public Task<bool> SignInWithEpicAsync(string idToken)
        {
            if (string.IsNullOrEmpty(idToken)) return Task.FromResult(false);
            SignInForTests(PlatformAccountLinked ? "BrowserRacer" : "EpicRacer");
            return Task.FromResult(true);
        }

        /// <summary>Links the signed-in test account.</summary>
        public Task<bool> LinkEpicAsync(string idToken)
        {
            if (!IsSignedIn || string.IsNullOrEmpty(idToken)) return Task.FromResult(false);
            PlatformAccountLinked = true;
            return Task.FromResult(true);
        }

        /// <summary>Signs out, as deleting the account would.</summary>
        public Task<bool> DeleteEpicAccountAsync(string idToken)
        {
            if (!IsSignedIn || PlatformAccountLinked || string.IsNullOrEmpty(idToken)) return Task.FromResult(false);
            SignOut();
            return Task.FromResult(true);
        }

        public void SignOut()
        {
            SignInPending = false;
            IsSignedIn = false;
            Username = "Offline";
        }

        /// <summary>Adds a time to a circuit's board; seed the fastest first.</summary>
        internal void SeedLeaderboard(CourseDefinition circuit, string username, double seconds) =>
            board.Add((circuit.Id, username, seconds));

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

        public Task<LeaderboardEntry[]> FetchLeaderboardAsync(CourseDefinition circuit)
        {
            var entries = new List<LeaderboardEntry>();
            foreach (var row in board)
            {
                if (row.Circuit == circuit.Id)
                    entries.Add(new LeaderboardEntry { rank = entries.Count + 1, username = row.Username, time = row.Time });
            }
            return Task.FromResult(entries.ToArray());
        }
    }
}
