using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The room rules over a platform lobby, with a stand-in lobby service shared by several players.
/// Nothing here contacts Epic.
/// </summary>
public sealed class PlatformRaceRoomTests
{
    private FakeLobbyService service;

    /// <summary>Each test gets an empty lobby service.</summary>
    [SetUp]
    public void CreateService() => service = new FakeLobbyService();

    private static CourseDefinition Circuit => CourseDefinition.RedesignedTokyo;

    /// <summary>A hosted room has a 4-character code, and its creator may start it.</summary>
    [Test]
    public void HostingMakesARoomWithACodeAndTheHostCanStart()
    {
        PlatformRaceRoom host = Hosted(out _);

        Assert.That(host.RoomCode, Does.Match("^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{4}$"));
        Assert.That(host.RoomCircuit, Is.EqualTo(Circuit.Id));
        Assert.That(host.RoomRevision, Is.EqualTo(Circuit.Revision));
        Assert.That(host.IsConnected, Is.True);
        Assert.That(host.CanStartRace, Is.True);
        Assert.That(host.StatusText, Is.EqualTo($"Room {host.RoomCode} (1 racer)"));
        Assert.That(service.Capacity, Is.EqualTo(10));
    }

    /// <summary>Joining by code in any letter case; only the host starts, and everyone learns of it.</summary>
    [Test]
    public void AGuestJoinsByCodeAndLearnsWhenTheHostStarts()
    {
        PlatformRaceRoom host = Hosted(out _);
        PlatformRaceRoom guest = Joined(" " + host.RoomCode.ToLowerInvariant() + " ", out _);
        host.DrainUpdates();

        Assert.That(guest.RoomCode, Is.EqualTo(host.RoomCode));
        Assert.That(host.PeerCount, Is.EqualTo(2));
        Assert.That(guest.PeerCount, Is.EqualTo(2));
        Assert.That(guest.CanStartRace, Is.False);

        guest.StartRaceAsync();
        Assert.That(host.DrainUpdates(), Is.False);

        host.StartRaceAsync();
        Assert.That(guest.DrainUpdates(), Is.True);
        Assert.That(guest.RaceStarted, Is.True);
        Assert.That(guest.StatusText, Is.EqualTo($"Room {host.RoomCode} Racing"));
        Assert.That(guest.DrainUpdates(), Is.False, "A start is reported once.");
    }

    /// <summary>A kart's pose reaches the other players, and goes with them when they leave.</summary>
    [Test]
    public void PosesReachTheOthersAndGoWhenThePlayerLeaves()
    {
        PlatformRaceRoom host = Hosted(out _);
        PlatformRaceRoom guest = Joined(host.RoomCode, out _);

        guest.SendStateAsync(new Vector3(4, 5, 6), 90f, 12.5f, 1, 3, "surya-prime");
        host.DrainUpdates();

        Assert.That(host.Remotes.Count, Is.EqualTo(1));
        RemotePeerState state = host.Remotes.Values.Single();
        Assert.That(state.Position, Is.EqualTo(new Vector3(4, 5, 6)));
        Assert.That(state.RotationY, Is.EqualTo(90f));
        Assert.That(state.Speed, Is.EqualTo(12.5f));
        Assert.That(state.Lap, Is.EqualTo(1));
        Assert.That(state.Gate, Is.EqualTo(3));
        Assert.That(state.DriverId, Is.EqualTo("surya-prime"));

        guest.LeaveRoomAsync();
        host.DrainUpdates();
        Assert.That(host.Remotes, Is.Empty);
        Assert.That(host.PeerCount, Is.EqualTo(1));
    }

    /// <summary>Other players' packets are not trusted: damaged or impossible ones are ignored.</summary>
    [Test]
    public void DamagedOrImpossiblePosesAreIgnored()
    {
        PlatformRaceRoom host = Hosted(out FakeRooms hostRooms);
        Joined(host.RoomCode, out FakeRooms guestRooms);

        hostRooms.Deliver(guestRooms.Id, new byte[] { 1, 2, 3 });
        hostRooms.Deliver(guestRooms.Id, new byte[2000]);
        hostRooms.Deliver(guestRooms.Id, PlatformRaceRoom.Encode(new Vector3(float.NaN, 0, 0), 0, 0, 0, 0, "a"));
        hostRooms.Deliver(guestRooms.Id, PlatformRaceRoom.Encode(Vector3.zero, float.PositiveInfinity, 0, 0, 0, "a"));
        hostRooms.Deliver("stranger", PlatformRaceRoom.Encode(Vector3.zero, 0, 0, 0, 0, "a"));
        host.DrainUpdates();

        Assert.That(host.Remotes, Is.Empty);
    }

