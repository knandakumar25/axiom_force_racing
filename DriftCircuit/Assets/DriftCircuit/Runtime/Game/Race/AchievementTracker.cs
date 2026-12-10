using System.Threading.Tasks;

namespace DriftCircuit
{
    /// <summary>
    /// Remembers what player one has earned and tells the store platform. Progress is kept even
    /// without a platform, and everything unlocked is sent again at each platform sign-in.
    /// </summary>
    internal sealed class AchievementTracker
    {
        private readonly AchievementStore progress;
        private readonly TrialRecordStore records;
        private readonly IPlatformServices platform;

        /// <summary>Creates the tracker; <paramref name="platform"/> may be null.</summary>
        internal AchievementTracker(AchievementStore progress, TrialRecordStore records, IPlatformServices platform)
        {
            this.progress = progress;
            this.records = records;
            this.platform = platform;
        }

        /// <summary>Unlocks once; later calls do nothing, so it is safe to call every physics step.</summary>
        internal void Unlock(string id)
        {
            if (progress.Unlock(id) && platform != null)
                _ = platform.UnlockAchievementsAsync(new[] { id });
        }

        /// <summary>Records a finished race and unlocks what it earned.</summary>
        internal void Finished(CourseDefinition circuit, bool timeTrial, bool online, bool wonQuickRace, bool beatRecord)
        {
            if (wonQuickRace)
                progress.Win(circuit.Id);
            foreach (string id in AchievementRules.ForFinish(circuit, timeTrial, online, wonQuickRace, beatRecord,
                         progress.WonCircuits, c => records.Load(c) != null))
                Unlock(id);
        }

        /// <summary>Sends everything unlocked, for what was earned while signed out or offline.</summary>
        internal Task SendAllAsync()
        {
            if (platform == null || progress.Unlocked.Count == 0)
                return Task.CompletedTask;
            var ids = new string[progress.Unlocked.Count];
            for (int i = 0; i < ids.Length; i++)
                ids[i] = progress.Unlocked[i];
            return platform.UnlockAchievementsAsync(ids);
        }
    }
}
