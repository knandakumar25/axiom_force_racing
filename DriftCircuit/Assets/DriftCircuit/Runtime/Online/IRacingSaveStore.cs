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
        /// <summary>Fastest three-lap total in seconds.</summary>
        public double time;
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
        /// <summary>The fastest times on one circuit layout, or null when they cannot be read.</summary>
        Task<LeaderboardEntry[]> FetchLeaderboardAsync(CourseDefinition circuit);
    }
}
