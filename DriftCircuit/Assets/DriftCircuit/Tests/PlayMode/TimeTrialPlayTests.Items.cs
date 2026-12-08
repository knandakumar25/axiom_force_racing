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

// Power-ups in a running race.
public sealed partial class TimeTrialPlayTests
{
    /// <summary>Stages both racers' hits, a dodge, rival offense/defense, and same-step Shield precedence.</summary>
    [UnityTest]
    public IEnumerator FluxShieldStagedContactsAndRivalUse()
    {
        yield return SelectQuickRace();
        yield return new WaitUntil(() => trial.Rules.Phase == TrialPhase.Racing);
        Kart player = trial.PlayerKart, other = trial.Rival.Kart;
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
        Kart player = trial.PlayerKart;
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
        Kart player = trial.PlayerKart, other = trial.Rival.Kart;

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

    /// <summary>Stages a physics pose and rebases race progression to avoid fabricated checkpoint crossings.</summary>
    private void StageItemKart(Kart kart, Vector3 position, Vector3 forward, float speed)
    {
        kart.Place(position, forward); kart.Body.linearVelocity = forward * speed;
        (kart == trial.PlayerKart ? trial.Rules : trial.Rival.Rules).Rebase(position);
        Physics.SyncTransforms();
    }

    /// <summary>Runs the real controller with one pending edge to test deterministic contact-step precedence.</summary>
    private void QueueItemStep()
    {
        trial.ItemRequested = true;
        trial.StepRace();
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
        Kart player = trial.PlayerKart;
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
        Assert.That(trial.ItemRequested, Is.False);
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
        trial.ItemRequested = true;
        trial.StepRace();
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
        AiDriver rival = trial.Rival;
        Kart player = trial.PlayerKart;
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
}
