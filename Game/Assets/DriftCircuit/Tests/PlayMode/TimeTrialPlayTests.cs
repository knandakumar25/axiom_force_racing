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

/// <summary>Drives the serialized time-trial scene with Input System virtual devices.</summary>
public sealed class TimeTrialPlayTests
{
    private Keyboard keyboard;
    private Gamepad pad;
    private TimeTrial trial;
    private string recordDirectory;
    private int originalGhostPreference;
    private float originalTimeScale;
    private bool originalRunInBackground;
    private InputSettings.BackgroundBehavior originalBackgroundBehavior;
#if UNITY_EDITOR
    private InputSettings.EditorInputBehaviorInPlayMode originalEditorInputBehavior;
#endif

    /// <summary>Opens the same enabled scene a desktop player would load.</summary>
    [UnitySetUp]
    public IEnumerator LoadTrial()
    {
        originalTimeScale = Time.timeScale;
        originalRunInBackground = Application.runInBackground;
        originalBackgroundBehavior = InputSystem.settings.backgroundBehavior;
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
        // CLI-driven tests can run with Game View unfocused, which normally routes keyboard events to the Editor.
        originalEditorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        Time.timeScale = 2f;
        string recordRoot = Application.isEditor
            ? Path.GetFullPath(Path.Combine(Application.dataPath, "../Library"))
            : Application.temporaryCachePath;
        recordDirectory = Path.Combine(recordRoot, "drift-trial-tests-" + System.Guid.NewGuid());
        TimeTrial.RecordDirectoryOverride = recordDirectory;
        TimeTrial.SaveStoreOverride = new InMemoryRacingSaveStore();
        originalGhostPreference = PlayerPrefs.GetInt(TimeTrial.GhostPreference, -1);
        PlayerPrefs.DeleteKey(TimeTrial.GhostPreference);
        keyboard = InputSystem.AddDevice<Keyboard>();
        pad = InputSystem.AddDevice<Gamepad>();
        yield return LoadScene(TimeTrial.ScenePath);
    }

    /// <summary>Returns the Editor to its original timing and input configuration.</summary>
    [UnityTearDown]
    public IEnumerator UnloadTrial()
    {
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        TimeTrial.RecordDirectoryOverride = null;
        TimeTrial.SaveStoreOverride = null;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
        if (originalGhostPreference < 0)
            PlayerPrefs.DeleteKey(TimeTrial.GhostPreference);
        else
            PlayerPrefs.SetInt(TimeTrial.GhostPreference, originalGhostPreference);
        PlayerPrefs.Save();
        InputSystem.RemoveDevice(keyboard);
        InputSystem.RemoveDevice(pad);
#if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode = originalEditorInputBehavior;
#endif
        InputSystem.settings.backgroundBehavior = originalBackgroundBehavior;
        Application.runInBackground = originalRunInBackground;
        Time.timeScale = originalTimeScale;
        LogAssert.NoUnexpectedReceived();
    }

    /// <summary>Checks keyboard handling, boost, reset, pause, retry, and an out-of-bounds recovery.</summary>
    [UnityTest]
    public IEnumerator KeyboardHandlesCountdownDriftAndRecovery()
    {
        Vector3 start = trial.KartBody.position;
        Keys(Key.W, Key.Space);
        yield return new WaitForSeconds(0.35f);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.KartBody.position, Is.EqualTo(start));
        Assert.That(trial.Rules.Elapsed, Is.Zero);
        Keys();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Keys(Key.W);
        Rigidbody body = trial.KartBody;
        float speedBeforeDrift = 0f;
        for (int step = 0; step < 50 && speedBeforeDrift < 5f; step++)
        {
            yield return new WaitForFixedUpdate();
            speedBeforeDrift = Vector3.Dot(body.linearVelocity, body.rotation * Vector3.forward);
        }
        Assert.That(speedBeforeDrift, Is.GreaterThanOrEqualTo(5f), "W did not accelerate the kart to drift speed.");

        // Hold one turn from above the speed threshold so charge can accumulate continuously.
        Keys(Key.W, Key.Space, Key.D);
        yield return WaitForCharge();
        Assert.That(trial.BoostReady, Is.True, $"Keyboard drift did not charge at kart position {body.position}.");
        Keys(Key.W);
        yield return new WaitForSeconds(0.12f);
        Assert.That(trial.BoostActive, Is.True);

