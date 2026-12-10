using System.Collections.Generic;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// One race from countdown to results: the built track, every racer, items, cameras and pause.
    /// It exists only while racing. <see cref="GameApp"/> creates it, steps it from Unity's callbacks
    /// and ends it. The order of operations inside <see cref="FixedStep"/> is part of the behaviour:
    /// recoveries happen before occupancy checks, and all items resolve before anyone is driven.
    /// </summary>
    internal sealed class RaceSession
    {
        private const int TotalFieldRacers = 10;
        // Rate of approach for remote karts: 35% of the remaining gap per frame at 60 frames a second.
        private const float RemoteSharpness = 25.85f;

        private readonly TrialInput input;
        private readonly RaceSettings settings;
        private readonly List<Object> owned = new();
        private readonly GameObject raceRoot;
        private readonly TrackBuilder course;
        private readonly KartFactory karts;
        private readonly RaceCameras cameras;
        private readonly TrialGhost ghost;
        private readonly ItemPool playerPool, rivalPool;
        private readonly Racer[] players;
        private readonly List<Racer> rivals = new();
        // The AI and crossing code take plain lists, so these mirror the racers above.
        private readonly List<AiDriver> aiDrivers = new();
        private readonly Dictionary<int, Kart> remoteKarts = new();
        private readonly TimeTrialRecorder recorder;
        // Achievements belong to player one, who owns the account; computer racers never earn them.
        private readonly AchievementTracker achievements;
        private readonly ShortcutTracker shortcut;
        private float previousTimeScale;
        private float shownGo;
        private bool ownsPause;

        internal CourseDefinition Circuit { get; }
        internal RaceMode Mode { get; }
        internal RaceItems Items { get; private set; }
        internal RaceResult? Result { get; private set; }
        internal Kart[] PlayerKarts { get; }

        /// <summary>Player one's rules.</summary>
        internal TrialRules Rules => players[0].Rules;

        /// <summary>
        /// The phase of the race as a whole: that of the first player still racing, and
        /// <see cref="TrialPhase.Finished"/> only once every local player has finished.
        /// </summary>
        internal TrialPhase Phase
        {
            get
            {
                foreach (Racer player in players)
                    if (player.Rules.Phase != TrialPhase.Finished)
                        return player.Rules.Phase;
                return TrialPhase.Finished;
            }
        }

        /// <summary>Time since GO. A finished player's clock stops, so this is the longest one.</summary>
        private double Clock
        {
            get
            {
                double longest = 0;
                foreach (Racer player in players)
                    longest = System.Math.Max(longest, player.Rules.Elapsed);
                return longest;
            }
        }

        internal TrialRules Player2Rules => players.Length >= 2 ? players[1].Rules : null;
        internal IReadOnlyList<AiDriver> AiRivals => aiDrivers;
        internal bool ItemsEnabled => players[0].Pickups != null;

        /// <summary>Screen area of each local player.</summary>
        internal Rect[] Viewports => cameras.Viewports;

        private Kart PlayerOne => players[0].Kart;
        private Kart PlayerTwo => players.Length >= 2 ? players[1].Kart : null;
        private bool Solo => Mode == RaceMode.TimeTrial;

        /// <summary>
        /// The kart computer racers react to: player one, or the next player still racing once player
        /// one is parked. A parked kart cannot be touched, so yielding or aiming at it would be wrong.
        /// </summary>
        private Kart AiOpponent
        {
            get
            {
                foreach (Racer player in players)
                    if (player.Rules.Phase != TrialPhase.Finished) return player.Kart;
                return PlayerOne;
            }
        }

        /// <summary>
        /// Builds the track and the field. Call <see cref="BeginCountdown"/> before the first step.
        /// </summary>
        /// <param name="quickRace">Adds a computer field and items for a single player.</param>
        /// <param name="online">Races other players' karts, with no computer field and no items.</param>
        internal RaceSession(CourseDefinition circuit, bool quickRace, bool online, int playerCount, Transform parent,
            RaceSetup setup, RaceSettings settings, TrialInput input, TimeTrialRecorder recorder, TrialVisualCatalog visuals,
            AchievementTracker achievements)
        {
            Circuit = circuit;
            Mode = online ? RaceMode.Online : playerCount > 1 ? RaceMode.LocalSplit
                : quickRace ? RaceMode.QuickRace : RaceMode.TimeTrial;
            this.settings = settings;
            this.input = input;
            this.recorder = recorder;
            this.achievements = achievements;
            shortcut = new ShortcutTracker(
                RouteSampler.Sample(circuit.Main, true, circuit.RouteBounds.HasValue),
                RouteSampler.Sample(circuit.Shortcut, false, circuit.RouteBounds.HasValue));
            raceRoot = new GameObject(circuit.Name);
            raceRoot.transform.SetParent(parent, false);
            course = new TrackBuilder(circuit, raceRoot.transform, owned, visuals);
            course.Build();
            course.ShowRouteBeacon(settings.ShowBeacon);
            input.SetPlayerCount(playerCount);
            karts = new KartFactory(circuit, course, raceRoot.transform, owned, visuals);

            players = new Racer[playerCount];
            PlayerKarts = new Kart[playerCount];
            for (int p = 0; p < playerCount; p++)
            {
                string kartName = playerCount == 1 ? "Player kart" : $"Player {p + 1} kart";
                PlayerKarts[p] = karts.Build(kartName, setup.DriverAt(p), out _);
                players[p] = new Racer(PlayerKarts[p], new TrialRules(circuit.Gates, circuit.Start));
            }

            bool enableItems = (quickRace || playerCount > 1) && PickupLayouts.GatesFor(circuit).Length > 0;
            if (enableItems)
            {
                bool randomPool = CircuitProfile.For(circuit).RandomItems;
                playerPool = randomPool ? new ItemPool(1337) : null;
                rivalPool = randomPool ? new ItemPool(7331) : null;
                foreach (Racer player in players)
                    player.Pickups = new ItemPickups(circuit, playerPool);
                course.BuildRelayGates();
                Items = new RaceItems(course, circuit);
                foreach (Racer player in players)
                    player.Shield = karts.BuildShield(player.Kart);
            }

            if (Mode != RaceMode.TimeTrial)
            {
                int aiCount = online ? 0 : Mathf.Max(0, TotalFieldRacers - playerCount);
                for (int i = 0; i < aiCount; i++)
                {
                    Kart aiKart = karts.Build(i == 0 ? "Rival kart" : $"Rival {i + 1} kart",
                        setup.AiDriverProfile(playerCount, i), out Material tailLights);
                    var driver = new AiDriver(circuit, aiKart, tailLights);
                    var racer = new Racer(driver);
                    aiDrivers.Add(driver);
                    rivals.Add(racer);
                    if (!enableItems) continue;
                    racer.Pickups = new ItemPickups(circuit, rivalPool);
                    racer.Shield = karts.BuildShield(aiKart);
                }
            }
            else
                ghost = new TrialGhost(raceRoot.transform, PlayerOne.Body.transform, karts.GhostMaterial());

            cameras = new RaceCameras(circuit, course, raceRoot.transform, owned, playerCount);
        }

        /// <summary>Places the karts on a 2-wide staggered grid and locks bodies until GO.</summary>
        internal void BeginCountdown()
        {
            RestoreTimeScale();
            foreach (Racer player in players)
            {
                player.ClearRequests();
                player.Kart.ClearItems();
                // A player who had finished was taken out of contact.
                player.Kart.Body.detectCollisions = true;
            }
            Items?.Clear();
            foreach (Racer player in players)
                if (player.Shield) player.Shield.enabled = false;
            foreach (Racer rival in rivals)
            {
                if (rival.Shield) rival.Shield.enabled = false;
                rival.Kart.ClearItems();
            }
            foreach (Racer player in players)
                player.Pickups?.Restart();
            foreach (Racer rival in rivals)
                rival.Pickups?.Restart();
            playerPool?.Reset();
            rivalPool?.Reset();
            shownGo = 0f;
            recorder.Reset(Circuit, Solo);
            shortcut.Reset();
            Result = null;

            Vector3 gridSide = Vector3.Cross(Vector3.up, Circuit.StartForward) * AiDriver.GridOffset;
            bool multiGrid = players.Length > 1 || rivals.Count > 0;
            for (int p = 0; p < players.Length; p++)
            {
                Vector3 position = !multiGrid ? Circuit.Start : GridPosition(p, gridSide);
                players[p].Rules.Restart(position);
                PlacePlayer(p, position, Circuit.StartForward);
                players[p].Kart.Freeze();
            }
            for (int i = 0; i < rivals.Count; i++)
            {
                Vector3 position = GridPosition(players.Length + i, gridSide);
                rivals[i].Ai.Restart(position, Circuit.StartForward);
                // The primary rival has player contact. Other rivals still make contact with each other.
                if (i > 0)
                {
                    Collider rivalCollider = rivals[i].Kart.Body.GetComponent<Collider>();
                    foreach (Kart player in PlayerKarts)
                        Physics.IgnoreCollision(rivalCollider, player.Body.GetComponent<Collider>(), true);
                }
            }
            course.UpdateCrossing(Clock, PlayerKarts, aiDrivers);
            ghost?.Refresh(null, 0, 0, false);
            course.ShowExpected(0);
        }

        /// <summary>Starts a clean run from an open pause or result screen.</summary>
        internal void Retry()
        {
            if (Phase == TrialPhase.Finished || Phase == TrialPhase.Paused)
                BeginCountdown();
        }

        /// <summary>Latches item presses for the next physics step; presses outside racing are discarded.</summary>
        internal void LatchItems()
        {
            for (int p = 0; p < players.Length; p++)
            {
                Racer player = players[p];
                if (player.Rules.Phase != TrialPhase.Racing || !ItemsEnabled || player.ResetRequested)
                    player.ItemRequested = false;
                else if (input.Slot(p).Item.WasPressedThisFrame())
                    player.ItemRequested = true;
            }
        }

        /// <summary>Latches reset presses; a reset also drops a latched item press.</summary>
        internal void LatchResets()
        {
            for (int p = 0; p < players.Length; p++)
            {
                if (players[p].Rules.Phase == TrialPhase.Racing && input.Slot(p).Reset.WasPressedThisFrame())
                {
                    players[p].ResetRequested = true;
                    players[p].ItemRequested = false;
                }
            }
        }

        /// <summary>Drops a drift whose button was let go while paused.</summary>
        internal void CancelReleasedDrifts()
        {
            for (int p = 0; p < players.Length; p++)
            {
                if (input.Slot(p).Drift.WasReleasedThisFrame())
                    players[p].Kart.CancelDrift();
            }
        }

        /// <summary>Player one's latched item press.</summary>
        internal bool PlayerOneItemRequested
        {
            get => players[0].ItemRequested;
            set => players[0].ItemRequested = value;
        }

        /// <summary>Freezes physics and race time while leaving menu input responsive, or resumes.</summary>
        internal void TogglePause()
        {
            foreach (Racer player in players)
                player.ItemRequested = false;
            ToggleRacePhases();
            if (Phase == TrialPhase.Paused)
            {
                for (int p = 0; p < players.Length; p++)
                {
                    if (!input.Slot(p).Drift.IsPressed())
                        players[p].Kart.CancelDrift();
                }
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                ownsPause = true;
            }
            else
                RestoreTimeScale();
        }

        /// <summary>Resumes if this race paused the game; used when the app is disabled.</summary>
        internal void ReleasePause()
        {
            if (!ownsPause)
                return;
            ToggleRacePhases();
            RestoreTimeScale();
        }

        /// <summary>Advances countdown or applies the racing step, including respawn and gate checks.</summary>
        internal void FixedStep()
        {
            if (Phase == TrialPhase.Countdown)
            {
                StepCountdown();
                return;
            }
            if (Phase != TrialPhase.Racing)
                return;

            SampleProgress();
            if (Phase == TrialPhase.Finished)
            {
                Finish();
                return;
            }
            RecoverRacers();

            // Both recovery attempts precede occupancy checks and all driving input.
            Kart activeOther = players.Length >= 2 && players[1].Rules.Phase == TrialPhase.Racing
                ? PlayerTwo
                : (rivals.Count > 0 && rivals[0].Ready ? rivals[0].Kart : null);
            course.UpdateCrossing(Clock, PlayerKarts, aiDrivers);
            CollectPickups(activeOther);
            UseItems();
            Drive(activeOther);
            Items?.Advance(Time.fixedDeltaTime);
            ShowEffects();
        }

        /// <summary>Counts the lights down and releases every kart at GO.</summary>
        private void StepCountdown()
        {
            foreach (Racer player in players)
                player.Pickups?.Sample(player.Kart, player.Rules);
            foreach (Racer rival in rivals)
                rival.Pickups?.Sample(rival.Kart, rival.Rules);
            foreach (Racer player in players)
                player.Rules.Tick(Time.fixedDeltaTime, player.Kart.Body.position);
            foreach (Racer rival in rivals)
                rival.Rules.Tick(Time.fixedDeltaTime, rival.Kart.Body.position);

            if (Rules.Phase != TrialPhase.Racing)
                return;
            foreach (Racer player in players)
                player.Kart.Body.isKinematic = false;
            foreach (Racer rival in rivals)
                rival.Kart.Body.isKinematic = false;
            if (Solo)
                recorder.Capture(Rules.Elapsed, PlayerOne);
            shownGo = 0.75f;
        }

        /// <summary>Passes gates, records time-trial progress and retires finishers.</summary>
        private void SampleProgress()
        {
            for (int p = 0; p < players.Length; p++)
            {
                Racer player = players[p];
                player.OutOfBounds = false;
                if (player.Rules.Phase != TrialPhase.Racing)
                    continue;
                player.OutOfBounds = player.Kart.OutOfBounds;
                int oldGate = player.Rules.NextGate;
                int oldLap = player.Rules.Laps;
                Sample(player);
                if (p == 0)
                {
                    if (player.Rules.Laps > oldLap)
                        achievements.Unlock(AchievementRules.FirstLap);
                    if (!player.OutOfBounds && shortcut.Advance(player.Kart.Body.position))
                        achievements.Unlock(AchievementRules.Shortcut);
                }
                if (p == 0 && (player.Rules.NextGate != oldGate || player.Rules.Laps != oldLap))
                {
                    if (Solo)
                        recorder.Checkpoint(Rules.Elapsed, oldLap * Circuit.Gates.Length + oldGate);
                    course.ShowExpected(Rules.NextGate);
                }
                if (players.Length > 1 && player.Rules.Phase == TrialPhase.Finished)
                    Park(player);
            }
            if (Solo && !players[0].OutOfBounds)
                recorder.Capture(Rules.Elapsed, PlayerOne);

            foreach (Racer rival in rivals)
            {
                rival.OutOfBounds = false;
                if (rival.Rules.Phase != TrialPhase.Racing)
                    continue;
                rival.OutOfBounds = rival.Kart.OutOfBounds;
                Sample(rival);
                if (rival.Rules.Phase == TrialPhase.Finished)
                {
                    Items?.RemoveOwned(rival.Kart);
                    rival.Ai.Retire();
                }
            }
        }

        /// <summary>
        /// Stops a split-screen finisher where it is, with no hazards left behind and no contact,
        /// so that it cannot block the players still racing.
        /// </summary>
        private void Park(Racer player)
        {
            Items?.RemoveOwned(player.Kart);
            player.ItemRequested = false;
            player.Kart.Freeze();
            player.Kart.Body.detectCollisions = false;
            if (player.Shield) player.Shield.enabled = false;
        }

        /// <summary>Stops the field once every player has finished and works out the result.</summary>
        private void Finish()
        {
            foreach (Racer player in players)
            {
                player.ItemRequested = false;
                player.Kart.Freeze();
            }
            if (Solo)
            {
                recorder.Finish(Circuit, Rules, PlayerOne.Driver);
                achievements.Finished(Circuit, timeTrial: true, online: false, wonQuickRace: false, recorder.BeatRecord);
                return;
            }
            foreach (Racer rival in rivals)
                rival.Kart.Freeze();
            var field = new List<RaceEntry>(players.Length + rivals.Count);
            for (int p = 0; p < players.Length; p++)
                field.Add(Entry(players.Length > 1 ? $"P{p + 1}" : "Player", players[p]));
            for (int i = 0; i < rivals.Count; i++)
                field.Add(Entry(i == 0 ? "Rival" : $"Rival {i + 1}", rivals[i]));
            Result = RaceResult.Rank(field);
            bool won = Mode == RaceMode.QuickRace
                && System.Array.Exists(Result.Value.Standings, s => s.Name == "Player" && s.Place == 1);
            achievements.Finished(Circuit, timeTrial: false, Mode == RaceMode.Online, won, beatRecord: false);
        }

        /// <summary>One racer's finish time, or how far it had got.</summary>
        private RaceEntry Entry(string name, Racer racer)
        {
            TrialRules rules = racer.Rules;
            if (rules.Phase == TrialPhase.Finished)
                return new RaceEntry(name, rules.Elapsed, Circuit.Gates.Length * TrialRules.LapCount, 0f);
            return new RaceEntry(name, null, rules.Laps * Circuit.Gates.Length + rules.NextGate,
                Vector3.Distance(racer.Kart.Body.position, rules.ExpectedGate.Center));
        }

        /// <summary>Puts reset, fallen or stuck racers back on the road when there is room.</summary>
        private void RecoverRacers()
        {
            for (int p = 0; p < players.Length; p++)
            {
                Racer player = players[p];
                if (player.Rules.Phase != TrialPhase.Racing)
                    continue;
                if (player.ResetRequested || player.OutOfBounds)
                {
                    player.ItemRequested = false;
                    if (TryRespawn(player, out Vector3 respawn, out Vector3 forward))
                    {
                        player.ResetRequested = false;
                        player.OutOfBounds = false;
                        PlacePlayer(p, respawn, forward);
                        if (p == 0)
                            shortcut.Reset();
                        Items?.Recover(player.Kart);
                        if (p == 0 && Solo)
                            recorder.Capture(Rules.Elapsed, PlayerOne, reset: true);
                    }
                }
            }

            foreach (Racer rival in rivals)
            {
                rival.Ready = rival.Rules.Phase == TrialPhase.Racing;
                if (rival.Ready && (rival.OutOfBounds || rival.Ai.NeedsRecovery))
                {
                    rival.Ready = TryRespawn(rival, out Vector3 respawn, out Vector3 forward);
                    if (rival.Ready)
                    {
                        rival.Ai.Recover(respawn, forward);
                        Items?.Recover(rival.Kart);
                    }
                }
            }
        }

        /// <summary>Hands out items; a racer behind the one it is compared with draws from better odds.</summary>
        private void CollectPickups(Kart activeOther)
        {
            Racer first = players[0];
            bool playerTrailing = activeOther != null &&
                ((players.Length >= 2 && first.Progress < players[1].Progress)
                 || (rivals.Count > 0 && first.Progress < rivals[0].Progress));
            first.Pickups?.Sample(first.Kart, first.Rules, playerTrailing);
            // The other players are compared with player one, as their slipstream is.
            for (int p = 1; p < players.Length; p++)
                players[p].Pickups?.Sample(players[p].Kart, players[p].Rules, players[p].Progress < first.Progress);
            foreach (Racer rival in rivals)
            {
                if (rival.Ready)
                    rival.Pickups?.Sample(rival.Kart, rival.Rules, rival.Progress < first.Progress);
            }
        }

        /// <summary>Lets the AI decide, then activates and resolves items for everyone.</summary>
        private void UseItems()
        {
            foreach (Racer rival in rivals)
            {
                if (rival.Ready)
                    rival.Ai.Decide(AiOpponent, Time.fixedDeltaTime, course.Crossing, ItemsEnabled, aiDrivers);
            }

            for (int p = 0; p < players.Length; p++)
            {
                Racer player = players[p];
                if (player.Rules.Phase == TrialPhase.Racing && player.ItemRequested && !player.OutOfBounds)
                    Items?.Activate(player.Kart, player.Kart.Grounded, input.Slot(p).Brake.ReadValue<float>());
                player.ItemRequested = false;
            }
            if (PlayerOne.ItemsUsed > 0)
                achievements.Unlock(AchievementRules.FirstItem);

            foreach (Racer rival in rivals)
            {
                if (rival.Ready) rival.Ai.ActivateItem(AiOpponent, Items);
            }
            foreach (Racer player in players)
            {
                if (player.Rules.Phase == TrialPhase.Racing && !player.OutOfBounds)
                    Items?.Resolve(player.Kart);
            }
            foreach (Racer rival in rivals)
            {
                if (rival.Ready) Items?.Resolve(rival.Kart);
            }
        }

        /// <summary>Applies player input and AI decisions to the karts.</summary>
        private void Drive(Kart activeOther)
        {
            for (int p = 0; p < players.Length; p++)
            {
                Racer player = players[p];
                if (player.Rules.Phase != TrialPhase.Racing || player.OutOfBounds)
                    continue;
                TrialInput.PlayerSlotActions slot = input.Slot(p);
                float throttle = slot.Throttle.ReadValue<float>();
                float brake = slot.Brake.ReadValue<float>();
                float steer = slot.Steer.ReadValue<float>();
                bool drift = slot.Drift.IsPressed();
                // A parked finisher gives no tow.
                Kart draftTarget = p == 0 ? activeOther
                    : Rules.Phase == TrialPhase.Finished ? null : PlayerOne;
                player.Kart.Step(throttle, brake, steer, drift, player.Kart.Grounded,
                    Time.fixedDeltaTime, false, RaceItems.IsInSlipstream(player.Kart, draftTarget));
                player.Kart.AdvanceEffects(Time.fixedDeltaTime);
                if (p == 0 && player.Kart.DriftBoosts > 0)
                    achievements.Unlock(AchievementRules.FirstDriftBoost);
            }
            foreach (Racer rival in rivals)
            {
                if (rival.Ready)
                {
                    rival.Ai.Apply(Time.fixedDeltaTime, false, RaceItems.IsInSlipstream(rival.Kart, AiOpponent));
                    rival.Kart.AdvanceEffects(Time.fixedDeltaTime);
                }
            }
        }

        /// <summary>Shows shield outlines and the route beacon.</summary>
        private void ShowEffects()
        {
            bool beacon = settings.ShowBeacon;
            foreach (Racer player in players)
            {
                bool racing = player.Rules.Phase == TrialPhase.Racing;
                if (player.Shield) player.Shield.enabled = racing && player.Kart.ShieldActive;
                beacon |= racing && player.Kart.BeaconActive;
            }
            foreach (Racer rival in rivals)
            {
                if (rival.Shield) rival.Shield.enabled = rival.Ready && rival.Kart.ShieldActive;
            }
            course.ShowRouteBeacon(beacon);
        }

        /// <summary>Lets the "GO" banner time out.</summary>
        internal void AdvanceGoBanner(float delta) => shownGo = Mathf.Max(0f, shownGo - delta);

        /// <summary>Writes each player's panel and the shared overlay.</summary>
        internal void RefreshHud(RaceHud hud)
        {
            for (int p = 0; p < players.Length; p++)
            {
                Kart current = players[p].Kart;
                // Player one is compared with player two or the first rival, the others with player one.
                Racer other = p > 0 ? players[0]
                    : players.Length >= 2 && players[1].Rules.Phase != TrialPhase.Finished ? players[1]
                    : rivals.Count > 0 ? rivals[0] : null;
                Kart opponent = other != null && other.Rules.Phase != TrialPhase.Finished ? other.Kart : null;
                hud.RefreshPlayer(p, players[p].Rules, current, shownGo > 0f,
                    p == 0 ? recorder.CheckpointDelta : null, Items?.Incoming(current) ?? false,
                    Items?.IncomingPulse(current) ?? false, RaceItems.IsInSlipstream(current, opponent));
            }
            hud.RefreshRaceOverlay(Phase, Rules, recorder.Result, Result);
        }

        /// <summary>Moves the ghost and cameras once the frame's motion has settled.</summary>
        internal void LateFrame(bool showGhost)
        {
            if (ghost != null && Rules.Phase != TrialPhase.Paused)
            {
                // Match the one-step interpolation used by the player body.
                double frameOffset = System.Math.Clamp(Time.timeAsDouble - Time.fixedTimeAsDouble, 0, Time.fixedDeltaTime);
                double renderTime = System.Math.Max(0, Rules.Elapsed - Time.fixedDeltaTime + frameOffset);
                ghost.Refresh(recorder.Comparison, Rules.Elapsed, renderTime, showGhost && Rules.Phase == TrialPhase.Racing);
            }
            cameras.Follow(PlayerKarts, 1f - Mathf.Exp(-8f * Time.deltaTime));
        }

        /// <summary>Creates and moves the karts of other players in an online race.</summary>
        /// <param name="delta">Seconds since the last frame.</param>
        internal void ApplyRemotes(IReadOnlyDictionary<int, RemotePeerState> peers, float delta)
        {
            RemoveDeparted(peers);
            float blend = 1f - Mathf.Exp(-RemoteSharpness * delta);
            foreach (var peer in peers)
            {
                if (!remoteKarts.TryGetValue(peer.Key, out Kart remote))
                {
                    DriverProfile driver = System.Array.Find(DriverProfile.All, d => d.Id == peer.Value.DriverId)
                        ?? DriverProfile.SuryaPrime;
                    remote = karts.Build($"Remote {peer.Key}", driver, out _);
                    remote.Body.isKinematic = true;
                    remoteKarts[peer.Key] = remote;
                }
                remote.Body.transform.position = Vector3.Lerp(remote.Body.transform.position, peer.Value.Position, blend);
                remote.Body.transform.rotation = Quaternion.Slerp(remote.Body.transform.rotation,
                    Quaternion.Euler(0f, peer.Value.RotationY, 0f), blend);
            }
        }

        /// <summary>Destroys the karts of players who are no longer reported by the relay.</summary>
        private void RemoveDeparted(IReadOnlyDictionary<int, RemotePeerState> peers)
        {
            List<int> departed = null;
            foreach (var remote in remoteKarts)
            {
                if (!peers.ContainsKey(remote.Key))
                    (departed ??= new List<int>()).Add(remote.Key);
            }
            if (departed == null)
                return;
            foreach (int id in departed)
            {
                GameObject body = remoteKarts[id].Body.gameObject;
                body.SetActive(false);
                Object.Destroy(body);
                remoteKarts.Remove(id);
            }
        }

        /// <summary>Removes the race: items, pause, scene objects, lighting and runtime assets.</summary>
        internal void End()
        {
            Items?.Clear();
            Items = null;
            RestoreTimeScale();
            raceRoot.SetActive(false);
            Object.Destroy(raceRoot);
            ReleaseResources();
        }

        /// <summary>Restores scene lighting and destroys the meshes and materials this race created.</summary>
        internal void ReleaseResources()
        {
            course.Environment.Atmosphere.Restore();
            foreach (Object item in owned)
                Object.Destroy(item);
            owned.Clear();
        }

        /// <summary>Samples one racer's gates, ignoring the jump made by a fall.</summary>
        private static void Sample(Racer racer)
        {
            Vector3 position = racer.Kart.Body.position;
            if (racer.OutOfBounds)
                racer.Rules.Rebase(position);
            racer.Rules.Tick(Time.fixedDeltaTime, position);
        }

        /// <summary>Finds a free spot at the last gate: the middle, then either side.</summary>
        private bool TryRespawn(Racer racer, out Vector3 position, out Vector3 forward)
        {
            var respawn = Circuit.Respawn(racer.Rules.LastGate);
            position = respawn.Position;
            forward = respawn.Forward;
            Quaternion rotation = Quaternion.LookRotation(forward);
            Vector3 side = Vector3.Cross(Vector3.up, forward) * 2.4f;
            if (RecoveryPositionFree(racer.Kart, position, rotation))
                return true;
            position = respawn.Position + side;
            if (RecoveryPositionFree(racer.Kart, position, rotation))
                return true;
            position = respawn.Position - side;
            return RecoveryPositionFree(racer.Kart, position, rotation);
        }

        /// <summary>True when no other kart overlaps the proposed placement.</summary>
        private bool RecoveryPositionFree(Kart racer, Vector3 position, Quaternion rotation)
        {
            foreach (Kart other in PlayerKarts)
                if (other != racer && other.Body.detectCollisions && racer.OverlapsAt(position, rotation, other))
                    return false;
            foreach (AiDriver rival in aiDrivers)
                if (rival.Kart != racer && racer.OverlapsAt(position, rotation, rival.Kart))
                    return false;
            return true;
        }

        /// <summary>Pauses or resumes every racer's clock.</summary>
        private void ToggleRacePhases()
        {
            foreach (Racer player in players)
                player.Rules.TogglePause();
            foreach (Racer rival in rivals)
                rival.Rules.TogglePause();
        }

        /// <summary>Releases the simulation pause owned by this race.</summary>
        private void RestoreTimeScale()
        {
            if (!ownsPause)
                return;
            Time.timeScale = previousTimeScale;
            ownsPause = false;
        }

        /// <summary>Grid slot: two abreast, rows 3.8 m apart behind the start line.</summary>
        private Vector3 GridPosition(int slotIndex, Vector3 gridSide)
        {
            int row = slotIndex / 2;
            float side = slotIndex % 2 == 0 ? 1f : -1f;
            return Circuit.Start + gridSide * side - Circuit.StartForward * (row * 3.8f);
        }

        /// <summary>Places a player's kart, rebases gate sampling, and hard-cuts its camera.</summary>
        private void PlacePlayer(int slot, Vector3 position, Vector3 forward)
        {
            players[slot].Kart.Place(position, forward);
            players[slot].Rules.Rebase(position);
            cameras.Cut(slot, position, forward);
        }
    }
}
