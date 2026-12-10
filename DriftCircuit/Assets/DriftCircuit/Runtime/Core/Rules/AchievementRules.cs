using System;
using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>
    /// The twenty achievements and what earns them. The ids are also typed into the Epic developer
    /// portal (docs/EOS_SETUP.md), so renaming one breaks it for players.
    /// </summary>
    internal static class AchievementRules
    {
        internal const string FirstLap = "first_lap", FirstFinish = "first_finish", FirstWin = "first_win",
            FirstDriftBoost = "first_drift_boost", FirstItem = "first_item", NewRecord = "new_record",
            WorldTour = "world_tour", Shortcut = "shortcut", OnlineRace = "online_race",
            CupComplete = "cup_complete";

        /// <summary>The achievement for winning a Quick Race on every circuit of a cup.</summary>
        internal static string CupWin(CourseDefinition.Cup cup) => "cup_win_" + cup switch
        {
            CourseDefinition.Cup.City => "city",
            CourseDefinition.Cup.Skyline => "skyline",
            CourseDefinition.Cup.Europe => "europe",
            CourseDefinition.Cup.NorthAmerica => "north_america",
            CourseDefinition.Cup.SouthAmerica => "south_america",
            CourseDefinition.Cup.Africa => "africa",
            CourseDefinition.Cup.MiddleEast => "middle_east",
            CourseDefinition.Cup.SouthAsia => "south_asia",
            CourseDefinition.Cup.EastAsia => "east_asia",
            CourseDefinition.Cup.Oceania => "oceania",
            _ => throw new ArgumentOutOfRangeException(nameof(cup))
        };

        /// <summary>
        /// What player one earns by finishing a race.
        /// </summary>
        /// <param name="beatRecord">A time trial improved a record that already existed.</param>
        /// <param name="wonCircuits">Ids of circuits won in Quick Race, including this race.</param>
        /// <param name="hasRecord">Whether a circuit has a saved time-trial record.</param>
        internal static List<string> ForFinish(CourseDefinition circuit, bool timeTrial, bool online,
            bool wonQuickRace, bool beatRecord, ICollection<string> wonCircuits, Func<CourseDefinition, bool> hasRecord)
        {
            var earned = new List<string> { FirstFinish };
            if (circuit.CircuitCup > CourseDefinition.Cup.Skyline) earned.Add(WorldTour);
            if (online) earned.Add(OnlineRace);
            if (beatRecord) earned.Add(NewRecord);
            CourseDefinition[] cup = CourseDefinition.ForCup(circuit.CircuitCup);
            if (wonQuickRace)
            {
                earned.Add(FirstWin);
                if (Array.TrueForAll(cup, c => wonCircuits.Contains(c.Id))) earned.Add(CupWin(circuit.CircuitCup));
            }
            // Only a time trial can add the record that completes a cup.
            if (timeTrial && Array.TrueForAll(cup, c => hasRecord(c))) earned.Add(CupComplete);
            return earned;
        }
    }
}
