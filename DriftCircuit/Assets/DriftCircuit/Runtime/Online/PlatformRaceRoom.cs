using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Online race rooms over the platform's lobbies: a 4-character code, up to ten players, the
    /// host starting the race, and kart poses sent straight to the other players. The rules and
    /// messages shown to the player match the race relay's.
    /// </summary>
    internal sealed class PlatformRaceRoom : IRaceRoom
    {
        /// <summary>Code letters, without the ones easily mistaken for each other.</summary>
        private const string CodeCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int Capacity = 10;
        /// <summary>First byte of a pose message; change it when the layout changes.</summary>
        private const byte PoseVersion = 1;
        /// <summary>Longer messages are not ours.</summary>
        private const int MaxPoseBytes = 128;
        private const string SignInFirst = "Online: Sign in first (Account button)";
        private const string LayoutMismatch =
            "Online error: Circuit layout mismatch. Update both games to the same layout before joining.";

        private readonly IPlatformRooms rooms;
        private readonly Func<bool> signedIn;
        private readonly Dictionary<int, RemotePeerState> remotes = new();
        /// <summary>The number each member id was given; ids are never reused within a room.</summary>
        private readonly Dictionary<string, int> peerIds = new();
        private bool inRoom, busy, isHost;
        /// <summary>The room's last description, so an error stays on screen until the room changes.</summary>
        private string roomStatus;
        /// <summary>Raised by leaving, so a request still in flight knows it was abandoned.</summary>
        private int generation;

        /// <summary>Creates the room client.</summary>
        /// <param name="signedIn">Whether the platform knows who the player is.</param>
        internal PlatformRaceRoom(IPlatformRooms rooms, Func<bool> signedIn)
        {
            this.rooms = rooms;
            this.signedIn = signedIn;
        }

        public bool IsConnected => inRoom;
        public string RoomCode { get; private set; }
        public string RoomCircuit { get; private set; }
        public int RoomRevision { get; private set; }
        public string StatusText { get; private set; } = "Online: Disconnected";
        public int PeerCount { get; private set; }
        public bool RaceStarted { get; private set; }
        public bool CanStartRace => inRoom && isHost && !string.IsNullOrEmpty(RoomCode);
        public IReadOnlyDictionary<int, RemotePeerState> Remotes => remotes;

        /// <summary>Opens a room on the circuit under a code no other room uses.</summary>
        public Task<bool> HostRoomAsync(CourseDefinition circuit, string driverId, string name) =>
            EnterAsync("Online: Creating a room...", async () =>
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    string code = NewCode();
                    PlatformRoomSearch search = await rooms.FindRoomAsync(code);
                    if (!search.Ok)
                        break;
                    if (search.Listing == null)
                    {
                        await MoveOutAsync();
                        return await rooms.CreateRoomAsync(code, circuit.Id, circuit.Revision, Capacity)
                            ? null : "Online error: Could not create a room";
                    }
                }
                return "Online error: Could not create a room";
            });

        /// <summary>Joins by code when this build has the same circuit and layout.</summary>
        public Task<bool> JoinRoomAsync(string code, string driverId, string name)
        {
            code = code?.Trim().ToUpperInvariant();
            // Joining the room already joined would close it when this player is alone in it.
            if (string.IsNullOrEmpty(code) || (inRoom && code == RoomCode))
                return Task.FromResult(false);
            return EnterAsync("Online: Joining...", async () =>
            {
                PlatformRoomSearch search = await rooms.FindRoomAsync(code);
                if (!search.Ok)
                    return "Online error: Could not look for the room";
                PlatformRoomListing listing = search.Listing;
                if (listing == null)
                    return "Online error: Room not found";
                if (!Array.Exists(CourseDefinition.AllCircuits,
                        c => c.Id == listing.Circuit && c.Revision == listing.Revision))
                    return LayoutMismatch;
                if (listing.FreeSlots <= 0)
                    return "Online error: Room is full";
                await MoveOutAsync();
                return await rooms.JoinRoomAsync(listing) switch
                {
                    PlatformJoin.Joined => null,
                    PlatformJoin.NotFound => "Online error: Room not found",
                    PlatformJoin.Full => "Online error: Room is full",
                    _ => "Online error: Could not join the room"
                };
            });
        }

        public Task StartRaceAsync() => CanStartRace ? rooms.StartRoomAsync() : Task.CompletedTask;

        /// <summary>Sends this kart's pose to the others; a lost one is replaced by the next.</summary>
        public Task SendStateAsync(Vector3 position, float rotationY, float speed, int lap, int gate, string driverId)
        {
            if (inRoom && PeerCount > 1)
                rooms.SendToRoom(Encode(position, rotationY, speed, lap, gate, driverId));
            return Task.CompletedTask;
        }

        public Task LeaveRoomAsync()
        {
            generation++;
            if (!inRoom)
                return Task.CompletedTask;
            Clear();
            StatusText = signedIn() ? "Online: Connected" : "Online: Disconnected";
            return rooms.LeaveRoomAsync();
        }

        /// <summary>Reads the room's latest members and the poses received since the last call.</summary>
        public bool DrainUpdates()
        {
            PlatformRoom room = inRoom ? rooms.Room : null;
            if (room == null)
            {
                // The platform closed the room, or the player signed out or was cut off.
                if (inRoom)
                {
                    Clear();
                    StatusText = "Online: Disconnected";
                }
                // Messages from a room that was left must not bring its karts back.
                while (rooms.TryReceive(out _, out _)) { }
                return false;
            }

            RoomCode = room.Code;
            RoomCircuit = room.Circuit;
            RoomRevision = room.Revision;
            PeerCount = room.Members.Length;
            isHost = room.HostId == room.LocalId;
            bool started = room.Started && !RaceStarted;
            RaceStarted = room.Started;
            string described = RaceStarted ? $"Room {RoomCode} Racing"
                : $"Room {RoomCode} ({PeerCount} racer{(PeerCount == 1 ? "" : "s")})";
            if (described != roomStatus)
                StatusText = roomStatus = described;

            foreach (KeyValuePair<string, int> peer in peerIds)
                if (!room.Members.Contains(peer.Key))
                    remotes.Remove(peer.Value);
            while (rooms.TryReceive(out string sender, out byte[] data))
            {
                if (sender == room.LocalId || !room.Members.Contains(sender) ||
                    !TryDecode(data, out RemotePeerState state))
                    continue;
                if (!peerIds.TryGetValue(sender, out int id))
                    peerIds[sender] = id = peerIds.Count + 1;
                state.PeerId = id;
                remotes[id] = state;
            }
            return started;
        }

        public void Dispose() => _ = LeaveRoomAsync();

        /// <summary>Writes one pose message.</summary>
        internal static byte[] Encode(Vector3 position, float rotationY, float speed, int lap, int gate, string driverId)
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(PoseVersion);
                writer.Write(position.x);
                writer.Write(position.y);
                writer.Write(position.z);
                writer.Write(rotationY);
                writer.Write(speed);
                writer.Write(lap);
                writer.Write(gate);
                writer.Write(driverId ?? "");
            }
            return stream.ToArray();
        }

        /// <summary>
        /// Reads a pose another player sent. Their game is not trusted: anything unexpected,
        /// including numbers that would break the kart's transform, is refused.
        /// </summary>
        private static bool TryDecode(byte[] data, out RemotePeerState state)
        {
            state = default;
            if (data == null || data.Length > MaxPoseBytes)
                return false;
            try
            {
                using var reader = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
                if (reader.ReadByte() != PoseVersion)
                    return false;
                state.Position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                state.RotationY = reader.ReadSingle();
                state.Speed = reader.ReadSingle();
                state.Lap = reader.ReadInt32();
                state.Gate = reader.ReadInt32();
                state.DriverId = reader.ReadString();
            }
            catch (Exception error) when (error is IOException or FormatException or ArgumentException)
            {
                return false;
            }
            return float.IsFinite(state.Position.x) && float.IsFinite(state.Position.y) &&
                float.IsFinite(state.Position.z) && float.IsFinite(state.RotationY) && float.IsFinite(state.Speed);
        }

        /// <summary>
        /// Runs a host or join request. <paramref name="enter"/> returns null once the player is in
        /// the new room, else what to tell them; a refused request leaves any present room as it is.
        /// </summary>
        private async Task<bool> EnterAsync(string waiting, Func<Task<string>> enter)
        {
            if (!signedIn())
            {
                StatusText = SignInFirst;
                return false;
            }
            // One request at a time: two would leave the player in an unknown room.
            if (busy)
                return false;
            busy = true;
            try
            {
                int mine = generation;
                StatusText = waiting;
                string problem = await enter();
                if (mine != generation)
                {
                    if (problem == null)
                        await rooms.LeaveRoomAsync();
                    StatusText = "Online: Connected";
                    return false;
                }
                if (problem != null)
                {
                    StatusText = problem;
                    return false;
                }
                inRoom = true;
                return true;
            }
            catch (Exception error)
            {
                // A platform failure must leave the menu usable.
                Debug.LogWarning("Online room request failed: " + error.Message);
                StatusText = "Online unavailable";
                return false;
            }
            finally
            {
                busy = false;
            }
        }

        /// <summary>Leaves the present room to enter another, without abandoning that request.</summary>
        private Task MoveOutAsync()
        {
            if (!inRoom)
                return Task.CompletedTask;
            Clear();
            return rooms.LeaveRoomAsync();
        }

        /// <summary>Forgets everything about the room.</summary>
        private void Clear()
        {
            inRoom = isHost = RaceStarted = false;
            RoomCode = RoomCircuit = roomStatus = null;
            RoomRevision = PeerCount = 0;
            remotes.Clear();
            peerIds.Clear();
        }

        /// <summary>Four random code characters.</summary>
        private static string NewCode()
        {
            var bytes = new byte[4];
            using (var random = RandomNumberGenerator.Create())
                random.GetBytes(bytes);
            // The alphabet has 32 characters, so every one is equally likely.
            return new string(Array.ConvertAll(bytes, b => CodeCharacters[b % CodeCharacters.Length]));
        }
    }
}
