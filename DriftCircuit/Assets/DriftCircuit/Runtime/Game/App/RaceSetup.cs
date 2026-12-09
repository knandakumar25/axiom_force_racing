namespace DriftCircuit
{
    /// <summary>
    /// What the player has picked on Race Setup: cup, circuit, race type, player count and drivers.
    /// Kept in memory only, so choices survive a race but not a restart of the game.
    /// </summary>
    internal sealed class RaceSetup
    {
        private readonly int[] selectedCircuitIndices = new int[CourseDefinition.Cups.Length];
        private readonly int[] driverIndices = { 0, 1, 2, 3 };
        private CourseDefinition.Cup activeCup = CourseDefinition.Cup.City;

        /// <summary>Circuits of the chosen cup, in menu order.</summary>
        internal CourseDefinition[] Circuits => CourseDefinition.ForCup(activeCup);

        /// <summary>The cup being shown.</summary>
        internal CourseDefinition.Cup ActiveCup => activeCup;

        /// <summary>True while one of the World Tour cups (any cup after City and Skyline) is shown.</summary>
        internal bool InWorldTour => activeCup > CourseDefinition.Cup.Skyline;

        /// <summary>The World Tour cup last shown, so the World Tour tab returns to it.</summary>
        private CourseDefinition.Cup lastWorldCup = CourseDefinition.Cup.Europe;

        /// <summary>Position of the chosen circuit in <see cref="Circuits"/>; each cup remembers its own.</summary>
        internal int SelectedCircuitIndex => selectedCircuitIndices[(int)activeCup];

        internal CourseDefinition SelectedCircuit => Circuits[SelectedCircuitIndex];
        internal SetupRaceType RaceType { get; set; }
        internal int PlayerCount { get; set; } = 2;

        /// <summary>Shows another cup.</summary>
        internal void ChooseCup(CourseDefinition.Cup cup)
        {
            activeCup = cup;
            if (InWorldTour) lastWorldCup = cup;
        }

        /// <summary>The World Tour tab: shows the World Tour cup that was open last, or the first one.</summary>
        internal void ChooseWorldTour() => ChooseCup(lastWorldCup);

        /// <summary>Moves to the next (+1) or previous (-1) World Tour cup, wrapping at the ends.</summary>
        internal void StepWorldCup(int direction)
        {
            int first = (int)CourseDefinition.Cup.Europe, count = CourseDefinition.Cups.Length - first;
            int current = InWorldTour ? (int)activeCup - first : (int)lastWorldCup - first;
            ChooseCup((CourseDefinition.Cup)(first + (current + direction % count + count) % count));
        }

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