    /// <summary>The host role passes to the next player when the host leaves.</summary>
    [Test]
    public void TheHostRolePassesOn()
    {
        PlatformRaceRoom host = Hosted(out _);
        PlatformRaceRoom guest = Joined(host.RoomCode, out _);

        host.LeaveRoomAsync();
        guest.DrainUpdates();

        Assert.That(host.RoomCode, Is.Null);
        Assert.That(host.StatusText, Is.EqualTo("Online: Connected"));
        Assert.That(guest.CanStartRace, Is.True);
    }

    /// <summary>A wrong code, a different track layout and a full room are refused with their reason.</summary>
    [Test]
    public void JoiningCanBeRefused()
    {
        PlatformRaceRoom player = Player(out _);
        player.JoinRoomAsync("ZZZZ", "cyber-shogun", "Test");
        Assert.That(player.StatusText, Is.EqualTo("Online error: Room not found"));

        PlatformRaceRoom host = Hosted(out _);
        service.Rooms.Single().Revision++;
        player.JoinRoomAsync(host.RoomCode, "cyber-shogun", "Test");
        Assert.That(player.StatusText, Is.EqualTo(
            "Online error: Circuit layout mismatch. Update both games to the same layout before joining."));
        service.Rooms.Single().Revision--;

        for (int i = 1; i < 10; i++)
            Joined(host.RoomCode, out _);
        player.JoinRoomAsync(host.RoomCode, "cyber-shogun", "Test");
        Assert.That(player.StatusText, Is.EqualTo("Online error: Room is full"));
        Assert.That(player.RoomCode, Is.Null);
    }

    /// <summary>A refused join keeps the player in their room; a new room replaces it.</summary>
    [Test]
    public void OnlyAnAcceptedRequestReplacesTheCurrentRoom()
    {
        PlatformRaceRoom host = Hosted(out _);
        string first = host.RoomCode;

        host.JoinRoomAsync("ZZZZ", "cyber-shogun", "Test");
        host.DrainUpdates();
        Assert.That(host.RoomCode, Is.EqualTo(first));
        Assert.That(host.StatusText, Is.EqualTo("Online error: Room not found"));

        host.JoinRoomAsync(first, "cyber-shogun", "Test");
        host.DrainUpdates();
        Assert.That(host.RoomCode, Is.EqualTo(first));

        host.HostRoomAsync(Circuit, "cyber-shogun", "Test");
        host.DrainUpdates();
        Assert.That(host.RoomCode, Is.Not.Null.And.Not.EqualTo(first));
        Assert.That(service.Rooms.Count, Is.EqualTo(1));
    }

    /// <summary>Signed out, nothing is asked of the platform.</summary>
    [Test]
    public void ASignedOutPlayerIsAskedToSignIn()
    {
        PlatformRaceRoom player = Player(out FakeRooms rooms, signedIn: false);

        player.HostRoomAsync(Circuit, "cyber-shogun", "Test");
        player.JoinRoomAsync("ABCD", "cyber-shogun", "Test");

        Assert.That(player.StatusText, Is.EqualTo("Online: Sign in first (Account button)"));
        Assert.That(rooms.Calls, Is.Zero);
    }

    /// <summary>When the platform drops the room, it and its karts are forgotten.</summary>
    [Test]
    public void ALostRoomIsForgotten()
    {
        PlatformRaceRoom host = Hosted(out _);
        PlatformRaceRoom guest = Joined(host.RoomCode, out FakeRooms guestRooms);
        host.SendStateAsync(Vector3.one, 0, 0, 0, 0, "cyber-shogun");
        guest.DrainUpdates();

        guestRooms.Drop();
        guest.DrainUpdates();

        Assert.That(guest.RoomCode, Is.Null);
        Assert.That(guest.Remotes, Is.Empty);
        Assert.That(guest.IsConnected, Is.False);
        Assert.That(guest.StatusText, Is.EqualTo("Online: Disconnected"));
    }

    /// <summary>Leaving while the room is still being made leaves it as soon as it exists.</summary>
    [Test]
    public void LeavingBeforeTheRoomExistsLeavesIt()
    {
        PlatformRaceRoom host = Player(out FakeRooms rooms);
        var gate = new TaskCompletionSource<bool>();
        rooms.CreateGate = gate;
        Task<bool> hosting = host.HostRoomAsync(Circuit, "cyber-shogun", "Test");

        host.LeaveRoomAsync();
        gate.SetResult(true);
        host.DrainUpdates();

        Assert.That(hosting.IsCompleted, Is.True);
        Assert.That(hosting.Result, Is.False);
        Assert.That(host.RoomCode, Is.Null);
        Assert.That(service.Rooms, Is.Empty);
    }

