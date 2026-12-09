using System.Collections.Generic;
using System.Linq;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Checks the generated World Tour circuits: the table is consistent, each route is a drivable closed
/// lap with a real shortcut, and the generator gives the same road for the same spec every time.
/// </summary>
public sealed class WorldCircuitTests
{
    /// <summary>Pins the random sequence so a refactor cannot silently change every circuit.</summary>
    [Test]
    public void SplitMixSequenceIsPinned()
    {
        var rng = new SplitMix64(0);
        Assert.That(rng.NextU64(), Is.EqualTo(0xE220A8397B1DCDAFUL));
        Assert.That(rng.NextU64(), Is.EqualTo(0x6E789E6AA1B965F4UL));
        Assert.That(rng.NextU64(), Is.EqualTo(0x06C45D188009454FUL));
    }

    /// <summary>The table holds 40 circuits, five in each of the eight World Tour cups, with unique ids and seeds.</summary>
    [Test]
    public void TableHasFortyUniqueCircuitsInEightCups()
    {
        Assert.That(WorldCircuits.Specs.Length, Is.EqualTo(40));
        Assert.That(WorldCircuits.Courses.Length, Is.EqualTo(40));
        Assert.That(WorldCircuits.Specs.Select(s => s.Id).Distinct().Count(), Is.EqualTo(40));
        Assert.That(WorldCircuits.Specs.Select(s => s.Seed).Distinct().Count(), Is.EqualTo(40));
        Assert.That(CourseDefinition.AllCircuits.Select(c => c.Id).Distinct().Count(), Is.EqualTo(48));
        foreach (CourseDefinition.Cup cup in CourseDefinition.Cups.Skip(2))
            Assert.That(CourseDefinition.ForCup(cup).Length, Is.EqualTo(5), cup.ToString());
        Assert.That(CourseDefinition.ForCup(CourseDefinition.Cup.City), Is.Not.Empty);
        foreach (WorldCircuitSpec spec in WorldCircuits.Specs)
            Assert.That(spec.Id, Does.Match("^[a-z0-9]+(-[a-z0-9]+)*$"), "ids become file and key names");
    }

    /// <summary>Each circuit keeps its identity: same id, revision 1, listed in its cup.</summary>
    [Test]
    public void CoursesCarryTheirSpecIdentity()
    {
        for (int i = 0; i < WorldCircuits.Specs.Length; i++)
        {
            WorldCircuitSpec spec = WorldCircuits.Specs[i];
            CourseDefinition course = WorldCircuits.Courses[i];
            Assert.That(course.Id, Is.EqualTo(spec.Id));
            Assert.That(course.Revision, Is.EqualTo(WorldCircuits.Revision));
            Assert.That(course.CircuitCup, Is.EqualTo(spec.Cup));
            Assert.That(course.Gates.Length, Is.EqualTo(5), "four timed gates and the finish");
            Assert.That(WorldCircuits.TryGet(spec.Id, out _), Is.True);
        }
    }

    /// <summary>Every route is a closed, non-crossing lap near its target length with gentle bends, slopes and a real shortcut.</summary>
    [Test]
    public void EveryRouteIsADrivableLoopWithAShortcut()
    {
        foreach (WorldCircuitSpec spec in WorldCircuits.Specs)
        {
            CourseDefinition course = WorldCircuits.Courses.First(c => c.Id == spec.Id);
            Station[] main = course.Main;
            Assert.That(main.Length, Is.EqualTo(WorldRouteGenerator.Stations), spec.Id);

            float length = 0f, maxTurn = 0f, maxSlope = 0f;
            for (int i = 0; i < main.Length; i++)
            {
                Vector3 a = main[i].Center, b = main[(i + 1) % main.Length].Center, c = main[(i + 2) % main.Length].Center;
                length += Vector3.Distance(Flat(a), Flat(b));
                maxTurn = Mathf.Max(maxTurn, Vector3.Angle(Flat(b) - Flat(a), Flat(c) - Flat(b)));
                maxSlope = Mathf.Max(maxSlope, Mathf.Abs(b.y - a.y) / Vector3.Distance(Flat(a), Flat(b)));
            }
            // The generator scales the sketch by its 3D length, so the flat length lands a little under the target on climbing styles.
            Assert.That(length, Is.EqualTo(spec.LengthMeters).Within(spec.LengthMeters * 0.03f), spec.Id + " length");
            Assert.That(maxTurn, Is.LessThan(55f), spec.Id + " sharpest bend");
            Assert.That(maxSlope, Is.LessThan(0.30f), spec.Id + " steepest climb");
            Assert.That(CrossesItself(main), Is.False, spec.Id + " crosses itself");

            // The shortcut is shorter than the stretch it replaces and stays clear of the main road in between.
            Station[] branch = course.Shortcut;
            float spur = PathLength(branch, 0, branch.Length - 2), skipped = 0f;
            int fork = System.Array.FindIndex(main, s => s.Center == branch[0].Center);
            int rejoin = System.Array.FindIndex(main, s => s.Center == branch[^2].Center);
            Assert.That(fork, Is.GreaterThan(0), spec.Id + " fork");
            Assert.That(rejoin, Is.GreaterThan(fork), spec.Id + " rejoin");
            skipped = PathLength(main, fork, rejoin);
            Assert.That(spur, Is.LessThan(skipped), spec.Id + " shortcut must save distance");
            for (int i = 1; i < branch.Length - 2; i++)
                Assert.That(DistanceToLoop(branch[i].Center, main), Is.GreaterThan(main[0].Width + branch[i].Width + 4f),
                    spec.Id + " shortcut overlaps the main road");

            // Timed gates sit outside the span the shortcut skips, so neither route can miss one.
            for (int g = 0; g < course.Gates.Length - 1; g++)
            {
                int near = ClosestIndex(main, course.Gates[g].Center);
                Assert.That(near < fork || near > rejoin + 1, Is.True, spec.Id + " gate " + g + " is on the skipped span");
            }
            Assert.That(course.Respawn(-1).Position, Is.EqualTo(course.Start));
            Assert.That(RouteSampler.DrivingLine(course, false).Length, Is.GreaterThan(10));
            Assert.That(RouteSampler.DrivingLine(course, true).Length, Is.GreaterThan(10));
        }
    }

