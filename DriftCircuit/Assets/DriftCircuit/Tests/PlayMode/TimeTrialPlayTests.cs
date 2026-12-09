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

/// <summary>
/// Drives the serialized time-trial scene with Input System virtual devices. The tests are grouped by
/// area in the TimeTrialPlayTests.*.cs files; this file holds the setup and the shared helpers.
/// </summary>
public sealed partial class TimeTrialPlayTests
{
    private Keyboard keyboard;
    private Gamepad pad;
    private GameApp trial;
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
        GameApp.RecordDirectoryOverride = recordDirectory;
        GameApp.SaveStoreOverride = new InMemoryRacingSaveStore();
        originalGhostPreference = PlayerPrefs.GetInt(GameApp.GhostPreference, -1);
        PlayerPrefs.DeleteKey(GameApp.GhostPreference);
        keyboard = InputSystem.AddDevice<Keyboard>();
        pad = InputSystem.AddDevice<Gamepad>();
        yield return LoadScene(GameApp.ScenePath);
    }

    /// <summary>Returns the Editor to its original timing and input configuration.</summary>
    [UnityTearDown]
    public IEnumerator UnloadTrial()
    {
        Time.captureDeltaTime = 0f;
        if (trial)
            yield return SceneManager.UnloadSceneAsync(trial.gameObject.scene);
        GameApp.RecordDirectoryOverride = null;
        GameApp.SaveStoreOverride = null;
        if (Directory.Exists(recordDirectory))
            Directory.Delete(recordDirectory, true);
        if (originalGhostPreference < 0)
            PlayerPrefs.DeleteKey(GameApp.GhostPreference);
        else
            PlayerPrefs.SetInt(GameApp.GhostPreference, originalGhostPreference);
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

    private string FocusedName => EventSystem.current.currentSelectedGameObject?.name;

    private IEnumerator Activate(string action, bool useKeyboard = false)
    {
        Button button = System.Array.Find(trial.GetComponentsInChildren<Button>(),
            candidate => candidate.name == action && candidate.IsInteractable());
        Assert.That(button, Is.Not.Null, $"Action {action} is unavailable.");
        EventSystem.current.SetSelectedGameObject(button.gameObject);
        yield return useKeyboard ? PressKey(Key.Enter) : PressPad(GamepadButton.South);
    }

    /// <summary>Opens a cup in Race Setup: City and Skyline by their tabs, a World Tour cup by paging with Next Cup.</summary>
    private IEnumerator ShowCup(CourseDefinition.Cup cup)
    {
        if (cup == CourseDefinition.Cup.City) { yield return Activate("City Cup"); yield break; }
        if (cup == CourseDefinition.Cup.Skyline) { yield return Activate("Skyline Cup"); yield break; }
        yield return Activate("World Tour");
        for (int guard = 0; guard < CourseDefinition.Cups.Length && trial.SetupCup != cup; guard++)
            yield return Activate("Next Cup");
        Assert.That(trial.SetupCup, Is.EqualTo(cup));
    }

    private IEnumerator PickCircuit(CourseDefinition circuit)
    {
        yield return ShowCup(circuit.CircuitCup);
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
