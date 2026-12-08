namespace DriftCircuit
{
    /// <summary>
    /// What the player has picked on Race Setup: cup, circuit, race type, player count and drivers.
    /// Kept in memory only, so choices survive a race but not a restart of the game.
    /// </summary>
    internal sealed class RaceSetup
    {
        private readonly int[] selectedCircuitIndices = new int[2];
        private readonly int[] driverIndices = { 0, 1, 2, 3 };
        private CourseDefinition.Cup activeCup = CourseDefinition.Cup.City;

        /// <summary>Circuits of the chosen cup, in menu order.</summary>
        internal CourseDefinition[] Circuits =>
            activeCup == CourseDefinition.Cup.City ? CourseDefinition.All : CourseDefinition.Skyline;

        /// <summary>Position of the chosen circuit in <see cref="Circuits"/>; each cup remembers its own.</summary>
        internal int SelectedCircuitIndex => selectedCircuitIndices[(int)activeCup];

        internal CourseDefinition SelectedCircuit => Circuits[SelectedCircuitIndex];
        internal SetupRaceType RaceType { get; set; }
        internal int PlayerCount { get; set; } = 2;

        /// <summary>Shows another cup.</summary>
        internal void ChooseCup(CourseDefinition.Cup cup) => activeCup = cup;

        /// <summary>Selects a circuit within the current cup.</summary>
        internal void ChooseCircuit(int index) => selectedCircuitIndices[(int)activeCup] = index;

        /// <summary>The driver picked for a local player slot (0 to 3).</summary>
        internal DriverProfile DriverAt(int slot) => DriverProfile.All[driverIndices[slot]];

        /// <summary>Quick Race rival: player two's pick, or the next driver when that matches player one.</summary>
        internal DriverProfile QuickRaceRival => DriverProfile.All[QuickRaceRivalIndex];

        private int QuickRaceRivalIndex => driverIndices[1] == driverIndices[0]
            ? DriverProfile.NextIndex(driverIndices[0]) : driverIndices[1];

        /// <summary>Advances a slot to the next driver. A Quick Race rival never matches player one.</summary>
        internal void CycleDriver(int slot)
        {
            bool rival = slot == 1 && RaceType == SetupRaceType.QuickRace;
            int next = DriverProfile.NextIndex(rival ? QuickRaceRivalIndex : driverIndices[slot]);
            driverIndices[slot] = rival && next == driverIndices[0] ? DriverProfile.NextIndex(next) : next;
        }

        /// <summary>Driver for the computer racer at <paramref name="aiIndex"/> behind the players.</summary>
        internal DriverProfile AiDriverProfile(int players, int aiIndex)
        {
            if (aiIndex == 0 && players == 1)
                return QuickRaceRival;
            return DriverProfile.All[(driverIndices[0] + players + aiIndex) % DriverProfile.All.Length];
        }
    }
}