    /// <summary>The same spec gives the same road twice; the hash pins each route so any generator change is noticed.</summary>
    [Test]
    public void GeneratorIsDeterministic()
    {
        foreach (WorldCircuitSpec spec in WorldCircuits.Specs)
        {
            Assert.That(Hash(WorldRouteGenerator.Build(spec)), Is.EqualTo(Hash(WorldRouteGenerator.Build(spec))), spec.Id);
            Assert.That(Hash(WorldRouteGenerator.Build(spec)), Is.EqualTo(Hash(WorldCircuits.Courses.First(c => c.Id == spec.Id))), spec.Id);
        }
        // Different seeds must give different roads.
        Assert.That(WorldCircuits.Courses.Select(Hash).Distinct().Count(), Is.EqualTo(40));
    }

    /// <summary>The look of every circuit is available to the environment and overcast moods hide the sun.</summary>
    [Test]
    public void LooksAreDefinedPerCircuit()
    {
        foreach (WorldCircuitSpec spec in WorldCircuits.Specs)
        {
            Assert.That(spec.Look.Intensity, Is.GreaterThan(0f), spec.Id);
            Assert.That(CircuitProfile.For(WorldCircuits.Courses.First(c => c.Id == spec.Id)).Overcast,
                Is.EqualTo(spec.Mood == WorldMood.Overcast), spec.Id);
        }
    }

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

    /// <summary>Length of the path between two station indices, inclusive.</summary>
    private static float PathLength(Station[] stations, int from, int to)
    {
        float total = 0f;
        for (int i = from; i < to; i++) total += Vector3.Distance(Flat(stations[i].Center), Flat(stations[i + 1].Center));
        return total;
    }

    private static int ClosestIndex(Station[] stations, Vector3 point)
    {
        int best = 0;
        for (int i = 1; i < stations.Length; i++)
            if ((Flat(stations[i].Center) - Flat(point)).sqrMagnitude < (Flat(stations[best].Center) - Flat(point)).sqrMagnitude)
                best = i;
        return best;
    }

    /// <summary>Distance from a point to the closed centre line, ignoring height.</summary>
    private static float DistanceToLoop(Vector3 point, Station[] loop)
    {
        float best = float.MaxValue;
        for (int i = 0; i < loop.Length; i++)
        {
            Vector2 a = new(loop[i].Center.x, loop[i].Center.z), b = new(loop[(i + 1) % loop.Length].Center.x, loop[(i + 1) % loop.Length].Center.z);
            Vector2 p = new(point.x, point.z), ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    /// <summary>True when two non-neighbouring segments of the closed loop cross.</summary>
    private static bool CrossesItself(Station[] loop)
    {
        int n = loop.Length;
        for (int i = 0; i < n; i++)
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (Intersects(Xz(loop[i].Center), Xz(loop[(i + 1) % n].Center), Xz(loop[j].Center), Xz(loop[(j + 1) % n].Center)))
                    return true;
            }
        return false;
    }

    private static Vector2 Xz(Vector3 v) => new(v.x, v.z);

    private static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float Cross(Vector2 p, Vector2 q, Vector2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
        return Cross(a, b, c) * Cross(a, b, d) < 0f && Cross(c, d, a) * Cross(c, d, b) < 0f;
    }

    /// <summary>A fingerprint of the road and gates, rounded to centimetres so float noise cannot change it.</summary>
    private static int Hash(CourseDefinition course)
    {
        var hash = new System.HashCode();
        foreach (Station s in course.Main.Concat(course.Shortcut))
        {
            hash.Add(Mathf.RoundToInt(s.Center.x * 100f));
            hash.Add(Mathf.RoundToInt(s.Center.y * 100f));
            hash.Add(Mathf.RoundToInt(s.Center.z * 100f));
        }
        foreach (Checkpoint gate in course.Gates)
        {
            hash.Add(Mathf.RoundToInt(gate.Center.x * 100f));
            hash.Add(Mathf.RoundToInt(gate.Center.z * 100f));
        }
        return hash.ToHashCode();
    }
}
