using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Race Setup, dialogs, accounts and focus.
public sealed partial class TimeTrialPlayTests
{
    /// <summary>Verifies Tokyo and Viaduct Quick Races, random ItemPool gates, Route Beacon, and API sync.</summary>
    [UnityTest]
    public IEnumerator CityCupQuickRacesAndRacingApiSync()
    {
        var api = new InMemoryRacingSaveStore();
        api.SignInForTests("ApiTester");
        GameApp.SaveStoreOverride = api;

        yield return SelectQuickRace(CourseDefinition.Tokyo);
        Assert.That(trial.Rival, Is.Not.Null);
        Assert.That(trial.Items, Is.Not.Null);
        Assert.That(trial.SaveStore.IsSignedIn, Is.True);

        yield return SelectQuickRace(CourseDefinition.Viaduct);
        Assert.That(trial.Rival, Is.Not.Null);
        Assert.That(trial.Items, Is.Not.Null);

        yield return LoadScene(GameApp.MenuScenePath);
        yield return Activate("Quick Race");
        yield return Activate("P1 Driver");
        Assert.That(trial.P1Driver, Is.SameAs(trial.P2Driver));
        Assert.That(Label("Label", "P2 Driver").text, Does.EndWith(DriverProfile.Oceanus.DisplayName));
        yield return Activate("Start Race");
        Assert.That(trial.Rival.Kart.Driver, Is.SameAs(DriverProfile.Oceanus));

        // Toggle Route Beacon from Track Select and verify setting syncs to IRacingSaveStore.
        int originalBeacon = PlayerPrefs.GetInt(GameApp.BeaconPreference, -1);
        try
        {
            PlayerPrefs.SetInt(GameApp.BeaconPreference, 0);
            yield return LoadScene(GameApp.MenuScenePath);
            yield return Activate("Settings", useKeyboard: true);
            yield return PressKey(Key.DownArrow);
            Assert.That(FocusedName, Is.EqualTo("Route Beacon"));
            yield return PressKey(Key.Enter);
            Assert.That(PlayerPrefs.GetInt(GameApp.BeaconPreference), Is.EqualTo(1));
            Assert.That(api.LastBeaconSetting, Is.True);
        }
        finally
        {
            if (originalBeacon < 0) PlayerPrefs.DeleteKey(GameApp.BeaconPreference);
            else PlayerPrefs.SetInt(GameApp.BeaconPreference, originalBeacon);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Updates the account label after restore without closing an open Track Select dialog.</summary>
    [UnityTest]
    public IEnumerator TrackSelectReflectsRestoredSession()
    {
        Directory.CreateDirectory(recordDirectory);
        string path = Path.Combine(recordDirectory, "test-auth.json");
        File.WriteAllText(path, "{\"access\":\"saved-access\"}");
        var handler = new DeferredProfileHandler();
        GameApp.SaveStoreOverride = new HttpRacingSaveStore("http://localhost:8001", path, handler);
        yield return LoadScene(GameApp.MenuScenePath);

        Text label = Label("Label", "Sign In");
        Assert.That(label.text, Is.EqualTo("Sign In"));
        Assert.That(trial.SaveStore.IsSignedIn, Is.False);
        yield return Activate("Online");
        Assert.That(FocusedName, Is.EqualTo("Host Room"));
        Text onlineStatus = Label("Online status");
        Assert.That(onlineStatus.gameObject.activeInHierarchy, Is.True);
        yield return PressPad(GamepadButton.DpadDown);
        Assert.That(FocusedName, Is.EqualTo("Close Online"));
        handler.Complete();
        for (int frame = 0; frame < 120 && label.text == "Sign In"; frame++)
            yield return null;
        Assert.That(label.text, Is.EqualTo("Sign Out"));
        Assert.That(trial.SaveStore.Username, Is.EqualTo("RestoredRacer"));
        Assert.That(onlineStatus.gameObject.activeInHierarchy, Is.True);
        Assert.That(FocusedName, Is.EqualTo("Close Online"));
        yield return PressPad(GamepadButton.East);
        Assert.That(FocusedName, Is.EqualTo("Online"));
    }

    /// <summary>Holds profile verification until the test has inspected the initial Track Select state.</summary>
    private sealed class DeferredProfileHandler : HttpMessageHandler
    {
        private readonly TaskCompletionSource<HttpResponseMessage> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Releases the saved profile request with the current account name.</summary>
        internal void Complete() => reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"username\":\"RestoredRacer\"}")
        });

