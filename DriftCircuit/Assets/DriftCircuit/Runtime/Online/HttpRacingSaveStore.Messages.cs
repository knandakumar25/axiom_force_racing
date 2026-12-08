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
    // The JSON shapes sent to and received from the racing API.
    internal sealed partial class HttpRacingSaveStore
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

        [Serializable]
        private sealed class LeaderboardResponse
        {
            public LeaderboardEntry[] entries;
        }
    }
}