    /// <summary>A player on the shared service.</summary>
    private PlatformRaceRoom Player(out FakeRooms rooms, bool signedIn = true)
    {
        rooms = new FakeRooms(service);
        return new PlatformRaceRoom(rooms, () => signedIn);
    }

    /// <summary>A player who has hosted a room.</summary>
    private PlatformRaceRoom Hosted(out FakeRooms rooms)
    {
        PlatformRaceRoom host = Player(out rooms);
        host.HostRoomAsync(Circuit, "cyber-shogun", "Host");
        host.DrainUpdates();
        return host;
    }

    /// <summary>A player who has joined the room with this code.</summary>
    private PlatformRaceRoom Joined(string code, out FakeRooms rooms)
    {
        PlatformRaceRoom guest = Player(out rooms);
        guest.JoinRoomAsync(code, "surya-prime", "Guest");
        guest.DrainUpdates();
        return guest;
    }

    /// <summary>The lobbies every stand-in player sees.</summary>
    private sealed class FakeLobbyService
    {
        internal sealed class Lobby
        {
            internal string Code, Circuit;
            internal int Revision, Capacity;
            internal bool Started;
            internal readonly List<FakeRooms> Members = new();
        }

        internal readonly List<Lobby> Rooms = new();
        internal int Capacity, NextId;
    }

    /// <summary>One player's view of the stand-in lobbies; every call answers at once.</summary>
    private sealed class FakeRooms : IPlatformRooms
    {
        private readonly FakeLobbyService service;
        private readonly Queue<(string, byte[])> inbox = new();
        private FakeLobbyService.Lobby lobby;

        internal FakeRooms(FakeLobbyService service)
        {
            this.service = service;
            Id = "player-" + service.NextId++;
        }

        internal string Id { get; }
        internal int Calls { get; private set; }
        /// <summary>When set, creating a room waits for this.</summary>
        internal TaskCompletionSource<bool> CreateGate;

        public PlatformRoom Room => lobby == null ? null : new PlatformRoom(lobby.Code, lobby.Circuit, lobby.Revision,
            Id, lobby.Members[0].Id, lobby.Members.Select(member => member.Id).ToArray(), lobby.Started);

        public async Task<bool> CreateRoomAsync(string code, string circuit, int revision, int capacity)
        {
            Calls++;
            if (CreateGate != null)
                await CreateGate.Task;
            lobby = new FakeLobbyService.Lobby { Code = code, Circuit = circuit, Revision = revision, Capacity = capacity };
            lobby.Members.Add(this);
            service.Rooms.Add(lobby);
            service.Capacity = capacity;
            return true;
        }

        public Task<PlatformRoomSearch> FindRoomAsync(string code)
        {
            Calls++;
            FakeLobbyService.Lobby found = service.Rooms.Find(room => room.Code == code);
            return Task.FromResult(new PlatformRoomSearch(true, found == null ? null
                : new PlatformRoomListing(found.Circuit, found.Revision, found.Capacity - found.Members.Count, found)));
        }

        public Task<PlatformJoin> JoinRoomAsync(PlatformRoomListing listing)
        {
            Calls++;
            lobby = (FakeLobbyService.Lobby)listing.Handle;
            lobby.Members.Add(this);
            return Task.FromResult(PlatformJoin.Joined);
        }

        public Task StartRoomAsync()
        {
            Calls++;
            if (lobby != null && lobby.Members[0] == this)
                lobby.Started = true;
            return Task.CompletedTask;
        }

        public Task LeaveRoomAsync()
        {
            Calls++;
            Drop();
            return Task.CompletedTask;
        }

        /// <summary>Takes this player out of the room, as a lost connection would.</summary>
        internal void Drop()
        {
            if (lobby == null)
                return;
            lobby.Members.Remove(this);
            if (lobby.Members.Count == 0)
                service.Rooms.Remove(lobby);
            lobby = null;
        }

        public void SendToRoom(byte[] data)
        {
            if (lobby != null)
                foreach (FakeRooms member in lobby.Members.Where(member => member != this))
                    member.Deliver(Id, data);
        }

        /// <summary>Puts a packet in this player's inbox.</summary>
        internal void Deliver(string sender, byte[] data) => inbox.Enqueue((sender, data));

        public bool TryReceive(out string sender, out byte[] data)
        {
            bool any = inbox.TryDequeue(out (string, byte[]) packet);
            (sender, data) = packet;
            return any;
        }
    }
}
