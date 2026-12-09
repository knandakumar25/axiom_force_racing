using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace DriftCircuit
{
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

    /// <summary>Connects to the Django (ASGI) WebSocket race relay (`/ws/race`) for online multiplayer rooms.</summary>
    internal sealed class NetRaceClient : IDisposable
    {
        [Serializable]
        private sealed class WireMessage
        {
            public string type;
            public string code;
            public string circuit;
            public int revision;
            public string driverId;
            public string error;
            public int peerId;
            public float x, y, z, ry, speed;
            public int lap, gate;
            public WirePeer peer;
            public WirePeer[] peers;
        }

        [Serializable]
        private sealed class WirePeer
        {
            public int id;
            public string name;
            public string driverId;
        }

        private readonly Uri relayUri;
        private readonly ConcurrentQueue<WireMessage> incoming = new();
        private readonly Dictionary<int, RemotePeerState> remotes = new();
        private readonly List<int> roomPeers = new();
        // A WebSocket allows one send at a time; without this a message sent during another is lost.
        private readonly SemaphoreSlim sendGate = new(1, 1);
        private ClientWebSocket socket;
        private CancellationTokenSource cts;

        /// <summary>The one-send-at-a-time lock; held by tests to imitate a slow connection.</summary>
        internal SemaphoreSlim SendGate => sendGate;

        public bool IsConnected => socket?.State == WebSocketState.Open;
        public string RoomCode { get; private set; }
        public string RoomCircuit { get; private set; }
        public int RoomRevision { get; private set; }
        public int LocalPeerId { get; private set; }
        public string StatusText { get; private set; } = "Online: Disconnected";
        public int PeerCount { get; private set; }
        public bool RaceStarted { get; private set; }
        public bool IsHost => roomPeers.Count > 0 && roomPeers[0] == LocalPeerId;
        public bool CanStartRace => IsConnected && IsHost && !string.IsNullOrEmpty(RoomCode);
        public IReadOnlyDictionary<int, RemotePeerState> Remotes => remotes;

        public NetRaceClient(string wsUrl = null)
        {
            string url = wsUrl ?? Environment.GetEnvironmentVariable("DRIFT_CIRCUIT_WS_URL")
                ?? "ws://localhost:8001/ws/race";
            relayUri = new Uri(url);
        }

        /// <summary>Hosts the selected circuit at the revision this build actually loads.</summary>
        public async Task<bool> HostRoomAsync(CourseDefinition circuit, string driverId, string name)
        {
            if (!await EnsureConnectedAsync())
                return false;
            await SendJsonAsync($"{{\"type\":\"create\",\"circuit\":\"{Escape(circuit.Id)}\",\"revision\":{circuit.Revision},\"driverId\":\"{Escape(driverId)}\",\"name\":\"{Escape(name)}\"}}");
            return true;
        }

        /// <summary>Supplies every installed layout so the relay can check compatibility by room code.</summary>
        public async Task<bool> JoinRoomAsync(string code, string driverId, string name)
        {
            if (string.IsNullOrWhiteSpace(code) || !await EnsureConnectedAsync())
                return false;
            string[] entries = Array.ConvertAll(CourseDefinition.AllCircuits, circuit =>
                $"\"{Escape(circuit.Id)}\":{circuit.Revision}");
            string layouts = string.Join(",", entries);
            await SendJsonAsync($"{{\"type\":\"join\",\"code\":\"{Escape(code.Trim().ToUpperInvariant())}\",\"layouts\":{{{layouts}}},\"driverId\":\"{Escape(driverId)}\",\"name\":\"{Escape(name)}\"}}");
            return true;
        }

        public Task StartRaceAsync() =>
            IsConnected ? SendJsonAsync("{\"type\":\"start\"}") : Task.CompletedTask;

        /// <summary>
        /// Reports this kart's pose. The report is dropped while another message is still being sent:
        /// a newer one follows shortly, and queued positions would only arrive late.
        /// </summary>
        public Task SendStateAsync(Vector3 pos, float rotY, float speed, int lap, int gate, string driverId)
        {
            if (!IsConnected || string.IsNullOrEmpty(RoomCode) || sendGate.CurrentCount == 0)
                return Task.CompletedTask;
            string msg = FormattableString.Invariant(
                $"{{\"type\":\"state\",\"x\":{pos.x:F2},\"y\":{pos.y:F2},\"z\":{pos.z:F2},\"ry\":{rotY:F1},\"speed\":{speed:F2},\"lap\":{lap},\"gate\":{gate},\"driverId\":\"{Escape(driverId)}\"}}");
            return SendJsonAsync(msg);
        }

        /// <summary>Leaves the current room but keeps the connection for hosting or joining again.</summary>
        public Task LeaveRoomAsync()
        {
            if (string.IsNullOrEmpty(RoomCode))
                return Task.CompletedTask;
            ClearRoom();
            StatusText = IsConnected ? "Online: Connected" : "Online: Disconnected";
            return SendJsonAsync("{\"type\":\"leave\"}");
        }

        /// <summary>Queues one relay message for the next <see cref="DrainUpdates"/>.</summary>
        internal void Receive(string json)
        {
            WireMessage msg = JsonUtility.FromJson<WireMessage>(json);
            if (msg != null && !string.IsNullOrEmpty(msg.type))
                incoming.Enqueue(msg);
        }

        public bool DrainUpdates()
        {
            bool started = false;
            while (incoming.TryDequeue(out WireMessage msg))
            {
                // Messages still in flight from a room that was left must not bring it back.
                if (string.IsNullOrEmpty(RoomCode) && msg.type is "peer_joined" or "peer_left" or "state")
                    continue;
                switch (msg.type)
                {
                    case "created":
                    case "joined":
                        if (!AcceptLayout(msg))
                        {
                            // An older relay may have accepted this request before reporting its implicit layout.
                            DisconnectSync();
                            while (incoming.TryDequeue(out _)) { }
                            return false;
                        }
                        RoomCode = msg.code;
                        RoomCircuit = msg.circuit;
                        RoomRevision = LayoutRevision(msg);
                        LocalPeerId = msg.peerId;
                        roomPeers.Clear();
                        remotes.Clear();
                        if (msg.peers != null)
                            foreach (WirePeer peer in msg.peers)
                                roomPeers.Add(peer.id);
                        PeerCount = roomPeers.Count;
                        RaceStarted = false;
                        started = false;
                        StatusText = $"Room {RoomCode} ({PeerCount} racer{(PeerCount == 1 ? "" : "s")})";
                        break;
                    case "peer_joined":
                        if (msg.peer != null && !roomPeers.Contains(msg.peer.id))
                            roomPeers.Add(msg.peer.id);
                        PeerCount = roomPeers.Count;
                        StatusText = $"Room {RoomCode} ({PeerCount} racers)";
                        break;
                    case "peer_left":
                        roomPeers.Remove(msg.peerId);
                        PeerCount = roomPeers.Count;
                        remotes.Remove(msg.peerId);
                        StatusText = $"Room {RoomCode} ({PeerCount} racer{(PeerCount == 1 ? "" : "s")})";
                        break;
                    case "started":
                        if (msg.code != RoomCode || !AcceptLayout(msg) || msg.circuit != RoomCircuit ||
                            LayoutRevision(msg) != RoomRevision)
                            break;
                        RoomCircuit = msg.circuit;
                        RaceStarted = true;
                        started = true;
                        StatusText = $"Room {RoomCode} Racing";
                        break;
                    case "state":
                        if (msg.peerId != LocalPeerId)
                        {
                            remotes[msg.peerId] = new RemotePeerState
                            {
                                PeerId = msg.peerId,
                                DriverId = msg.driverId,
                                Position = new Vector3(msg.x, msg.y, msg.z),
                                RotationY = msg.ry,
                                Speed = msg.speed,
                                Lap = msg.lap,
                                Gate = msg.gate
                            };
                        }
                        break;
                    case "disconnected":
                        // Queued by the receive loop when the relay or the network goes away.
                        ClearRoom();
                        StatusText = "Online: Disconnected";
                        break;
                    case "error":
                        StatusText = $"Online error: {msg.error}";
                        break;
                }
            }
            return started;
        }

        /// <summary>Interprets missing revisions as the frozen pre-negotiation layouts.</summary>
        private static int LayoutRevision(WireMessage message) => message.revision != 0 ? message.revision :
            message.circuit is "cyber-grave-circuit" or "apex-bastion-descent" ? 2 : 1;

        /// <summary>Rejects a room accepted by an older relay when its layout cannot be verified.</summary>
        private bool AcceptLayout(WireMessage message)
        {
            CourseDefinition definition = Array.Find(CourseDefinition.AllCircuits, circuit => circuit.Id == message.circuit);
            if (definition != null && definition.Revision == LayoutRevision(message)) return true;
            StatusText = "Online: Circuit layout mismatch. Update the game and race relay.";
            return false;
        }

        private async Task<bool> EnsureConnectedAsync()
        {
            if (IsConnected)
                return true;
            try
            {
                DisconnectSync();
                cts = new CancellationTokenSource();
                socket = new ClientWebSocket();
                await socket.ConnectAsync(relayUri, cts.Token);
                StatusText = "Online: Connected";
                _ = ReceiveLoopAsync(socket, cts.Token);
                return true;
            }
            catch (Exception ex)
            {
                StatusText = $"Online unavailable ({ex.GetType().Name})";
                return false;
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken token)
        {
            byte[] buffer = new byte[4096];
            var sb = new StringBuilder();
            try
            {
                while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
                {
                    WebSocketReceiveResult result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                    if (result.EndOfMessage)
                    {
                        string json = sb.ToString();
                        sb.Clear();
                        // A malformed frame (JsonUtility throws) drops only that one message. Letting it reach the
                        // outer catch would report "disconnected" while the socket stays open and nothing reads it.
                        try { Receive(json); }
                        catch { /* skip the bad message and keep reading */ }
                    }
                }
            }
            catch
            {
                // A transport failure (dropped socket, aborted close) ends the loop: the "disconnected" message
                // below tells the game, so the exception text is not needed. Bad frames are handled above.
            }
            // A cancelled token means this client closed the connection itself and has already forgotten the room.
            if (!token.IsCancellationRequested)
                incoming.Enqueue(new WireMessage { type = "disconnected" });
        }

        private async Task SendJsonAsync(string json)
        {
            if (!IsConnected) return;
            await sendGate.WaitAsync();
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true,
                    cts?.Token ?? CancellationToken.None);
            }
            catch
            {
                // A failed send is not reported here. On a dead socket the receive loop also fails and raises
                // "disconnected". After a local disconnect (token cancelled, socket disposed) the room is already
                // cleared, so there is nothing left to tell the game. A half-open connection has no send timeout.
            }
            finally
            {
                sendGate.Release();
            }
        }

        private static string Escape(string s) =>
            string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private void DisconnectSync()
        {
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
            socket?.Dispose();
            socket = null;
            ClearRoom();
        }

        /// <summary>Forgets everything about the current room.</summary>
        private void ClearRoom()
        {
            RoomCode = null;
            RoomCircuit = null;
            RoomRevision = 0;
            LocalPeerId = 0;
            PeerCount = 0;
            RaceStarted = false;
            roomPeers.Clear();
            remotes.Clear();
        }

        public void Dispose() => DisconnectSync();
    }
}
