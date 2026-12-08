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

// Full laps with virtual devices, recovery and the ghost.
public sealed partial class TimeTrialPlayTests
{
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
        yield return LoadScene(GameApp.MenuScenePath);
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
        yield return LoadScene(GameApp.MenuScenePath);
        yield return Activate("Settings", useKeyboard: true);
        Assert.That(FocusedName, Is.EqualTo("Ghost"));
        Assert.That(Label("Label", "Ghost").text, Is.EqualTo("Ghost   ON"));
        yield return PressKey(Key.Enter);
        Assert.That(Label("Label", "Ghost").text, Is.EqualTo("Ghost   OFF"));
        Assert.That(PlayerPrefs.GetInt(GameApp.GhostPreference), Is.Zero);
        yield return PressKey(Key.Escape);
        Assert.That(FocusedName, Is.EqualTo("Settings"));
        yield return LoadScene(GameApp.MenuScenePath);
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
        Assert.That(startupScene, Is.EqualTo(GameApp.MenuScenePath));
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

    [UnityTest]
    public IEnumerator GhostUsesRaceClockAndCannotAffectPhysicsOrProgress()
    {
        CourseDefinition circuit = CourseDefinition.Tokyo;
        SeedGhost(circuit);
        yield return LoadScene(GameApp.ScenePath);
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

        yield return LoadScene(GameApp.MenuScenePath);
        // One physics step per frame. Unity applies queued gamepad input once a frame, so on slow
        // frames the scripted driver would steer several steps late and leave the Ridge ramp.
        Time.captureDeltaTime = Time.fixedDeltaTime;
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

        yield return LoadScene(GameApp.MenuScenePath);
        // The menu serves the stage 3 layout, so the retained layout's Quick Race starts directly.
        trial.StartCircuit(circuit, quickRace: true);
        Assert.That(trial.Circuit, Is.SameAs(circuit));
        Assert.That(trial.ItemsEnabled, Is.True);
        Assert.That(trial.PlayerKarts.Length + trial.AiRivals.Count, Is.EqualTo(10));
        Physics.SyncTransforms();
        foreach (Checkpoint gate in PickupLayouts.GatesFor(circuit))
        {
            Assert.That(Physics.Raycast(gate.Center + Vector3.up * 2f, Vector3.down, out RaycastHit surface, 4f, 1), Is.True);
            Vector3 kartHeight = surface.point + Vector3.up * 0.5f;
            Assert.That(ItemPickups.Crossed(gate, kartHeight - gate.Forward, kartHeight + gate.Forward), Is.True,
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
        AiDriver firstFinisher = null;
        while (firstFinisher == null && trial.Rules.Elapsed < 220)
        {
            foreach (AiDriver rival in trial.AiRivals)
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
        Vector3[] line = RouteSampler.DrivingLine(trial.Circuit, shortcut);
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
                target.z -= AiDriver.GridOffset * Mathf.Clamp01(Mathf.Min((target.x + 15f) / 10f, (55f - target.x) / 15f));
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
                Kart player = trial.PlayerKart;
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
}
