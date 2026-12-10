using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>Another player's latest reported kart.</summary>
    internal struct RemotePeerState
    {
        public int PeerId;
        public string DriverId;
        public Vector3 Position;
        public float RotationY;
        public float Speed;
        public int Lap;
        public int Gate;
    }

    /// <summary>
    /// One online race room, as the game sees it. <see cref="PlatformRaceRoom"/> uses the online
    /// platform; <see cref="NetRaceClient"/> uses the race relay when there is no platform.
    /// Requests return at once; <see cref="DrainUpdates"/> applies what has happened since.
    /// </summary>
    internal interface IRaceRoom : IDisposable
    {
        /// <summary>True while requests about the room can be made.</summary>
        bool IsConnected { get; }
        /// <summary>The 4-character code, or null outside a room.</summary>
        string RoomCode { get; }
        /// <summary>The room's circuit id.</summary>
        string RoomCircuit { get; }
        /// <summary>The room's track layout revision.</summary>
        int RoomRevision { get; }
        /// <summary>What to tell the player.</summary>
        string StatusText { get; }
        /// <summary>Players in the room, including this one.</summary>
        int PeerCount { get; }
        /// <summary>True once the host has started the race.</summary>
        bool RaceStarted { get; }
        /// <summary>True when this player is the host of a room.</summary>
        bool CanStartRace { get; }
        /// <summary>The other players' karts, keyed by a number that stays fixed while they are here.</summary>
        IReadOnlyDictionary<int, RemotePeerState> Remotes { get; }

        /// <summary>Opens a room on the circuit.</summary>
        Task<bool> HostRoomAsync(CourseDefinition circuit, string driverId, string name);
        /// <summary>Joins the room with this code.</summary>
        Task<bool> JoinRoomAsync(string code, string driverId, string name);
        /// <summary>Starts the race for everyone; only the host's request counts.</summary>
        Task StartRaceAsync();
        /// <summary>Reports this player's kart.</summary>
        Task SendStateAsync(Vector3 position, float rotationY, float speed, int lap, int gate, string driverId);
        /// <summary>Leaves the room.</summary>
        Task LeaveRoomAsync();
        /// <summary>Applies pending changes. True when the race has just started.</summary>
        bool DrainUpdates();
    }
}
