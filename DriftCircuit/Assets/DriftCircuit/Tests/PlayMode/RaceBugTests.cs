using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Regression tests for faults found during the 2026-12 restructure. Each one failed before its fix.
/// Races are stepped by hand with scripted physics, so no frame timing or input device is involved.
/// </summary>
public sealed class RaceBugTests
{
    private GameApp trial;
    private string recordDirectory;
    private float timeScale;
    private SimulationMode simulationMode;

    /// <summary>Keeps records and the account store away from the player's real files.</summary>
    [SetUp]
    public void Pin()
    {
        timeScale = Time.timeScale;
        simulationMode = Physics.simulationMode;
        recordDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library",
            "drift-bug-tests-" + Guid.NewGuid()));
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
    }

    /// <summary>Unloads the race and restores the Editor's settings.</summary>
    [UnityTearDown]
    public IEnumerator Restore()
    {
        Physics.simulationMode = simulationMode;
        Time.timeScale = timeScale;
        if (trial)
        {
            AsyncOperation unload = SceneManager.UnloadSceneAsync(trial.gameObject.scene);
            yield return unload;
        }
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        GameApp.VisualsDisabledOverride = false;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>Bug 1: every local player collects from item gates, not only player one.</summary>
    [UnityTest]
    public IEnumerator EverySplitScreenPlayerCollectsItems()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, players: 4);
        Checkpoint pickup = PickupLayouts.GatesFor(CourseDefinition.RedesignedViaduct)[0];
        for (int p = 0; p < 4; p++)
        {
            Kart kart = trial.PlayerKarts[p];
            kart.Place(pickup.Center - pickup.Forward * 1.5f + Vector3.up * 0.6f, pickup.Forward);
            trial.StepRace();
            kart.Body.position = pickup.Center + pickup.Forward * 1.5f + Vector3.up * 0.6f;
            trial.StepRace();
            Assert.That(kart.ItemsCollected, Is.EqualTo(1), $"Player {p + 1} drove through an item gate.");
        }
    }

    /// <summary>Bug 2: a shield outlines the kart that raised it and no other.</summary>
    [UnityTest]
    public IEnumerator ShieldOutlineFollowsItsOwnKart()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, players: 4);
        for (int p = 1; p < 4; p++)
        {
            Kart kart = trial.PlayerKarts[p];
            kart.CollectItem(RaceItem.PulseShield);
            Assert.That(kart.TryUseShield(), Is.True);
            trial.StepRace();
            Assert.That(Outline(kart), Is.Not.Null.And.Property("enabled").True, $"Player {p + 1} has a shield up.");
            Assert.That(Outline(trial.Rival.Kart).enabled, Is.EqualTo(trial.Rival.Kart.ShieldActive),
                "The first rival shows only its own shield.");
            kart.ClearItems();
        }
    }

    /// <summary>Bug 3: split screen runs until every player finishes, then ranks the whole field.</summary>
    [UnityTest]
    public IEnumerator SplitScreenEndsWhenEveryPlayerFinishesAndRanksTheField()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, players: 2);
        Finish(trial.PlayerKarts[0], trial.Rules);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        Assert.That(trial.RaceResult, Is.Null, "Player 2 is still racing.");
        double elapsed = trial.Player2Rules.Elapsed;
        trial.StepRace();
        Assert.That(trial.Player2Rules.Elapsed, Is.GreaterThan(elapsed), "Player 2's clock keeps running.");

        Finish(trial.PlayerKarts[1], trial.Player2Rules);
        yield return null;
        RaceStanding[] standings = trial.RaceResult.Value.Standings;
        Assert.That(standings.Length, Is.EqualTo(10), "Two players and eight computer racers.");
        Assert.That(standings.Select(s => s.Name).Take(2), Is.EqualTo(new[] { "P1", "P2" }));
        Assert.That(standings.Select(s => s.Place).Take(2), Is.EqualTo(new[] { 1, 2 }));
        Assert.That(standings[0].Time, Is.LessThan(standings[1].Time));
        Assert.That(standings.Skip(2).Select(s => s.Time), Is.All.Null);
        string shown = string.Join("\n", Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude)
            .Where(t => t.name is "Details" or "Lap times").Select(t => t.text));
        Assert.That(shown, Does.Contain("P1").And.Contain("P2").And.Contain("10    Rival"));
    }

    /// <summary>A computer racer drives past a parked finisher instead of stopping behind a kart it cannot touch.</summary>
    [UnityTest]
    public IEnumerator RivalsIgnoreAParkedFinisher()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, players: 2);
        Assert.That(BrakeBehindPlayerOne(), Is.GreaterThan(0f), "A racing player ahead is yielded to.");
        Finish(trial.PlayerKarts[0], trial.Rules);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Finished));
        Assert.That(BrakeBehindPlayerOne(), Is.Zero, "The parked kart is not traffic.");
    }

    /// <summary>Puts the first rival at speed just behind player one and returns how hard it brakes.</summary>
    private float BrakeBehindPlayerOne()
    {
        var pose = trial.Circuit.Respawn(1);
        AiDriver rival = trial.Rival;
        rival.Recover(pose.Position, pose.Forward);
        rival.Kart.Body.linearVelocity = pose.Forward * 10f;
        trial.PlayerKarts[0].Place(pose.Position + pose.Forward * 3f, pose.Forward);
        Physics.SyncTransforms();
        trial.StepRace();
        return rival.BrakeIntent;
    }

    /// <summary>Restarting after one player has finished gives the parked kart its contact back.</summary>
    [UnityTest]
    public IEnumerator RetryAfterOneFinisherRestoresContact()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, players: 2);
        Finish(trial.PlayerKarts[0], trial.Rules);
        Assert.That(trial.PlayerKarts[0].Body.detectCollisions, Is.False);
        // Retry is offered from the pause menu while another player is still racing.
        trial.TogglePause();
        trial.Retry();
        Assert.That(trial.PlayerKarts.All(kart => kart.Body.detectCollisions), Is.True);
        Assert.That(trial.Rules.Phase, Is.EqualTo(TrialPhase.Countdown));
    }

    /// <summary>Bug 4: computer racers drop ribbons on the road of the circuit being raced.</summary>
    [UnityTest]
    public IEnumerator RivalDropsARibbonOnTheServedCircuit()
    {
        CourseDefinition circuit = CourseDefinition.RedesignedViaduct;
        yield return Race(circuit, quickRace: true);
        Kart rival = trial.Rival.Kart, player = trial.PlayerKart;
        bool placed = false, wouldDrop = false;
        for (int i = 0; i < circuit.Main.Length && !wouldDrop; i++)
        {
            Station a = circuit.Main[i], b = circuit.Main[(i + 1) % circuit.Main.Length];
            Vector3 tangent = (b.Center - a.Center).normalized;
            for (float along = 25f; along < Vector3.Distance(a.Center, b.Center) - 18f && !wouldDrop; along += 4f)
            {
                Vector3 position = a.Center + tangent * along + Vector3.up * 0.58f;
                rival.Place(position, tangent);
                player.Place(position - tangent * 18f, tangent);
                rival.Body.linearVelocity = tangent * 14f;
                player.Body.linearVelocity = tangent * 14f;
                Physics.SyncTransforms();
                rival.ClearItems();
                rival.CollectItem(RaceItem.FluxRibbon);
                if (!rival.Grounded || !player.Grounded || !RaceItems.TryPlacement(rival, circuit, out _, out _))
                    continue;
                placed = true;
                wouldDrop = trial.Items.RivalShouldDrop(rival, player, brake: false, yielding: false);
            }
        }
        Assert.That(placed, Is.True, "The circuit has no legal ribbon straight to test on.");
        Assert.That(wouldDrop, Is.True, "A rival ahead of the player on a legal straight should drop its ribbon.");
    }

    /// <summary>Bug 6: the kart of a player who left the room is removed.</summary>
    [UnityTest]
    public IEnumerator DepartedOnlineKartsAreRemoved()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, online: true);
        var peers = new Dictionary<int, RemotePeerState> { [7] = Peer(7, Vector3.zero) };
        trial.ApplyRemotes(peers, 0.02f);
        Transform remote = trial.transform.Find("Concrete Wards Viaduct/Remote 7");
        Assert.That(remote && remote.gameObject.activeSelf, Is.True);
        peers.Clear();
        trial.ApplyRemotes(peers, 0.02f);
        Assert.That(!remote || !remote.gameObject.activeSelf, Is.True, "Peer 7 is no longer in the room.");
    }

    /// <summary>Bug 6: a remote kart moves the same distance in a given time at any frame rate.</summary>
    [UnityTest]
    public IEnumerator RemoteKartSmoothingDoesNotDependOnFrameRate()
    {
        yield return Race(CourseDefinition.RedesignedViaduct, online: true);
        float slow = AdvanceTowards(new Vector3(10, 0, 0), frames: 3, delta: 1f / 30f);
        float fast = AdvanceTowards(new Vector3(10, 0, 0), frames: 12, delta: 1f / 120f);
        Assert.That(fast, Is.EqualTo(slow).Within(0.01f));
        Assert.That(slow, Is.InRange(5f, 10f), "A tenth of a second closes most of the gap.");
    }

    /// <summary>Settles a remote kart at the origin, moves its target and returns how far it got.</summary>
    private float AdvanceTowards(Vector3 target, int frames, float delta)
    {
        var peers = new Dictionary<int, RemotePeerState> { [7] = Peer(7, Vector3.zero) };
        for (int i = 0; i < 100; i++)
            trial.ApplyRemotes(peers, 0.1f);
        peers[7] = Peer(7, target);
        for (int i = 0; i < frames; i++)
            trial.ApplyRemotes(peers, delta);
        return trial.transform.Find("Concrete Wards Viaduct/Remote 7").position.x;
    }

    /// <summary>One relay state at a position.</summary>
    private static RemotePeerState Peer(int id, Vector3 position) =>
        new() { PeerId = id, DriverId = "cyber-shogun", Position = position };

    /// <summary>Bug 5: the served Viaduct keeps its overcast light, with soft shadows.</summary>
    [UnityTest]
    public IEnumerator ServedViaductIsOvercast()
    {
        yield return Race(CourseDefinition.RedesignedViaduct);
        Light sun = trial.GetComponentsInChildren<Light>().Single(light => light.name == "Circuit light");
        Assert.That(sun.shadowStrength, Is.EqualTo(0.35f).Within(0.001f));
    }

    /// <summary>Bug 5: each served circuit is dressed with its own kind of scenery.</summary>
    [UnityTest]
    public IEnumerator ServedCircuitsGetTheirOwnScenery()
    {
        // Without the optional art every prop is a primitive named after its model, on any machine.
        GameApp.VisualsDisabledOverride = true;
        var expected = new (CourseDefinition Circuit, string Model)[]
        {
            (CourseDefinition.RedesignedTokyo, "sidewalk"),
            (CourseDefinition.RedesignedViaduct, "office"),
            (CourseDefinition.RedesignedRustrail, "vent"),
            (CourseDefinition.RedesignedFoundry, "foundry-wall"),
            (CourseDefinition.RedesignedCyberGrave, "scrap-bin"),
            (CourseDefinition.RedesignedSpireHull, "spire-floor"),
            (CourseDefinition.RedesignedApexDescent, "keep")
        };
        var missing = new List<string>();
        foreach (var (circuit, model) in expected)
        {
            yield return Race(circuit);
            if (!trial.GetComponentsInChildren<Transform>().Any(t => t.name == model + " scenery"))
                missing.Add($"{circuit.Name}: {model}");
            Physics.simulationMode = simulationMode;
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        }
        Assert.That(missing, Is.Empty);
    }

    /// <summary>On the grid, the finish gantry's header is above the chase camera's view on every circuit.</summary>
    [UnityTest, Timeout(900000)]
    public IEnumerator FinishHeaderStaysOutOfTheStartingView()
    {
        var blocked = new List<string>();
        foreach (CourseDefinition circuit in CourseDefinition.AllCircuits)
        {
            yield return Race(circuit);
            trial.TogglePause();
            trial.Retry();
            yield return null;
            Transform header = trial.GetComponentsInChildren<Transform>().First(t => t.name == "Finish header");
            Vector3 underside = header.position - Vector3.up * header.lossyScale.y * 0.5f;
            Vector3 seen = Camera.main.WorldToViewportPoint(underside);
            if (seen.z > 0f && seen.y < 1f)
                blocked.Add($"{circuit.Name}: {seen.y:0.00} of the view height");
            Physics.simulationMode = simulationMode;
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        }
        Assert.That(blocked, Is.Empty);
    }

    /// <summary>Starts a race on the served menu scene and steps it past the countdown.</summary>
    private IEnumerator Race(CourseDefinition circuit, bool quickRace = false, int players = 1, bool online = false)
    {
        yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
        trial = Object.FindAnyObjectByType<GameApp>();
        yield return null;
        Physics.simulationMode = SimulationMode.Script;
        trial.StartCircuit(circuit, quickRace, online, players);
        while (trial.Rules.Phase == TrialPhase.Countdown)
            trial.StepRace();
    }

    /// <summary>Carries one kart through every gate of every lap, one gate per race step.</summary>
    private void Finish(Kart kart, TrialRules rules)
    {
        for (int i = 0; i < trial.Circuit.Gates.Length * TrialRules.LapCount; i++)
        {
            Checkpoint gate = rules.ExpectedGate;
            rules.Rebase(gate.Center + Vector3.up * 0.58f - gate.Forward);
            kart.Body.position = gate.Center + Vector3.up * 0.58f + gate.Forward;
            kart.Body.rotation = Quaternion.LookRotation(gate.Forward);
            trial.StepRace();
        }
    }

    /// <summary>The shield outline attached to a kart, or null when it has none.</summary>
    private static LineRenderer Outline(Kart kart) =>
        kart.Body.transform.Find("Pulse Shield outline")?.GetComponent<LineRenderer>();
}
