using System;
using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>
    /// Tracks unique, non-reserved <see cref="IntPtr" /> handles for peers in an Easy Anti-Cheat
    /// PeerToPeer session. Zero and <c>-1</c> (<c>PEER_SELF</c>) are never issued.
    /// </summary>
    internal sealed class AntiCheatPeerRegistry
    {
        private readonly Dictionary<string, IntPtr> peerToHandle = new(StringComparer.Ordinal);
        private readonly Dictionary<IntPtr, string> handleToPeer = new();
        private long nextHandle = 1;

        internal bool TryRegister(string peerId, out IntPtr handle)
        {
            if (string.IsNullOrEmpty(peerId))
            {
                handle = IntPtr.Zero;
                return false;
            }
            if (peerToHandle.TryGetValue(peerId, out handle))
                return false;

            handle = new IntPtr(nextHandle++);
            peerToHandle[peerId] = handle;
            handleToPeer[handle] = peerId;
            return true;
        }

        internal bool TryUnregister(string peerId, out IntPtr handle)
        {
            if (string.IsNullOrEmpty(peerId) || !peerToHandle.TryGetValue(peerId, out handle))
            {
                handle = IntPtr.Zero;
                return false;
            }
            peerToHandle.Remove(peerId);
            handleToPeer.Remove(handle);
            return true;
        }

        internal bool TryGetHandle(string peerId, out IntPtr handle)
        {
            if (string.IsNullOrEmpty(peerId))
            {
                handle = IntPtr.Zero;
                return false;
            }
            return peerToHandle.TryGetValue(peerId, out handle);
        }

        internal bool TryGetPeerId(IntPtr handle, out string peerId) =>
            handleToPeer.TryGetValue(handle, out peerId);

        internal void SyncPeers(
            IEnumerable<string> activePeerIds,
            List<(string PeerId, IntPtr Handle)> added,
            List<(string PeerId, IntPtr Handle)> removed)
        {
            var active = new HashSet<string>(activePeerIds ?? Array.Empty<string>(), StringComparer.Ordinal);

            var stale = new List<string>();
            foreach (string existing in peerToHandle.Keys)
            {
                if (!active.Contains(existing))
                    stale.Add(existing);
            }
            foreach (string peerId in stale)
            {
                if (TryUnregister(peerId, out IntPtr handle))
                    removed?.Add((peerId, handle));
            }

            foreach (string peerId in active)
            {
                if (TryRegister(peerId, out IntPtr handle))
                    added?.Add((peerId, handle));
            }
        }

        internal IEnumerable<(string PeerId, IntPtr Handle)> Snapshot()
        {
            foreach (KeyValuePair<string, IntPtr> entry in peerToHandle)
                yield return (entry.Key, entry.Value);
        }

        internal void Clear()
        {
            peerToHandle.Clear();
            handleToPeer.Clear();
            nextHandle = 1;
        }
    }
}
