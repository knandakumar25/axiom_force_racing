using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Cloud records and leaderboards over a stand-in platform. Its calls complete at once, so each
/// result can be read without waiting.
/// </summary>
public sealed class PlatformRacingSaveStoreTests
{
    private static readonly CourseDefinition Circuit = CourseDefinition.AllCircuits[0];
    private FakeCloud cloud;
    private PlatformRacingSaveStore store;
    private string directory;

    /// <summary>A signed-in player with an empty cloud.</summary>
    [SetUp]
    public void Create()
    {
        cloud = new FakeCloud { Player = new PlatformPlayer("EpicRacer", false) };
        store = new PlatformRacingSaveStore(cloud, cloud);
        directory = Path.Combine(Application.temporaryCachePath, "cloud-store-" + Guid.NewGuid());
    }

    /// <summary>Removes the records made for the test.</summary>
    [TearDown]
    public void Delete()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    /// <summary>A first record is stored whole and its total goes on the board in milliseconds.</summary>
    [Test]
    public void AFirstRecordIsStoredAndRanked()
    {
        Assert.That(Sync(Run(40)), Is.True);

        TrialRecord stored = Stored();
        Assert.That(stored.BestTotal, Is.EqualTo(120).Within(0.001));
        Assert.That(stored.Poses.Length, Is.EqualTo(2));
        Assert.That(cloud.Scores, Is.EqualTo(new[] { (Key, 120000) }));
    }

    /// <summary>A slower run from another computer never replaces the faster total or its ghost.</summary>
    [Test]
    public void TheCloudKeepsTheFasterTotalAndTheFasterLap()
    {
        Sync(Run(38));
        TrialRecord slower = Run(40);
        slower.BestLap = 30;

        Assert.That(Sync(slower), Is.True);

        Assert.That(Stored().BestTotal, Is.EqualTo(114).Within(0.001));
        Assert.That(Stored().BestLap, Is.EqualTo(30).Within(0.001));
        Assert.That(cloud.Scores[^1], Is.EqualTo((Key, 114000)));
    }

    /// <summary>With nothing better the file is left alone, but the time is sent again.</summary>
    [Test]
    public void NothingBetterWritesNothing()
    {
        Sync(Run(38));
        Sync(Run(40));

        Assert.That(cloud.Writes, Is.EqualTo(1));
        Assert.That(cloud.Scores.Count, Is.EqualTo(2));
    }

    /// <summary>A cloud copy that cannot be read is not overwritten.</summary>
    [Test]
    public void AReadFailureWritesNothing()
    {
        Sync(Run(38));
        cloud.FailReads = true;

        Assert.That(Sync(Run(36)), Is.False);
        Assert.That(cloud.Writes, Is.EqualTo(1));
    }

    /// <summary>A record written by a newer game is left alone.</summary>
    [Test]
    public void ANewerCloudRecordIsLeftAlone()
    {
        cloud.Files[Key + ".json"] = "{\"Version\":2}";

        Assert.That(Sync(Run(40)), Is.False);
        Assert.That(cloud.Writes, Is.Zero);
    }

    /// <summary>Unreadable text in the cloud is replaced by the local record.</summary>
    [Test]
    public void ADamagedCloudRecordIsReplaced()
    {
        cloud.Files[Key + ".json"] = "not json";

        Assert.That(Sync(Run(40)), Is.True);
        Assert.That(Stored().BestTotal, Is.EqualTo(120).Within(0.001));
    }

    /// <summary>A total that could not have been driven is neither stored nor ranked.</summary>
    [Test]
    public void AnImpossibleTimeIsRefused()
    {
        Assert.That(Sync(Run(20)), Is.False);
        Assert.That(cloud.Writes, Is.Zero);
        Assert.That(cloud.Scores, Is.Empty);
    }

    /// <summary>Signed out, nothing is sent and the board cannot be read.</summary>
    [Test]
    public void SignedOutNothingIsSent()
    {
        cloud.Player = null;

        Assert.That(store.IsSignedIn, Is.False);
        Assert.That(Sync(Run(40)), Is.False);
        Assert.That(store.SyncSettingsAsync(true, false).Result, Is.False);
        Assert.That(store.FetchLeaderboardAsync(Circuit).Result, Is.Null);
        Assert.That(cloud.Writes, Is.Zero);
    }

