using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>
/// Runs the real relay client against a stand-in relay on this machine, to check what is actually
/// sent over the connection and what happens when it drops. Nothing leaves the loopback address.
/// </summary>
public sealed class OnlineConnectionTests
{
    private const string RelayVariable = "DRIFT_CIRCUIT_WS_URL";

    private FakeRelay relay;
    private GameApp trial;
    private string previousUrl, recordDirectory;

    /// <summary>Points the game at the stand-in relay and away from the player's real files.</summary>
    [SetUp]
    public void Pin()
    {
        relay = new FakeRelay();
        previousUrl = Environment.GetEnvironmentVariable(RelayVariable);
        Environment.SetEnvironmentVariable(RelayVariable, relay.Url);
        recordDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library",
            "drift-online-tests-" + Guid.NewGuid()));
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
    }

    /// <summary>Unloads the scene, closes the relay and restores the environment.</summary>
    [UnityTearDown]
    public IEnumerator Restore()
    {
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        relay.Dispose();
        Environment.SetEnvironmentVariable(RelayVariable, previousUrl);
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>Going back to Track Select during an online race tells the relay this player has left.</summary>
    [UnityTest]
    public IEnumerator LeavingAnOnlineRaceTellsTheRelay()
    {
        yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
        trial = Object.FindAnyObjectByType<GameApp>();
        yield return null;
        CourseDefinition circuit = CourseDefinition.RedesignedTokyo;
        trial.HostOnlineRoom();
        yield return Until(() => relay.Received("create"));
        relay.Send(Created(circuit));
        // The game reads relay messages once a frame.
        for (int i = 0; i < 20; i++)
            yield return null;

        trial.StartCircuit(circuit, online: true);
        yield return null;
        trial.OpenTrackSelect();
        yield return Until(() => relay.Received("leave"));
    }

    /// <summary>When the relay goes away, the room and its karts are forgotten.</summary>
    [UnityTest]
    public IEnumerator ADroppedConnectionClearsTheRoom()
    {
        using var client = new NetRaceClient(relay.Url);
        yield return Join(client);
        relay.Send("{\"type\":\"state\",\"peerId\":2,\"x\":4}");
        yield return Until(() => { client.DrainUpdates(); return client.Remotes.Count == 1; });

        relay.Drop();
        yield return Until(() => { client.DrainUpdates(); return client.RoomCode == null; });
        Assert.That(client.Remotes, Is.Empty);
        Assert.That(client.StatusText, Is.EqualTo("Online: Disconnected"));
    }

    /// <summary>A pose report is dropped, not queued, while an earlier message is still being sent.</summary>
    [UnityTest]
    public IEnumerator PoseReportsAreNotQueuedOnASlowConnection()
    {
        using var client = new NetRaceClient(relay.Url);
        yield return Join(client);
        client.SendGate.Wait();
        Task report = client.SendStateAsync(Vector3.one, 0f, 1f, 0, 0, "cyber-shogun");
        bool finishedAtOnce = report.IsCompleted;
        client.SendGate.Release();
        Assert.That(finishedAtOnce, Is.True);

        // The leave sent next arrives after anything queued before it would have.
        client.LeaveRoomAsync();
        yield return Until(() => relay.Received("leave"));
        Assert.That(relay.Received("state"), Is.False);
    }

    /// <summary>Hosts a room and waits until the client has taken the relay's answer.</summary>
    private IEnumerator Join(NetRaceClient client)
    {
        CourseDefinition circuit = CourseDefinition.RedesignedTokyo;
        Task<bool> hosted = client.HostRoomAsync(circuit, "cyber-shogun", "Test");
        yield return Until(() => hosted.IsCompleted && relay.Received("create"));
        relay.Send(Created(circuit));
        yield return Until(() => { client.DrainUpdates(); return client.RoomCode != null; });
    }

    /// <summary>The relay's answer to a create request.</summary>
    private static string Created(CourseDefinition circuit) =>
        "{\"type\":\"created\",\"code\":\"AB12\",\"peerId\":1,\"circuit\":\"" + circuit.Id +
        "\",\"revision\":" + circuit.Revision + ",\"peers\":[{\"id\":1}]}";

    /// <summary>Waits up to five real seconds for a condition.</summary>
    private static IEnumerator Until(Func<bool> condition)
    {
        float deadline = Time.realtimeSinceStartup + 5f;
        while (!condition())
        {
            Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Timed out waiting for the connection.");
            yield return null;
        }
    }

    /// <summary>A one-client WebSocket server: enough of the protocol to read and send short text messages.</summary>
    private sealed class FakeRelay : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly ConcurrentQueue<string> messages = new();
        private TcpClient client;

        /// <summary>Starts listening on a free port.</summary>
        public FakeRelay()
        {
            listener.Start();
            Url = $"ws://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/ws/race";
            Task.Run(Serve);
        }

        public string Url { get; }

        /// <summary>True once a message of this type has arrived.</summary>
        public bool Received(string type) =>
            Array.Exists(messages.ToArray(), m => m.Contains("\"type\":\"" + type + "\""));

        /// <summary>Sends one text message of up to 65535 bytes, unmasked as servers must.</summary>
        public void Send(string text)
        {
            byte[] payload = Encoding.UTF8.GetBytes(text);
            var frame = new MemoryStream();
            frame.WriteByte(0x81);
            if (payload.Length < 126)
                frame.WriteByte((byte)payload.Length);
            else
            {
                frame.WriteByte(126);
                frame.WriteByte((byte)(payload.Length >> 8));
                frame.WriteByte((byte)payload.Length);
            }
            frame.Write(payload, 0, payload.Length);
            byte[] bytes = frame.ToArray();
            client.GetStream().Write(bytes, 0, bytes.Length);
        }

        /// <summary>Cuts the connection without a close message, as a restart or network loss would.</summary>
        public void Drop() => client?.Close();

        /// <summary>Closes the connection and stops listening.</summary>
        public void Dispose()
        {
            Drop();
            listener.Stop();
        }

        /// <summary>Upgrades the first connection, then records every text message until it ends.</summary>
        private void Serve()
        {
            try
            {
                client = listener.AcceptTcpClient();
                NetworkStream stream = client.GetStream();
                var request = new StringBuilder();
                while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                    request.Append((char)Next(stream));
                const string header = "Sec-WebSocket-Key: ";
                string text = request.ToString();
                int start = text.IndexOf(header, StringComparison.OrdinalIgnoreCase) + header.Length;
                string key = text.Substring(start, text.IndexOf('\r', start) - start);
                using var sha = SHA1.Create();
                string accept = Convert.ToBase64String(sha.ComputeHash(
                    Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n" +
                    "Connection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                stream.Write(response, 0, response.Length);

                while (true)
                {
                    int opcode = Next(stream) & 0x0f;
                    int length = Next(stream) & 0x7f;
                    if (length == 126)
                        length = Next(stream) << 8 | Next(stream);
                    byte[] mask = { Next(stream), Next(stream), Next(stream), Next(stream) };
                    var payload = new byte[length];
                    for (int i = 0; i < length; i++)
                        payload[i] = (byte)(Next(stream) ^ mask[i % 4]);
                    if (opcode == 1)
                        messages.Enqueue(Encoding.UTF8.GetString(payload));
                }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException
                or InvalidOperationException)
            {
                // The connection or the listener was closed, which ends the stand-in.
            }
        }

        /// <summary>Reads one byte, or ends the loop when the stream is finished.</summary>
        private static byte Next(Stream stream)
        {
            int value = stream.ReadByte();
            return value >= 0 ? (byte)value : throw new IOException("closed");
        }
    }
}
