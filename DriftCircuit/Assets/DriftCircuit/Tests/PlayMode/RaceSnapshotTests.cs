using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DriftCircuit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Characterization tests for restructuring: they record what the eight served circuits contain, build
/// and simulate, and fail when any of it changes. Baselines live in <c>Tests/Snapshots~</c>. A missing
/// baseline is written and reported as a failure, so a new recording is never mistaken for a pass.
/// Delete a baseline only when a change to that behaviour is intended.
/// </summary>
public sealed class RaceSnapshotTests
{
    private const int TraceSteps = 700;
    private const int TraceInterval = 100;
    private const double TraceTolerance = 0.05;

    private readonly List<string> failures = new();
    private GameApp trial;
    private Gamepad pad;
    private string recordDirectory;
    private int ghostPreference, beaconPreference;
    private float timeScale;
    private SimulationMode simulationMode;
    private InputSettings.BackgroundBehavior backgroundBehavior;
#if UNITY_EDITOR
    private InputSettings.EditorInputBehaviorInPlayMode editorInputBehavior;
#endif

    /// <summary>Pins every input that could change the output: records, account store and preferences.</summary>
    [SetUp]
    public void Pin()
    {
        failures.Clear();
        timeScale = Time.timeScale;
        simulationMode = Physics.simulationMode;
        backgroundBehavior = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
        editorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        recordDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library",
            "drift-snapshot-tests-" + Guid.NewGuid()));
        GameApp.RecordDirectoryOverride = recordDirectory;
        ghostPreference = PlayerPrefs.GetInt(GameApp.GhostPreference, -1);
        beaconPreference = PlayerPrefs.GetInt(GameApp.BeaconPreference, -1);
        PlayerPrefs.SetInt(GameApp.GhostPreference, 1);
        PlayerPrefs.SetInt(GameApp.BeaconPreference, 0);
        pad = InputSystem.AddDevice<Gamepad>();
    }

    /// <summary>Unloads the scene and restores the Editor's settings and preferences.</summary>
    [UnityTearDown]
    public IEnumerator Restore()
    {
        Physics.simulationMode = simulationMode;
        Time.timeScale = timeScale;
        yield return Unload();
        InputSystem.RemoveDevice(pad);
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        GameApp.VisualsDisabledOverride = false;
        RestorePreference(GameApp.GhostPreference, ghostPreference);
        RestorePreference(GameApp.BeaconPreference, beaconPreference);
        InputSystem.settings.backgroundBehavior = backgroundBehavior;
#if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode = editorInputBehavior;
#endif
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
    }

    /// <summary>The eight Axiom Force circuits: they each get a full baseline of their own.</summary>
    private static IEnumerable<CourseDefinition> AxiomForceCircuits => CourseDefinition.AllCircuits.Take(8);

    /// <summary>
    /// The scene baselines of the World Tour: its first circuit of each road style. The other circuits
    /// share their style's builders, and <see cref="WorldCircuitDataIsUnchanged"/> pins every road.
    /// </summary>
    private static IEnumerable<CourseDefinition> WorldStyleSamples =>
        WorldCircuits.Specs.GroupBy(spec => spec.Style).Select(group => WorldCircuits.Courses.First(c => c.Id == group.First().Id));

    /// <summary>Circuit identity, road stations, gates, scenery spans and pickup tables.</summary>
    [Test]
    public void CircuitDataIsUnchanged()
    {
        foreach (CourseDefinition circuit in AxiomForceCircuits)
        {
            var lines = new List<string>
            {
                $"id {circuit.Id} rev {circuit.Revision} cup {circuit.CircuitCup} name {circuit.Name}",
                $"start {V(circuit.Start)} forward {V(circuit.StartForward)} rejoin {circuit.ShortcutRejoin}",
                $"routes {circuit.MainName} | {circuit.ShortcutName}",
                $"bounds {(circuit.RouteBounds is Bounds b ? V(b.center) + " " + V(b.size) : "none")}",
                $"landmarks {circuit.Landmarks.Length}"
            };
            AddStations(lines, "main", circuit.Main);
            AddStations(lines, "branch", circuit.Shortcut);
            AddGates(lines, "gate", circuit.Gates);
            AddGates(lines, "pickup", PickupLayouts.GatesFor(circuit));
            lines.Add("items " + string.Join(",", PickupLayouts.ItemsFor(circuit)));
            if (circuit.Design != null)
            {
                lines.Add($"water {circuit.Design.WaterHeight} crossing " +
                    (circuit.Design.CrossingShift is Vector3 shift ? V(shift) : "none"));
                for (int i = 0; i < circuit.Design.Sections.Length; i++)
                {
                    RouteSection section = circuit.Design.Sections[i];
                    lines.Add($"section {i:00} {section.Kind} {section.Name} {section.First}-{section.Last}");
                }
            }
            Verify("circuit-" + circuit.Id, lines);
        }
        Report();
    }

    /// <summary>
    /// One line per World Tour circuit: identity, sizes, and a checksum of every station, gate, section
    /// and pickup rounded to the centimetre. A generator change shows up as changed checksums and
    /// needs a new revision for the circuits it touches.
    /// </summary>
    [Test]
    public void WorldCircuitDataIsUnchanged()
    {
        var lines = new List<string>();
        foreach (CourseDefinition circuit in CourseDefinition.AllCircuits.Skip(8))
        {
            uint sum = 2166136261;
            void Mix(float value) => sum = (sum ^ (uint)Mathf.RoundToInt(value * 100f)) * 16777619;
            foreach (Station s in circuit.Main.Concat(circuit.Shortcut)) { Mix(s.Center.x); Mix(s.Center.y); Mix(s.Center.z); Mix(s.Width); }
            foreach (Checkpoint g in circuit.Gates.Concat(PickupLayouts.GatesFor(circuit))) { Mix(g.Center.x); Mix(g.Center.y); Mix(g.Center.z); }
            foreach (RouteSection section in circuit.Design.Sections) { Mix(section.First); Mix(section.Last); Mix((int)section.Kind); }
            lines.Add($"{circuit.Id} rev {circuit.Revision} cup {circuit.CircuitCup} stations {circuit.Main.Length}+{circuit.Shortcut.Length} " +
                $"gates {circuit.Gates.Length} pickups {PickupLayouts.GatesFor(circuit).Length} water {circuit.Design.WaterHeight} sum {sum:x8}");
        }
        Verify("world-circuits", lines);
        Report();
    }

    /// <summary>The JSON field names of saved records, which existing files and the API depend on.</summary>
    [Test]
    public void SavedRecordFormatIsUnchanged()
    {
        var record = new TrialRecord
        {
            Version = 1, Circuit = "stratos-docks", Revision = 2, BestLap = 61.5, BestTotal = 190.25,
            DriverId = "cyber-shogun", DriverName = "Kaito", Checkpoints = new[] { 1.5 },
            Poses = new[] { new GhostPose { Time = 0.5, Position = Vector3.one, Rotation = Quaternion.identity, Reset = true } }
        };
        Verify("record-format", new List<string> { JsonUtility.ToJson(record) });
        Report();
    }

    /// <summary>Everything the menu and each circuit build, with the optional art switched off.</summary>
    [UnityTest, Timeout(300000)]
    public IEnumerator BuiltScenesWithoutArtAreUnchanged() => BuiltScenes(false);

    /// <summary>The same with the local art catalog; skipped on a machine that does not have it.</summary>
    [UnityTest, Timeout(300000)]
    public IEnumerator BuiltScenesWithArtAreUnchanged()
    {
        if (!Resources.Load<TrialVisualCatalog>(TrialVisualCatalog.ResourceName))
            Assert.Ignore("The licensed art catalog is not on this machine.");
        yield return BuiltScenes(true);
    }

    /// <summary>Positions, progress and items of a full field after a fixed number of scripted steps.</summary>
    [UnityTest, Timeout(420000)]
    public IEnumerator ScriptedRacesAreUnchanged()
    {
        GameApp.VisualsDisabledOverride = true;
        foreach (CourseDefinition circuit in AxiomForceCircuits.Concat(WorldStyleSamples))
        {
            yield return Trace(circuit, true, 1);
            if (circuit.Id is "stratos-docks" or "rustrail-junction")
                yield return Trace(circuit, false, 4);
        }
        Report();
    }

    /// <summary>Dumps the menu, then each circuit as a time trial, Quick Race and four-player race.</summary>
    private IEnumerator BuiltScenes(bool art)
    {
        GameApp.VisualsDisabledOverride = !art;
        string suffix = art ? "art" : "plain";
        yield return Load();
        Verify($"menu-{suffix}", DumpScene());
        foreach (CourseDefinition circuit in AxiomForceCircuits.Concat(WorldStyleSamples))
        {
            foreach ((string mode, bool quick, int players) in new[] { ("trial", false, 1), ("quick", true, 1), ("split4", false, 4) })
            {
                // Without art, one mode per circuit already covers the shared track and kart builders.
                if (art && mode != "quick") continue;
                if (!art && mode == "split4" && circuit.Id != "stratos-docks") continue;
                yield return Load();
                Time.timeScale = 0f;
                trial.StartCircuit(circuit, quick, false, players);
                yield return null;
                Verify($"scene-{suffix}-{circuit.Id}-{mode}", DumpScene());
                Time.timeScale = timeScale;
            }
        }
        Report();
    }

    /// <summary>Steps physics by hand within one frame so render timing cannot affect the result.</summary>
    private IEnumerator Trace(CourseDefinition circuit, bool quick, int players)
    {
        yield return Load();
        Time.timeScale = 0f;
        Physics.simulationMode = SimulationMode.Script;
        trial.StartCircuit(circuit, quick, false, players);
        yield return null;
        InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
        var lines = new List<string>();
        for (int step = 1; step <= TraceSteps; step++)
        {
            InputSystem.Update();
            trial.StepRace();
            Physics.Simulate(Time.fixedDeltaTime);
            if (step % TraceInterval != 0) continue;
            for (int p = 0; p < trial.PlayerKarts.Length; p++)
                lines.Add(KartLine(step, "p" + (p + 1), trial.PlayerKarts[p]));
            for (int i = 0; i < trial.AiRivals.Count; i++)
                lines.Add(KartLine(step, "ai" + i.ToString("00"), trial.AiRivals[i].Kart) +
                    $" gate {trial.AiRivals[i].Rules.NextGate} lap {trial.AiRivals[i].Rules.Laps}");
        }
        InputSystem.QueueStateEvent(pad, default(GamepadState));
        InputSystem.Update();
        Physics.simulationMode = simulationMode;
        Time.timeScale = timeScale;
        Verify($"trace-{circuit.Id}-{(quick ? "quick" : "split" + players)}", lines, TraceTolerance);
    }

    /// <summary>Describes one racer's position and inventory at a trace step.</summary>
    private static string KartLine(int step, string name, Kart kart)
    {
        Vector3 p = kart.Body.position;
        return $"step {step:0000} {name} {N(p.x)} {N(p.y)} {N(p.z)} item {kart.HeldItem} used {kart.ItemsUsed}";
    }

    /// <summary>Loads a fresh copy of the menu scene with its own in-memory account store.</summary>
    private IEnumerator Load()
    {
        yield return Unload();
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
        yield return SceneManager.LoadSceneAsync(GameApp.MenuScenePath, LoadSceneMode.Additive);
        foreach (GameObject root in SceneManager.GetSceneByPath(GameApp.MenuScenePath).GetRootGameObjects())
            if (root.TryGetComponent(out trial))
                break;
        Assert.That(trial, Is.Not.Null);
        yield return null;
    }

    /// <summary>Removes the loaded game and waits for its deferred destruction.</summary>
    private IEnumerator Unload()
    {
        if (!trial) yield break;
        yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        trial = null;
        yield return null;
    }

    /// <summary>One line per object, keyed by its path, so sibling order does not matter.</summary>
    private List<string> DumpScene()
    {
        var lines = new List<string>
        {
            $"render fog {RenderSettings.fog} {C(RenderSettings.fogColor)} {RenderSettings.fogMode} " +
            $"{N(RenderSettings.fogDensity)} {N(RenderSettings.fogStartDistance)} {N(RenderSettings.fogEndDistance)} " +
            $"ambient {RenderSettings.ambientMode} {C(RenderSettings.ambientLight)} sky {Describe(RenderSettings.skybox)}"
        };
        foreach (GameObject root in trial.gameObject.scene.GetRootGameObjects())
            Dump(root.transform, "", lines);
        return lines;
    }

    /// <summary>Records the visible and physical properties of one object and its children.</summary>
    private static void Dump(Transform node, string parent, List<string> lines)
    {
        string path = parent + "/" + node.name;
        var line = new StringBuilder(path).Append(node.gameObject.activeSelf ? "" : " off");
        if (node is RectTransform rect)
            line.Append($" rect {V(rect.anchorMin)} {V(rect.anchorMax)} {V(rect.anchoredPosition)} {V(rect.sizeDelta)}");
        else if (!node.GetComponent<Camera>())
            line.Append($" at {V(node.localPosition)} {V(node.localEulerAngles)} {V(node.localScale)}");
        // A canvas scales with the Game view, which is not part of the behaviour under test.
        if (node.GetComponent<Canvas>()) line = new StringBuilder(path);
        foreach (Component component in node.GetComponents<Component>())
        {
            switch (component)
            {
                case MeshFilter filter when filter.sharedMesh:
                    Mesh mesh = filter.sharedMesh;
                    line.Append($" mesh {mesh.vertexCount} {V(mesh.bounds.center)} {V(mesh.bounds.size)}");
                    if (mesh.isReadable) line.Append(" #" + Hash(string.Join(";", mesh.vertices.Select(v => V(v)))));
                    break;
                case Renderer renderer:
                    line.Append($" draw {renderer.enabled} [{string.Join(",", renderer.sharedMaterials.Select(Describe))}]");
                    if (renderer is LineRenderer trail) line.Append($" points {trail.positionCount} width {N(trail.widthMultiplier)}");
                    break;
                case Light light:
                    line.Append($" light {light.type} {C(light.color)} {N(light.intensity)} {N(light.range)} {light.shadows} {N(light.shadowStrength)}");
                    break;
                case BoxCollider box:
                    line.Append($" box {V(box.center)} {V(box.size)} {box.isTrigger}");
                    break;
                case Collider collider:
                    line.Append($" collider {collider.GetType().Name} {collider.isTrigger}");
                    break;
                case Rigidbody body:
                    line.Append($" body {N(body.mass)} {body.isKinematic} {body.constraints}");
                    break;
                case Camera view:
                    line.Append($" camera {view.rect} {N(view.fieldOfView)} {view.clearFlags} {C(view.backgroundColor)}");
                    break;
                case Text text:
                    line.Append($" text '{text.text.Replace("\n", "\\n")}' {text.fontSize} {C(text.color)} {text.alignment}");
                    break;
                case Image image:
                    line.Append($" image {C(image.color)}");
                    break;
                case Button button:
                    line.Append($" button {button.interactable}");
                    break;
            }
        }
        lines.Add(line.ToString());
        foreach (Transform child in node)
            Dump(child, path, lines);
    }

    /// <summary>Summarizes a material by shader, queue, keywords and a hash of its numeric properties.</summary>
    private static string Describe(Material material)
    {
        if (!material) return "none";
        Shader shader = material.shader;
        var values = new StringBuilder();
        for (int i = 0; i < shader.GetPropertyCount(); i++)
        {
            string name = shader.GetPropertyName(i);
            switch (shader.GetPropertyType(i))
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color: values.Append(name + C(material.GetColor(name))); break;
                case UnityEngine.Rendering.ShaderPropertyType.Float:
                case UnityEngine.Rendering.ShaderPropertyType.Range: values.Append(name + N(material.GetFloat(name))); break;
                case UnityEngine.Rendering.ShaderPropertyType.Texture:
                    Texture texture = material.GetTexture(name);
                    if (texture) values.Append($"{name}{texture.width}x{texture.height}");
                    break;
            }
        }
        string keywords = string.Join("+", material.shaderKeywords.OrderBy(k => k, StringComparer.Ordinal));
        return $"{shader.name}:{material.renderQueue}:{keywords}:{Hash(values.ToString())}";
    }

    /// <summary>Appends indexed road stations.</summary>
    private static void AddStations(List<string> lines, string label, Station[] stations)
    {
        for (int i = 0; i < stations.Length; i++)
            lines.Add($"{label} {i:00} {V(stations[i].Center)} width {N(stations[i].Width)} bank {N(stations[i].Bank)}");
    }

    /// <summary>Appends indexed gate planes.</summary>
    private static void AddGates(List<string> lines, string label, Checkpoint[] gates)
    {
        for (int i = 0; i < gates.Length; i++)
            lines.Add($"{label} {i:00} {gates[i].Name} {V(gates[i].Center)} {V(gates[i].Forward)} {N(gates[i].HalfWidth)}");
    }

    /// <summary>
    /// Blanks the property hash of text materials. It includes the size of the font atlas, which Unity
    /// grows with whatever text the Editor session has drawn before, so it is not part of the scene.
    /// </summary>
    private static string WithoutFontAtlas(string line) =>
        System.Text.RegularExpressions.Regex.Replace(line, "(GUI/Text Shader:[0-9]+::)[0-9a-f]{8}", "$1font");

    /// <summary>Compares lines with a stored baseline, allowing numeric differences up to a tolerance.</summary>
    private void Verify(string name, List<string> lines, double tolerance = 0)
    {
        lines.Sort(StringComparer.Ordinal);
        string folder = Path.Combine(Application.dataPath, "DriftCircuit/Tests/Snapshots~");
        string path = Path.Combine(folder, name + ".txt");
        string actual = Path.Combine(folder, name + ".actual.txt");
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(path, lines);
            failures.Add(name + ": recorded a new baseline");
            return;
        }
        string[] expected = File.ReadAllLines(path);
        int differences = Math.Abs(expected.Length - lines.Count);
        string first = null;
        for (int i = 0; i < Math.Min(expected.Length, lines.Count); i++)
        {
            if (Matches(WithoutFontAtlas(expected[i]), WithoutFontAtlas(lines[i]), tolerance)) continue;
            differences++;
            first ??= $"\n  was {expected[i]}\n  now {lines[i]}";
        }
        if (differences == 0)
        {
            File.Delete(actual);
            return;
        }
        File.WriteAllLines(actual, lines);
        failures.Add($"{name}: {differences} lines differ ({expected.Length} -> {lines.Count}){first}");
    }

    /// <summary>Compares two lines word by word, treating numbers within the tolerance as equal.</summary>
    private static bool Matches(string a, string b, double tolerance)
    {
        if (a == b) return true;
        if (tolerance <= 0) return false;
        string[] left = a.Split(' '), right = b.Split(' ');
        if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] == right[i]) continue;
            if (!double.TryParse(left[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ||
                !double.TryParse(right[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) ||
                Math.Abs(x - y) > tolerance)
                return false;
        }
        return true;
    }

    /// <summary>Fails once with every mismatch collected by the test.</summary>
    private void Report()
    {
        if (failures.Count > 0)
            Assert.Fail(string.Join("\n", failures));
    }

    /// <summary>Formats a number to two decimals without a negative zero.</summary>
    private static string N(float value) =>
        (Mathf.Abs(value) < 0.005f ? 0f : value).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Formats a vector.</summary>
    private static string V(Vector3 v) => $"({N(v.x)} {N(v.y)} {N(v.z)})";

    /// <summary>Formats a color.</summary>
    private static string C(Color c) => $"<{N(c.r)} {N(c.g)} {N(c.b)} {N(c.a)}>";

    /// <summary>Stable 32-bit FNV-1a hash, used to keep long property lists readable.</summary>
    private static string Hash(string value)
    {
        uint hash = 2166136261;
        foreach (char c in value)
            hash = unchecked((hash ^ c) * 16777619);
        return hash.ToString("x8");
    }

    /// <summary>Puts a preference back, removing it if it did not exist.</summary>
    private static void RestorePreference(string key, int value)
    {
        if (value < 0) PlayerPrefs.DeleteKey(key);
        else PlayerPrefs.SetInt(key, value);
        PlayerPrefs.Save();
    }
}
