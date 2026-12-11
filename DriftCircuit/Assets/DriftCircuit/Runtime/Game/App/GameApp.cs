using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DriftCircuit
{
    /// <summary>
    /// The game's single component and entry point. It owns the menu state, the account and online
    /// controllers and, while racing, one <see cref="RaceSession"/>, and passes Unity's callbacks on
    /// to them. <see cref="Rules"/> is null exactly when the menu is showing.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        public const string ScenePath = "Assets/DriftCircuit/Scenes/LittleTokyoSkyportTimeTrial.unity";

        public const string MenuScenePath = "Assets/DriftCircuit/Scenes/TrackSelect.unity";
        internal const string GhostPreference = "DriftCircuit.ShowGhost";
        internal const string BeaconPreference = "DriftCircuit.ShowBeacon";
        internal static string RecordDirectoryOverride { get; set; }
        internal static IRacingSaveStore SaveStoreOverride { get; set; }
        /// <summary>Test seam: the online platform to use when the store or record folder is replaced.</summary>
        internal static IPlatformServices PlatformOverride { get; set; }
        /// <summary>Test seam: receives sign-in addresses instead of the system browser.</summary>
        internal static System.Action<string> OpenUrlOverride { get; set; }
        /// <summary>Test seam: ignores the optional local art catalog, as on a machine without it.</summary>
        internal static bool VisualsDisabledOverride { get; set; }

        [SerializeField] private bool startAtTrackSelect;
        private readonly RaceSetup setup = new();
        private RaceSettings settings;
        private TrialRecordStore records;
        private IRacingSaveStore saveStore;
        private TimeTrialRecorder recorder;
        private AchievementTracker achievements;
        private TrialVisualCatalog visuals;
        private TrialInput input;
        private RaceHud hud;
        private AccountController account;
        private OnlineRaceController online;
        private RaceSession session;
        private IPlatformServices platform;
        private string presenceTemplate;
        private IReadOnlyDictionary<string, string> presenceParameters;
        // Kept after a race ends, so it reports the last race's player count in the menu.
        private int playerCount = 1;

        internal CourseDefinition[] SetupCircuits => setup.Circuits;
        internal CourseDefinition.Cup SetupCup => setup.ActiveCup;
        internal int SelectedCircuitIndex => setup.SelectedCircuitIndex;
        internal SetupRaceType RaceType => setup.RaceType;
        internal int SetupPlayerCount => setup.PlayerCount;
        internal DriverProfile DriverAt(int slot) => setup.DriverAt(slot);
        internal DriverProfile P1Driver => setup.DriverAt(0);
        internal DriverProfile P2Driver => setup.DriverAt(1);
        internal DriverProfile QuickRaceRival => setup.QuickRaceRival;
        internal IRacingSaveStore SaveStore => saveStore;

        internal CourseDefinition Circuit => session?.Circuit;
        internal RaceItems Items => session?.Items;
        internal bool ItemsEnabled => session?.ItemsEnabled ?? false;
        internal Kart[] PlayerKarts => session?.PlayerKarts ?? System.Array.Empty<Kart>();
        internal Kart PlayerKart => session?.PlayerKarts[0];
        internal Kart Player2Kart => session != null && session.PlayerKarts.Length >= 2 ? session.PlayerKarts[1] : null;
        internal TrialRules Player2Rules => session?.Player2Rules;
        internal int PlayerCount => playerCount;
        internal bool TwoPlayerMode => playerCount >= 2;
        internal IReadOnlyList<AiDriver> AiRivals => session?.AiRivals ?? System.Array.Empty<AiDriver>();
        internal AiDriver Rival => AiRivals.Count > 0 ? AiRivals[0] : null;
        internal RaceResult? RaceResult => session?.Result;
        public TrialRules Rules => session?.Rules;
        public Rigidbody KartBody => PlayerKart?.Body;
        public bool BoostReady => PlayerKart?.BoostReady ?? false;
        public bool BoostActive => PlayerKart?.BoostActive ?? false;

        /// <summary>Test seam: advances the race by exactly one fixed step; the caller simulates physics.</summary>
        internal void StepRace() => FixedUpdate();

        /// <summary>Test seam: applies relay state to the other players' karts for one frame.</summary>
        internal void ApplyRemotes(IReadOnlyDictionary<int, RemotePeerState> peers, float delta) =>
            session?.ApplyRemotes(peers, delta);

        /// <summary>Test seam: player one's latched item press.</summary>
        internal bool ItemRequested
        {
            get => session?.PlayerOneItemRequested ?? false;
            set { if (session != null) session.PlayerOneItemRequested = value; }
        }

        /// <summary>Creates the services and HUD, then shows the menu or the scene's circuit.</summary>
        private void Awake()
        {
            visuals = VisualsDisabledOverride ? null : Resources.Load<TrialVisualCatalog>(TrialVisualCatalog.ResourceName);
            input = new TrialInput();
            records = new TrialRecordStore(RecordDirectoryOverride ??
                Path.Combine(Application.persistentDataPath, "time-trial-records"));
            settings = new RaceSettings();
            hud = new RaceHud(transform, TogglePause, Retry, OpenTrackSelect, this);
            // A test that replaces the store or the record folder must never reach the real platform.
            IPlatformServices platform = SaveStoreOverride != null || RecordDirectoryOverride != null
                ? PlatformOverride : PlatformServices.Create();
            this.platform = platform;
            saveStore = SaveStoreOverride ?? (platform is IPlatformCloud cloud
                ? new PlatformRacingSaveStore(platform, cloud) : new HttpRacingSaveStore());
            recorder = new TimeTrialRecorder(records, saveStore);
            if (platform != null)
                hud.AddPlatformAccount(() => account.PlatformEpic(), () => account.PlatformGuestOrSignOut(),
                    () => account.PlatformDelete());
            // Tests keep progress inside their record folder, so they never touch the player's.
            string progress = RecordDirectoryOverride != null
                ? Path.Combine(RecordDirectoryOverride, "achievements", "progress.json")
                : Path.Combine(Application.persistentDataPath, "achievements.json");
            achievements = new AchievementTracker(new AchievementStore(progress), records, platform);
            account = new AccountController(saveStore, hud, () => this && isActiveAndEnabled, () => session == null,
                platform, OpenUrlOverride, () =>
                {
                    // Whatever was earned or driven while signed out goes to this player now.
                    _ = achievements.SendAllAsync();
                    _ = UploadRecordsAsync();
                    if (presenceTemplate != null)
                        platform?.SetPresence(presenceTemplate, presenceParameters);
                });
            // Rooms come from the platform when it has them, else from the race relay.
            IRaceRoom room = platform is IPlatformRooms platformRooms
                ? new PlatformRaceRoom(platformRooms, () => platform.Player != null)
                : new NetRaceClient();
            online = new OnlineRaceController(room, saveStore, hud, circuit => StartCircuit(circuit, online: true),
                platform == null ? null : () => platform.Player is { IsGuest: false } player ? player.Name : null);
            if (startAtTrackSelect)
                OpenTrackSelect();
            else
                StartCircuit(CourseDefinition.Tokyo);
            _ = account.RestoreSessionAsync();
        }

        /// <summary>Starts whatever Race Setup currently describes.</summary>
        internal void StartSelectedRace()
        {
            StartCircuit(setup.SelectedCircuit, setup.RaceType == SetupRaceType.QuickRace,
                players: setup.RaceType == SetupRaceType.LocalSplit ? setup.PlayerCount : 1);
        }

        /// <summary>Creates a solo time trial, 10-racer Quick Race, 2-4P split-screen race, or online race.</summary>
        internal void StartCircuit(CourseDefinition definition, bool quickRace = false, bool online = false, int players = 1)
        {
            if (session != null) return;
            this.online.CancelPendingStart();
            playerCount = players;
            session = new RaceSession(definition, quickRace, online, players, transform, setup, settings, input,
                recorder, visuals, achievements);
            hud.ShowCircuit(definition.Name, quickRace, session.Viewports, session.ItemsEnabled, online);
            session.BeginCountdown();
            session.RefreshHud(hud);
            string mode = online ? "online_race" : quickRace ? "quick_race" : players > 1 ? "split_screen" : "time_trial";
            bool secondBucket = IsSecondPresenceBucket(definition.Id);
            SetPresence(secondBucket ? mode + "_b" : mode,
                new Dictionary<string, string> { [secondBucket ? "circuit_b" : "circuit"] = definition.Id });
        }

        private static bool IsSecondPresenceBucket(string circuitId) => circuitId is
            "shanghai-bund-night" or "bangkok-canal-rush" or "hanoi-lake-loop" or "sydney-harbour-bridge" or
            "auckland-volcano-rim" or "reykjavik-lava-fields" or "honolulu-diamond-head" or "hobart-mount-wellington";

        /// <summary>Releases the current race before showing the menu.</summary>
        internal void OpenTrackSelect()
        {
            if (session?.Mode == RaceMode.Online)
                online.LeaveRoom();
            session?.End();
            session = null;
            online.CancelPendingStart();
            hud.ShowSetup(this, records, settings.ShowGhost, settings.ShowBeacon);
            account.RefreshStatus();
            SetPresence("race_setup");
        }

        /// <summary>Updates the player's localized rich presence template on the active platform.</summary>
        private void SetPresence(string templateId, IReadOnlyDictionary<string, string> parameters = null)
        {
            if (string.IsNullOrWhiteSpace(templateId)) return;
            presenceTemplate = templateId;
            presenceParameters = parameters != null ? new Dictionary<string, string>(parameters) : null;
            if (platform?.Player != null)
                platform.SetPresence(presenceTemplate, presenceParameters);
        }

        /// <summary>Menu action: shows another cup.</summary>
        internal void ChooseCup(CourseDefinition.Cup cup)
        {
            setup.ChooseCup(cup);
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: opens the World Tour cups at the one shown last.</summary>
        internal void ChooseWorldTour()
        {
            setup.ChooseWorldTour();
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: moves to the next or previous World Tour cup.</summary>
        internal void StepWorldCup(int direction)
        {
            setup.StepWorldCup(direction);
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: selects a circuit.</summary>
        internal void ChooseCircuit(int index)
        {
            setup.ChooseCircuit(index);
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: time trial, Quick Race or local split screen.</summary>
        internal void ChooseRaceType(SetupRaceType type)
        {
            setup.RaceType = type;
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: number of split-screen players.</summary>
        internal void ChoosePlayerCount(int count)
        {
            setup.PlayerCount = count;
            hud.UpdateSetup(this, records);
        }

        /// <summary>Menu action: next driver for a slot.</summary>
        internal void CycleDriver(int slot)
        {
            setup.CycleDriver(slot);
            hud.UpdateSetup(this, records);
        }

        internal void OpenOnlineModal() => hud.ShowOnlineModal();
        /// <summary>Sends every local time-trial record to the account now signed in.</summary>
        private async System.Threading.Tasks.Task UploadRecordsAsync()
        {
            foreach (CourseDefinition circuit in CourseDefinition.AllCircuits)
            {
                TrialRecord record = records.Load(circuit);
                if (record != null)
                    await saveStore.SyncRecordAsync(circuit, record);
            }
        }

        internal void HostOnlineRoom() => online.Host(setup.SelectedCircuit, P1Driver);
        internal void JoinOnlineRoom(string code) => online.Join(code, P1Driver);
        internal void StartOnlineRace() => online.StartRace();
        internal void ToggleAuth() => account.ToggleAuth();
        internal void ShowLeaderboard() => account.ShowLeaderboard(setup.SelectedCircuit);
        internal void TurnLeaderboardTrack(int direction) => account.TurnLeaderboardTrack(direction);

        /// <summary>Menu action: toggles the ghost and uploads both preferences.</summary>
        internal void ToggleGhost()
        {
            settings.ToggleGhost();
            hud.ShowGhostPreference(settings.ShowGhost);
            _ = saveStore.SyncSettingsAsync(settings.ShowGhost, settings.ShowBeacon);
        }

        /// <summary>Menu action: toggles the route beacon and uploads both preferences.</summary>
        internal void ToggleBeacon()
        {
            settings.ToggleBeacon();
            hud.ShowBeaconPreference(settings.ShowBeacon);
            _ = saveStore.SyncSettingsAsync(settings.ShowGhost, settings.ShowBeacon);
        }

        /// <summary>Starts reading devices when the game is active.</summary>
        private void OnEnable() => input.Enable();

        /// <summary>Restores the caller's time scale if a paused race is disabled or unloaded.</summary>
        private void OnDisable()
        {
            ItemRequested = false;
            input?.Disable();
            online?.ReleaseKeyboard();
            session?.ReleasePause();
        }

        /// <summary>Releases runtime meshes, materials, connections and actions when leaving the scene.</summary>
        private void OnDestroy()
        {
            input?.Dispose();
            online?.Dispose();
            (saveStore as System.IDisposable)?.Dispose();
            session?.ReleaseResources();
        }

        /// <summary>Reads frame-edge button actions, including the actions used during pause.</summary>
        private void Update()
        {
            online.Pump(session == null);
            if (session?.Mode == RaceMode.Online)
                session.ApplyRemotes(online.Remotes, Time.deltaTime);
            online.CaptureRoomCode(hud.EditingRoomCode, input.DeleteCharacter.WasPressedThisFrame());

            // Latch an edge for exactly one racing physics step. Menu/countdown edges are discarded.
            session?.LatchItems();

            if (session == null || session.Phase == TrialPhase.Paused || session.Phase == TrialPhase.Finished)
                UpdateMenuInput();
            else if (input.Pause.WasPressedThisFrame())
                TogglePause();
            else if (session.Phase == TrialPhase.Racing)
                session.LatchResets();

            // A menu button above may have started or ended the race.
            if (session == null)
            {
                account.Poll(Time.unscaledDeltaTime);
                return;
            }
            if (session.Phase == TrialPhase.Racing)
            {
                session.AdvanceGoBanner(Time.deltaTime);
                if (session.Mode == RaceMode.Online)
                    online.SendState(Time.deltaTime, PlayerKart, Rules, P1Driver.Id);
            }
            session.RefreshHud(hud);
        }

        /// <summary>Keyboard and gamepad navigation for the menu, pause and results screens.</summary>
        private void UpdateMenuInput()
        {
            if (session?.Phase == TrialPhase.Paused)
                session.CancelReleasedDrifts();
            bool cancel = input.Cancel.WasPressedThisFrame();
            if (session?.Phase == TrialPhase.Paused && (cancel || input.Pause.WasPressedThisFrame()))
                TogglePause();
            else if (session == null && cancel && hud.CloseSetupDialog())
                online.CancelPendingStart();
            else
            {
                Vector2 direction = Vector2.zero;
                if (input.MenuUp.WasPressedThisFrame()) direction = Vector2.up;
                else if (input.MenuDown.WasPressedThisFrame()) direction = Vector2.down;
                else if (input.MenuLeft.WasPressedThisFrame()) direction = Vector2.left;
                else if (input.MenuRight.WasPressedThisFrame()) direction = Vector2.right;
                bool confirm = input.Confirm.WasPressedThisFrame();
                if (direction != Vector2.zero || confirm)
                    hud.Navigate(direction, confirm);
            }
            hud.UpdateFocusMarker();
        }

        /// <summary>Steps the race at the physics rate.</summary>
        private void FixedUpdate() => session?.FixedStep();

        /// <summary>Follows the interpolated bodies after frame motion has settled.</summary>
        private void LateUpdate() => session?.LateFrame(settings.ShowGhost);

        internal void TogglePause() => session.TogglePause();
        internal void Retry() => session.Retry();
    }
}
