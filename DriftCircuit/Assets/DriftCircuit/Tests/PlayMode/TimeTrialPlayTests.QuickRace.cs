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

// Races against the computer field.
public sealed partial class TimeTrialPlayTests
{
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
        AiDriver rival = trial.Rival;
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

        AiDriver leader = trial.AiRivals[1];
        AiDriver follower = trial.AiRivals[2];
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
        AiDriver other = trial.AiRivals[3];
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
        AiDriver rival = trial.Rival;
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
        // Other computer racers may also have finished, so only the order of these two is fixed.
        Assert.That(Standing("Rival").Time, Is.EqualTo(rivalTime));
        Assert.That(Standing("Rival").Place, Is.LessThan(Standing("Player").Place));
        Assert.That(Label("Details").text + "\n" + Label("Lap times").text,
            Does.Contain($"{Standing("Rival").Place}    Rival ").And.Contain($"{Standing("Player").Place}    Player"));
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
        PlayerPrefs.SetInt(GameApp.GhostPreference, 1);
        var startingFiles = new System.Collections.Generic.Dictionary<string, byte[]>();
        foreach (CourseDefinition definition in CourseDefinition.All)
        {
            SeedGhost(definition, gateInterval: 60);
            string path = Path.Combine(recordDirectory, $"{definition.Id}-r{definition.Revision}.json");
            startingFiles.Add(path, File.ReadAllBytes(path));
        }

        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        AiDriver rival = trial.Rival;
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
        Assert.That(trial.RaceResult.Value.Standings.Length, Is.EqualTo(10));
        Assert.That(Standing("Rival").Place < Standing("Player").Place, Is.EqualTo(rivalFinished));
        Assert.That(Standing("Rival").Time, Is.EqualTo(rivalFinished ? rival.Rules.Elapsed : (double?)null));
        Assert.That(Label("Checkpoint delta").text, Is.Empty);
        Assert.That(trial.transform.Find("Stratos Docks/Personal best ghost"), Is.Null);
        Assert.That(PlayerPrefs.GetInt(GameApp.GhostPreference), Is.EqualTo(1));
        foreach (var file in startingFiles)
            Assert.That(File.ReadAllBytes(file.Key), Is.EqualTo(file.Value), file.Key);
        Debug.Log($"Quick Race player finished yard, quay, yard in {trial.Rules.Elapsed:F2}s; " +
            $"items collected {trial.PlayerKart.ItemsCollected}, used {trial.PlayerKart.ItemsUsed}.");
    }

    [UnityTest]
    public IEnumerator QuickRaceSameTickFinishAwardsSharedFirst()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        AiDriver rival = trial.Rival;
        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount; i++)
        {
            StageGate(trial.KartBody, trial.Rules, trial.Rules.ExpectedGate, 1.6f);
            StageGate(rival.Kart.Body, rival.Rules, rival.Rules.ExpectedGate, -1.6f);
            yield return new WaitForFixedUpdate();
        }
        yield return null;
        Assert.That(Standing("Player").Place, Is.EqualTo(1));
        Assert.That(Standing("Rival").Place, Is.EqualTo(1));
        Assert.That(Standing("Rival").Time, Is.EqualTo(Standing("Player").Time));
        Assert.That(Label("Record status").text, Is.EqualTo("Shared first"));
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
        PlayerPrefs.SetInt(GameApp.GhostPreference, 0);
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
        Assert.That(PlayerPrefs.GetInt(GameApp.GhostPreference), Is.Zero);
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
        yield return LoadScene(GameApp.MenuScenePath);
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
    /// <summary>The named racer's row in the current result.</summary>
    private RaceStanding Standing(string name) =>
        System.Array.Find(trial.RaceResult.Value.Standings, standing => standing.Name == name);

    private static void StageGate(Rigidbody body, TrialRules rules, Checkpoint gate, float lane)
    {
        Vector3 center = gate.Center + Vector3.up * 0.58f + Vector3.Cross(Vector3.up, gate.Forward) * lane;
        rules.Rebase(center - gate.Forward);
        body.position = center + gate.Forward;
        body.rotation = Quaternion.LookRotation(gate.Forward);
        if (!body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
    }
}
