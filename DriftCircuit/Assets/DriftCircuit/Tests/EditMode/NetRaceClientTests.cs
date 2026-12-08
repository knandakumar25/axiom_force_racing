using DriftCircuit;
using NUnit.Framework;

/// <summary>Exercises the relay client's handling of messages without opening a connection.</summary>
public sealed class NetRaceClientTests
{
    /// <summary>After leaving, late messages from the old room are ignored.</summary>
    [Test]
    public void LeavingARoomForgetsItAndItsLateMessages()
    {
        using var client = new NetRaceClient("ws://localhost:1/ws/race");
        int revision = CourseDefinition.RedesignedTokyo.Revision;
        client.Receive("{\"type\":\"created\",\"code\":\"AB12\",\"peerId\":1,\"circuit\":\"little-tokyo-skyport\"," +
            "\"revision\":" + revision + ",\"peers\":[{\"id\":1}]}");
        client.Receive("{\"type\":\"state\",\"peerId\":2,\"x\":4}");
        client.DrainUpdates();
        Assert.That(client.RoomCode, Is.EqualTo("AB12"));
        Assert.That(client.Remotes.Count, Is.EqualTo(1));

        client.LeaveRoomAsync();
        Assert.That(client.RoomCode, Is.Null);
        Assert.That(client.PeerCount, Is.Zero);
        Assert.That(client.Remotes, Is.Empty);

        client.Receive("{\"type\":\"state\",\"peerId\":2,\"x\":5}");
        client.Receive("{\"type\":\"peer_joined\",\"peer\":{\"id\":3}}");
        client.DrainUpdates();
        Assert.That(client.Remotes, Is.Empty);
        Assert.That(client.PeerCount, Is.Zero);
    }
}
