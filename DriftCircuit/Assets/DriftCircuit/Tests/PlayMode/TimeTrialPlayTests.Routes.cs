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

// The rail crossing and the harbor routes.
public sealed partial class TimeTrialPlayTests
{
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
            Vector3 end = RailBarrier.Center + new Vector3(3.6f * side, -0.25f, 0);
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

        yield return LoadScene(GameApp.MenuScenePath);
        yield return PickCircuit(harbor);
        yield return Activate("Start Race");
        Assert.That(trial.Circuit, Is.SameAs(harbor));
        SimulationMode previousMode = Physics.simulationMode;
        float previousScale = Time.timeScale;
        var tick = (System.Action)trial.StepRace;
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
        yield return LoadScene(GameApp.MenuScenePath);
        CourseDefinition rustrail = CourseDefinition.RedesignedRustrail;
        trial.StartCircuit(rustrail, players: 4);
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Transform barrier = trial.transform.Find(rustrail.Name + "/Crossing barrier");
        Assert.That(barrier, Is.Not.Null);
        Kart third = trial.PlayerKarts[2];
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
        yield return LoadScene(GameApp.MenuScenePath);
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
        Vector3[] line = RouteSampler.DrivingLine(circuit, false);
        float length = 0f;
        for (int i = 0; i < line.Length; i++)
            length += Vector3.Distance(line[i], line[(i + 1) % line.Length]);
        return length;
    }

    /// <summary>Uses stick and pedals to complete one lap, observing physical passage on each deck.</summary>
    private IEnumerator DriveHarborLap(CourseDefinition harbor, int lap, bool alternate,
        bool fromBranchApproach = false, System.Action step = null)
    {
        Vector3[] line = RouteSampler.DrivingLine(harbor, alternate);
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
        yield return LoadScene(GameApp.MenuScenePath);
        yield return PickCircuit(CourseDefinition.Rustrail);
        trial.StartCircuit(CourseDefinition.Rustrail);
        Assert.That(trial.Circuit, Is.SameAs(CourseDefinition.Rustrail));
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
}
