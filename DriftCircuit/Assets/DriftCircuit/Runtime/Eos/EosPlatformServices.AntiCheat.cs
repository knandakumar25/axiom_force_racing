using System;
using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.AntiCheatClient;
using Epic.OnlineServices.AntiCheatCommon;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.P2P;
using PlayEveryWare.EpicOnlineServices;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// Easy Anti-Cheat (PeerToPeer mode) session and peer message bridge over a dedicated EOS P2P
    /// socket. In the Editor or unsigned builds without the EAC bootstrapper, <c>BeginSession</c>
    /// returns a non-success code and online rooms fall back cleanly without blocking development.
    /// </summary>
    internal sealed partial class EosPlatformServices
    {
        private const byte RaceChannel = 0;
        private const byte AntiCheatChannel = 1;

        private readonly AntiCheatPeerRegistry antiCheatPeers = new();
        private readonly Dictionary<string, ProductUserId> peerUsers = new(StringComparer.Ordinal);
        private readonly List<(string PeerId, IntPtr Handle)> addedPeersBuffer = new();
        private readonly List<(string PeerId, IntPtr Handle)> removedPeersBuffer = new();
        private readonly byte[] antiCheatPacket = new byte[P2PInterface.MAX_PACKET_SIZE];

        private bool antiCheatActive;
        private ulong antiCheatMessageNotice;
        private ulong antiCheatActionNotice;
        private ulong antiCheatIntegrityNotice;

        private static AntiCheatClientInterface AntiCheat() =>
            EOSManager.Instance.GetEOSPlatformInterface().GetAntiCheatClientInterface();

        private static AntiCheatCommonClientPlatform CurrentAntiCheatPlatform()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return AntiCheatCommonClientPlatform.Windows;
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            return AntiCheatCommonClientPlatform.Mac;
#elif UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            return AntiCheatCommonClientPlatform.Linux;
#elif UNITY_IOS
            return AntiCheatCommonClientPlatform.iOS;
#elif UNITY_ANDROID
            return AntiCheatCommonClientPlatform.Android;
#else
            return AntiCheatCommonClientPlatform.Unknown;
#endif
        }

        private void StartAntiCheatSession(ProductUserId localUser)
        {
            if (antiCheatActive || localUser == null)
                return;

            AntiCheatClientInterface client = AntiCheat();
            if (client == null)
                return;

            var msgOptions = new AddNotifyMessageToPeerOptions();
            antiCheatMessageNotice = client.AddNotifyMessageToPeer(ref msgOptions, null, OnAntiCheatMessageToPeer);

            var actionOptions = new AddNotifyPeerActionRequiredOptions();
            antiCheatActionNotice = client.AddNotifyPeerActionRequired(ref actionOptions, null, OnAntiCheatPeerActionRequired);

            var integrityOptions = new AddNotifyClientIntegrityViolatedOptions();
            antiCheatIntegrityNotice = client.AddNotifyClientIntegrityViolated(ref integrityOptions, null,
                (ref OnClientIntegrityViolatedCallbackInfo info) =>
                {
                    Debug.LogWarning($"Easy Anti-Cheat integrity violation ({info.ViolationType}): {info.ViolationMessage}");
                    _ = LeaveRoomAsync();
                });

            var begin = new BeginSessionOptions
            {
                LocalUserId = localUser,
                Mode = AntiCheatClientMode.PeerToPeer
            };
            Result result = client.BeginSession(ref begin);
            if (result != Result.Success)
            {
                Debug.LogWarning($"Easy Anti-Cheat PeerToPeer session inactive ({result}). " +
                    "Signed builds launched via the EAC bootstrapper are required for full enforcement.");
                RemoveAntiCheatNotifications(client);
                return;
            }

            antiCheatActive = true;
            SyncAntiCheatPeers();
        }

        private void StopAntiCheatSession()
        {
            AntiCheatClientInterface client = AntiCheat();
            if (antiCheatActive && client != null)
            {
                foreach ((string _, IntPtr handle) in antiCheatPeers.Snapshot())
                {
                    var unregister = new UnregisterPeerOptions { PeerHandle = handle };
                    client.UnregisterPeer(ref unregister);
                }
                var end = new EndSessionOptions();
                client.EndSession(ref end);
            }

            antiCheatActive = false;
            antiCheatPeers.Clear();
            peerUsers.Clear();
            if (client != null)
                RemoveAntiCheatNotifications(client);
        }

        private void RemoveAntiCheatNotifications(AntiCheatClientInterface client)
        {
            if (antiCheatMessageNotice != 0)
            {
                client.RemoveNotifyMessageToPeer(antiCheatMessageNotice);
                antiCheatMessageNotice = 0;
            }
            if (antiCheatActionNotice != 0)
            {
                client.RemoveNotifyPeerActionRequired(antiCheatActionNotice);
                antiCheatActionNotice = 0;
            }
            if (antiCheatIntegrityNotice != 0)
            {
                client.RemoveNotifyClientIntegrityViolated(antiCheatIntegrityNotice);
                antiCheatIntegrityNotice = 0;
            }
        }

        private void SyncAntiCheatPeers()
        {
            if (!antiCheatActive)
                return;

            AntiCheatClientInterface client = AntiCheat();
            if (client == null)
                return;

            peerUsers.Clear();
            var ids = new List<string>(others.Length);
            foreach (ProductUserId peer in others)
            {
                if (peer == null)
                    continue;
                string id = peer.ToString();
                peerUsers[id] = peer;
                ids.Add(id);
            }

            addedPeersBuffer.Clear();
            removedPeersBuffer.Clear();
            antiCheatPeers.SyncPeers(ids, addedPeersBuffer, removedPeersBuffer);

            foreach ((string _, IntPtr handle) in removedPeersBuffer)
            {
                var unregister = new UnregisterPeerOptions { PeerHandle = handle };
                client.UnregisterPeer(ref unregister);
            }

            foreach ((string peerId, IntPtr handle) in addedPeersBuffer)
            {
                if (!peerUsers.TryGetValue(peerId, out ProductUserId peerUser))
                    continue;
                var register = new RegisterPeerOptions
                {
                    PeerHandle = handle,
                    ClientType = AntiCheatCommonClientType.ProtectedClient,
                    ClientPlatform = CurrentAntiCheatPlatform(),
                    AuthenticationTimeout = AntiCheatClientInterface.REGISTERPEER_MIN_AUTHENTICATIONTIMEOUT,
                    PeerProductUserId = peerUser
                };
                Result result = client.RegisterPeer(ref register);
                if (result != Result.Success)
                    Debug.LogWarning($"Easy Anti-Cheat could not register peer {peerId}: {result}");
            }
        }

        private void PollAntiCheatPackets()
        {
            if (!antiCheatActive || lobbyId == null || lobbyUser == null)
                return;

            AntiCheatClientInterface client = AntiCheat();
            if (client == null)
                return;

            while (true)
            {
                var options = new ReceivePacketOptions
                {
                    LocalUserId = lobbyUser,
                    MaxDataSizeBytes = P2PInterface.MAX_PACKET_SIZE,
                    RequestedChannel = AntiCheatChannel
                };
                ProductUserId sender = null;
                SocketId socket = default;
                if (Peers().ReceivePacket(ref options, ref sender, ref socket, out _,
                        new ArraySegment<byte>(antiCheatPacket), out uint written) != Result.Success)
                    break;

                if (sender == null || !antiCheatPeers.TryGetHandle(sender.ToString(), out IntPtr handle))
                    continue;

                var receive = new ReceiveMessageFromPeerOptions
                {
                    PeerHandle = handle,
                    Data = new ArraySegment<byte>(antiCheatPacket, 0, (int)written)
                };
                client.ReceiveMessageFromPeer(ref receive);
            }
        }

        private void OnAntiCheatMessageToPeer(ref OnMessageToClientCallbackInfo info)
        {
            if (!antiCheatActive || lobbyUser == null || info.MessageData.Array == null)
                return;

            if (!antiCheatPeers.TryGetPeerId(info.ClientHandle, out string peerId)
                || !peerUsers.TryGetValue(peerId, out ProductUserId target))
                return;

            var options = new SendPacketOptions
            {
                LocalUserId = lobbyUser,
                RemoteUserId = target,
                SocketId = Socket(),
                Channel = AntiCheatChannel,
                Data = info.MessageData,
                AllowDelayedDelivery = true,
                Reliability = PacketReliability.ReliableOrdered
            };
            Peers().SendPacket(ref options);
        }

        private void OnAntiCheatPeerActionRequired(ref OnClientActionRequiredCallbackInfo info)
        {
            if (info.ClientHandle == AntiCheatClientInterface.PEER_SELF)
            {
                Debug.LogWarning($"Easy Anti-Cheat local action ({info.ActionReasonCode}): {info.ActionReasonDetailsString}");
                _ = LeaveRoomAsync();
                return;
            }

            if (info.ClientAction != AntiCheatCommonClientAction.RemovePlayer)
                return;

            if (!antiCheatPeers.TryGetPeerId(info.ClientHandle, out string peerId))
                return;

            Debug.LogWarning($"Easy Anti-Cheat requested removal for peer {peerId} " +
                $"({info.ActionReasonCode}): {info.ActionReasonDetailsString}");

            if (peerUsers.TryGetValue(peerId, out ProductUserId target))
            {
                var closeRace = new CloseConnectionOptions
                {
                    LocalUserId = lobbyUser,
                    RemoteUserId = target,
                    SocketId = Socket()
                };
                Peers().CloseConnection(ref closeRace);

                if (room != null && room.HostId == room.LocalId && lobbyId != null)
                {
                    var kick = new KickMemberOptions
                    {
                        LobbyId = lobbyId,
                        LocalUserId = lobbyUser,
                        TargetUserId = target
                    };
                    Lobbies().KickMember(ref kick, null, null);
                }
            }

            if (antiCheatPeers.TryUnregister(peerId, out IntPtr handle))
            {
                var unregister = new UnregisterPeerOptions { PeerHandle = handle };
                AntiCheat()?.UnregisterPeer(ref unregister);
            }
        }
    }
}