    /// <summary>The board is shown in seconds, without impossible times, ranked again.</summary>
    [Test]
    public void TheBoardHidesImpossibleTimes()
    {
        cloud.Board = new[]
        {
            new PlatformScore(1, "Cheat", 1000), new PlatformScore(2, "Ava", 118500), new PlatformScore(3, null, 120000)
        };

        LeaderboardEntry[] entries = store.FetchLeaderboardAsync(Circuit).Result;

        Assert.That(entries.Length, Is.EqualTo(2));
        Assert.That(entries[0].rank, Is.EqualTo(1));
        Assert.That(entries[0].username, Is.EqualTo("Ava"));
        Assert.That(entries[0].time, Is.EqualTo(118.5).Within(0.001));
        Assert.That(entries[1].username, Is.EqualTo("Racer"));
    }

    /// <summary>The two preferences are stored in their own file.</summary>
    [Test]
    public void SettingsAreStored()
    {
        Assert.That(store.SyncSettingsAsync(true, false).Result, Is.True);
        Assert.That(cloud.Files["settings.json"], Does.Contain("\"showGhost\":true").And.Contain("\"showBeacon\":false"));
    }

    private static string Key => LeaderboardFloors.Key(Circuit);

    /// <summary>Syncs a record of the test circuit.</summary>
    private bool Sync(TrialRecord record) => store.SyncRecordAsync(Circuit, record).Result;

    /// <summary>The record now in the cloud.</summary>
    private TrialRecord Stored() => JsonUtility.FromJson<TrialRecord>(cloud.Files[Key + ".json"]);

    /// <summary>A real finished record whose three laps each take this many seconds.</summary>
    private TrialRecord Run(double lapSeconds)
    {
        var rules = new TrialRules(Circuit.Gates, Circuit.Start);
        rules.Tick(TrialRules.CountdownLength, Circuit.Start);
        var times = new double[TrialRules.LapCount * Circuit.Gates.Length];
        int index = 0;
        for (int lap = 0; lap < TrialRules.LapCount; lap++)
            foreach (Checkpoint gate in Circuit.Gates)
            {
                rules.Rebase(gate.Center - gate.Forward);
                rules.Tick(lapSeconds / Circuit.Gates.Length, gate.Center + gate.Forward);
                times[index++] = rules.Elapsed;
            }
        var records = new TrialRecordStore(Path.Combine(directory, Guid.NewGuid().ToString("N")));
        records.SaveResult(Circuit, rules, times, new[]
        {
            new GhostPose(0, Circuit.Start, Quaternion.LookRotation(Circuit.StartForward)),
            new GhostPose(rules.Elapsed, Circuit.Gates[^1].Center, Quaternion.LookRotation(Circuit.Gates[^1].Forward))
        });
        return records.Load(Circuit);
    }

    /// <summary>A platform and its cloud in memory.</summary>
    private sealed class FakeCloud : IPlatformServices, IPlatformCloud
    {
        internal readonly Dictionary<string, string> Files = new();
        internal readonly List<(string, int)> Scores = new();
        internal PlatformScore[] Board = Array.Empty<PlatformScore>();
        internal int Writes;
        internal bool FailReads;

        public PlatformPlayer Player { get; set; }

        public Task<bool> SignInAsync(PlatformSignIn how) => Task.FromResult(Player != null);
        public Task<PlatformLink> LinkEpicAsync() => Task.FromResult(PlatformLink.Failed);
        public Task SignOutAsync() => Task.CompletedTask;
        public Task<bool> DeleteDataAsync() => Task.FromResult(false);
        public Task<bool> UnlockAchievementsAsync(string[] ids) => Task.FromResult(false);

        public Task<PlatformFile> ReadFileAsync(string name) => Task.FromResult(FailReads ? PlatformFile.Failed
            : new PlatformFile(true, Files.TryGetValue(name, out string text) ? text : null));

        public Task<bool> WriteFileAsync(string name, string text)
        {
            Writes++;
            Files[name] = text;
            return Task.FromResult(true);
        }

        public Task<bool> SubmitScoreAsync(string board, int value)
        {
            Scores.Add((board, value));
            return Task.FromResult(true);
        }

        public Task<PlatformScore[]> QueryBoardAsync(string board) => Task.FromResult(Board);
    }
}