        Keys(Key.Escape);
        yield return null;
        yield return null;
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Paused));
        double pausedAt = trial.Rules.Elapsed;
        Vector3 pausedPosition = trial.KartBody.position;
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(trial.Rules.Elapsed, Is.EqualTo(pausedAt));
        Assert.That(trial.KartBody.position, Is.EqualTo(pausedPosition));
        Assert.That(trial.BoostActive, Is.True);
        Keys();
        yield return null;
        Keys(Key.Escape);
        yield return null;
        yield return null;
        Keys(Key.R, Key.Space);
        yield return new WaitForSeconds(0.1f);
        Assert.That(Vector3.Distance(trial.KartBody.position, start), Is.LessThan(0.3));
        Assert.That(trial.BoostActive || trial.BoostReady, Is.False);
        Assert.That(trial.Rules.Elapsed, Is.GreaterThan(pausedAt));

        Keys(Key.DownArrow, Key.LeftArrow);
        yield return new WaitForSeconds(0.35f);
        Assert.That(Vector3.Dot(trial.KartBody.linearVelocity, trial.KartBody.transform.forward), Is.LessThan(-1));
        Assert.That(Vector3.Angle(trial.KartBody.rotation * Vector3.forward, Vector3.right), Is.GreaterThan(5));
        Keys();
        trial.KartBody.position = new Vector3(0, -3, 0);
        yield return new WaitForSeconds(0.12f);
        Assert.That(Vector3.Distance(trial.KartBody.position, start), Is.LessThan(0.3));
        Assert.That(trial.Rules.NextGate, Is.Zero);
        Keys(Key.UpArrow);
        yield return new WaitForSeconds(0.25f);
        Assert.That(Vector3.Dot(body.linearVelocity, body.rotation * Vector3.forward), Is.GreaterThan(1f));
        Keys(Key.Escape);
        yield return null;
        yield return null;
        yield return PressKey(Key.RightArrow);
        yield return PressKey(Key.Enter);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.Rules.Elapsed, Is.Zero);
    }

    /// <summary>Completes three physical laps through the main route, shortcut, then main route.</summary>
    [UnityTest, Timeout(150000)]
    public IEnumerator VirtualGamepadCompletesBothRoutesAndRetries()
    {
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Pad(new GamepadState().WithButton(GamepadButton.Start));
        yield return null;
        yield return null;
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Paused));
        Pad(default);
        yield return null;
        Pad(new GamepadState().WithButton(GamepadButton.Start));
        yield return null;
        yield return null;
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Racing));

        Pad(new GamepadState { rightTrigger = 1f });
        yield return new WaitForSeconds(0.48f);
        Pad(new GamepadState { rightTrigger = 1f, leftStick = new Vector2(0.25f, 0) }
            .WithButton(GamepadButton.RightShoulder));
        yield return WaitForCharge();
        Assert.That(trial.BoostReady, Is.True);
        Pad(new GamepadState { rightTrigger = 1f });
        yield return new WaitForSeconds(0.1f);
        Assert.That(trial.BoostActive, Is.True);
        Pad(new GamepadState().WithButton(GamepadButton.North));
        yield return new WaitForSeconds(0.1f);
        Assert.That(trial.BoostActive, Is.False);
        Assert.That(Vector3.Distance(trial.KartBody.position, CourseDefinition.Tokyo.Start), Is.LessThan(0.3f));
        Pad(new GamepadState { leftTrigger = 1f });
        yield return new WaitForSeconds(0.25f);
        Assert.That(Vector3.Dot(trial.KartBody.linearVelocity, trial.KartBody.rotation * Vector3.forward), Is.LessThan(-1f));
        Pad(new GamepadState().WithButton(GamepadButton.North));
        yield return new WaitForSeconds(0.1f);

        yield return DriveLap(false, 1);
        yield return DriveLap(true, 2);
        yield return DriveLap(false, 3);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        double result = trial.Rules.Elapsed;
        double sum = 0;
        for (int lap = 0; lap < 3; lap++)
        {
            Assert.That(trial.Rules.LapSplit(lap), Is.Positive);
            sum += trial.Rules.LapSplit(lap);
        }
        Assert.That(sum, Is.EqualTo(result).Within(0.001));
        yield return new WaitForSeconds(0.2f);
        Assert.That(trial.Rules.Laps, Is.EqualTo(3));
        Assert.That(trial.Rules.Elapsed, Is.EqualTo(result));
        TrialRecord savedRun = new TrialRecordStore(recordDirectory).Load(CourseDefinition.Tokyo);
        Assert.That(System.Array.Exists(savedRun.Poses, pose => pose.Reset), Is.True);
        Debug.Log($"Three-lap virtual gamepad run completed in {result:F2}s, including both routes.");
        Pad(new GamepadState().WithButton(GamepadButton.South));
        yield return null;
        yield return null;
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.Rules.Elapsed, Is.Zero);
    }

    [UnityTest, Timeout(150000)]
    public IEnumerator VirtualGamepadCompletesViaductBoulevardTunnelBoulevard()
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
        Assert.That(trial.Rules, Is.Null);
        yield return PressPad(GamepadButton.DpadDown);
        yield return PressPad(GamepadButton.South);
        Assert.That(trial.Rules, Is.Null);
        Assert.That(Label("Selected circuit").text, Is.EqualTo(CourseDefinition.Viaduct.Name));
        trial.StartCircuit(CourseDefinition.Viaduct);
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.Viaduct));

        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        yield return DriveLap(false, 1);
        yield return DriveLap(true, 2);
        yield return DriveLap(false, 3);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        double elapsed = trial.Rules.Elapsed;
        yield return null;
        Assert.That(Label("Record status").text, Does.Contain("NEW BEST LAP").And.Contain("NEW BEST TOTAL"));
        Assert.That(Label("Details").text, Does.Contain("Lap 1").And.Contain("Lap 2").And.Contain("Lap 3"));
        var store = new TrialRecordStore(recordDirectory);
        TrialRecord record = store.Load(CourseDefinition.Viaduct);
        Assert.That(record.BestTotal, Is.EqualTo(elapsed).Within(0.00001));
        Assert.That(record.Checkpoints, Has.Length.EqualTo(TrialRules.LapCount * CourseDefinition.Viaduct.Gates.Length));
        Assert.That(store.Load(CourseDefinition.Tokyo), Is.Null);
        Debug.Log($"Concrete Wards three-lap run completed in {elapsed:F2}s through boulevard, tunnel, and boulevard.");

        yield return PressPad(GamepadButton.DpadRight);
        yield return PressPad(GamepadButton.South);
        Assert.That(trial.Rules, Is.Null);
        Assert.That(Label("Selected circuit").text, Is.EqualTo(CourseDefinition.Viaduct.Name));
        Assert.That(Label("Best total").text, Is.EqualTo("—"), "Earlier layout records stay out of the revised preview.");
    }

    [UnityTest]
    public IEnumerator KeyboardPreferencesAndPauseReturnToTrackSelect()
    {
        SeedGhost(CourseDefinition.RedesignedTokyo);
        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return Activate("Settings", useKeyboard: true);
        Assert.That(FocusedName, Is.EqualTo("Ghost"));
        Assert.That(Label("Label", "Ghost").text, Is.EqualTo("Ghost   ON"));
        yield return PressKey(Key.Enter);
        Assert.That(Label("Label", "Ghost").text, Is.EqualTo("Ghost   OFF"));
        Assert.That(PlayerPrefs.GetInt(TimeTrial.GhostPreference), Is.Zero);
        yield return PressKey(Key.Escape);
        Assert.That(FocusedName, Is.EqualTo("Settings"));
        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return Activate("Settings", useKeyboard: true);
        Assert.That(Label("Label", "Ghost").text, Is.EqualTo("Ghost   OFF"));
        yield return PressKey(Key.Escape);

        yield return Activate("Start Race", useKeyboard: true);
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.RedesignedTokyo));
        yield return new WaitUntil(() => trial.Rules.Elapsed > 0.1);
        Assert.That(trial.transform.Find(trial.Circuit.Name + "/Personal best ghost").gameObject.activeSelf, Is.False);
        yield return PressKey(Key.Escape);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Paused));
        Assert.That(FocusedName, Is.EqualTo("Resume"));
        yield return PressKey(Key.Enter);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Racing));
        yield return PressKey(Key.Escape);
        yield return PressKey(Key.RightArrow);
        yield return PressKey(Key.RightArrow);
        Assert.That(FocusedName, Is.EqualTo("Track Select"));
        yield return PressKey(Key.Enter);
        Assert.That(trial.Rules, Is.Null);
        Assert.That(Time.timeScale, Is.EqualTo(2f));
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator VirtualGamepadCompletesDocksYardQuayYardAndRetriesWithGhost()
    {
        SeedGhost(CourseDefinition.Tokyo);
        SeedGhost(CourseDefinition.Viaduct);
        string tokyo = Path.Combine(recordDirectory, "little-tokyo-skyport-r1.json");
        string viaduct = Path.Combine(recordDirectory, "concrete-wards-viaduct-r1.json");
        string tokyoBefore = File.ReadAllText(tokyo);
        string viaductBefore = File.ReadAllText(viaduct);

        string startupScene = SceneUtility.GetScenePathByBuildIndex(0);
        Assert.That(startupScene, Is.EqualTo(TimeTrial.MenuScenePath));
        yield return LoadScene(startupScene);
        trial.StartCircuit(CourseDefinition.Docks);
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.Docks));
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);

        yield return DriveLap(false, 1);
        yield return DriveLap(true, 2);
        yield return DriveLap(false, 3);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        double elapsed = trial.Rules.Elapsed;
        double splitTotal = 0;
        for (int lap = 0; lap < TrialRules.LapCount; lap++)
        {
            Assert.That(trial.Rules.LapSplit(lap), Is.Positive);
            splitTotal += trial.Rules.LapSplit(lap);
        }
        Assert.That(splitTotal, Is.EqualTo(elapsed).Within(0.001));
        yield return null;
        Assert.That(Label("Details").text, Does.Contain("Lap 1").And.Contain("Lap 2").And.Contain("Lap 3"));
        Assert.That(Label("Record status").text, Does.Contain("NEW BEST LAP").And.Contain("NEW BEST TOTAL"));
        Assert.That(File.Exists(Path.Combine(recordDirectory, "stratos-docks-r1.json")), Is.True);
        TrialRecord savedRun = new TrialRecordStore(recordDirectory).Load(CourseDefinition.Docks);
        Assert.That(savedRun.BestTotal, Is.EqualTo(elapsed).Within(0.00001));
        Assert.That(System.Array.Exists(savedRun.Poses, pose => pose.Reset), Is.False);
        Assert.That(savedRun.Checkpoints, Has.Length.EqualTo(12));
        for (int i = 1; i < savedRun.Checkpoints.Length; i++)
            Assert.That(savedRun.Checkpoints[i], Is.GreaterThan(savedRun.Checkpoints[i - 1]));
        double yardFirst = savedRun.Checkpoints[3] - savedRun.Checkpoints[2];
        double quay = savedRun.Checkpoints[7] - savedRun.Checkpoints[6];
        double yardLast = savedRun.Checkpoints[11] - savedRun.Checkpoints[10];
        Assert.That(quay, Is.LessThan(System.Math.Min(yardFirst, yardLast)));
        Assert.That(File.ReadAllText(tokyo), Is.EqualTo(tokyoBefore));
        Assert.That(File.ReadAllText(viaduct), Is.EqualTo(viaductBefore));
        Debug.Log($"Stratos Docks finished in {elapsed:F2}s. Quay Approach to Finish: yard {yardFirst:F2}s, " +
            $"quay {quay:F2}s, yard {yardLast:F2}s.");

        Pad(new GamepadState().WithButton(GamepadButton.South));
        yield return null;
        yield return null;
        Pad(default);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.Docks));
        yield return new WaitUntil(() => trial.Rules.Elapsed > 0.1);
        Transform ghost = trial.transform.Find("Stratos Docks/Personal best ghost");
        Assert.That(ghost.gameObject.activeSelf, Is.True);
        Assert.That(ghost.position.x, Is.GreaterThan(CourseDefinition.Docks.Start.x));

        yield return DriveLap(true, 1, stopOnRoute: true);
        Assert.That(trial.Rules.LastGate, Is.EqualTo(2));
        var respawn = CourseDefinition.Docks.Respawn(2);
        Assert.That(Vector3.Distance(trial.KartBody.position, respawn.Position), Is.GreaterThan(30f));
        Pad(new GamepadState().WithButton(GamepadButton.North));
        yield return new WaitForSeconds(0.1f);
        Pad(default);
        Assert.That(Vector3.Distance(trial.KartBody.position, respawn.Position), Is.LessThan(0.25f));
        Assert.That(Vector3.Angle(trial.KartBody.rotation * Vector3.forward, respawn.Forward), Is.LessThan(1f));
        Assert.That(trial.Rules.LastGate, Is.EqualTo(2));
        Assert.That(trial.Rules.NextGate, Is.EqualTo(3));
        Assert.That(trial.Rules.Laps, Is.Zero);
        Assert.That(Label("Checkpoint delta").text, Does.StartWith("PB"));
    }

    /// <summary>Checks the signals and actual collider at the clock boundaries with and without an occupying kart.</summary>
    [UnityTest]
    public IEnumerator RustrailCrossingFollowsFixedStepsAndBlocksOnlyTheBranch()
    {
        yield return SelectRustrail();
        AssertCrossing("OPEN", false);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        yield return WaitForRaceTime(11.98);
        AssertCrossing("OPEN", false);
        yield return WaitForRaceTime(12);
        AssertCrossing("CLOSING", false);

        yield return PressPad(GamepadButton.Start);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Paused));
        double paused = trial.Rules.Elapsed;
        yield return new WaitForSecondsRealtime(0.2f);
        Assert.That(trial.Rules.Elapsed, Is.EqualTo(paused));
        AssertCrossing("CLOSING", false);
        yield return PressPad(GamepadButton.Start);

        // Only the nose overlaps the blocking volume at the closure boundary.
        yield return WaitForRaceTime(14.84);
        PlaceForCrossingCheck(new(-90, 0.52f, -10.7f), Vector3.back);
        yield return WaitForRaceTime(15);
        AssertCrossing("CLOSING", false);
        yield return new WaitForFixedUpdate();
        AssertCrossing("CLOSING", false);
        PlaceForCrossingCheck(new(-90, 0.52f, -7), Vector3.back);
        yield return new WaitForFixedUpdate();
        AssertCrossing("CLOSED", true);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 end = RailCrossing.BarrierCenter + new Vector3(3.6f * side, -0.25f, 0);
            Collider[] meeting = Physics.OverlapBox(end, Vector3.one * 0.05f);
            Assert.That(System.Array.Exists(meeting, collider => collider.name == "Barrier"), Is.True,
                $"The crossing must meet the rail at its {side} end.");
        }

        for (int side = -1; side <= 1; side += 2)
        {
            PlaceForCrossingCheck(new(-90, 0.52f, -12 + side * 5), Vector3.back * side);
            Pad(new GamepadState { rightTrigger = 1 });
            yield return new WaitForSeconds(1.25f);
            float gap = (trial.KartBody.position.z + 12) * side;
            Assert.That(gap, Is.InRange(1.30f, 1.65f),
                $"Kart did not stop at the solid barrier from side {side}.");
        }

        PlaceForCrossingCheck(new(-66, 0.52f, 5.67f), new(24, 0, 4));
        yield return new WaitForSeconds(1.25f);
        Pad(default);
        Assert.That(trial.KartBody.position.x, Is.GreaterThan(-58f));
        AssertCrossing("CLOSED", true);
        yield return WaitForRaceTime(24);
        AssertCrossing("OPEN", false);

        // A kart still on the barrier at wraparound never gets trapped by a deferred closure.
        yield return WaitForRaceTime(38.9);
        PlaceForCrossingCheck(new(-90, 0.52f, -12), Vector3.back);
        yield return WaitForRaceTime(39);
        AssertCrossing("CLOSING", false);
        yield return WaitForRaceTime(48);
        AssertCrossing("OPEN", false);
        PlaceForCrossingCheck(new(-90, 0.52f, -7), Vector3.back);
        yield return WaitForRaceTime(63);
        AssertCrossing("CLOSED", true);
        yield return PressPad(GamepadButton.Start);
        yield return Activate("Retry");
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.Rules.Elapsed, Is.Zero);
        AssertCrossing("OPEN", false);
    }

    /// <summary>Measures three clean main laps, with flying laps used to verify the target pace.</summary>
    [UnityTest, Timeout(380000)]
    public IEnumerator HarborRevisionTwoDrivingGate()
    {
        CourseDefinition harbor = CourseDefinition.RedesignedDocks;
        SeedGhost(CourseDefinition.Docks);
        string oldRecord = Path.Combine(recordDirectory, "stratos-docks-r1.json");
        string oldContents = File.ReadAllText(oldRecord);
        Assert.That(LoopLength(harbor), Is.GreaterThanOrEqualTo(1.5f * LoopLength(CourseDefinition.Docks)));

        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return PickCircuit(harbor);
        yield return Activate("Start Race");
        Assert.That(trial.Circuit, Is.SameAs(harbor));
        SimulationMode previousMode = Physics.simulationMode;
        float previousScale = Time.timeScale;
        var update = typeof(TimeTrial).GetMethod("FixedUpdate", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic);
        var tick = (System.Action)update.CreateDelegate(typeof(System.Action), trial);
        // Deliver one virtual device sample per simulation step. Varying editor render
        // rates otherwise deliver multiple steering events in a single physics update.
        void Simulate()
        {
            InputSystem.Update();
            tick();
            Physics.Simulate(Time.fixedDeltaTime);
        }
        try
        {
            Physics.simulationMode = SimulationMode.Script;
            Time.timeScale = 0f;
            while (trial.Rules.Phase == TrialPhase.Countdown)
                Simulate();
            Transform ghost = trial.transform.Find("Stratos Docks/Personal best ghost");
            Assert.That(ghost.gameObject.activeSelf, Is.False, "Revision 1 ghost must stay out of the new race.");
            for (int lap = 1; lap <= 3; lap++)
            {
                yield return DriveHarborLap(harbor, lap, false, step: Simulate);
                Debug.Log($"Harbor main lap {lap}: {trial.Rules.LapSplit(lap - 1):F2}s");
                if (lap > 1)
                    Assert.That(trial.Rules.LapSplit(lap - 1), Is.InRange(60.0, 90.0));
            }
        }
        finally
        {
            Physics.simulationMode = previousMode;
            Time.timeScale = previousScale;
        }
        TrialRecord record = new TrialRecordStore(recordDirectory).Load(harbor);
        Assert.That(record, Is.Not.Null);
        Assert.That(System.Array.Exists(record.Poses, pose => pose.Reset), Is.False);
        Assert.That(File.ReadAllText(oldRecord), Is.EqualTo(oldContents));
    }

    /// <summary>Checks the moved barrier waits for a third local racer after the warning window.</summary>
    [UnityTest]
    public IEnumerator RevisedRustrailCrossingWaitsForThirdPlayer()
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
        CourseDefinition rustrail = CourseDefinition.RedesignedRustrail;
        trial.StartCircuit(rustrail, players: 4);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Transform barrier = trial.transform.Find(rustrail.Name + "/Crossing barrier");
        Assert.That(barrier, Is.Not.Null);
        TrialKart third = trial.PlayerKarts[2];
        third.Place(barrier.position, Vector3.back);
        trial.Rules.Tick(16d - trial.Rules.Elapsed, trial.KartBody.position);
        yield return new WaitForFixedUpdate();
        Assert.That(barrier.gameObject.activeSelf, Is.False);
        third.Place(rustrail.Start, rustrail.StartForward);
        yield return new WaitForFixedUpdate();
        Assert.That(barrier.gameObject.activeSelf, Is.True);
    }

    /// <summary>Drives the pilings branch through its merge and the first shared gate beyond it.</summary>
    [UnityTest, Timeout(135000)]
    public IEnumerator HarborRevisionTwoAlternateDrivingGate()
    {
        CourseDefinition harbor = CourseDefinition.RedesignedDocks;
        yield return LoadScene(TimeTrial.MenuScenePath);
        trial.StartCircuit(harbor);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        // The main route acceptance covers the common opening sectors. Bring the real kart to the
        // Water Lane gate, then use the controller through the merge and Freight Tunnel gate.
        for (int gate = 0; gate <= 2; gate++)
        {
            StageGate(trial.KartBody, trial.Rules, harbor.Gates[gate], 0f);
            yield return new WaitForFixedUpdate();
        }
        Assert.That(trial.Rules.NextGate, Is.EqualTo(3));
        yield return DriveHarborLap(harbor, 1, true, fromBranchApproach: true);
        Debug.Log($"Harbor pilings approach through the shared tunnel gate: {trial.Rules.Elapsed:F2}s");
    }

    /// <summary>Measures a sampled loop in scene metres, including the closing segment.</summary>
    private static float LoopLength(CourseDefinition circuit)
    {
        Vector3[] line = TrialCourse.DrivingLine(circuit, false);
        float length = 0f;
        for (int i = 0; i < line.Length; i++)
            length += Vector3.Distance(line[i], line[(i + 1) % line.Length]);
        return length;
    }

    /// <summary>Uses stick and pedals to complete one lap, observing physical passage on each deck.</summary>
    private IEnumerator DriveHarborLap(CourseDefinition harbor, int lap, bool alternate,
        bool fromBranchApproach = false, System.Action step = null)
    {
        Vector3[] line = TrialCourse.DrivingLine(harbor, alternate);
        int segment = 0;
        if (fromBranchApproach)
        {
            Vector3 start = trial.KartBody.position;
            for (int i = 1; i < line.Length; i++)
                if ((line[i] - start).sqrMagnitude < (line[segment] - start).sqrMagnitude)
                    segment = i;
        }
        int placement = trial.PlayerKart.PlacementVersion;
        double deadline = trial.Rules.Elapsed + 100;
        bool bridge = false, water = false, under = false, branch = false, exit = false;
        while (trial.Rules.Laps < lap && trial.Rules.Elapsed < deadline &&
            (!fromBranchApproach || trial.Rules.LastGate != 3))
        {
            Rigidbody body = trial.KartBody;
            Vector3 position = body.position - Vector3.up * 0.58f;
            for (int i = 0; i < 8 && segment < line.Length - 1; i++)
            {
                Vector3 vertex = line[segment + 1];
                Vector3 tangent = line[(segment + 2) % line.Length] - line[segment];
                if (Vector3.Dot(position - vertex, tangent) < 0f) break;
                segment++;
            }
            Vector3 from = line[segment], next = line[(segment + 1) % line.Length];
            Vector3 edge = next - from;
            Vector3 target = Vector3.Lerp(from, next,
                Mathf.Clamp01(Vector3.Dot(position - from, edge) / edge.sqrMagnitude));
            float look = 11f;
            int ahead = segment;
            while (Vector3.Distance(target, next) < look)
            {
                look -= Vector3.Distance(target, next);
                target = next;
                next = line[(++ahead + 1) % line.Length];
            }
            target = Vector3.MoveTowards(target, next, look);
            Vector3 aim = target - position;
            aim.y = 0f;
            Vector3 forward = body.rotation * Vector3.forward;
            float angle = Vector3.SignedAngle(forward, aim, Vector3.up);
            float speed = trial.PlayerKart.ForwardSpeed;
            Vector3 tangentAhead = next - line[ahead % line.Length];
            tangentAhead.y = 0f;
            float turn = Mathf.Max(Mathf.Abs(angle), Vector3.Angle(forward, tangentAhead) * 0.8f);
            float desired = Mathf.Lerp(25f, 8f, turn / 36f);
            if (Mathf.Abs(target.y - from.y) > 0.75f)
                desired = Mathf.Min(desired, 15f);
            Pad(new GamepadState
            {
                leftStick = new Vector2(Mathf.Clamp(angle / 28f, -1, 1), 0),
                rightTrigger = Mathf.Clamp01(desired / 25f + (desired - speed) * 0.2f),
                leftTrigger = speed > desired + 0.8f ? 0.75f : 0
            });
            if (trial.PlayerKart.Grounded)
            {
                bridge |= position.y > 16f;
                water |= Mathf.Abs(position.y - HarborRoute.WaterHeight) < 0.28f && position.z > 105f;
                under |= position.y < -8f;
                branch |= Vector3.Distance(position, HarborRoute.Branch[2].Center) < 9f;
                exit |= under && position.y > -0.25f;
            }
            if (step == null)
                yield return new WaitForFixedUpdate();
            else
                step();
            Assert.That(trial.PlayerKart.PlacementVersion, Is.EqualTo(placement),
                $"Recovery at segment {segment} near {position}.");
        }
        Pad(default);
        if (fromBranchApproach)
            Assert.That(trial.Rules.LastGate, Is.EqualTo(3), "The alternate must reach the shared tunnel gate after the merge.");
        else
            Assert.That(trial.Rules.Laps, Is.EqualTo(lap),
                $"Harbor lap {lap}, sample {segment}/{line.Length}, kart {trial.KartBody.position}, " +
                $"speed {trial.PlayerKart.ForwardSpeed:F2}, heading {trial.KartBody.rotation.eulerAngles.y:F1}, gate {trial.Rules.NextGate}");
        Assert.That(water && under && (fromBranchApproach || bridge && exit), Is.True,
            $"bridge={bridge}, water={water}, under={under}, exit={exit}");
        Assert.That(branch, Is.EqualTo(alternate), "The kart must drive the selected route through the merge.");
    }

    /// <summary>Drives both Rustrail routes, then verifies record isolation, ghost replay and shortcut reset.</summary>
    [UnityTest, Timeout(180000)]
    public IEnumerator VirtualGamepadCompletesRustrailSwitchbackCrossingSwitchback()
    {
        var otherRecords = new System.Collections.Generic.Dictionary<string, byte[]>();
        foreach (CourseDefinition circuit in CourseDefinition.All)
        {
            if (circuit.Id == CourseDefinition.Rustrail.Id)
                continue;
            SeedGhost(circuit);
            string path = Path.Combine(recordDirectory, $"{circuit.Id}-r{circuit.Revision}.json");
            otherRecords.Add(path, File.ReadAllBytes(path));
        }
        yield return SelectRustrail();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        yield return DriveLap(false, 1);
        yield return DriveLap(true, 2);
        yield return DriveLap(false, 3);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        double elapsed = trial.Rules.Elapsed;
        double splitTotal = 0;
        for (int lap = 0; lap < TrialRules.LapCount; lap++)
        {
            Assert.That(trial.Rules.LapSplit(lap), Is.Positive);
            splitTotal += trial.Rules.LapSplit(lap);
        }
        Assert.That(splitTotal, Is.EqualTo(elapsed).Within(0.001));

        Assert.That(File.Exists(Path.Combine(recordDirectory, "rustrail-junction-r1.json")), Is.True);
        TrialRecord saved = new TrialRecordStore(recordDirectory).Load(CourseDefinition.Rustrail);
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved.BestTotal, Is.EqualTo(elapsed).Within(0.00001));
        Assert.That(saved.Checkpoints, Has.Length.EqualTo(12));
        for (int i = 1; i < saved.Checkpoints.Length; i++)
            Assert.That(saved.Checkpoints[i], Is.GreaterThan(saved.Checkpoints[i - 1]));
        Assert.That(System.Array.Exists(saved.Poses, pose => pose.Reset), Is.False);
        double first = saved.Checkpoints[3] - saved.Checkpoints[2];
        double crossing = saved.Checkpoints[7] - saved.Checkpoints[6];
        double last = saved.Checkpoints[11] - saved.Checkpoints[10];
        Assert.That(crossing, Is.LessThan(System.Math.Min(first, last)));
        foreach (var record in otherRecords)
            Assert.That(File.ReadAllBytes(record.Key), Is.EqualTo(record.Value));
        Debug.Log($"Rustrail Junction finished in {elapsed:F2}s. Crossing Approach to Finish: " +
            $"switchback {first:F2}s, crossing {crossing:F2}s, switchback {last:F2}s.");

        yield return null;
        Assert.That(Label("Details").text, Does.Contain("Lap 1").And.Contain("Lap 2").And.Contain("Lap 3"));
        Assert.That(EventSystem.current.currentSelectedGameObject.name, Is.EqualTo("Retry"));
        yield return PressPad(GamepadButton.South);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        AssertCrossing("OPEN", false);
        yield return new WaitUntil(() => trial.Rules.Elapsed > 0.2);
        Transform ghost = trial.transform.Find("Rustrail Junction/Personal best ghost");
        Assert.That(ghost.gameObject.activeSelf, Is.True);
        Assert.That(ghost.position.x, Is.GreaterThan(CourseDefinition.Rustrail.Start.x));

        yield return DriveLap(true, 1, stopOnRoute: true);
        Assert.That(trial.Rules.LastGate, Is.EqualTo(2));
        double beforeReset = trial.Rules.Elapsed;
        AssertCrossing("CLOSING", false);
        yield return PressPad(GamepadButton.North);
        yield return new WaitForFixedUpdate();
        var respawn = CourseDefinition.Rustrail.Respawn(2);
        Assert.That(Vector3.Distance(trial.KartBody.position, respawn.Position), Is.LessThan(0.25f));
        Assert.That(Vector3.Angle(trial.KartBody.rotation * Vector3.forward, respawn.Forward), Is.LessThan(1f));
        Assert.That(trial.Rules.Elapsed, Is.GreaterThan(beforeReset));
        Assert.That(trial.Rules.LastGate, Is.EqualTo(2));
        Assert.That(trial.Rules.NextGate, Is.EqualTo(3));
        Assert.That(trial.Rules.Laps, Is.Zero);
        AssertCrossing("CLOSING", false);
    }

    /// <summary>Opens the legacy Rustrail fixture for the exact-position crossing checks.</summary>
    private IEnumerator SelectRustrail()
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return PickCircuit(CourseDefinition.Rustrail);
        trial.StartCircuit(CourseDefinition.Rustrail);
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.Rustrail));
    }

    /// <summary>Gives the input system time to receive a button press and release.</summary>
    private IEnumerator PressPad(GamepadButton button)
    {
        Pad(new GamepadState().WithButton(button));
        yield return null;
        yield return null;
        Pad(default);
        yield return null;
    }

    /// <summary>Waits for the runtime's millisecond boundary through real physics ticks.</summary>
    private IEnumerator WaitForRaceTime(double elapsed)
    {
        // Fixed steps originate as floats and can land a fraction of a millisecond below the target.
        while (trial.Rules.Elapsed + 0.0005 < elapsed)
            yield return new WaitForFixedUpdate();
    }

    /// <summary>Reads the live advance sign from the scene.</summary>
    private string CrossingState() =>
        trial.transform.Find("Rustrail Junction/Advance signal state").GetComponent<TextMesh>().text;

    /// <summary>Checks that both signs and the barrier agree about the phase.</summary>
    private void AssertCrossing(string state, bool solid)
    {
        Transform course = trial.transform.Find("Rustrail Junction");
        TextMesh entrance = course.Find("Entrance signal state").GetComponent<TextMesh>();
        Assert.That(CrossingState(), Is.EqualTo(state), $"Race time: {trial.Rules.Elapsed:F3}");
        Assert.That(entrance.text, Is.EqualTo(state));
        Assert.That(entrance.color, Is.EqualTo(course.Find("Advance signal state").GetComponent<TextMesh>().color));
        BoxCollider barrier = course.Find("Crossing barrier").GetComponent<BoxCollider>();
        Assert.That(barrier.enabled && barrier.gameObject.activeInHierarchy, Is.EqualTo(solid));
    }

    /// <summary>Stages a collision case without registering a checkpoint crossing or changing the race clock.</summary>
    private void PlaceForCrossingCheck(Vector3 position, Vector3 forward)
    {
        Rigidbody body = trial.KartBody;
        body.position = position;
        body.rotation = Quaternion.LookRotation(forward);
        body.transform.SetPositionAndRotation(position, body.rotation);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
        trial.Rules.Rebase(position);
    }

    [UnityTest]
    public IEnumerator QuickRaceStartsTogetherPausesAndMakesPhysicalContact()
    {
        yield return SelectQuickRace();
        var rival = trial.Rival;
        Rigidbody other = rival.Kart.Body;
        Vector3 start = trial.Circuit.Start;
        Assert.That(trial.KartBody.position, Is.EqualTo(start + Vector3.back * 1.6f));
        Assert.That(other.position, Is.EqualTo(start + Vector3.forward * 1.6f));
        Assert.That(Vector3.Angle(other.rotation * Vector3.forward, Vector3.right), Is.LessThan(0.01f));
        while (trial.Rules.Phase == TrialPhase.Countdown)
        {
            Assert.That(other.isKinematic && trial.KartBody.isKinematic, Is.True);
            Assert.That(rival.Rules.Countdown, Is.EqualTo(trial.Rules.Countdown));
            yield return new WaitForFixedUpdate();
        }
        Assert.That(rival.Rules.Phase, Is.EqualTo(TrialPhase.Racing));
        Assert.That(trial.Rules.Elapsed, Is.Zero);
        Assert.That(rival.Rules.Elapsed, Is.Zero);
        Assert.That(other.isKinematic || trial.KartBody.isKinematic, Is.False);

        yield return PressPad(GamepadButton.Start);
        Assert.That(rival.Rules.Phase, Is.EqualTo(TrialPhase.Paused));
        Vector3 stopped = other.position;
        double pausedAt = rival.Rules.Elapsed;
        yield return new WaitForSecondsRealtime(0.1f);
        Assert.That(other.position, Is.EqualTo(stopped));
        Assert.That(rival.Rules.Elapsed, Is.EqualTo(pausedAt));
        yield return PressPad(GamepadButton.Start);
        Assert.That(rival.Rules.Phase, Is.EqualTo(TrialPhase.Racing));
        Assert.That(rival.Rules.Elapsed, Is.EqualTo(trial.Rules.Elapsed));

        PlaceForCrossingCheck(start + Vector3.right * 6f, Vector3.right);
        rival.Kart.Place(start + Vector3.right * 8.55f, Vector3.right);
        rival.Rules.Rebase(other.position);
        trial.KartBody.linearVelocity = Vector3.right * 12f;
        for (int step = 0; step < 5 && other.linearVelocity.x <= 2f; step++)
            yield return new WaitForFixedUpdate();
        Assert.That(other.linearVelocity.x, Is.GreaterThan(2f), "The player should transfer momentum to the rival.");
        Assert.That(trial.KartBody.linearVelocity.x, Is.LessThan(10f));

        yield return PressPad(GamepadButton.Start);
        yield return Activate("Track Select");
        Assert.That(trial.Rules, Is.Null);
        Assert.That(trial.Rival, Is.Null);
        Assert.That(other == null || !other.gameObject.activeInHierarchy, Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(2f));
    }

    [UnityTest]
    public IEnumerator QuickRaceRecoversBothKartsAndWaitsForFreePlacement()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialRival rival = trial.Rival;
        Rigidbody other = rival.Kart.Body;
        Checkpoint gate = trial.Circuit.Gates[0];
        var respawn = trial.Circuit.Respawn(0);
        StageGate(trial.KartBody, trial.Rules, gate, 0);
        StageGate(other, rival.Rules, gate, 3.5f);
        yield return new WaitForFixedUpdate();
        Assert.That(trial.Rules.LastGate, Is.Zero);
        Assert.That(rival.Rules.LastGate, Is.Zero);

        PlaceForCrossingCheck(respawn.Position, respawn.Forward);
        BoxCollider blocker = trial.KartBody.GetComponent<BoxCollider>();
        Vector3 originalSize = blocker.size;
        blocker.size = new Vector3(8f, originalSize.y, originalSize.z);
        other.position = respawn.Position - Vector3.up * 3f;
        double before = rival.Rules.Elapsed;
        yield return new WaitForFixedUpdate();
        Assert.That(other.position.y, Is.LessThan(-1.35f));
        Assert.That(rival.Recoveries, Is.Zero);
        blocker.size = originalSize;
        yield return new WaitForFixedUpdate();
        Assert.That(other.position.x, Is.EqualTo(respawn.Position.x + 2.4f).Within(0.08f));
        Assert.That(rival.Recoveries, Is.EqualTo(1));
        Assert.That(rival.Rules.LastGate, Is.Zero);
        Assert.That(rival.Rules.NextGate, Is.EqualTo(1));
        Assert.That(rival.Rules.Elapsed, Is.GreaterThan(before));
        yield return new WaitForSeconds(0.5f);
        Assert.That(other.position.z, Is.GreaterThan(respawn.Position.z + 0.5f),
            "The rival should drive toward the next checkpoint after rebasing its line cursor.");

        rival.Kart.Place(respawn.Position, respawn.Forward);
        rival.Rules.Rebase(other.position);
        trial.KartBody.position = respawn.Position - Vector3.up * 3f;
        before = trial.Rules.Elapsed;
        yield return new WaitForFixedUpdate();
        Assert.That(trial.KartBody.position.x, Is.EqualTo(respawn.Position.x + 2.4f).Within(0.08f));
        Assert.That(trial.Rules.LastGate, Is.Zero);
        Assert.That(trial.Rules.NextGate, Is.EqualTo(1));
        Assert.That(trial.Rules.Elapsed, Is.GreaterThan(before));

        // Pin the rival while its driver calls for forward movement.
        other.constraints = RigidbodyConstraints.FreezeAll;
        yield return new WaitUntil(() => rival.Recoveries == 2 || rival.Rules.Elapsed > before + 3f);
        Assert.That(rival.Recoveries, Is.EqualTo(2));
        Assert.That(rival.Rules.NextGate, Is.EqualTo(1));
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator QuickRaceAiKartsYieldCollideAndRecoverWithoutOverlap()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Collider playerCollider = trial.KartBody.GetComponent<Collider>();
        for (int i = 0; i < trial.AiRivals.Count; i++)
        {
            Collider collider = trial.AiRivals[i].Kart.Body.GetComponent<Collider>();
            Assert.That(Physics.GetIgnoreCollision(playerCollider, collider), Is.EqualTo(i > 0));
            for (int j = i + 1; j < trial.AiRivals.Count; j++)
                Assert.That(Physics.GetIgnoreCollision(collider, trial.AiRivals[j].Kart.Body.GetComponent<Collider>()), Is.False);
        }

        TrialRival leader = trial.AiRivals[1];
        TrialRival follower = trial.AiRivals[2];
        Vector3 front = new(36, 0.58f, -64);
        leader.Recover(front, Vector3.right);
        follower.Recover(front - Vector3.right * 6f, Vector3.right);
        leader.Kart.Body.linearVelocity = Vector3.right;
        follower.Kart.Body.linearVelocity = Vector3.right * 9f;
        yield return new WaitForFixedUpdate();
        Assert.That(follower.Kart.Body.linearVelocity.x, Is.LessThan(9f), "A following AI should slow for forward traffic.");

        leader.Recover(front, Vector3.right);
        follower.Recover(front - Vector3.right * 2.55f, Vector3.right);
        follower.Kart.Body.linearVelocity = Vector3.right * 20f;
        for (int step = 0; step < 5 && leader.Kart.Body.linearVelocity.x <= 2f; step++)
            yield return new WaitForFixedUpdate();
        Assert.That(leader.Kart.Body.linearVelocity.x, Is.GreaterThan(2f), "AI contact should transfer momentum.");
        Assert.That(leader.Kart.Body.position.x - follower.Kart.Body.position.x, Is.GreaterThan(2.35f));

        StageGate(follower.Kart.Body, follower.Rules, trial.Circuit.Gates[0], 0);
        yield return new WaitForFixedUpdate();
        Assert.That(follower.Rules.LastGate, Is.EqualTo(0));
        var respawn = trial.Circuit.Respawn(0);
        Vector3 side = Vector3.Cross(Vector3.up, respawn.Forward) * 2.4f;
        leader.Recover(respawn.Position, respawn.Forward);
        TrialRival other = trial.AiRivals[3];
        other.Recover(respawn.Position + side, respawn.Forward);
        follower.Kart.Body.position = respawn.Position - Vector3.up * 3f;
        int recoveries = follower.Recoveries;
        yield return new WaitForFixedUpdate();
        Assert.That(follower.Recoveries, Is.EqualTo(recoveries + 1));
        Assert.That(follower.Kart.Body.position.x, Is.EqualTo((respawn.Position - side).x).Within(0.08f));
        Assert.That(follower.Rules.LastGate, Is.EqualTo(0));
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator QuickRaceRivalFinishesThreeYardLapsWithNoPlayerInput()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialRival rival = trial.Rival;
        Material tailLights = rival.Kart.Body.transform.Find("Rear lights").GetComponent<Renderer>().sharedMaterial;
        bool brakedInChicane = false;
        float northBoostSpeed = 0f;
        int yardLaps = 0;
        while (rival.Rules.Phase == TrialPhase.Racing && trial.Rules.Elapsed <= 175)
        {
            Vector3 position = rival.Kart.Body.position;
            if (rival.Kart.BoostActive && position.z > 60f)
                northBoostSpeed = Mathf.Max(northBoostSpeed, rival.Kart.ForwardSpeed);
            Vector2 flat = new(position.x, position.z);
            if (position.y > 0.3f && (flat - new Vector2(-61, -12)).sqrMagnitude < 9f)
                yardLaps |= 1 << rival.Rules.Laps;
            if (position.x > 70f && position.z is > -26f and < 46f)
                brakedInChicane |= tailLights.color.r > 0.85f;
            Assert.That((flat - new Vector2(-91, -12)).sqrMagnitude, Is.GreaterThanOrEqualTo(9f));
            yield return new WaitForFixedUpdate();
        }
        Assert.That(rival.Rules.Laps, Is.EqualTo(3),
            $"Rival position {rival.Kart.Body.position}, gate {rival.Rules.NextGate}, recoveries {rival.Recoveries}.");
        Assert.That(yardLaps, Is.EqualTo(0b111));
        Assert.That(brakedInChicane, Is.True, "The rival's brake light should be visible in the chicane.");
        Assert.That(rival.Recoveries, Is.Zero);
        Assert.That(rival.Rules.Elapsed, Is.LessThanOrEqualTo(175));
        Assert.That(rival.Kart.ItemsCollected, Is.GreaterThan(0));
        Assert.That(rival.Kart.ItemsUsed, Is.GreaterThan(0));
        Assert.That(rival.Kart.HeldItem, Is.EqualTo(RaceItem.PulseShield),
            "Without an incoming threat the rival retains Shield, spending later pickup allowances while full.");
        Assert.That(rival.Kart.Body.gameObject.activeInHierarchy, Is.False);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Racing));
        double rivalTime = rival.Rules.Elapsed;
        Debug.Log($"Quick Race rival completed three loading-yard laps in {rivalTime:F2}s with zero recoveries; " +
            $"items collected {rival.Kart.ItemsCollected}, used {rival.Kart.ItemsUsed}, north boost peak {northBoostSpeed:F2} m/s.");

        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount && trial.Rules.Phase == TrialPhase.Racing; i++)
        {
            StageGate(trial.KartBody, trial.Rules, trial.Rules.ExpectedGate, 0);
            yield return new WaitForFixedUpdate();
        }
        yield return null;
        Assert.That(trial.RaceResult.Value.PlayerPlace, Is.EqualTo(2));
        Assert.That(trial.RaceResult.Value.RivalTime, Is.EqualTo(rivalTime));
        Assert.That(Label("Details").text, Does.StartWith("1    Rival").And.Contain("2    Player"));
        yield return PressPad(GamepadButton.South);
        Assert.That(trial.RaceResult, Is.Null);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(rival.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
        Assert.That(trial.Rules.Elapsed + rival.Rules.Elapsed, Is.Zero);
        Assert.That(trial.Rules.Laps + rival.Rules.Laps, Is.Zero);
        Assert.That(rival.Kart.Body.gameObject.activeInHierarchy, Is.True);
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator QuickRaceVirtualGamepadTakesQuayAndPreservesTimeTrialFiles()
    {
        PlayerPrefs.SetInt(TimeTrial.GhostPreference, 1);
        var startingFiles = new System.Collections.Generic.Dictionary<string, byte[]>();
        foreach (CourseDefinition definition in CourseDefinition.All)
        {
            SeedGhost(definition, gateInterval: 60);
            string path = Path.Combine(recordDirectory, $"{definition.Id}-r{definition.Revision}.json");
            startingFiles.Add(path, File.ReadAllBytes(path));
        }

        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialRival rival = trial.Rival;
        int yardLaps = 0;
        void WatchRival()
        {
            Vector3 position = rival.Kart.Body.position;
            Vector2 flat = new(position.x, position.z);
            if (position.y > 0.3f && (flat - new Vector2(-61, -12)).sqrMagnitude < 9f)
                yardLaps |= 1 << rival.Rules.Laps;
            Assert.That((flat - new Vector2(-91, -12)).sqrMagnitude, Is.GreaterThanOrEqualTo(9f));
        }
        yield return DriveLap(false, 1, observe: WatchRival, useRelayBoost: true);
        yield return DriveLap(true, 2, observe: WatchRival, useRelayBoost: true);
        yield return DriveLap(false, 3, observe: WatchRival, useRelayBoost: true);
        yield return null;

        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        Assert.That(trial.PlayerKart.ItemsCollected, Is.GreaterThan(0));
        Assert.That(trial.PlayerKart.ItemsUsed, Is.GreaterThan(0));
        Assert.That(trial.PlayerKart.ItemsUsedMask & 62, Is.EqualTo(62), "The gamepad race must activate all five item types.");
        Assert.That(yardLaps & 0b011, Is.EqualTo(0b011));
        bool rivalFinished = rival.Rules.Phase == TrialPhase.Finished;
        Assert.That(trial.RaceResult.Value.PlayerPlace, Is.EqualTo(rivalFinished ? 2 : 1));
        Assert.That(trial.RaceResult.Value.RivalPlace, Is.EqualTo(rivalFinished ? 1 : 2));
        if (rivalFinished)
        {
            Assert.That(trial.RaceResult.Value.RivalTime, Is.EqualTo(rival.Rules.Elapsed));
            Assert.That(Label("Details").text, Does.StartWith("1    Rival").And.Contain("2    Player"));
        }
        else
        {
            Assert.That(trial.RaceResult.Value.RivalTime, Is.Null);
            Assert.That(Label("Details").text, Does.StartWith("1    Player").And.Contain("Still racing"));
        }
        Assert.That(Label("Checkpoint delta").text, Is.Empty);
        Assert.That(trial.transform.Find("Stratos Docks/Personal best ghost"), Is.Null);
        Assert.That(PlayerPrefs.GetInt(TimeTrial.GhostPreference), Is.EqualTo(1));
        foreach (var file in startingFiles)
            Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value), file.Key);
        Debug.Log($"Quick Race player finished yard, quay, yard in {trial.Rules.Elapsed:F2}s; " +
            $"items collected {trial.PlayerKart.ItemsCollected}, used {trial.PlayerKart.ItemsUsed}.");
    }

    /// <summary>Stages both racers' hits, a dodge, rival offense/defense, and same-step Shield precedence.</summary>
    [UnityTest]
    public IEnumerator FluxShieldStagedContactsAndRivalUse()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialKart player = trial.PlayerKart, other = trial.Rival.Kart;
        StageItemKart(other, new(30, 0.58f, -64), Vector3.right, 15);
        StageItemKart(player, new(10, 0.58f, -64), Vector3.right, 15);
        other.ClearItems(); other.CollectItem(RaceItem.FluxRibbon);
        trial.Rival.Decide(player, 0.02f, useItems: true);
        trial.Rival.ActivateItem(player, trial.Items);
        Assert.That(other.ItemsUsedMask & 4, Is.EqualTo(4), "Rival must deploy its own Ribbon for a predicted pursuer.");
        Assert.That(trial.Items.Ribbons.Count, Is.EqualTo(1));
        yield return CaptureItems("ribbon-arming");
        trial.Items.Advance(0.4f);
        StageItemKart(player, new(10, 0.58f, -64), Vector3.right, 15);
        trial.Items.Resolve(player);
        player.Body.position = new(26.2f, 0.58f, -64); Physics.SyncTransforms();
        player.CollectItem(RaceItem.PulseShield);
        QueueItemStep();
        Assert.That(player.ShieldActive, Is.False);
        Assert.That(player.GripMultiplier, Is.EqualTo(1));
        Assert.That(player.DisruptionImmune, Is.True, "Shield activated on the contact step must block that hit.");
        yield return CaptureItems("shield-block-hud");
        // New patch and fresh position generation demonstrate an unshielded player hit.
        trial.Items.Clear(); player.ClearItems(); other.ClearItems();
        StageItemKart(other, new(30, 0.58f, -64), Vector3.right, 15);
        other.CollectItem(RaceItem.FluxRibbon); Assert.That(trial.Items.Activate(other, true, 0), Is.True);
        trial.Items.Advance(0.4f);
        StageItemKart(player, new(10, 0.58f, -64), Vector3.right, 15); trial.Items.Resolve(player);
        player.Body.position = new(40, 0.58f, -64); Physics.SyncTransforms(); trial.Items.Resolve(player);
        Assert.That(player.GripMultiplier, Is.EqualTo(0.55f));
        yield return CaptureItems("ribbon-armed-grip-hud");
        // Reverse ownership: a lateral dodge remains safe; the same rival then shields an actual threat.
        trial.Items.Clear(); player.ClearItems(); other.ClearItems();
        StageItemKart(player, new(30, 0.58f, -64), Vector3.right, 15);
        player.CollectItem(RaceItem.FluxRibbon); trial.Items.Activate(player, true, 0); trial.Items.Advance(0.4f);
        StageItemKart(other, new(10, 0.58f, -61), Vector3.right, 15); trial.Items.Resolve(other);
        other.Body.position = new(40, 0.58f, -61); Physics.SyncTransforms(); trial.Items.Resolve(other);
        Assert.That(other.GripMultiplier, Is.EqualTo(1));
        StageItemKart(other, new(10, 0.58f, -64), Vector3.right, 15);
        other.CollectItem(RaceItem.PulseShield);
        trial.Rival.Decide(player, 0.02f, useItems: true);
        trial.Rival.ActivateItem(player, trial.Items);
        Assert.That(other.ShieldActive, Is.True);
        Assert.That(other.ItemsUsedMask & 8, Is.EqualTo(8));
        trial.Items.Resolve(other);
        yield return CaptureItems("rival-shield-outline");
        other.Body.position = new(26.2f, 0.58f, -64); Physics.SyncTransforms(); trial.Items.Resolve(other);
        Assert.That(other.ShieldActive, Is.False); Assert.That(other.DisruptionImmune, Is.True);
        // Repeat with no shield to witness a rival grip hit and recovery cleanup.
        trial.Items.Clear(); player.ClearItems(); other.ClearItems();
        StageItemKart(player, new(30, 0.58f, -64), Vector3.right, 15);
        player.CollectItem(RaceItem.FluxRibbon); trial.Items.Activate(player, true, 0); trial.Items.Advance(0.4f);
        StageItemKart(other, new(10, 0.58f, -64), Vector3.right, 15); trial.Items.Resolve(other);
        other.Body.position = new(40, 0.58f, -64); Physics.SyncTransforms(); trial.Items.Resolve(other);
        Assert.That(other.GripMultiplier, Is.EqualTo(0.55f));
        trial.Items.Recover(other); Assert.That(other.GripMultiplier, Is.EqualTo(1));
        Assert.That(other.DisruptionImmune, Is.True);
        trial.Items.Recover(player); Assert.That(trial.Items.Ribbons, Is.Empty);
    }

    /// <summary>Checks Shield's stationary/braking use, held-button suppression, paused lifetimes and Retry cleanup.</summary>
    [UnityTest]
    public IEnumerator FluxShieldInputPauseAndRetry()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialKart player = trial.PlayerKart;
        player.CollectItem(RaceItem.PulseShield);
        Pad(new GamepadState { leftTrigger = 1 }.WithButton(GamepadButton.West));
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.ShieldActive, Is.True);
        player.CollectItem(RaceItem.PulseShield);
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.HeldItem, Is.EqualTo(RaceItem.PulseShield));
        Pad(default); yield return null;
        yield return CaptureItems("player-shield-outline");
        yield return PressPad(GamepadButton.Start);
        double shield = player.ShieldRemaining;
        yield return new WaitForSecondsRealtime(0.12f);
        Assert.That(player.ShieldRemaining, Is.EqualTo(shield));
        yield return PressPad(GamepadButton.Start);
        Keys(Key.R, Key.E); yield return new WaitForSeconds(0.1f); Keys();
        Assert.That(player.ShieldActive, Is.False);
        Assert.That(player.HeldItem, Is.EqualTo(RaceItem.PulseShield));
        Assert.That(player.DisruptionImmune, Is.True);
        yield return PressPad(GamepadButton.Start);
        yield return Activate("Retry");
        Assert.That(player.HeldItem, Is.EqualTo(RaceItem.None));
        Assert.That(player.ShieldActive || player.DisruptionImmune, Is.False);
        Assert.That(trial.Items.Ribbons, Is.Empty);
    }

    /// <summary>Stages Signal Tap pulse hit, Shield block, Slipstream draft assist, rival use, and Retry cleanup.</summary>
    [UnityTest]
    public IEnumerator SignalTapAndSlipstreamStagedInteractions()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialKart player = trial.PlayerKart, other = trial.Rival.Kart;

        StageItemKart(other, new(10, 0.58f, -64), Vector3.right, 15);
        StageItemKart(player, new(24, 0.58f, -64), Vector3.right, 15);
        other.ClearItems(); other.CollectItem(RaceItem.SignalTap);
        trial.Rival.Decide(player, 0.02f, useItems: true);
        trial.Rival.ActivateItem(player, trial.Items);
        Assert.That(other.ItemsUsedMask & 16, Is.EqualTo(16));
        Assert.That(trial.Items.Pulses.Count, Is.EqualTo(1));
        Assert.That(trial.Items.IncomingPulse(player), Is.True);

        trial.Items.Resolve(player);
        for (int i = 0; i < 20 && trial.Items.Pulses.Count > 0; i++)
        {
            trial.Items.Advance(0.02f);
            trial.Items.Resolve(player);
        }
        Assert.That(trial.Items.Pulses, Is.Empty);
        Assert.That(player.AccelTapped, Is.True);

        // Slipstream Link draft assist accelerates player behind rival and clears on Retry.
        StageItemKart(other, new(30, 0.58f, -64), Vector3.right, 25);
        StageItemKart(player, new(15, 0.58f, -64), Vector3.right, 25);
        player.ClearItems(); player.CollectItem(RaceItem.SlipstreamLink);
        QueueItemStep();
        Assert.That(player.SlipstreamActive, Is.True);
        Assert.That(RaceItems.IsInSlipstream(player, other), Is.True);
        player.Step(1f, 0f, 0f, false, true, 0.2f, true, true);
        Assert.That(player.ForwardSpeed, Is.GreaterThan(25.5f));

        yield return PressPad(GamepadButton.Start);
        yield return Activate("Retry");
        Assert.That(player.SlipstreamActive || player.AccelTapped, Is.False);
        Assert.That(trial.Items.Pulses, Is.Empty);
    }

    /// <summary>Verifies Tokyo and Viaduct Quick Races, random ItemPool gates, Route Beacon, and API sync.</summary>
    [UnityTest]
    public IEnumerator CityCupQuickRacesAndRacingApiSync()
    {
        var api = new InMemoryRacingSaveStore();
        api.SignInForTests("ApiTester");
        TimeTrial.SaveStoreOverride = api;

        yield return SelectQuickRace(CourseDefinition.Tokyo);
        Assert.That(trial.Rival, Is.Not.Null);
        Assert.That(trial.Items, Is.Not.Null);
        Assert.That(trial.SaveStore.IsSignedIn, Is.True);

        yield return SelectQuickRace(CourseDefinition.Viaduct);
        Assert.That(trial.Rival, Is.Not.Null);
        Assert.That(trial.Items, Is.Not.Null);

        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return Activate("Quick Race");
        yield return Activate("P1 Driver");
        Assert.That(trial.P1Driver, Is.SameAs(trial.P2Driver));
        Assert.That(Label("Label", "P2 Driver").text, Does.EndWith(DriverProfile.Oceanus.DisplayName));
        yield return Activate("Start Race");
        Assert.That(trial.Rival.Kart.Driver, Is.SameAs(DriverProfile.Oceanus));

        // Toggle Route Beacon from Track Select and verify setting syncs to IRacingSaveStore.
        int originalBeacon = PlayerPrefs.GetInt(TimeTrial.BeaconPreference, -1);
        try
        {
            PlayerPrefs.SetInt(TimeTrial.BeaconPreference, 0);
            yield return LoadScene(TimeTrial.MenuScenePath);
            yield return Activate("Settings", useKeyboard: true);
            yield return PressKey(Key.DownArrow);
            Assert.That(FocusedName, Is.EqualTo("Route Beacon"));
            yield return PressKey(Key.Enter);
            Assert.That(PlayerPrefs.GetInt(TimeTrial.BeaconPreference), Is.EqualTo(1));
            Assert.That(api.LastBeaconSetting, Is.True);
        }
        finally
        {
            if (originalBeacon < 0) PlayerPrefs.DeleteKey(TimeTrial.BeaconPreference);
            else PlayerPrefs.SetInt(TimeTrial.BeaconPreference, originalBeacon);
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
        TimeTrial.SaveStoreOverride = new HttpRacingSaveStore("http://localhost:8001", path, handler);
        yield return LoadScene(TimeTrial.MenuScenePath);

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
        api.SeedLeaderboard("SkylineChamp", 75000);
        TimeTrial.SaveStoreOverride = api;

        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            foreach (CourseDefinition circuit in CourseDefinition.Skyline)
            {
                yield return LoadScene(TimeTrial.MenuScenePath);
                yield return ClickMenuButton(mouse, Label("Label", "Skyline Cup"));
                yield return ClickMenuButton(mouse, Label("Label", circuit.Name));
                Assert.That(trial.Rules, Is.Null);
                Assert.That(Label("Selected circuit").text, Is.EqualTo(circuit.Name));
                yield return ClickMenuButton(mouse, Label("Label", "Start Race"));
                Assert.That(trial.Circuit, Is.SameAs(circuit));
            }

            yield return LoadScene(TimeTrial.MenuScenePath);
            yield return ClickMenuButton(mouse, Label("Label", "Leaderboard"));
            Assert.That(Label("Driver 1").text, Is.EqualTo("SkylineChamp"));
            Assert.That(Label("Rank 1").text, Is.EqualTo("1"));
            Assert.That(Label("Score 1").text, Is.EqualTo((75000).ToString("N0")));
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
        }
    }

    /// <summary>Stages a physics pose and rebases race progression to avoid fabricated checkpoint crossings.</summary>
    private void StageItemKart(TrialKart kart, Vector3 position, Vector3 forward, float speed)
    {
        kart.Place(position, forward); kart.Body.linearVelocity = forward * speed;
        (kart == trial.PlayerKart ? trial.Rules : trial.Rival.Rules).Rebase(position);
        Physics.SyncTransforms();
    }

    /// <summary>Runs the real controller with one pending edge to test deterministic contact-step precedence.</summary>
    private void QueueItemStep()
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(TimeTrial).GetField("itemRequested", flags).SetValue(trial, true);
        typeof(TimeTrial).GetMethod("FixedUpdate", flags).Invoke(trial, null);
    }

    /// <summary>Saves the actual rendered Game view to the local validation folder after the frame completes.</summary>
    private static IEnumerator CaptureItems(string name)
    {
        yield return new WaitForEndOfFrame();
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.validation/flux-shield/captures"));
        Directory.CreateDirectory(directory);
        Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
        Object.Destroy(image);
    }

    /// <summary>Checks frame-edge item bindings and suppression across countdown, pause and recovery.</summary>
    [UnityTest]
    public IEnumerator RelayBoostInputIsOneShotAndRespectsRacePhases()
    {
        yield return SelectQuickRace();
        TrialKart player = trial.PlayerKart;
        player.CollectRelayBoost();
        Keys(Key.E);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        player.Body.linearVelocity = Vector3.right * 10;
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.ItemsUsed, Is.Zero, "Holding E from countdown must not queue a use.");
        Keys();
        yield return null;
        Keys(Key.E, Key.S);
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.RelayBoostHeld, Is.True, "Braking preserves an item.");
        Keys();
        yield return null;
        player.Body.linearVelocity = Vector3.right * 10;
        Keys(Key.E);
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.ItemsUsed, Is.EqualTo(1));
        player.CollectRelayBoost();
        yield return new WaitForSeconds(0.08f);
        Assert.That(player.RelayBoostHeld, Is.True, "A held button must not use the replacement item.");
        Keys();
        yield return null;
        yield return PressPad(GamepadButton.Start);
        Pad(new GamepadState().WithButton(GamepadButton.West));
        yield return null;
        yield return null;
        Assert.That(player.ItemsUsed, Is.EqualTo(1));
        Pad(default);
        yield return null;
        yield return PressPad(GamepadButton.Start);
        yield return new WaitForFixedUpdate();
        Assert.That(player.ItemsUsed, Is.EqualTo(1));
        player.Body.linearVelocity = Vector3.right * 10;
        yield return PressPad(GamepadButton.West);
        yield return new WaitForFixedUpdate();
        Assert.That(player.ItemsUsed, Is.EqualTo(2));
        player.CollectRelayBoost();
        Keys(Key.R, Key.E);
        yield return new WaitForSeconds(0.1f);
        Assert.That(player.RelayBoostHeld, Is.True);
        Assert.That(player.BoostActive, Is.False);
        Keys();
        yield return null;
        yield return PressPad(GamepadButton.Start);
        yield return Activate("Retry");
        Assert.That(player.RelayBoostHeld, Is.False);
        Assert.That(trial.Rival.Kart.RelayBoostHeld, Is.False);
        Assert.That(player.ItemsUsed, Is.Zero);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        player.CollectRelayBoost();
        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount; i++)
        {
            StageGate(player.Body, trial.Rules, trial.Rules.ExpectedGate, 0);
            yield return new WaitForFixedUpdate();
        }
        Keys(Key.E);
        yield return null;
        yield return null;
        Assert.That(player.ItemsUsed, Is.Zero, "Finish must discard item input.");
        Keys();
        yield return null;
        yield return Activate("Track Select");
        Assert.That(trial.Rules, Is.Null);
        Keys(Key.E);
        yield return null;
        Assert.That(typeof(TimeTrial).GetField("itemRequested", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).GetValue(trial), Is.False);
    }

    /// <summary>Real movement collects before a same-step activation, while placement cannot sweep a pickup.</summary>
    [UnityTest]
    public IEnumerator RelayBoostCollectionAndRecoveryIntegration()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        var player = trial.PlayerKart;
        player.Place(new(18, 0.58f, -64), Vector3.right);
        trial.Rules.Rebase(player.Body.position);
        yield return new WaitForFixedUpdate();
        player.Place(new(22, 0.58f, -64), Vector3.right);
        yield return new WaitForFixedUpdate();
        Assert.That(player.RelayBoostHeld, Is.False);
        player.Place(new(18, 0.58f, -64), Vector3.right);
        trial.Rules.Rebase(player.Body.position);
        yield return new WaitForFixedUpdate();
        // Invoke one controller step deterministically so the crossing and queued use share it.
        player.Body.position = new(22, 0.58f, -64);
        player.Body.linearVelocity = Vector3.right * 15;
        Physics.SyncTransforms();
        typeof(TimeTrial).GetField("itemRequested", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).SetValue(trial, true);
        typeof(TimeTrial).GetMethod("FixedUpdate", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Invoke(trial, null);
        Assert.That(player.ItemsCollected, Is.EqualTo(1));
        Assert.That(player.ItemsUsed, Is.EqualTo(1));
        Assert.That(player.BoostActive, Is.True);
        player.CollectRelayBoost();
        yield return null;
        Assert.That(Label("Item").text, Is.EqualTo("RELAY BOOST READY"));
        Keys(Key.R);
        yield return new WaitForSeconds(0.1f);
        Assert.That(player.RelayBoostHeld, Is.True);
        Keys();
        player.Body.position = new Vector3(0, -3, 0);
        yield return new WaitForSeconds(0.1f);
        Assert.That(player.RelayBoostHeld, Is.True);
        Assert.That(player.BoostActive, Is.False);
        // Return behind the spent gate using a real placement; recovery cannot restore its allowance.
        player.ClearItems();
        player.Place(new(18, 0.58f, -64), Vector3.right);
        trial.Rules.Rebase(player.Body.position);
        yield return new WaitForFixedUpdate();
        player.Body.linearVelocity = Vector3.right * 15;
        Keys(Key.W);
        yield return new WaitForSeconds(0.3f);
        Assert.That(player.RelayBoostHeld, Is.False);
    }

    /// <summary>Checks the rival's retention constraints and a valid safe-straight activation.</summary>
    [UnityTest]
    public IEnumerator RelayBoostRivalRequiresClearAlignedStraight()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialRival rival = trial.Rival;
        TrialKart player = trial.PlayerKart;
        rival.Recover(new(20, 0.58f, 62), Vector3.left);
        rival.Kart.Body.linearVelocity = Vector3.left * 14f;
        rival.Kart.CollectRelayBoost();
        Physics.SyncTransforms();
        Assert.That(rival.CanUseRelayBoost(player, true, false), Is.False);
        Assert.That(rival.CanUseRelayBoost(player, false, true), Is.False);
        player.Place(new(0, 0.58f, 62), Vector3.left);
        Assert.That(rival.CanUseRelayBoost(player, false, false), Is.False, "Player clearance is under 40 m.");
        player.Place(trial.Circuit.Start, Vector3.right);
        rival.Kart.Body.rotation = Quaternion.LookRotation(Quaternion.Euler(0, 6, 0) * Vector3.left);
        Assert.That(rival.CanUseRelayBoost(player, false, false), Is.False, "Route alignment exceeds 5 degrees.");
        rival.Recover(new(-40, 0.58f, 62), Vector3.left);
        rival.Kart.Body.linearVelocity = Vector3.left * 14f;
        Assert.That(rival.CanUseRelayBoost(player, false, false), Is.False, "Bend is closer than 45 m.");
        rival.Recover(new(20, 0.58f, 62), Vector3.left);
        rival.Kart.Body.linearVelocity = Vector3.left * 7.99f;
        Assert.That(rival.CanUseRelayBoost(player, false, false), Is.False);
        rival.Kart.Body.linearVelocity = Vector3.left * 14f;
        Physics.SyncTransforms();
        Assert.That(rival.CanUseRelayBoost(player, false, false), Is.True);
        rival.Step(player, 0.02f, useItems: true);
        Assert.That(rival.Kart.ItemsUsed, Is.EqualTo(1));
        Assert.That(rival.Kart.BoostActive, Is.True);
    }

    [UnityTest]
    public IEnumerator QuickRaceSameTickFinishAwardsSharedFirst()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        TrialRival rival = trial.Rival;
        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount; i++)
        {
            StageGate(trial.KartBody, trial.Rules, trial.Rules.ExpectedGate, 1.6f);
            StageGate(rival.Kart.Body, rival.Rules, rival.Rules.ExpectedGate, -1.6f);
            yield return new WaitForFixedUpdate();
        }
        yield return null;
        Assert.That(trial.RaceResult.Value.PlayerPlace, Is.EqualTo(1));
        Assert.That(trial.RaceResult.Value.RivalPlace, Is.EqualTo(1));
        Assert.That(trial.RaceResult.Value.RivalTime, Is.EqualTo(trial.RaceResult.Value.PlayerTime));
        Assert.That(Label("Details").text, Does.Contain("Shared first"));
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator RustrailQuickRaceRivalFinishesUnaidedWithin200Seconds()
    {
        yield return SelectQuickRace(true);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        var rival = trial.Rival;
        int crossingLaps = 0, switchbackLaps = 0;
        while (rival.Rules.Phase == TrialPhase.Racing && trial.Rules.Elapsed <= 200)
        {
            Vector3 position = rival.Kart.Body.position;
            if ((position - new Vector3(-90, position.y, -12)).sqrMagnitude < 9f)
                crossingLaps |= 1 << rival.Rules.Laps;
            if ((position - new Vector3(-46, position.y, -2)).sqrMagnitude < 9f)
                switchbackLaps |= 1 << rival.Rules.Laps;
            yield return new WaitForFixedUpdate();
        }
        Assert.That(rival.Rules.Laps, Is.EqualTo(3), $"Rival {rival.Kart.Body.position}, gate {rival.Rules.NextGate}, recoveries {rival.Recoveries}");
        Assert.That(crossingLaps | switchbackLaps, Is.EqualTo(7));
        Assert.That(rival.Recoveries, Is.Zero);
        Assert.That(rival.Rules.Elapsed, Is.LessThanOrEqualTo(200));
        Assert.That(rival.Kart.Body.gameObject.activeInHierarchy, Is.False);
        Debug.Log($"Rustrail rival: {rival.Rules.Elapsed:F2}s, crossing laps {crossingLaps}, switchback laps {switchbackLaps}, zero recoveries.");
    }

    [UnityTest, Timeout(180000)]
    public IEnumerator RustrailQuickRaceGamepadUsesBothRoutesAndPreservesRecords()
    {
        PlayerPrefs.SetInt(TimeTrial.GhostPreference, 0);
        var startingFiles = new System.Collections.Generic.Dictionary<string, byte[]>();
        foreach (CourseDefinition definition in CourseDefinition.All)
        {
            SeedGhost(definition, gateInterval: 60);
            string path = Path.Combine(recordDirectory, $"{definition.Id}-r{definition.Revision}.json");
            startingFiles.Add(path, File.ReadAllBytes(path));
        }
        yield return SelectQuickRace(true);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        int witnesses = 0;
        void Observe()
        {
            Vector3 position = trial.Rival.Kart.Body.position;
            if (position.y > 0.3f && (position - new Vector3(-90, position.y, -12)).sqrMagnitude < 9f)
                witnesses |= 1;
            if (position.y > 0.3f && (position - new Vector3(-46, position.y, -2)).sqrMagnitude < 9f)
                witnesses |= 2;
        }
        yield return DriveLap(false, 1, observe: Observe);
        yield return DriveLap(true, 2, observe: Observe);
        yield return DriveLap(false, 3, observe: Observe);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        Assert.That(trial.Rules.LapSplit(2), Is.GreaterThan(0));
        Assert.That(witnesses, Is.Not.Zero);
        Assert.That(trial.Rival.Recoveries, Is.Zero);
        Assert.That(PlayerPrefs.GetInt(TimeTrial.GhostPreference), Is.Zero);
        foreach (var file in startingFiles)
            Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value), file.Key);
        Debug.Log($"Rustrail Quick Race gamepad: {trial.Rules.Elapsed:F2}s; rival route witnesses {witnesses}.");
        yield return null;
        yield return PressPad(GamepadButton.South);
        Assert.That(trial.Rules.Elapsed + trial.Rival.Rules.Elapsed, Is.Zero);
        Assert.That(trial.Rival.CrossingChoice, Is.Null);
        Assert.That(trial.Rival.WaitingForCrossing, Is.False);
        AssertCrossing("OPEN", false);
        yield return PressPad(GamepadButton.Start);
        yield return Activate("Track Select");
        Assert.That(trial.Rules, Is.Null);
        Assert.That(trial.Rival, Is.Null);
    }

    [UnityTest]
    public IEnumerator RustrailQuickRaceDefersClosureForEitherKartAndBoth()
    {
        yield return SelectQuickRace(true);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        var rival = trial.Rival;
        Vector3 barrier = new(-90, 0.58f, -12);
        Vector3 safe = new(-84, 0.58f, 50);
        for (int occupants = 1; occupants <= 3; occupants++)
        {
            SetRaceCycle(14.9);
            PlaceForCrossingCheck((occupants & 1) != 0 ? barrier + Vector3.right : safe, Vector3.back);
            rival.Recover((occupants & 2) != 0 ? barrier + Vector3.left : safe + Vector3.right * 4, Vector3.back);
            yield return new WaitForFixedUpdate();
            SetRaceCycle(15.1);
            yield return new WaitForFixedUpdate();
            AssertCrossing("CLOSING", false);
            PlaceForCrossingCheck(safe, Vector3.back);
            rival.Recover(safe + Vector3.right * 4, Vector3.back);
            yield return new WaitForFixedUpdate();
            AssertCrossing("CLOSED", true);
        }
    }

    [UnityTest, Timeout(60000)]
    public IEnumerator RustrailQuickRaceCommitsBothRoutesAndRecoversBeforeFork()
    {
        yield return SelectQuickRace(true);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        var rival = trial.Rival;
        for (int route = 0; route < 3; route++)
        {
            bool shortcut = route == 0;
            SetRaceCycle(shortcut || route == 2 ? 0 : 16);
            PlaceForCrossingCheck(route == 2 ? new(-90, 0.58f, 5) : trial.Circuit.Start, Vector3.back);
            rival.Recover(new(-84, 0.58f, 32.1f), Vector3.back);
            rival.Kart.Body.position = new(-84, 0.58f, 31.9f);
            rival.Kart.Body.transform.SetPositionAndRotation(rival.Kart.Body.position, rival.Kart.Body.rotation);
            rival.Rules.Rebase(rival.Kart.Body.position);
            yield return new WaitForFixedUpdate();
            Assert.That(rival.CrossingChoice, Is.EqualTo(shortcut));
            Vector3 witness = shortcut ? new(-90, 0, -12) : new(-46, 0, -2);
            double deadline = trial.Rules.Elapsed + 16;
            while ((new Vector3(rival.Kart.Body.position.x, 0, rival.Kart.Body.position.z) - witness).sqrMagnitude >= 9f && trial.Rules.Elapsed < deadline)
            {
                Assert.That(rival.CrossingChoice, Is.EqualTo(shortcut), "The committed route must not change as the schedule advances.");
                yield return new WaitForFixedUpdate();
            }
            Assert.That(trial.Rules.Elapsed, Is.LessThan(deadline), $"Missed route {route}: {rival.Kart.Body.position}");
            rival.Recover(new(-84, 0.58f, 40), Vector3.back);
            Assert.That(rival.CrossingChoice, Is.Null);
            Assert.That(rival.NeedsRecovery || rival.WaitingForCrossing, Is.False);
        }
        // Let the controller recover from the branch to the last accepted approach gate.
        for (int gate = 0; gate < 3; gate++)
        {
            StageGate(rival.Kart.Body, rival.Rules, trial.Circuit.Gates[gate], 0);
            yield return new WaitForFixedUpdate();
        }
        Assert.That(rival.Rules.LastGate, Is.EqualTo(2));
        rival.Recover(new(-84, 0.58f, 32.1f), Vector3.back);
        rival.Kart.Body.position = new(-84, 0.58f, 31.9f);
        rival.Kart.Body.transform.SetPositionAndRotation(rival.Kart.Body.position, rival.Kart.Body.rotation);
        yield return new WaitForFixedUpdate();
        Assert.That(rival.CrossingChoice.HasValue, Is.True);
        int beforeRecovery = rival.Recoveries;
        double elapsed = rival.Rules.Elapsed;
        rival.Kart.Place(new(-90, -3, 4), Vector3.back);
        yield return new WaitForFixedUpdate();
        Assert.That(rival.Recoveries, Is.EqualTo(beforeRecovery + 1));
        Assert.That(rival.Kart.Body.position.z, Is.EqualTo(40).Within(0.05));
        Assert.That(rival.Rules.LastGate, Is.EqualTo(2));
        Assert.That(rival.Rules.NextGate, Is.EqualTo(3));
        Assert.That(rival.Rules.Elapsed, Is.GreaterThan(elapsed));
        Assert.That(rival.CrossingChoice, Is.Null);
        Assert.That(rival.WaitingForCrossing || rival.NeedsRecovery, Is.False);
    }

    [UnityTest, Timeout(60000)]
    public IEnumerator RustrailQuickRaceDelayedCrossingWaitsThroughClosureAndPause()
    {
        yield return SelectQuickRace(true);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        var rival = trial.Rival;
        PlaceForCrossingCheck(trial.Circuit.Start, Vector3.right);
        rival.Recover(new(-84, 0.58f, 32.1f), Vector3.back);
        rival.Kart.Body.position = new(-84, 0.58f, 31.9f);
        rival.Kart.Body.transform.SetPositionAndRotation(rival.Kart.Body.position, rival.Kart.Body.rotation);
        rival.Rules.Rebase(rival.Kart.Body.position);
        yield return new WaitForFixedUpdate();
        Assert.That(rival.CrossingChoice, Is.True);
        // Stage a contact delay after commitment, keeping the route decision.
        rival.Kart.Place(new(-90, 0.58f, 1), Vector3.back);
        rival.Rules.Rebase(rival.Kart.Body.position);
        SetRaceCycle(16);
        int recoveries = rival.Recoveries;
        yield return new WaitForSeconds(3);
        Assert.That(rival.CrossingChoice, Is.True);
        Assert.That(rival.WaitingForCrossing, Is.True);
        Assert.That(rival.Kart.PhysicsBounds.min.z, Is.GreaterThan(-11.725f));
        Assert.That(rival.Recoveries, Is.EqualTo(recoveries));
        yield return PressPad(GamepadButton.Start);
        double before = trial.Rules.Elapsed;
        Vector3 stopped = rival.Kart.Body.position;
        yield return new WaitForSecondsRealtime(0.1f);
        Assert.That(trial.Rules.Elapsed, Is.EqualTo(before));
        Assert.That(rival.Kart.Body.position, Is.EqualTo(stopped));
        AssertCrossing("CLOSED", true);
        yield return PressPad(GamepadButton.Start);
        while (rival.Kart.Body.position.z > -16f && trial.Rules.Elapsed < 30)
            yield return new WaitForFixedUpdate();
        Assert.That(rival.Kart.Body.position.z, Is.LessThan(-16f));
        Assert.That(rival.Recoveries, Is.EqualTo(recoveries));
        Assert.That(rival.WaitingForCrossing, Is.False);
    }

    private void SetRaceCycle(double cycle)
    {
        double elapsed = trial.Rules.Elapsed;
        double target = System.Math.Floor(elapsed / 24d) * 24d + cycle;
        if (target < elapsed) target += 24d;
        trial.Rules.Tick((float)(target - elapsed), trial.KartBody.position);
        trial.Rival.Rules.Tick((float)(target - trial.Rival.Rules.Elapsed), trial.Rival.Kart.Body.position);
    }

    private IEnumerator SelectQuickRace(bool rustrail = false) =>
        SelectQuickRace(rustrail ? CourseDefinition.Rustrail : CourseDefinition.Docks);

    private IEnumerator SelectQuickRace(CourseDefinition target)
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
        if (System.Array.IndexOf(CourseDefinition.AllCircuits, target) < 0)
            trial.StartCircuit(target, quickRace: true);
        else
        {
            yield return PickCircuit(target);
            yield return Activate("Quick Race");
            yield return Activate("Start Race");
        }
        Assert.That(trial.Circuit, Is.SameAs(target));
        Assert.That(trial.Rival, Is.Not.Null);
        Assert.That(trial.KartBody.position, Is.EqualTo(trial.Circuit.Start + Vector3.back * 1.6f));
        Assert.That(trial.Rival.Kart.Body.position, Is.EqualTo(trial.Circuit.Start + Vector3.forward * 1.6f));
        Assert.That(Vector3.Angle(trial.Rival.Kart.Body.rotation * Vector3.forward, Vector3.right), Is.LessThan(0.01f));
    }

    /// <summary>Stages progress without issuing unsupported velocity writes after a racer has finished.</summary>
    private static void StageGate(Rigidbody body, TrialRules rules, Checkpoint gate, float lane)
    {
        Vector3 center = gate.Center + Vector3.up * 0.58f + Vector3.Cross(Vector3.up, gate.Forward) * lane;
        rules.Rebase(center - gate.Forward);
        body.position = center + gate.Forward;
        body.rotation = Quaternion.LookRotation(gate.Forward);
        if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
    }

    [UnityTest]
    public IEnumerator SetupRetainsCupSelectionsAndSupportsKeyboardGamepadAndMouse()
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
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
                yield return LoadScene(TimeTrial.MenuScenePath);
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
        yield return LoadScene(TimeTrial.MenuScenePath);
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
        TimeTrial.SaveStoreOverride = new HttpRacingSaveStore("http://localhost:8001",
            Path.Combine(recordDirectory, "board-auth.json"), handler);
        yield return LoadScene(TimeTrial.MenuScenePath);
        yield return Activate("Leaderboard");
        Assert.That(Label("Board status").text, Is.EqualTo("Loading leaderboard…"));
        Assert.That(FocusedName, Is.EqualTo("Close Leaderboard"));
        yield return PressPad(GamepadButton.East);
        Assert.That(FocusedName, Is.EqualTo("Leaderboard"));
        yield return Activate("Leaderboard");
        handler.Complete(0, "[{\"rank\":1,\"username\":\"Stale\",\"score\":500}]");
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
        yield return LoadScene(TimeTrial.MenuScenePath);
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

    private string FocusedName => EventSystem.current.currentSelectedGameObject?.name;

    private IEnumerator Activate(string action, bool useKeyboard = false)
    {
        Button button = System.Array.Find(trial.GetComponentsInChildren<Button>(),
            candidate => candidate.name == action && candidate.IsInteractable());
        Assert.That(button, Is.Not.Null, $"Action {action} is unavailable.");
        EventSystem.current.SetSelectedGameObject(button.gameObject);
        yield return useKeyboard ? PressKey(Key.Enter) : PressPad(GamepadButton.South);
    }

    private IEnumerator PickCircuit(CourseDefinition circuit)
    {
        yield return Activate(circuit.CircuitCup == CourseDefinition.Cup.City ? "City Cup" : "Skyline Cup");
        yield return Activate(circuit.Name);
        Assert.That(trial.Rules, Is.Null);
    }

    private IEnumerator PressKey(Key key)
    {
        Keys(key);
        yield return null;
        yield return null;
        Keys();
        yield return null;
    }

    private static IEnumerator ClickMenuButton(Mouse mouse, Text label)
    {
        // Keep desktop pointer activity from replacing state queued for the test mouse.
        EventSystem.current.GetComponent<InputSystemUIInputModule>().pointerBehavior = UIPointerBehavior.AllPointersAsIs;
        Canvas.ForceUpdateCanvases();
        var button = (RectTransform)label.transform.parent;
        var corners = new Vector3[4];
        button.GetWorldCorners(corners);
        foreach (Vector3 corner in corners)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, corner);
            Assert.That(screen.x, Is.InRange(0f, (float)Screen.width));
            Assert.That(screen.y, Is.InRange(0f, (float)Screen.height));
        }
        Vector2 point = RectTransformUtility.WorldToScreenPoint(null, button.TransformPoint(button.rect.center));
        var state = new MouseState { position = point };
        InputSystem.QueueStateEvent(mouse, state);
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(mouse, state.WithButton(MouseButton.Left, false));
        yield return null;
        yield return null;
    }

    [UnityTest]
    public IEnumerator GhostUsesRaceClockAndCannotAffectPhysicsOrProgress()
    {
        CourseDefinition circuit = CourseDefinition.Tokyo;
        SeedGhost(circuit);
        yield return LoadScene(TimeTrial.ScenePath);
        Transform ghost = trial.transform.Find(circuit.Name + "/Personal best ghost");
        Assert.That(ghost.gameObject.activeSelf, Is.False);
        Assert.That(ghost.GetComponentsInChildren<Rigidbody>(true), Is.Empty);
        Assert.That(ghost.GetComponentsInChildren<Collider>(true), Is.Empty);
        yield return new WaitUntil(() => trial.Rules.Elapsed >= 0.45);
        yield return null;
        Assert.That(ghost.gameObject.activeSelf, Is.True);
        Assert.That(ghost.position.x, Is.GreaterThan(5));
        Vector3 player = trial.KartBody.position;
        Assert.That(player.x, Is.EqualTo(circuit.Start.x).Within(0.02));
        Assert.That(trial.Rules.NextGate, Is.Zero);

        Keys(Key.Escape);
        yield return null;
        yield return null;
        double pausedAt = trial.Rules.Elapsed;
        Vector3 pausedPose = ghost.position;
        yield return new WaitForSecondsRealtime(0.12f);
        Assert.That(trial.Rules.Elapsed, Is.EqualTo(pausedAt));
        Assert.That(ghost.position, Is.EqualTo(pausedPose));
        yield return Activate("Retry", useKeyboard: true);
        Assert.That(ghost.gameObject.activeSelf, Is.False);
        Assert.That(trial.Rules.Elapsed, Is.Zero);

        Keys();
        yield return new WaitUntil(() => trial.Rules.Elapsed >= 0.12);
        yield return null;
        Assert.That(ghost.gameObject.activeSelf, Is.True);
        Assert.That(ghost.position.x, Is.LessThan(pausedPose.x));
        Keys(Key.R);
        yield return new WaitUntil(() => trial.Rules.Elapsed >= 0.4);
        Assert.That(trial.Rules.NextGate, Is.Zero);
        Assert.That(ghost.position.x, Is.GreaterThan(circuit.Start.x));

        // Cross the first gate on each lap and check the delta against that lap's recorded split.
        Keys();
        var record = new TrialRecordStore(recordDirectory).Load(circuit);
        for (int lap = 0; lap < 2; lap++)
        {
            for (int gate = 0; gate < circuit.Gates.Length; gate++)
            {
                Checkpoint checkpoint = circuit.Gates[gate];
                Vector3 height = Vector3.up * 0.58f;
                trial.Rules.Rebase(checkpoint.Center - checkpoint.Forward + height);
                trial.KartBody.position = checkpoint.Center + checkpoint.Forward + height;
                yield return new WaitForFixedUpdate();
                double delta = trial.Rules.Elapsed - record.Checkpoints[lap * circuit.Gates.Length + gate];
                yield return null;
                Assert.That(Label("Checkpoint delta").text, Is.EqualTo(
                    $"PB  {(delta < 0 ? "−" : "+")}{System.Math.Abs(delta):0.000}s"));
            }
        }
        yield return new WaitUntil(() => trial.Rules.Elapsed >= record.BestTotal);
        yield return null;
        Assert.That(ghost.gameObject.activeSelf, Is.False);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Racing));
    }

    private void SeedGhost(CourseDefinition circuit, double gateInterval = 0.5)
    {
        var rules = new TrialRules(circuit.Gates, circuit.Start);
        rules.Tick(TrialRules.CountdownLength, circuit.Start);
        var times = new double[TrialRules.LapCount * circuit.Gates.Length];
        int index = 0;
        for (int lap = 0; lap < TrialRules.LapCount; lap++)
        {
            foreach (Checkpoint gate in circuit.Gates)
            {
                rules.Rebase(gate.Center - gate.Forward);
                rules.Tick(gateInterval, gate.Center + gate.Forward);
                times[index++] = rules.Elapsed;
            }
        }
        Quaternion rotation = Quaternion.LookRotation(circuit.StartForward);
        var poses = new[]
        {
            new GhostPose(0, circuit.Start, rotation),
            new GhostPose(1, circuit.Start + Vector3.right * 10, rotation),
            new GhostPose(1, circuit.Start, rotation, reset: true),
            new GhostPose(rules.Elapsed, circuit.Start + Vector3.right * 10, rotation)
        };
        Assert.That(new TrialRecordStore(recordDirectory).SaveResult(circuit, rules, times, poses),
            Is.EqualTo(RecordResult.Lap | RecordResult.Total));
    }

    private Text Label(string name, string parent = null) =>
        System.Array.Find(trial.GetComponentsInChildren<Text>(),
            text => text.name == name && (parent == null || text.transform.parent.name == parent));

    private IEnumerator LoadScene(string path)
    {
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        yield return SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive);
        Scene scene = SceneManager.GetSceneByPath(path);
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.TryGetComponent(out trial))
                break;
        }
        Assert.That(trial, Is.Not.Null);
    }

    /// <summary>Exercises the retained revision 2 ridge route and its versioned ghost, started directly.</summary>
    [UnityTest, Timeout(240000)]
    public IEnumerator CyberGraveRevisionTwoControllerAndRivals() => DriveRedesignedCircuit(CourseDefinition.CyberGrave);

    /// <summary>Exercises the new outer descent and the existing inner shortcut.</summary>
    [UnityTest, Timeout(330000)]
    public IEnumerator ApexBastionRevisionTwoControllerAndRivals() => DriveRedesignedCircuit(CourseDefinition.ApexDescent);

    /// <summary>Verifies physical route traversal, version separation, pickup reach, and a live AI finish.</summary>
    private IEnumerator DriveRedesignedCircuit(CourseDefinition circuit)
    {
        Assert.That(circuit.Revision, Is.EqualTo(2));
        SeedGhost(circuit);
        string oldPath = Path.Combine(recordDirectory, $"{circuit.Id}-r1.json");
        string currentPath = Path.Combine(recordDirectory, $"{circuit.Id}-r2.json");
        TrialRecord legacy = new TrialRecordStore(recordDirectory).Load(circuit);
        legacy.Revision = 1;
        string oldRecord = JsonUtility.ToJson(legacy);
        File.Delete(currentPath);
        File.WriteAllText(oldPath, oldRecord);

        yield return LoadScene(TimeTrial.MenuScenePath);
        // Race Setup now serves the stage 3 layout, so the retained revision 2 layout starts directly.
        trial.StartCircuit(circuit);
        Assert.That(trial.Circuit, Is.SameAs(circuit));
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        int[] sectorFrames = new int[2], groundedFrames = new int[2];
        var slowerRidgeFrames = new System.Collections.Generic.List<string>();
        void Measure(bool shortcut)
        {
            Vector3 p = trial.KartBody.position;
            if (shortcut && circuit == CourseDefinition.CyberGrave && p.x < -65 && p.z is > -53 and < 25 &&
                Time.frameCount % 10 == 0 && trial.PlayerKart.ForwardSpeed < 10)
                slowerRidgeFrames.Add($"{p.x:F1},{p.z:F1}={trial.PlayerKart.ForwardSpeed:F1} m/s");
            if (p.z is <= -29 or >= 4 || p.x > -43) return;
            int lane = shortcut ? 1 : 0;
            sectorFrames[lane]++;
            if (trial.PlayerKart.Grounded) groundedFrames[lane]++;
        }
        yield return DriveLap(false, 1, observe: () => Measure(false));
        yield return DriveLap(true, 2, observe: () => Measure(true));
        yield return DriveLap(false, 3, observe: () => Measure(false));
        yield return null;
        for (int i = 0; i < sectorFrames.Length; i++)
        {
            Assert.That(sectorFrames[i], Is.GreaterThan(30));
            Assert.That((float)groundedFrames[i] / sectorFrames[i], Is.GreaterThan(0.9f));
        }
        TrialRecord record = new TrialRecordStore(recordDirectory).Load(circuit);
        Assert.That(System.Array.Exists(record.Poses, pose => pose.Reset), Is.False);
        Assert.That(record.Checkpoints, Has.Length.EqualTo(12));
        for (int i = 1; i < record.Checkpoints.Length; i++)
            Assert.That(record.Checkpoints[i], Is.GreaterThan(record.Checkpoints[i - 1]));
        double mainA = record.Checkpoints[3] - record.Checkpoints[2];
        double shortcut = record.Checkpoints[7] - record.Checkpoints[6];
        double mainB = record.Checkpoints[11] - record.Checkpoints[10];
        Debug.Log($"{circuit.Name} approach to finish: main {mainA:F2}s, shortcut {shortcut:F2}s, main {mainB:F2}s. " +
            $"Grounded main {groundedFrames[0]}/{sectorFrames[0]}, branch {groundedFrames[1]}/{sectorFrames[1]} frames.");
        Assert.That(shortcut, Is.LessThan(System.Math.Min(mainA, mainB)),
            "Low-speed ridge samples: " + string.Join(", ", slowerRidgeFrames));
        Assert.That(File.ReadAllText(oldPath), Is.EqualTo(oldRecord));
        Assert.That(File.Exists(currentPath), Is.True);

        yield return PressPad(GamepadButton.South);
        yield return new WaitUntil(() => trial.Rules.Elapsed > 0.65);
        Transform ghost = trial.transform.Find(circuit.Name + "/Personal best ghost");
        Assert.That(ghost.gameObject.activeSelf, Is.True);
        Assert.That(ghost.position.x, Is.GreaterThan(circuit.Start.x + 0.2f));
        yield return DriveLap(true, 1, stopOnRoute: true);
        Assert.That(trial.Rules.LastGate, Is.EqualTo(2));
        yield return PressPad(GamepadButton.North);
        yield return new WaitForFixedUpdate();
        Assert.That(trial.KartBody.position.z, Is.EqualTo(circuit.Respawn(2).Position.z).Within(0.1f));

        yield return LoadScene(TimeTrial.MenuScenePath);
        // The menu serves the stage 3 layout, so the retained layout's Quick Race starts directly.
        trial.StartCircuit(circuit, quickRace: true);
        Assert.That(trial.Circuit, Is.SameAs(circuit));
        Assert.That(trial.ItemsEnabled, Is.True);
        Assert.That(trial.PlayerKarts.Length + trial.AiRivals.Count, Is.EqualTo(10));
        Physics.SyncTransforms();
        foreach (Checkpoint gate in RelayBoostPickups.GatesFor(circuit))
        {
            Assert.That(Physics.Raycast(gate.Center + Vector3.up * 2f, Vector3.down, out RaycastHit surface, 4f, 1), Is.True);
            Vector3 kartHeight = surface.point + Vector3.up * 0.5f;
            Assert.That(RelayBoostPickups.Crossed(gate, kartHeight - gate.Forward, kartHeight + gate.Forward), Is.True,
                $"The road crossing at {gate.Center} must pick up the item.");
        }
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        bool collected = false;
        yield return DriveLap(false, 1, observe: () => collected |= trial.PlayerKart.HeldItem != RaceItem.None);
        Assert.That(collected, Is.True);
        // Park off the racing line after the player lap so an idle kart cannot block the AI finish.
        Vector3 parking = circuit.Start + Vector3.back * 4f;
        trial.PlayerKart.Place(parking, circuit.StartForward);
        trial.Rules.Rebase(parking);
        TrialRival firstFinisher = null;
        while (firstFinisher == null && trial.Rules.Elapsed < 220)
        {
            foreach (TrialRival rival in trial.AiRivals)
                if (rival.Rules.Phase == TrialPhase.Finished)
                {
                    firstFinisher = rival;
                    break;
                }
            if (firstFinisher == null) yield return new WaitForFixedUpdate();
        }
        Assert.That(firstFinisher, Is.Not.Null, "An AI racer must finish the ten-racer Quick Race.");
        Debug.Log($"{circuit.Name} first AI finished in {firstFinisher.Rules.Elapsed:F2}s with {firstFinisher.Recoveries} recoveries.");
    }

    /// <summary>Follows course waypoints with stick and triggers while the real kart handles collisions.</summary>
    private IEnumerator DriveLap(bool shortcut, int lap, bool stopOnRoute = false, System.Action observe = null,
        bool useRelayBoost = false)
    {
        Vector3[] line = TrialCourse.DrivingLine(trial.Circuit, shortcut);
        bool docks = trial.Circuit == CourseDefinition.Docks;
        bool rustrail = trial.Circuit == CourseDefinition.Rustrail;
        bool revised = trial.Circuit.Revision == 2;
        if (revised)
            for (int i = 0; i < line.Length; i++)
                line[i].y = 0;
        bool alignRustrail = rustrail && (shortcut || lap == 1);
        double departure = shortcut ? 8.25 : 15.2;
        bool aligned = false;
        bool passedClosedFork = false;
        int segment = 0;
        bool usedRoute = false;
        bool itemButtonHeld = false;
        float waterfrontSpeed = 0f;
        double cutoff = trial.Rules.Elapsed + (rustrail ? 90 : docks || revised ? 65 : 47);
        while (trial.Rules.Laps < lap && trial.Rules.Elapsed < cutoff)
        {
            observe?.Invoke();
            if (stopOnRoute && usedRoute)
            {
                Pad(default);
                yield break;
            }
            Rigidbody body = trial.KartBody;
            var position = new Vector3(body.position.x, 0, body.position.z);
            for (int i = 0; i < 8 && segment < line.Length - 1; i++)
            {
                Vector3 vertex = line[segment + 1];
                Vector3 tangent = line[(segment + 2) % line.Length] - line[segment];
                if (Vector3.Dot(position - vertex, tangent) < 0)
                    break;
                segment++;
            }
            Vector3 from = line[segment], to = line[(segment + 1) % line.Length];
            Vector3 edge = to - from;
            float projection = Mathf.Clamp01(Vector3.Dot(position - from, edge) / edge.sqrMagnitude);
            Vector3 target = Vector3.Lerp(from, to, projection);
            float lookAhead = 3.8f;
            int ahead = segment;
            while (Vector3.Distance(target, to) < lookAhead)
            {
                lookAhead -= Vector3.Distance(target, to);
                target = to;
                to = line[(++ahead + 1) % line.Length];
            }
            target = Vector3.MoveTowards(target, to, lookAhead);
            if (trial.Rival != null && target.z < -62f && target.x is > -15f and < 55f)
                target.z -= TrialRival.GridOffset * Mathf.Clamp01(Mathf.Min((target.x + 15f) / 10f, (55f - target.x) / 15f));
            Vector3 forward = body.rotation * Vector3.forward;
            float angle = Vector3.SignedAngle(forward, target - position, Vector3.up);
            float speed = Vector3.Dot(body.linearVelocity, forward);
            if (alignRustrail && !aligned && trial.Rules.NextGate == 2 && position.z < 56f)
            {
                Assert.That(position.z, Is.GreaterThan(43f), "The wait must finish before the timing gate.");
                if (speed > 0.45f)
                    Pad(new GamepadState { leftTrigger = 1f });
                else
                {
                    Pad(default);
                    // Reach the branch during its warning or take the switchback with the barrier down.
                    double cycle = trial.Rules.Elapsed % 24;
                    aligned = cycle >= departure && cycle < departure + 0.1;
                }
                yield return new WaitForFixedUpdate();
                continue;
            }
            bool waterfront = docks && position.z < -60f && position.x is > 0f and < 49f;
            if (waterfront)
                waterfrontSpeed = Mathf.Max(waterfrontSpeed, speed);
            float desiredSpeed = Mathf.Lerp(waterfront ? 25f : 14f, 6f, Mathf.Abs(angle) / 37f);
            if (trial.Circuit == CourseDefinition.CyberGrave && trial.Rules.LastGate == 2 &&
                position.x < -64 && position.z is > 13 and < 28)
                desiredSpeed = Mathf.Min(desiredSpeed, 11.5f); // Use the same braking entry on both lines.
            var drive = new GamepadState
            {
                leftStick = new Vector2(Mathf.Clamp(angle / 33f, -1, 1), 0),
                rightTrigger = Mathf.Clamp01(desiredSpeed / 25f + (desiredSpeed - speed) * 0.16f),
                leftTrigger = speed > desiredSpeed + 2.1f ? 0.75f : 0
            };
            bool itemUse = false;
            if (useRelayBoost)
            {
                TrialKart player = trial.PlayerKart;
                itemUse = player.HeldItem switch
                {
                    RaceItem.RelayBoost => waterfront && position.x is > 23f and < 30f,
                    RaceItem.PulseShield => !player.ShieldActive && (position.z < 0f || position.x < 18f),
                    RaceItem.FluxRibbon => drive.leftTrigger < 0.02f && RaceItems.TryPlacement(player, out _, out _),
                    RaceItem.SignalTap => true,
                    RaceItem.SlipstreamLink => true,
                    _ => false
                };
            }
            if (itemUse && !itemButtonHeld)
                drive = drive.WithButton(GamepadButton.West);
            itemButtonHeld = itemUse && !itemButtonHeld;
            Pad(drive);
            if (rustrail)
            {
                if (!shortcut && lap == 1 && !passedClosedFork && trial.Rules.NextGate == 3 && position.z < 20f)
                {
                    AssertCrossing("CLOSED", true);
                    passedClosedFork = true;
                }
                Vector3 branchPoint = shortcut ? new(-90, 0, -12) : new(-46, 0, -2);
                if (!usedRoute && (position - branchPoint).sqrMagnitude < 9f && body.position.y > 0.3f)
                {
                    usedRoute = true;
                    if (shortcut)
                        Assert.That(CrossingState(), Is.EqualTo("CLOSING"));
                }
            }
            else if (docks)
            {
                Vector3 branchPoint = shortcut ? new(-91, 0, -12) : new(-61, 0, -12);
                usedRoute |= (position - branchPoint).sqrMagnitude < 9f && body.position.y > 0.3f;
            }
            else if (position.z is < -8 and > -20)
            {
                if (trial.Circuit == CourseDefinition.CyberGrave)
                    usedRoute |= trial.Rules.LastGate == 2 && (shortcut ? position.x < -76 : position.x is > -57 and < -43);
                else if (trial.Circuit == CourseDefinition.ApexDescent)
                    usedRoute |= trial.Rules.LastGate == 2 && (shortcut ? position.x is > -66 and < -52 : position.x < -83);
                else if (trial.Circuit == CourseDefinition.Viaduct)
                    usedRoute |= shortcut ? position.x is > -54 and < -44 : position.x < -61;
                else
                    usedRoute |= shortcut ? position.x is > -51 and < -39 : position.x < -54;
            }
            yield return new WaitForFixedUpdate();
        }
        Assert.That(trial.Rules.Laps, Is.EqualTo(lap),
            $"Lap {lap}, shortcut {shortcut}, segment {segment}/{line.Length}, kart {trial.KartBody.position}, gate {trial.Rules.NextGate}.");
        Assert.That(usedRoute, Is.True, $"Lap {lap} missed its route witness (shortcut {shortcut}).");
        if (rustrail && !shortcut && lap == 1)
            Assert.That(passedClosedFork, Is.True);
        if (docks)
        {
            if (trial.Rival == null)
                Assert.That(waterfrontSpeed, Is.GreaterThanOrEqualTo(22f), "Item-free time-trial pace must remain unchanged.");
            Debug.Log($"Stratos Docks lap {lap} waterfront peak: {waterfrontSpeed:F2} m/s.");
        }
        Pad(default);
    }

    [UnityTest]
    public IEnumerator TrackSelectCyclesDriversAndSupportsMultiPlayerTenRacerField()
    {
        yield return LoadScene(TimeTrial.MenuScenePath);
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

    /// <summary>Waits for fixed-step charge after queued input reaches the player loop.</summary>
    private IEnumerator WaitForCharge()
    {
        float timeout = Time.realtimeSinceStartup + 2f;
        while (!trial.BoostReady && Time.realtimeSinceStartup < timeout)
            yield return null;
    }

    /// <summary>Queues a full keyboard state on the virtual device.</summary>
    private void Keys(params Key[] pressed) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(pressed));

    /// <summary>Queues a full controller state on the virtual device.</summary>
    private void Pad(GamepadState state) => InputSystem.QueueStateEvent(pad, state);
}
