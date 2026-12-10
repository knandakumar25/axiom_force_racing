using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>The race hooks: what player one earns reaches the platform, and computer racers earn nothing.</summary>
public sealed class AchievementPlayTests
{
    private readonly RecordingPlatform platform = new();
    private GameApp trial;
    private string recordDirectory;
    private SimulationMode simulationMode;

    /// <summary>Uses a throwaway record folder, a fake account store and a recording platform.</summary>
    [SetUp]
    public void Pin()
    {
        platform.Sent.Clear();
        simulationMode = Physics.simulationMode;
        recordDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library",
            "drift-achievement-tests-" + Guid.NewGuid()));
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
        GameApp.PlatformOverride = platform;
    }

    /// <summary>Unloads the race and removes the test seams.</summary>
    [UnityTearDown]
    public IEnumerator Restore()
    {
        Physics.simulationMode = simulationMode;
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        GameApp.PlatformOverride = null;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>A first time trial earns a lap and a finish, once each, and no record award.</summary>
    [UnityTest]
    public IEnumerator ATimeTrialEarnsLapAndFinish()
    {
        yield return Race(CourseDefinition.RedesignedViaduct);
        Finish();
        Assert.That(platform.Sent, Is.EqualTo(new[] { AchievementRules.FirstLap, AchievementRules.FirstFinish }));
    }

    /// <summary>Winning a Quick Race is noticed, though nine computer racers are on the track.</summary>
    [UnityTest]
    public IEnumerator AWonQuickRaceEarnsTheWin()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, quickRace: true);
        Finish();
        Assert.That(platform.Sent, Does.Contain(AchievementRules.FirstWin));
    }

    /// <summary>A power-up used by a computer racer earns the player nothing; the player's own does.</summary>
    [UnityTest]
    public IEnumerator OnlyThePlayersOwnItemCounts()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, quickRace: true);
        Kart rival = trial.Rival.Kart;
        rival.CollectItem(RaceItem.PulseShield);
        Assert.That(rival.TryUseShield(), Is.True);
        trial.StepRace();
        Assert.That(platform.Sent, Does.Not.Contain(AchievementRules.FirstItem));

        trial.PlayerKart.CollectItem(RaceItem.PulseShield);
        Assert.That(trial.PlayerKart.TryUseShield(), Is.True);
        trial.StepRace();
        Assert.That(platform.Sent, Does.Contain(AchievementRules.FirstItem));
    }

    /// <summary>Loads the menu, starts a race and steps through the countdown.</summary>
    private IEnumerator Race(CourseDefinition circuit, bool quickRace = false)
    {
        yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
        trial = Object.FindAnyObjectByType<GameApp>();
        yield return null;
        // Anything saved from earlier play would be re-sent at sign-in; only this race matters.
        platform.Sent.Clear();
        Physics.simulationMode = SimulationMode.Script;
        trial.StartCircuit(circuit, quickRace);
        while (trial.Rules.Phase == TrialPhase.Countdown)
            trial.StepRace();
    }

    /// <summary>Carries player one through every gate of every lap, one gate per race step.</summary>
    private void Finish()
    {
        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount; i++)
        {
            Checkpoint gate = trial.Rules.ExpectedGate;
            trial.Rules.Rebase(gate.Center + Vector3.up * 0.58f - gate.Forward);
            trial.PlayerKart.Body.position = gate.Center + Vector3.up * 0.58f + gate.Forward;
            trial.PlayerKart.Body.rotation = Quaternion.LookRotation(gate.Forward);
            trial.StepRace();
        }
    }

    /// <summary>Remembers what it was asked to unlock.</summary>
    private sealed class RecordingPlatform : IPlatformServices
    {
        internal readonly List<string> Sent = new();

        public PlatformPlayer Player { get; private set; }

        /// <summary>Always signs in.</summary>
        public Task<bool> SignInAsync(PlatformSignIn how)
        {
            Player = new PlatformPlayer("EpicRacer", false);
            return Task.FromResult(true);
        }

        /// <summary>Not used here.</summary>
        public Task<PlatformLink> LinkEpicAsync() => Task.FromResult(PlatformLink.Failed);

        /// <summary>Not used here.</summary>
        public Task SignOutAsync() => Task.CompletedTask;

        /// <summary>Not used here.</summary>
        public Task<bool> DeleteDataAsync() => Task.FromResult(false);

        /// <summary>Records the ids.</summary>
        public Task<bool> UnlockAchievementsAsync(string[] ids)
        {
            Sent.AddRange(ids);
            return Task.FromResult(true);
        }
    }
}
