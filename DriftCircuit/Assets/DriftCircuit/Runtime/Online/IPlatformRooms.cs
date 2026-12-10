using System.Threading.Tasks;

namespace DriftCircuit
{
    /// <summary>The platform room this player is in, as last heard.</summary>
    internal sealed class PlatformRoom
    {
        internal PlatformRoom(string code, string circuit, int revision, string localId, string hostId,
            string[] members, bool started)
        {
            Code = code;
            Circuit = circuit;
            Revision = revision;
            LocalId = localId;
            HostId = hostId;
            Members = members;
            Started = started;
        }

        internal string Code { get; }
        internal string Circuit { get; }
        internal int Revision { get; }
        /// <summary>This player's id.</summary>
        internal string LocalId { get; }
        internal string HostId { get; }
        /// <summary>Everyone's id, including this player's.</summary>
        internal string[] Members { get; }
        internal bool Started { get; }
    }

    /// <summary>A room found by its code, not yet joined.</summary>
    internal sealed class PlatformRoomListing
    {
        internal PlatformRoomListing(string circuit, int revision, int freeSlots, object handle)
        {
            Circuit = circuit;
            Revision = revision;
            FreeSlots = freeSlots;
            Handle = handle;
        }

        internal string Circuit { get; }
        internal int Revision { get; }
        internal int FreeSlots { get; }
        /// <summary>What the platform needs to join it.</summary>
        internal object Handle { get; }
    }

    /// <summary>The outcome of looking for a room.</summary>
    internal readonly struct PlatformRoomSearch
    {
        internal PlatformRoomSearch(bool ok, PlatformRoomListing listing)
        {
            Ok = ok;
            Listing = listing;
        }

        /// <summary>True when the platform answered.</summary>
        internal bool Ok { get; }
        /// <summary>The room, or null when there is none with that code.</summary>
        internal PlatformRoomListing Listing { get; }
    }

    /// <summary>What came of joining a room.</summary>
    internal enum PlatformJoin { Joined, NotFound, Full, Failed }

    /// <summary>
    /// The platform's rooms and the direct messages between the players in one. The platform
    /// delivers messages only between members of the same room; they can be lost or arrive out
    /// of order.
    /// </summary>
    internal interface IPlatformRooms
    {
        /// <summary>The room this player is in, or null; kept up to date by the platform.</summary>
        PlatformRoom Room { get; }

        /// <summary>Creates a room others can find by its code.</summary>
        Task<bool> CreateRoomAsync(string code, string circuit, int revision, int capacity);

        /// <summary>Looks for the room with this code.</summary>
        Task<PlatformRoomSearch> FindRoomAsync(string code);

        /// <summary>Joins a room that was just found.</summary>
        Task<PlatformJoin> JoinRoomAsync(PlatformRoomListing listing);

        /// <summary>Marks the room as racing; ignored unless this player is the host.</summary>
        Task StartRoomAsync();

        /// <summary>Leaves the room, if in one.</summary>
        Task LeaveRoomAsync();

        /// <summary>Sends one small message to everyone else in the room.</summary>
        void SendToRoom(byte[] data);

        /// <summary>The next message received, or false when there is none.</summary>
        bool TryReceive(out string sender, out byte[] data);
    }
}
