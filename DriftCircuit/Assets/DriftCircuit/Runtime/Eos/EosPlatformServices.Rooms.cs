using System;
using System.Linq;
using System.Threading.Tasks;
using Epic.OnlineServices;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.P2P;
using PlayEveryWare.EpicOnlineServices;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Online rooms as EOS lobbies, and kart poses over EOS peer-to-peer. Traffic always goes
    /// through Epic's relays, so players never learn each other's IP address.
    /// </summary>
    internal sealed partial class EosPlatformServices : IPlatformRooms
    {
        /// <summary>Groups this game's lobbies.</summary>
        private const string Bucket = "race";
        /// <summary>Names this game's peer-to-peer connections.</summary>
        private const string SocketName = "DriftRace";
        private const string CodeKey = "CODE";
        private const string CircuitKey = "CIRCUIT";
        private const string RevisionKey = "REVISION";
        private const string StartedKey = "STARTED";

        /// <summary>The lobby this player is in, or null.</summary>
        private string lobbyId;
        /// <summary>Who joined it; kept because sign-out clears the current user first.</summary>
        private ProductUserId lobbyUser;
        private PlatformRoom room;
        /// <summary>The last search result's handle, which must be released.</summary>
        private LobbyDetails foundLobby;
        private ProductUserId[] others = Array.Empty<ProductUserId>();
        private ulong updateNotice, memberNotice, connectionNotice;
        private readonly byte[] packet = new byte[P2PInterface.MAX_PACKET_SIZE];

        public PlatformRoom Room => room;

        /// <summary>The SDK's lobby interface.</summary>
        private static LobbyInterface Lobbies() => EOSManager.Instance.GetEOSPlatformInterface().GetLobbyInterface();

        /// <summary>The SDK's peer-to-peer interface.</summary>
        private static P2PInterface Peers() => EOSManager.Instance.GetEOSPlatformInterface().GetP2PInterface();

        private static SocketId Socket() => new() { SocketName = SocketName };

        /// <summary>Creates a public lobby, then gives it the code and track that others search for.</summary>
        public async Task<bool> CreateRoomAsync(string code, string circuit, int revision, int capacity)
        {
            ProductUserId user = UserId;
            if (user == null)
                return false;
            var created = new TaskCompletionSource<(Result, string)>();
            var options = new CreateLobbyOptions
            {
                LocalUserId = user,
                MaxLobbyMembers = (uint)capacity,
                PermissionLevel = LobbyPermissionLevel.Publicadvertised,
                BucketId = Bucket
            };
            Lobbies().CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo info) =>
                created.TrySetResult((info.ResultCode, info.LobbyId?.ToString())));
            (Result result, string id) = await Within(created.Task, TimeoutMilliseconds, (Result.TimedOut, null));
            if (result != Result.Success)
            {
                Debug.LogWarning($"Room could not be created: {result}");
                return false;
            }
            Enter(id, user);
            if (await SetAttributesAsync((CodeKey, code), (CircuitKey, circuit), (RevisionKey, (long?)revision),
                    (StartedKey, (bool?)false)))
            {
                Refresh();
                if (room != null)
                    return true;
            }
            await LeaveRoomAsync();
            return false;
        }

        /// <summary>Searches the public lobbies for the code.</summary>
        public async Task<PlatformRoomSearch> FindRoomAsync(string code)
        {
            ProductUserId user = UserId;
            var failed = new PlatformRoomSearch(false, null);
            if (user == null)
                return failed;
            foundLobby?.Release();
            foundLobby = null;
            var create = new CreateLobbySearchOptions { MaxResults = 1 };
            if (Lobbies().CreateLobbySearch(ref create, out LobbySearch search) != Result.Success)
                return failed;
            try
            {
                var parameter = new LobbySearchSetParameterOptions
                {
                    Parameter = new AttributeData { Key = CodeKey, Value = code },
                    ComparisonOp = ComparisonOp.Equal
                };
                search.SetParameter(ref parameter);
                var done = new TaskCompletionSource<Result>();
                var find = new LobbySearchFindOptions { LocalUserId = user };
                search.Find(ref find, null, (ref LobbySearchFindCallbackInfo info) => done.TrySetResult(info.ResultCode));
                Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
                var none = new PlatformRoomSearch(true, null);
                if (result == Result.NotFound)
                    return none;
                if (result != Result.Success)
                {
                    Debug.LogWarning($"Rooms could not be searched: {result}");
                    return failed;
                }
                var count = new LobbySearchGetSearchResultCountOptions();
                if (search.GetSearchResultCount(ref count) == 0)
                    return none;
                var copy = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = 0 };
                if (search.CopySearchResultByIndex(ref copy, out LobbyDetails details) != Result.Success)
                    return failed;
                var infoOptions = new LobbyDetailsCopyInfoOptions();
                if (details.CopyInfo(ref infoOptions, out LobbyDetailsInfo? found) != Result.Success || !found.HasValue)
                {
                    details.Release();
                    return failed;
                }
                // Released after the join, or by the next search.
                foundLobby = details;
                return new PlatformRoomSearch(true, new PlatformRoomListing(
                    ReadAttribute(details, CircuitKey)?.AsUtf8?.ToString(),
                    (int)(ReadAttribute(details, RevisionKey)?.AsInt64 ?? 0),
                    (int)found.Value.AvailableSlots, details));
            }
            finally
            {
                search.Release();
            }
        }

        public async Task<PlatformJoin> JoinRoomAsync(PlatformRoomListing listing)
        {
            ProductUserId user = UserId;
            if (user == null || listing.Handle is not LobbyDetails details || details != foundLobby)
                return PlatformJoin.Failed;
            var joined = new TaskCompletionSource<(Result, string)>();
            var options = new JoinLobbyOptions { LobbyDetailsHandle = details, LocalUserId = user };
            Lobbies().JoinLobby(ref options, null, (ref JoinLobbyCallbackInfo info) =>
                joined.TrySetResult((info.ResultCode, info.LobbyId?.ToString())));
            (Result result, string id) = await Within(joined.Task, TimeoutMilliseconds, (Result.TimedOut, null));
            details.Release();
            foundLobby = null;
            if (result == Result.Success)
            {
                Enter(id, user);
                Refresh();
                if (room != null)
                    return PlatformJoin.Joined;
                await LeaveRoomAsync();
                return PlatformJoin.Failed;
            }
            Debug.LogWarning($"Room could not be joined: {result}");
            return result switch
            {
                Result.NotFound => PlatformJoin.NotFound,
                Result.LobbyTooManyPlayers => PlatformJoin.Full,
                _ => PlatformJoin.Failed
            };
        }

        public async Task StartRoomAsync()
        {
            if (room != null && room.HostId == room.LocalId && await SetAttributesAsync((StartedKey, (bool?)true)))
                Refresh();
        }

        /// <summary>Stops listening, closes the connections and leaves the lobby.</summary>
        public async Task LeaveRoomAsync()
        {
            string id = lobbyId;
            ProductUserId user = lobbyUser;
            if (id == null)
                return;
            Forget();
            var done = new TaskCompletionSource<Result>();
            var options = new LeaveLobbyOptions { LocalUserId = user, LobbyId = id };
            Lobbies().LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo info) => done.TrySetResult(info.ResultCode));
            Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
            if (result != Result.Success && result != Result.NotFound)
                Debug.LogWarning($"Room could not be left cleanly: {result}");
        }

        /// <summary>Sends to every other member; the first packet opens the connection.</summary>
        public void SendToRoom(byte[] data)
        {
            foreach (ProductUserId other in others)
            {
                var options = new SendPacketOptions
                {
                    LocalUserId = lobbyUser,
                    RemoteUserId = other,
                    SocketId = Socket(),
                    Channel = RaceChannel,
                    Data = new ArraySegment<byte>(data),
                    AllowDelayedDelivery = true,
                    Reliability = PacketReliability.UnreliableUnordered
                };
                Peers().SendPacket(ref options);
            }
        }

        public bool TryReceive(out string sender, out byte[] data)
        {
            sender = null;
            data = null;
            if (lobbyId == null)
                return false;
            PollAntiCheatPackets();
            var options = new ReceivePacketOptions
            {
                LocalUserId = lobbyUser,
                MaxDataSizeBytes = P2PInterface.MAX_PACKET_SIZE,
                RequestedChannel = RaceChannel
            };
            ProductUserId peer = null;
            SocketId socket = default;
            if (Peers().ReceivePacket(ref options, ref peer, ref socket, out _, new ArraySegment<byte>(packet),
                    out uint written) != Result.Success)
                return false;
            sender = peer.ToString();
            data = new ArraySegment<byte>(packet, 0, (int)written).ToArray();
            return true;
        }

        /// <summary>Starts listening for the lobby's changes and its members' connections.</summary>
        private void Enter(string id, ProductUserId user)
        {
            lobbyId = id;
            lobbyUser = user;
            var relays = new SetRelayControlOptions { RelayControl = RelayControl.ForceRelays };
            Peers().SetRelayControl(ref relays);

            var update = new AddNotifyLobbyUpdateReceivedOptions();
            updateNotice = Lobbies().AddNotifyLobbyUpdateReceived(ref update, null,
                (ref LobbyUpdateReceivedCallbackInfo info) =>
                {
                    if (info.LobbyId == lobbyId)
                        Refresh();
                });
            var member = new AddNotifyLobbyMemberStatusReceivedOptions();
            memberNotice = Lobbies().AddNotifyLobbyMemberStatusReceived(ref member, null,
                (ref LobbyMemberStatusReceivedCallbackInfo info) =>
                {
                    if (info.LobbyId != lobbyId)
                        return;
                    bool gone = info.CurrentStatus == LobbyMemberStatus.Closed ||
                        (info.TargetUserId == lobbyUser && info.CurrentStatus is LobbyMemberStatus.Left
                            or LobbyMemberStatus.Disconnected or LobbyMemberStatus.Kicked);
                    if (gone)
                        Forget();
                    else
                        Refresh();
                });
            var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = user, SocketId = Socket() };
            connectionNotice = Peers().AddNotifyPeerConnectionRequest(ref request, null,
                (ref OnIncomingConnectionRequestInfo info) =>
                {
                    // Only people in this room may connect. They may be newer than the last news.
                    ProductUserId remote = info.RemoteUserId;
                    Refresh();
                    if (!others.Contains(remote))
                        return;
                    var accept = new AcceptConnectionOptions
                    {
                        LocalUserId = lobbyUser,
                        RemoteUserId = remote,
                        SocketId = Socket()
                    };
                    Peers().AcceptConnection(ref accept);
                });
            StartAntiCheatSession(user);
        }

        /// <summary>Drops everything about the lobby on this side.</summary>
        private void Forget()
        {
            if (lobbyId == null)
                return;
            StopAntiCheatSession();
            Lobbies().RemoveNotifyLobbyUpdateReceived(updateNotice);
            Lobbies().RemoveNotifyLobbyMemberStatusReceived(memberNotice);
            Peers().RemoveNotifyPeerConnectionRequest(connectionNotice);
            var socket = new CloseConnectionsOptions { LocalUserId = lobbyUser, SocketId = Socket() };
            Peers().CloseConnections(ref socket);
            lobbyId = null;
            room = null;
            others = Array.Empty<ProductUserId>();
        }

        /// <summary>Reads the lobby's members and attributes from the SDK's local copy.</summary>
        private void Refresh()
        {
            if (lobbyId == null)
                return;
            var options = new CopyLobbyDetailsHandleOptions { LocalUserId = lobbyUser, LobbyId = lobbyId };
            if (Lobbies().CopyLobbyDetailsHandle(ref options, out LobbyDetails details) != Result.Success)
                return;
            var count = new LobbyDetailsGetMemberCountOptions();
            var members = new ProductUserId[details.GetMemberCount(ref count)];
            for (uint i = 0; i < members.Length; i++)
            {
                var member = new LobbyDetailsGetMemberByIndexOptions { MemberIndex = i };
                members[i] = details.GetMemberByIndex(ref member);
            }
            var owner = new LobbyDetailsGetLobbyOwnerOptions();
            string code = ReadAttribute(details, CodeKey)?.AsUtf8?.ToString();
            // Until the creator's attributes arrive there is no room to show.
            if (code != null)
            {
                room = new PlatformRoom(code, ReadAttribute(details, CircuitKey)?.AsUtf8?.ToString(),
                    (int)(ReadAttribute(details, RevisionKey)?.AsInt64 ?? 0), lobbyUser.ToString(),
                    details.GetLobbyOwner(ref owner)?.ToString(),
                    Array.ConvertAll(members, member => member.ToString()),
                    ReadAttribute(details, StartedKey)?.AsBool ?? false);
                others = members.Where(member => member != lobbyUser).ToArray();
                SyncAntiCheatPeers();
            }
            details.Release();
        }

        /// <summary>One lobby attribute's value, or null when there is none.</summary>
        private static AttributeDataValue? ReadAttribute(LobbyDetails details, string key)
        {
            var options = new LobbyDetailsCopyAttributeByKeyOptions { AttrKey = key };
            return details.CopyAttributeByKey(ref options, out Epic.OnlineServices.Lobby.Attribute? found) == Result.Success
                ? found?.Data?.Value : null;
        }

        /// <summary>Sets public lobby attributes; only the owner may.</summary>
        private async Task<bool> SetAttributesAsync(params (string key, AttributeDataValue value)[] attributes)
        {
            var begin = new UpdateLobbyModificationOptions { LocalUserId = lobbyUser, LobbyId = lobbyId };
            if (Lobbies().UpdateLobbyModification(ref begin, out LobbyModification change) != Result.Success)
                return false;
            try
            {
                foreach ((string key, AttributeDataValue value) in attributes)
                {
                    var add = new LobbyModificationAddAttributeOptions
                    {
                        Attribute = new AttributeData { Key = key, Value = value },
                        Visibility = LobbyAttributeVisibility.Public
                    };
                    if (change.AddAttribute(ref add) != Result.Success)
                        return false;
                }
                var done = new TaskCompletionSource<Result>();
                var update = new UpdateLobbyOptions { LobbyModificationHandle = change };
                Lobbies().UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo info) => done.TrySetResult(info.ResultCode));
                Result result = await Within(done.Task, TimeoutMilliseconds, Result.TimedOut);
                if (result != Result.Success)
                    Debug.LogWarning($"Room could not be updated: {result}");
                return result == Result.Success;
            }
            finally
            {
                change.Release();
            }
        }
    }
}