        /// <summary>Returns a pending response for the profile GET.</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/auth/profile/"));
            return reply.Task;
        }
    }

    /// <summary>Verifies Skyline Cup switching, all four Skyline circuits, and Leaderboard/Sign-In UI controls.</summary>
    [UnityTest]
    public IEnumerator SkylineCupTracksAndBrowserSignInUi()
    {
        var api = new InMemoryRacingSaveStore();
        api.SeedLeaderboard(CourseDefinition.RedesignedTokyo, "SkylineChamp", 75);
        GameApp.SaveStoreOverride = api;

        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            foreach (CourseDefinition circuit in CourseDefinition.Skyline)
            {
                yield return LoadScene(GameApp.MenuScenePath);
                yield return ClickMenuButton(mouse, Label("Label", "Skyline Cup"));
                yield return ClickMenuButton(mouse, Label("Label", circuit.Name));
                Assert.That(trial.Rules, Is.Null);
                Assert.That(Label("Selected circuit").text, Is.EqualTo(circuit.Name));
                yield return ClickMenuButton(mouse, Label("Label", "Start Race"));
                Assert.That(trial.Circuit, Is.SameAs(circuit));
            }

            yield return LoadScene(GameApp.MenuScenePath);
            yield return ClickMenuButton(mouse, Label("Label", "Leaderboard"));
            Assert.That(Label("Driver 1").text, Is.EqualTo("SkylineChamp"));
            Assert.That(Label("Rank 1").text, Is.EqualTo("1"));
            Assert.That(Label("Score 1").text, Is.EqualTo("01:15.000"));
            Assert.That(Label("Board track").text, Is.EqualTo(CourseDefinition.RedesignedTokyo.Name));
            yield return ClickMenuButton(mouse, Label("Label", "Next Track"));
            Assert.That(Label("Board track").text, Is.EqualTo(CourseDefinition.AllCircuits[1].Name));
            Assert.That(Label("Board status").text, Is.EqualTo("No leaderboard entries"));
            yield return ClickMenuButton(mouse, Label("Label", "Previous Track"));
            Assert.That(Label("Driver 1").text, Is.EqualTo("SkylineChamp"));
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
        }
    }

    /// <summary>Every World Tour cup can be paged to, lists five circuits, and any circuit can be started from the menu.</summary>
    [UnityTest]
    public IEnumerator WorldTourCupsPageAndStartTheirCircuits()
    {
        yield return LoadScene(GameApp.MenuScenePath);
        yield return Activate("World Tour");
        Assert.That(trial.SetupCup, Is.EqualTo(CourseDefinition.Cup.Europe));
        Assert.That(Label("World cup name").text, Is.EqualTo("Europe Cup"));
        // Paging forward through all eight cups and back to the first.
        for (int i = 1; i <= 8; i++)
        {
            yield return Activate("Next Cup");
            Assert.That(trial.SetupCup, Is.EqualTo(i == 8 ? CourseDefinition.Cup.Europe : CourseDefinition.Cup.Europe + i));
            Assert.That(trial.SetupCircuits.Length, Is.EqualTo(5));
        }
        yield return Activate("Previous Cup");
        Assert.That(trial.SetupCup, Is.EqualTo(CourseDefinition.Cup.Oceania));
        // Leaving for another tab and coming back returns to the cup that was open.
        yield return Activate("City Cup");
        yield return Activate("World Tour");
        Assert.That(trial.SetupCup, Is.EqualTo(CourseDefinition.Cup.Oceania));

        CourseDefinition target = WorldCircuits.Courses.First(c => c.CircuitCup == CourseDefinition.Cup.Africa && c.Name.StartsWith("Cairo"));
        yield return PickCircuit(target);
        Assert.That(Label("Selected circuit").text, Is.EqualTo(target.Name));
        yield return Activate("Start Race");
        Assert.That(trial.Circuit, Is.SameAs(target));
    }

    [UnityTest]
    public IEnumerator SetupRetainsCupSelectionsAndSupportsKeyboardGamepadAndMouse()
    {
        yield return LoadScene(GameApp.MenuScenePath);
        Assert.That(Label("Game title").font.name, Does.Contain("ChakraPetch"));
        Assert.That(FocusedName, Is.EqualTo(CourseDefinition.Tokyo.Name));
        yield return PressKey(Key.DownArrow);
        yield return PressKey(Key.Enter);
        Assert.That(Label("Selected circuit").text, Is.EqualTo(CourseDefinition.Viaduct.Name));
        Assert.That(trial.Rules, Is.Null);

        yield return Activate("Skyline Cup");
        yield return PickCircuit(CourseDefinition.SpireHull);
        yield return Activate("City Cup");
        Assert.That(Label("Selected circuit").text, Is.EqualTo(CourseDefinition.Viaduct.Name));
        yield return Activate("Skyline Cup");
        Assert.That(Label("Selected circuit").text, Is.EqualTo(CourseDefinition.SpireHull.Name));

        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            foreach (CourseDefinition definition in CourseDefinition.All)
            {
                yield return LoadScene(GameApp.MenuScenePath);
                yield return ClickMenuButton(mouse, Label("Label", definition.Name));
                Assert.That(trial.Rules, Is.Null);
                Assert.That(Label("Selected circuit").text, Is.EqualTo(definition.Name));
                yield return ClickMenuButton(mouse, Label("Label", "Start Race"));
                Assert.That(trial.Circuit, Is.SameAs(definition));
                Assert.That(trial.ItemsEnabled, Is.False);
                foreach (TextMesh label in trial.transform.GetComponentsInChildren<TextMesh>())
                    Assert.That(label.text, Does.Not.Contain("RELAY BOOST"));
            }
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
        }
    }

    [UnityTest]
    public IEnumerator OnlineCodePickerAcceptsControllerAndKeyboardAndReturnsFocus()
    {
        yield return LoadScene(GameApp.MenuScenePath);
        yield return Activate("Online");
        yield return PressPad(GamepadButton.DpadUp);
        Assert.That(FocusedName, Is.EqualTo("Room Code"));
        yield return PressPad(GamepadButton.South);
        Assert.That(FocusedName, Is.EqualTo("A"));
        yield return PressPad(GamepadButton.South);
        yield return PressPad(GamepadButton.DpadRight);
        yield return PressPad(GamepadButton.South);
        InputSystem.QueueTextEvent(keyboard, 'c');
        InputSystem.QueueTextEvent(keyboard, '2');
        yield return null;
        yield return null;
        Assert.That(Label("Code text").text, Is.EqualTo("A   B   C   2"));
        yield return PressKey(Key.Backspace);
        Assert.That(Label("Code text").text, Is.EqualTo("A   B   C   _"));
        InputSystem.QueueTextEvent(keyboard, '8');
        yield return null;
        yield return null;
        Assert.That(FocusedName, Is.EqualTo("Use Code"));
        yield return PressKey(Key.Enter);
        Assert.That(FocusedName, Is.EqualTo("Room Code"));
        Assert.That(Label("Label", "Room Code").text, Does.EndWith("ABC8"));
        yield return PressPad(GamepadButton.East);
        Assert.That(FocusedName, Is.EqualTo("Online"));
    }

    [UnityTest]
    public IEnumerator LeaderboardPreservesFocusAndDiscardsLateResponses()
    {
        var handler = new DeferredBoardHandler();
        GameApp.SaveStoreOverride = new HttpRacingSaveStore("http://localhost:8001",
            Path.Combine(recordDirectory, "board-auth.json"), handler);
        yield return LoadScene(GameApp.MenuScenePath);
        yield return Activate("Leaderboard");
        Assert.That(Label("Board status").text, Is.EqualTo("Loading leaderboard…"));
        Assert.That(FocusedName, Is.EqualTo("Close Leaderboard"));
        yield return PressPad(GamepadButton.East);
        Assert.That(FocusedName, Is.EqualTo("Leaderboard"));
        yield return Activate("Leaderboard");
        handler.Complete(0, "[{\"rank\":1,\"username\":\"Stale\",\"time\":500}]");
        yield return null;
        yield return null;
        Assert.That(Label("Board status").text, Is.EqualTo("Loading leaderboard…"));
        handler.Complete(1, "[]");
        for (int frame = 0; frame < 120 && Label("Board status").text != "No leaderboard entries"; frame++)
            yield return null;
        Assert.That(Label("Board status").text, Is.EqualTo("No leaderboard entries"));
        Assert.That(FocusedName, Is.EqualTo("Close Leaderboard"));
        yield return PressKey(Key.Escape);
        yield return Activate("Leaderboard");
        handler.Complete(2, "", HttpStatusCode.ServiceUnavailable);
        for (int frame = 0; frame < 120 && Label("Board status").text != "Leaderboard offline"; frame++)
            yield return null;
        Assert.That(Label("Board status").text, Is.EqualTo("Leaderboard offline"));
        Assert.That(FocusedName, Is.EqualTo("Close Leaderboard"));
    }

    private sealed class DeferredBoardHandler : HttpMessageHandler
    {
        private readonly List<TaskCompletionSource<HttpResponseMessage>> requests = new();

        public void Complete(int request, string json, HttpStatusCode status = HttpStatusCode.OK) =>
            requests[request].SetResult(new HttpResponseMessage(status) { Content = new StringContent(json) });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/game/leaderboard/"));
            var response = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            requests.Add(response);
            return response.Task;
        }
    }

    [UnityTest]
    public IEnumerator ControllerCanReachAllSetupAndDialogControls()
    {
        yield return LoadScene(GameApp.MenuScenePath);
        yield return AssertControllerReachable("Race Setup");
        yield return Activate("Local Split");
        yield return Activate("4 Players");
        yield return AssertControllerReachable("Race Setup");
        yield return Activate("Settings");
        yield return AssertControllerReachable("Settings dialog");
        yield return PressPad(GamepadButton.East);
        yield return Activate("Online");
        yield return AssertControllerReachable("Online dialog");
        yield return Activate("Room Code");
        yield return AssertControllerReachable("Room code dialog");
        yield return PressPad(GamepadButton.East);
        yield return PressPad(GamepadButton.East);
        yield return Activate("Start Race");
        yield return PressPad(GamepadButton.Start);
        Assert.That(FocusedName, Is.EqualTo("Resume"));
        yield return AssertControllerReachable("Pause and results");
        yield return PressPad(GamepadButton.East);
        Assert.That(trial.Rules.Phase, Is.Not.EqualTo(TrialPhase.Paused));
    }

    private IEnumerator AssertControllerReachable(string screenName)
    {
        Button initial = EventSystem.current.currentSelectedGameObject.GetComponent<Button>();
        var controls = new HashSet<Button>();
        foreach (Button button in GameObject.Find(screenName).GetComponentsInChildren<Button>())
            if (button.IsInteractable())
                controls.Add(button);

        var queue = new Queue<Button>();
        queue.Enqueue(initial);
        controls.Remove(initial);
        GamepadButton[] directions =
        {
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight
        };
        while (queue.Count > 0 && controls.Count > 0)
        {
            Button origin = queue.Dequeue();
            foreach (GamepadButton direction in directions)
            {
                EventSystem.current.SetSelectedGameObject(origin.gameObject);
                yield return PressPad(direction);
                Button destination = EventSystem.current.currentSelectedGameObject.GetComponent<Button>();
                if (controls.Remove(destination))
                    queue.Enqueue(destination);
            }
        }
        Assert.That(controls, Is.Empty, $"{screenName} has unreachable controls.");
        EventSystem.current.SetSelectedGameObject(initial.gameObject);
    }

    [UnityTest]
    public IEnumerator TrackSelectCyclesDriversAndSupportsMultiPlayerTenRacerField()
    {
        yield return LoadScene(GameApp.MenuScenePath);
        Assert.That(trial.P1Driver.DisplayName, Is.EqualTo("Cyber Shogun"));
        Assert.That(trial.P2Driver.DisplayName, Is.EqualTo("Surya Prime"));
        Assert.That(trial.PlayerCount, Is.EqualTo(1));

        yield return Activate("Local Split");
        yield return Activate("P1 Driver");
        yield return Activate("P2 Driver");
        yield return Activate("Start Race");
        Assert.That(trial.PlayerCount, Is.EqualTo(2));
        Assert.That(trial.TwoPlayerMode, Is.True);

        Assert.That(trial.PlayerKart, Is.Not.Null);
        Assert.That(trial.Player2Kart, Is.Not.Null);
        Assert.That(trial.PlayerKart.Driver.DisplayName, Is.EqualTo("Surya Prime"));
        Assert.That(trial.Player2Kart.Driver.DisplayName, Is.EqualTo("Oceanus"));
        Assert.That(trial.PlayerKarts.Length + trial.AiRivals.Count, Is.EqualTo(10));

        Camera[] cameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
        Assert.That(cameras.Length, Is.EqualTo(2));
        bool hasLeft = System.Array.Exists(cameras, c => Mathf.Approximately(c.rect.x, 0f) && Mathf.Approximately(c.rect.width, 0.5f));
        bool hasRight = System.Array.Exists(cameras, c => Mathf.Approximately(c.rect.x, 0.5f) && Mathf.Approximately(c.rect.width, 0.5f));
        Assert.That(hasLeft && hasRight, Is.True, "2P split-screen cameras must occupy left and right halves.");

        // Verify independent P1 (W) and P2 (UpArrow) driving inputs after countdown.
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Keys(Key.W);
        for (int i = 0; i < 15; i++)
            yield return new WaitForFixedUpdate();
        Assert.That(trial.PlayerKart.ForwardSpeed, Is.GreaterThan(1.5f));
        Assert.That(trial.Player2Kart.ForwardSpeed, Is.LessThan(0.5f));

        Keys(Key.UpArrow);
        for (int i = 0; i < 15; i++)
            yield return new WaitForFixedUpdate();
        Assert.That(trial.Player2Kart.ForwardSpeed, Is.GreaterThan(1.5f));
        Keys();

        yield return PressPad(GamepadButton.Start);
        yield return Activate("Track Select");
        Assert.That(trial.RaceType, Is.EqualTo(SetupRaceType.LocalSplit));
        Assert.That(trial.SetupPlayerCount, Is.EqualTo(2));
        yield return Activate("3 Players");
        yield return Activate("Start Race");
        Assert.That(trial.PlayerKarts.Length, Is.EqualTo(3));
        Assert.That(trial.AiRivals.Count, Is.EqualTo(7));

        yield return PressPad(GamepadButton.Start);
        yield return Activate("Track Select");
        yield return Activate("4 Players");
        yield return Activate("P4 Driver");
        yield return Activate("Start Race");
        Assert.That(trial.PlayerKarts[3].Driver, Is.SameAs(trial.DriverAt(3)));
        Assert.That(trial.PlayerKarts.Length, Is.EqualTo(4));
        Assert.That(trial.AiRivals.Count, Is.EqualTo(6));
        Assert.That(trial.PlayerKarts.Length + trial.AiRivals.Count, Is.EqualTo(10));
        Camera[] fourCams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
        Assert.That(fourCams.Length, Is.EqualTo(4));
    }
}
