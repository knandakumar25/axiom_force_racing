using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

/// <summary>Race Setup's Epic account dialog, with a stand-in platform and the in-memory store.</summary>
public sealed class PlatformAccountTests
{
    private readonly List<string> opened = new();
    private InMemoryRacingSaveStore store;
    private GameApp app;
    private string recordDirectory;

    /// <summary>Loads Race Setup as if a store platform had started the game, with one saved record.</summary>
    [UnitySetUp]
    public IEnumerator LoadMenu()
    {
        opened.Clear();
        recordDirectory = Path.Combine(Application.temporaryCachePath, "platform-tests-" + System.Guid.NewGuid());
        SaveRecord(new TrialRecordStore(recordDirectory), CourseDefinition.AllCircuits[0]);
        store = new InMemoryRacingSaveStore();
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = store;
        GameApp.PlatformOverride = new FakePlatform();
        GameApp.OpenUrlOverride = opened.Add;
        yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
        foreach (GameObject root in SceneManager.GetSceneByPath(GameApp.MenuScenePath).GetRootGameObjects())
            if (root.TryGetComponent(out app))
                break;
        Assert.That(app, Is.Not.Null);
        yield return null;
    }

    /// <summary>Unloads the menu and removes the test seams.</summary>
    [UnityTearDown]
    public IEnumerator Unload()
    {
        if (app)
            yield return SceneManager.UnloadSceneAsync(app.gameObject.scene);
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        GameApp.PlatformOverride = null;
        GameApp.OpenUrlOverride = null;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>The platform signs the player in at launch, with no browser.</summary>
    [UnityTest]
    public IEnumerator PlatformSignsInAtLaunch()
    {
        Assert.That(store.IsSignedIn, Is.True);
        Assert.That(store.Username, Is.EqualTo("EpicRacer"));
        Assert.That(ButtonNamed("Sign In").GetComponentInChildren<Text>().text, Is.EqualTo("Epic Account"));
        Assert.That(opened, Is.Empty);
        yield break;
    }

    /// <summary>Linking opens the browser once, ties the account and uploads the local records.</summary>
    [UnityTest]
    public IEnumerator LinkingOpensTheBrowserAndUploadsRecords()
    {
        Press("Sign In");
        Press("Link Existing Account");
        yield return null;
        Assert.That(opened.Count, Is.EqualTo(1));

        float deadline = Time.realtimeSinceStartup + 15f;
        while (!store.PlatformAccountLinked && Time.realtimeSinceStartup < deadline)
            yield return null;
        yield return null;

        Assert.That(store.PlatformAccountLinked, Is.True);
        Assert.That(store.SyncedRecords.Count, Is.EqualTo(1));
        Assert.That(ButtonNamed("Delete Account").gameObject.activeSelf, Is.False);
    }

    /// <summary>Cancelling a link returns to the platform account.</summary>
    [UnityTest]
    public IEnumerator CancellingALinkSignsBackIn()
    {
        Press("Sign In");
        Press("Link Existing Account");
        yield return null;
        Press("Link Existing Account");
        yield return null;

        Assert.That(store.SignInPending, Is.False);
        Assert.That(store.Username, Is.EqualTo("EpicRacer"));
    }

    /// <summary>One press only asks; the second deletes.</summary>
    [UnityTest]
    public IEnumerator DeletingNeedsASecondPress()
    {
        Press("Sign In");
        Press("Delete Account");
        yield return null;
        Assert.That(store.IsSignedIn, Is.True);

        Press("Delete Account");
        yield return null;
        Assert.That(store.IsSignedIn, Is.False);
    }

    /// <summary>The button object with this name; names stay while labels change.</summary>
    private Button ButtonNamed(string name) =>
        app.GetComponentsInChildren<Button>(true).Single(button => button.name == name);

    /// <summary>Presses a button as a confirm input would.</summary>
    private void Press(string name) => ButtonNamed(name).onClick.Invoke();

    /// <summary>Writes a finished three-lap record for one circuit.</summary>
    private static void SaveRecord(TrialRecordStore records, CourseDefinition course)
    {
        var rules = new TrialRules(course.Gates, course.Start);
        rules.Tick(TrialRules.CountdownLength, course.Start);
        var times = new double[TrialRules.LapCount * course.Gates.Length];
        int index = 0;
        for (int lap = 0; lap < TrialRules.LapCount; lap++)
            foreach (Checkpoint gate in course.Gates)
            {
                rules.Rebase(gate.Center - gate.Forward);
                rules.Tick(40.0 / course.Gates.Length, gate.Center + gate.Forward);
                times[index++] = rules.Elapsed;
            }
        records.SaveResult(course, rules, times, new[]
        {
            new GhostPose(0, course.Start, Quaternion.LookRotation(course.StartForward)),
            new GhostPose(rules.Elapsed, course.Gates[^1].Center, Quaternion.LookRotation(course.Gates[^1].Forward))
        });
    }

    /// <summary>A platform that always has a token.</summary>
    private sealed class FakePlatform : IPlatformServices
    {
        public Task<string> SignInAsync() => Task.FromResult("platform-token");

        /// <summary>Accepts anything; achievement sending is checked in AchievementPlayTests.</summary>
        public Task<bool> UnlockAchievementsAsync(string[] ids) => Task.FromResult(true);
    }
}
