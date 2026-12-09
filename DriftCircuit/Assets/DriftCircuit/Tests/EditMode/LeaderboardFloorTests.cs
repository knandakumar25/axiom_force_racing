using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Keeps the server's shortest believable race times in step with the circuits the game serves. A new
/// layout or revision fails here until the server has a figure for it.
/// </summary>
public sealed class LeaderboardFloorTests
{
    /// <summary>Corner cutting allowed for, as a share of the route's centre line.</summary>
    private const float Slack = 0.9f;

    /// <summary>Every served layout has a floor no higher than the fastest the karts could physically go.</summary>
    [Test]
    public void ServerFloorsMatchTheServedLayouts()
    {
        string path = Path.Combine(Application.dataPath, "../../backend/game/racing/floors.py");
        var floors = Regex.Matches(File.ReadAllText(path), @"'(trial_\w+)':\s*(\d+)")
            .Cast<Match>()
            .ToDictionary(m => m.Groups[1].Value, m => int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        float fastest = DriverProfile.All.Max(driver => driver.BoostSpeed);

        var wanted = new StringBuilder();
        var wrong = new List<string>();
        foreach (CourseDefinition circuit in CourseDefinition.AllCircuits)
        {
            float shortest = Mathf.Min(Length(circuit, false), Length(circuit, true));
            int limit = Mathf.FloorToInt(TrialRules.LapCount * shortest * Slack / fastest);
            string key = HttpRacingSaveStore.TrialKey(circuit);
            wanted.AppendLine($"  '{key}': {limit},");
            // Not far below the limit either, or the floor stops doing anything.
            if (!floors.TryGetValue(key, out int floor) || floor > limit || floor < limit - 10)
                wrong.Add(key);
        }
        Assert.That(wrong, Is.Empty, "Set these in backend/game/racing/floors.py:\n" + wanted);
        Assert.That(floors.Count, Is.EqualTo(CourseDefinition.AllCircuits.Length));
    }

    /// <summary>Length of one lap along the main route or through the branch.</summary>
    private static float Length(CourseDefinition circuit, bool branch)
    {
        Vector3[] line = RouteSampler.DrivingLine(circuit, branch);
        float length = 0f;
        for (int i = 0; i < line.Length; i++)
            length += Vector3.Distance(line[i], line[(i + 1) % line.Length]);
        return length;
    }
}
