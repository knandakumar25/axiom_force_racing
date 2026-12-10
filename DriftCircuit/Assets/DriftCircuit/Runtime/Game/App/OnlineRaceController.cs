using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DriftCircuit
{
    /// <summary>
    /// Owns the online room: the room dialog, entering a started race and sending the
    /// local kart's state. The remote karts themselves belong to the running race.
    /// </summary>
    internal sealed class OnlineRaceController : IDisposable
    {
        private readonly IRaceRoom client;
        private readonly IRacingSaveStore store;
        /// <summary>With a platform: the player's name, or null for guests and signed-out players.</summary>
        private readonly Func<string> platformName;
        private readonly RaceHud hud;
        private readonly Action<CourseDefinition> enterRace;
        private Keyboard codeKeyboard;
        private bool startPending;
        private float startDeadline;
        private float sendTimer;

        /// <summary>Creates the controller.</summary>
        /// <param name="client">The room service in use; disposed with the controller.</param>
        /// <param name="enterRace">Starts an online race on the room's circuit.</param>
        internal OnlineRaceController(IRaceRoom client, IRacingSaveStore store, RaceHud hud,
            Action<CourseDefinition> enterRace, Func<string> platformName = null)
        {
            this.client = client;
            this.store = store;
            this.platformName = platformName;
            this.hud = hud;
            this.enterRace = enterRace;
        }

        /// <summary>Other players' latest reported state, keyed by their room id.</summary>
        internal System.Collections.Generic.IReadOnlyDictionary<int, RemotePeerState> Remotes => client.Remotes;

        /// <summary>Opens a room on the given circuit.</summary>
        internal async void Host(CourseDefinition circuit, DriverProfile driver) =>
            await client.HostRoomAsync(circuit, driver.Id, DisplayName(driver));

        /// <summary>Joins a room by its code.</summary>
        internal async void Join(string code, DriverProfile driver) =>
            await client.JoinRoomAsync(code, driver.Id, DisplayName(driver));

        /// <summary>Tells the others this player has left, so others stop seeing the kart.</summary>
        internal void LeaveRoom()
        {
            startPending = false;
            _ = client.LeaveRoomAsync();
        }

        /// <summary>The dialog's start button: enters a running race or asks for it to start.</summary>
        internal async void StartRace()
        {
            if (!hud.OnlineOpen || !client.IsConnected || startPending)
                return;
            if (client.RaceStarted)
            {
                EnterRoomRace();
                return;
            }
            if (!client.CanStartRace)
                return;

            startPending = true;
            startDeadline = Time.unscaledTime + 8f;
            await client.StartRaceAsync();
        }

        /// <summary>Forgets a start request, for example when the dialog closes or a race begins.</summary>
        internal void CancelPendingStart() => startPending = false;

        /// <summary>Applies room changes each frame; in the menu it also refreshes the dialog.</summary>
        internal void Pump(bool inMenu)
        {
            bool roomStarted = client.DrainUpdates();
            if (!inMenu)
                return;
            if (!hud.OnlineOpen || Time.unscaledTime >= startDeadline)
                startPending = false;
            bool canEnter = client.IsConnected && client.RaceStarted;
            hud.UpdateOnlineStatus(client.StatusText, (canEnter || client.CanStartRace) && !startPending, canEnter);
            if (roomStarted && hud.OnlineOpen && startPending)
                EnterRoomRace();
        }

        /// <summary>Sends typed characters to the room code box while it is being edited.</summary>
        internal void CaptureRoomCode(bool editing, bool deletePressed)
        {
            Keyboard keyboard = editing ? Keyboard.current : null;
            if (keyboard != codeKeyboard)
            {
                ReleaseKeyboard();
                codeKeyboard = keyboard;
                if (codeKeyboard != null)
                    codeKeyboard.onTextInput += hud.EnterRoomCharacter;
            }
            if (editing && deletePressed)
                hud.DeleteRoomCharacter();
        }

        /// <summary>Stops listening for typed characters.</summary>
        internal void ReleaseKeyboard()
        {
            if (codeKeyboard != null)
                codeKeyboard.onTextInput -= hud.EnterRoomCharacter;
            codeKeyboard = null;
        }

        /// <summary>Sends the local kart's state twenty times a second.</summary>
        internal void SendState(float delta, Kart kart, TrialRules rules, string driverId)
        {
            if ((sendTimer += delta) < 0.05f)
                return;
            sendTimer = 0f;
            _ = client.SendStateAsync(kart.Body.position, kart.Body.rotation.eulerAngles.y,
                kart.ForwardSpeed, rules.Laps, rules.NextGate, driverId);
        }

        /// <summary>Closes the connection.</summary>
        public void Dispose() => client.Dispose();

        /// <summary>Enters the room's race if this build has the same circuit and route revision.</summary>
        private void EnterRoomRace()
        {
            CourseDefinition circuit = RoomCircuit();
            if (circuit != null)
                enterRace(circuit);
        }

        /// <summary>The room's circuit, or null when it is unknown or its revision differs.</summary>
        private CourseDefinition RoomCircuit()
        {
            CourseDefinition circuit = Array.Find(CourseDefinition.AllCircuits, c => c.Id == client.RoomCircuit);
            return circuit != null && circuit.Revision == client.RoomRevision ? circuit : null;
        }

        /// <summary>The account name when signed in, otherwise the driver's name.</summary>
        private string DisplayName(DriverProfile driver) =>
            platformName != null ? platformName() ?? driver.DisplayName
                : store.IsSignedIn ? store.Username : driver.DisplayName;
    }
}
