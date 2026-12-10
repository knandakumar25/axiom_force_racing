using System;

namespace DriftCircuit
{
    // The JSON shapes sent to and received from the racing API. Field names are the wire names.

    /// <summary>Persisted credentials and the last known account name.</summary>
    [Serializable]
    internal sealed class TokenSession
    {
        public string access;
        public string refresh;
        public string username;
        [NonSerialized] public bool persistenceFailed;
        /// <summary>A platform session: signed in again at each launch, so never written to disk.</summary>
        [NonSerialized] public bool memoryOnly;
    }

    /// <summary>Request body of the Epic routes.</summary>
    [Serializable]
    internal sealed class EpicRequest
    {
        public string id_token;
        public string confirmation;
    }

    /// <summary>Reply of the Epic sign-in and link routes.</summary>
    [Serializable]
    internal sealed class EpicSessionResponse
    {
        public string access;
        public string refresh;
        public ProfileResponse user;
        public bool linked;
    }

    /// <summary>Wraps the server's slot array for JsonUtility.</summary>
    [Serializable]
    internal sealed class SlotListResponse
    {
        public SlotSummary[] slots;
    }

    /// <summary>Identifies a slot and its optimistic concurrency revision.</summary>
    [Serializable]
    internal sealed class SlotSummary
    {
        public long id;
        public long revision;
        public string character;
    }

    /// <summary>Reads the slot snapshot shared by commit successes and revision conflicts.</summary>
    [Serializable]
    internal sealed class CommitResponse
    {
        public SlotSummary slot;
        public string error;
    }

    /// <summary>The account name returned by profile and browser approval.</summary>
    [Serializable]
    internal sealed class ProfileResponse
    {
        public string username;
    }

    /// <summary>Browser approval URL and its pending challenge.</summary>
    [Serializable]
    internal sealed class BrowserStartResponse
    {
        public string session_id;
        public string secret;
        public string auth_url;
    }

    /// <summary>Credentials returned once the browser approves the challenge.</summary>
    [Serializable]
    internal sealed class BrowserPollResponse
    {
        public string status;
        public string access;
        public string refresh;
        public ProfileResponse user;
    }

    /// <summary>Account-wide Ghost and Route Beacon preferences.</summary>
    [Serializable]
    internal sealed class SettingsPayload
    {
        public bool showGhost;
        public bool showBeacon;
    }

    /// <summary>Wraps the leaderboard array for JsonUtility.</summary>
    [Serializable]
    internal sealed class LeaderboardResponse
    {
        public LeaderboardEntry[] entries;
    }
}
