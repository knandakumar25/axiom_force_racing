using System.Collections.Generic;
using System.IO;
using System.Linq;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;

/// <summary>The achievement rules, the progress file and shortcut detection on every circuit.</summary>
public sealed class AchievementTests
{
    private string directory;

    /// <summary>A fresh folder for the progress file.</summary>
    [SetUp]
    public void Create() => directory = Path.Combine(Application.temporaryCachePath, "ach-" + System.Guid.NewGuid());

    /// <summary>Removes it.</summary>
    [TearDown]
    public void Delete()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    /// <summary>A first finish in a City time trial earns only that.</summary>
    [Test]
    public void ACityFinishEarnsOnlyTheFinish() =>
        Assert.That(Earned(CourseDefinition.All[0]), Is.EqualTo(new[] { AchievementRules.FirstFinish }));

    /// <summary>World Tour, online and a beaten record each add their own.</summary>
    [Test]
    public void SpecialFinishesAddTheirOwn()
    {
        CourseDefinition world = CourseDefinition.ForCup(CourseDefinition.Cup.Europe)[0];
        Assert.That(Earned(world, online: true, beatRecord: true), Is.EquivalentTo(new[]
        {
            AchievementRules.FirstFinish, AchievementRules.WorldTour, AchievementRules.OnlineRace,
            AchievementRules.NewRecord
        }));
    }

    /// <summary>The cup award needs a win on every circuit of the cup.</summary>
    [Test]
    public void ACupWinNeedsEveryCircuit()
    {
        CourseDefinition[] cup = CourseDefinition.ForCup(CourseDefinition.Cup.Skyline);
        var won = cup.Skip(1).Select(c => c.Id).ToList();
        string award = AchievementRules.CupWin(CourseDefinition.Cup.Skyline);
        Assert.That(Earned(cup[0], wonQuickRace: true, won: won), Does.Contain(AchievementRules.FirstWin)
            .And.Not.Contain(award));
        won.Add(cup[0].Id);
        Assert.That(Earned(cup[0], wonQuickRace: true, won: won), Does.Contain("cup_win_skyline"));
    }

    /// <summary>Records on a whole cup count only when a time trial is finished.</summary>
    [Test]
    public void ACompletedCupNeedsATimeTrial()
    {
        CourseDefinition circuit = CourseDefinition.All[0];
        Assert.That(Earned(circuit, timeTrial: true, hasRecords: true), Does.Contain(AchievementRules.CupComplete));
        Assert.That(Earned(circuit, hasRecords: true), Does.Not.Contain(AchievementRules.CupComplete));
    }

    /// <summary>Every cup has its own id.</summary>
    [Test]
    public void EveryCupHasItsOwnWin() =>
        Assert.That(CourseDefinition.Cups.Select(AchievementRules.CupWin).ToArray(), Is.Unique.And.Length.EqualTo(10));

    /// <summary>Unlocks and wins survive a restart, and each unlock reports true once.</summary>
    [Test]
    public void ProgressIsSaved()
    {
        string path = Path.Combine(directory, "progress.json");
        var store = new AchievementStore(path);
        Assert.That(store.Unlock("first_lap"), Is.True);
        Assert.That(store.Unlock("first_lap"), Is.False);
        store.Win("some-circuit");
        var reloaded = new AchievementStore(path);
        Assert.That(reloaded.Unlocked, Is.EqualTo(new[] { "first_lap" }));
        Assert.That(reloaded.WonCircuits, Is.EqualTo(new[] { "some-circuit" }));
    }

    /// <summary>A file from a newer game is not overwritten.</summary>
    [Test]
    public void ANewerFileIsLeftAlone()
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "progress.json");
        const string newer = "{\"Version\":99,\"Unlocked\":[]}";
        File.WriteAllText(path, newer);
        new AchievementStore(path).Unlock("first_lap");
        Assert.That(File.ReadAllText(path), Is.EqualTo(newer));
    }

    /// <summary>
    /// On every served circuit, driving the shortcut is noticed, and neither the main road nor the
    /// shortcut backwards is.
    /// </summary>
    [Test]
    public void EveryShortcutIsDetectedOnlyWhenDriven()
    {
        var failures = new List<string>();
        foreach (CourseDefinition circuit in CourseDefinition.AllCircuits)
        {
            Vector3[] through = RouteSampler.DrivingLine(circuit, true);
            if (Completions(circuit, through) != 1) failures.Add(circuit.Id + ": shortcut not noticed");
            if (Completions(circuit, RouteSampler.DrivingLine(circuit, false)) != 0)
                failures.Add(circuit.Id + ": main road counted");
            if (Completions(circuit, through.Reverse().ToArray()) != 0)
                failures.Add(circuit.Id + ": backwards counted");
        }
        Assert.That(failures, Is.Empty);
    }

    /// <summary>How often one pass along a line completes the shortcut, sampled as a kart would be.</summary>
    private static int Completions(CourseDefinition circuit, Vector3[] line)
    {
        var tracker = new ShortcutTracker(
            RouteSampler.Sample(circuit.Main, true, circuit.RouteBounds.HasValue),
            RouteSampler.Sample(circuit.Shortcut, false, circuit.RouteBounds.HasValue));
        int count = 0;
        for (int i = 1; i < line.Length; i++)
            for (float t = 0f; t < 1f; t += 0.5f / Mathf.Max(0.5f, Vector3.Distance(line[i - 1], line[i])))
                if (tracker.Advance(Vector3.Lerp(line[i - 1], line[i], t) + Vector3.up * 0.58f))
                    count++;
        return count;
    }

    /// <summary>The ids a finish earns.</summary>
    private static List<string> Earned(CourseDefinition circuit, bool timeTrial = false, bool online = false,
        bool wonQuickRace = false, bool beatRecord = false, List<string> won = null, bool hasRecords = false) =>
        AchievementRules.ForFinish(circuit, timeTrial, online, wonQuickRace, beatRecord,
            won ?? new List<string>(), _ => hasRecords);
}
