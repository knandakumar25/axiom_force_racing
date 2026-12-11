using System;
using System.Collections.Generic;
using DriftCircuit;
using NUnit.Framework;

/// <summary>
/// Peer-handle bookkeeping for Easy Anti-Cheat PeerToPeer sessions.
/// </summary>
public sealed class AntiCheatPeerRegistryTests
{
    [Test]
    public void RegisterAssignsDistinctValidHandlesAndRejectsDuplicates()
    {
        var registry = new AntiCheatPeerRegistry();

        Assert.That(registry.TryRegister("peer-a", out IntPtr handleA), Is.True);
        Assert.That(registry.TryRegister("peer-b", out IntPtr handleB), Is.True);
        Assert.That(registry.TryRegister("peer-a", out IntPtr duplicate), Is.False);

        Assert.That(handleA, Is.Not.EqualTo(IntPtr.Zero));
        Assert.That(handleA, Is.Not.EqualTo((IntPtr)(-1)));
        Assert.That(handleB, Is.Not.EqualTo(IntPtr.Zero));
        Assert.That(handleB, Is.Not.EqualTo((IntPtr)(-1)));
        Assert.That(handleA, Is.Not.EqualTo(handleB));
        Assert.That(duplicate, Is.EqualTo(handleA));
        Assert.That(registry.TryGetPeerId(handleA, out string resolvedA), Is.True);
        Assert.That(resolvedA, Is.EqualTo("peer-a"));
    }

    [Test]
    public void SyncPeersTracksAdditionsAndRemovals()
    {
        var registry = new AntiCheatPeerRegistry();
        var added = new List<(string PeerId, IntPtr Handle)>();
        var removed = new List<(string PeerId, IntPtr Handle)>();

        registry.SyncPeers(new[] { "peer-a", "peer-b" }, added, removed);
        Assert.That(added.Count, Is.EqualTo(2));
        Assert.That(removed.Count, Is.EqualTo(0));

        added.Clear();
        removed.Clear();
        registry.SyncPeers(new[] { "peer-b", "peer-c" }, added, removed);
        Assert.That(added.Count, Is.EqualTo(1));
        Assert.That(added[0].PeerId, Is.EqualTo("peer-c"));
        Assert.That(removed.Count, Is.EqualTo(1));
        Assert.That(removed[0].PeerId, Is.EqualTo("peer-a"));
        Assert.That(registry.TryGetHandle("peer-a", out _), Is.False);
        Assert.That(registry.TryGetHandle("peer-b", out _), Is.True);
        Assert.That(registry.TryGetHandle("peer-c", out _), Is.True);
    }

    [Test]
    public void UnregisterAndClearRemoveTrackedPeers()
    {
        var registry = new AntiCheatPeerRegistry();
        registry.TryRegister("peer-a", out IntPtr handleA);
        Assert.That(registry.TryUnregister("peer-a", out IntPtr removed), Is.True);
        Assert.That(removed, Is.EqualTo(handleA));
        Assert.That(registry.TryUnregister("peer-a", out _), Is.False);

        registry.TryRegister("peer-b", out _);
        registry.Clear();
        Assert.That(registry.TryGetHandle("peer-b", out _), Is.False);
    }
}
