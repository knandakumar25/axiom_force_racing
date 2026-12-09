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

/// <summary>
/// Drives every generated World Tour circuit with the computer racer that Quick Race provides, with no
/// player input, and checks that it finishes three laps. A road that the geometry tests accept can still
/// be undrivable (a bend too tight for the kart, a gate the line misses, a wall the line scrapes), and
/// this is the check that finds it. Physics is stepped by hand so the result does not depend on frame rate.
/// </summary>
public sealed class WorldCircuitDrivingTests
{
    /// <summary>Longest a rival may take, in simulated seconds. The rival needs about 75 s a lap on the longest roads.</summary>
    private const float TimeLimitSeconds = 320f;

    /// <summary>
    /// Recoveries tolerated per circuit. The field has several computer racers, and on narrow roads two of
    /// them can jam at a bend until the stuck one is put back on the line; a trace of the first run showed
    /// that was the cause on Mexico City, Edinburgh and Nairobi (each needed one). More than one means a
    /// road problem, and a rival that does not finish is always a failure.
    /// </summary>
    private const int MaxRecoveries = 1;

    private string recordDirectory;
    private float timeScale;
    private SimulationMode simulationMode;
    private GameApp trial;

    /// <summary>The eight World Tour cups as numbers (the cup type is internal), so that a failure names the cup.</summary>
    public static IEnumerable<int> WorldCups => Enumerable.Range((int)CourseDefinition.Cup.Europe, 8);

    /// <summary>Keeps records and accounts away from the player's real ones.</summary>
    [SetUp]
    public void Pin()
    {
        timeScale = Time.timeScale;
        simulationMode = Physics.simulationMode;
        recordDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library", "drift-world-tests-" + Guid.NewGuid()));
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
        // The rival does not need the optional art, and primitives build much faster.
        GameApp.VisualsDisabledOverride = true;
    }

    /// <summary>Unloads the game and restores the settings the test changed.</summary>
    [UnityTearDown]
    public IEnumerator Restore()
    {
        Physics.simulationMode = simulationMode;
        Time.timeScale = timeScale;
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        trial = null;
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        GameApp.VisualsDisabledOverride = false;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>
    /// For each of a cup's five circuits, starts a Quick Race and steps it with no player input until the
    /// rival has finished three laps. Reports every circuit that fails, not just the first.
    /// </summary>
    [UnityTest, Timeout(1200000)]
    public IEnumerator RivalFinishesThreeLapsOnEveryCircuitOfTheCup([ValueSource(nameof(WorldCups))] int cupNumber)
    {
        var problems = new List<string>();
        foreach (CourseDefinition circuit in CourseDefinition.ForCup((CourseDefinition.Cup)cupNumber))
        {
            yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
            trial = UnityEngine.Object.FindAnyObjectByType<GameApp>();
            yield return null;
            Time.timeScale = 0f;
            Physics.simulationMode = SimulationMode.Script;
            trial.StartCircuit(circuit, quickRace: true);
            yield return null;
            AiDriver rival = trial.Rival;
            Assert.That(rival, Is.Not.Null, circuit.Name);
            // Nobody is driving the player's kart, and left on the grid it sits on the racing line at the end
            // of each lap and blocks the computer racers. Taking it off the road keeps the test about the road.
            trial.PlayerKart.Body.gameObject.SetActive(false);

            int steps = (int)(TimeLimitSeconds / Time.fixedDeltaTime);
            for (int step = 0; step < steps && rival.Rules.Laps < TrialRules.LapCount; step++)
            {
                trial.StepRace();
                Physics.Simulate(Time.fixedDeltaTime);
            }
            string report = $"{circuit.Name}: laps {rival.Rules.Laps}, time {rival.Rules.Elapsed:F1}s, recoveries {rival.Recoveries}, " +
                $"gate {rival.Rules.NextGate}, at {rival.Kart.Body.position}";
            Debug.Log("World Tour rival " + report);
            if (rival.Rules.Laps < TrialRules.LapCount || rival.Recoveries > MaxRecoveries)
                problems.Add(report);

            Physics.simulationMode = simulationMode;
            Time.timeScale = timeScale;
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
            trial = null;
        }
        Assert.That(problems, Is.Empty, "Circuits where the rival did not finish cleanly:\n" + string.Join("\n", problems));
    }
}
