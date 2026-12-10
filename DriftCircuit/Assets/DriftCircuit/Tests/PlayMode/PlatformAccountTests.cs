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

/// <summary>Race Setup's account dialog, with a stand-in platform and the in-memory store.</summary>
public sealed class PlatformAccountTests
{
    private readonly List<string> opened = new();
    private FakePlatform platform;
    private GameApp app;
    private string recordDirectory;

    /// <summary>Clears the test state; each test decides what the platform remembers.</summary>
    [SetUp]
    public void CreatePlatform()
    {
        opened.Clear();
        platform = new FakePlatform();
    }

    /// <summary>Loads Race Setup with the stand-in platform.</summary>
    private IEnumerator LoadMenu()
    {
        recordDirectory = Path.Combine(Application.temporaryCachePath, "platform-tests-" + System.Guid.NewGuid());
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
        GameApp.PlatformOverride = platform;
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

    /// <summary>With nothing remembered the player starts signed out and is offered both choices.</summary>
    [UnityTest]
    public IEnumerator StartsSignedOutAndOffersEpicOrGuest()
    {
        yield return LoadMenu();
        Press("Sign In");

        Assert.That(platform.Calls, Is.EqualTo(new[] { "Remembered" }));
        Assert.That(Label("Sign In"), Is.EqualTo("Account"));
        Assert.That(Label("Epic Sign In"), Is.EqualTo("Sign In With Epic"));
        Assert.That(Label("Guest Or Sign Out"), Is.EqualTo("Play As Guest"));
        Assert.That(ButtonNamed("Delete My Data").gameObject.activeSelf, Is.False);
        Assert.That(opened, Is.Empty);
    }

    /// <summary>A remembered player is signed in at launch without pressing anything.</summary>
    [UnityTest]
    public IEnumerator ARememberedPlayerIsSignedInAtLaunch()
    {
        platform.RememberedPlayer = new PlatformPlayer("EpicRacer", false);
        yield return LoadMenu();
        Press("Sign In");

        Assert.That(Status(), Is.EqualTo("Signed in as EpicRacer"));
        Assert.That(Label("Guest Or Sign Out"), Is.EqualTo("Sign Out"));
        Assert.That(ButtonNamed("Epic Sign In").gameObject.activeSelf, Is.False);
    }

    /// <summary>A guest can add an Epic account.</summary>
    [UnityTest]
    public IEnumerator AGuestCanLinkAnEpicAccount()
    {
        yield return LoadMenu();
        Press("Sign In");
        Press("Guest Or Sign Out");
        yield return null;
        Assert.That(Status(), Is.EqualTo("Playing as a guest"));
        Assert.That(Label("Epic Sign In"), Is.EqualTo("Link Epic Account"));

        Press("Epic Sign In");
        yield return null;
        Assert.That(platform.Calls.Last(), Is.EqualTo("Link"));
        Assert.That(Status(), Is.EqualTo("Signed in as EpicRacer"));
    }

    /// <summary>A refused sign-in says so and leaves both choices.</summary>
    [UnityTest]
    public IEnumerator ARefusedSignInSaysSo()
    {
        platform.Refuse = true;
        yield return LoadMenu();
        Press("Sign In");
        Press("Epic Sign In");
        yield return null;

        Assert.That(Note(), Is.EqualTo("Epic sign-in did not work. Try again, or play as a guest."));
        Assert.That(ButtonNamed("Guest Or Sign Out").gameObject.activeSelf, Is.True);
    }

    /// <summary>Signing out returns to the two choices.</summary>
    [UnityTest]
    public IEnumerator SigningOutReturnsToTheChoices()
    {
        platform.RememberedPlayer = new PlatformPlayer("EpicRacer", false);
        yield return LoadMenu();
        Press("Sign In");
        Press("Guest Or Sign Out");
        yield return null;

        Assert.That(platform.Player, Is.Null);
        Assert.That(Label("Guest Or Sign Out"), Is.EqualTo("Play As Guest"));
    }

    /// <summary>One press only asks, and warns what stays; the second deletes.</summary>
    [UnityTest]
    public IEnumerator DeletingNeedsASecondPress()
    {
        platform.RememberedPlayer = new PlatformPlayer("Guest", true);
        yield return LoadMenu();
        Press("Sign In");
        Press("Delete My Data");
        yield return null;
        Assert.That(platform.Player, Is.Not.Null);
        Assert.That(Note(), Does.Contain("Achievements and stats stay with Epic"));

        Press("Delete My Data");
        yield return null;
        Assert.That(platform.Calls.Last(), Is.EqualTo("Delete"));
        Assert.That(platform.Player, Is.Null);
    }

    /// <summary>The button object with this name; names stay while labels change.</summary>
    private Button ButtonNamed(string name) =>
        app.GetComponentsInChildren<Button>(true).Single(button => button.name == name);

    /// <summary>The words on a button.</summary>
    private string Label(string name) => ButtonNamed(name).GetComponentInChildren<Text>(true).text;

    /// <summary>The account dialog's status line.</summary>
    private string Status() => TextNamed("Platform status");

    /// <summary>The account dialog's explanation.</summary>
    private string Note() => TextNamed("Platform note");

    /// <summary>The words of the text object with this name.</summary>
    private string TextNamed(string name) =>
        app.GetComponentsInChildren<Text>(true).Single(text => text.name == name).text;

    /// <summary>Presses a button as a confirm input would.</summary>
    private void Press(string name) => ButtonNamed(name).onClick.Invoke();

    /// <summary>A platform that answers at once and records what it was asked.</summary>
    private sealed class FakePlatform : IPlatformServices
    {
        internal readonly List<string> Calls = new();
        internal PlatformPlayer RememberedPlayer;
        internal bool Refuse;

        public PlatformPlayer Player { get; private set; }

        /// <summary>Signs in as the kind of player asked for.</summary>
        public Task<bool> SignInAsync(PlatformSignIn how)
        {
            Calls.Add(how.ToString());
            if (!Refuse)
                Player = how == PlatformSignIn.Epic ? new PlatformPlayer("EpicRacer", false)
                    : how == PlatformSignIn.Guest ? new PlatformPlayer("Guest", true) : RememberedPlayer;
            return Task.FromResult(Player != null);
        }

        /// <summary>Turns the guest into an Epic player.</summary>
        public Task<PlatformLink> LinkEpicAsync()
        {
            Calls.Add("Link");
            Player = new PlatformPlayer("EpicRacer", false);
            return Task.FromResult(PlatformLink.Linked);
        }

        /// <summary>Signs out.</summary>
        public Task SignOutAsync()
        {
            Calls.Add("SignOut");
            Player = null;
            return Task.CompletedTask;
        }

        /// <summary>Signs out as a delete would.</summary>
        public Task<bool> DeleteDataAsync()
        {
            Calls.Add("Delete");
            Player = null;
            return Task.FromResult(true);
        }

        /// <summary>Accepts anything; achievement sending is checked in AchievementPlayTests.</summary>
        public Task<bool> UnlockAchievementsAsync(string[] ids) => Task.FromResult(true);
    }
}
