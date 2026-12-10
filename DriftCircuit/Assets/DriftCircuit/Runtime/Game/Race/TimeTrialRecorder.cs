using System.Collections.Generic;

namespace DriftCircuit
{
    /// <summary>
    /// Records a solo run (checkpoint times and ghost poses), compares it with the personal best and
    /// saves and uploads it at the finish. Only a time trial feeds it, so other modes leave record
    /// files untouched.
    /// </summary>
    internal sealed class TimeTrialRecorder
    {
        private readonly TrialRecordStore records;
        private readonly IRacingSaveStore store;
        private readonly List<double> checkpointTimes = new();
        private readonly List<GhostPose> poses = new();

        /// <summary>The personal best being raced against; null outside a time trial or with none saved.</summary>
        internal TrialRecord Comparison { get; private set; }

        /// <summary>Seconds ahead (negative) or behind the personal best at the last checkpoint.</summary>
        internal double? CheckpointDelta { get; private set; }

        internal RecordResult Result { get; private set; }

        /// <summary>The finished run improved a record that existed before it; a first record does not count.</summary>
        internal bool BeatRecord => Comparison != null && (Result & (RecordResult.Lap | RecordResult.Total)) != 0;

        /// <summary>Creates a recorder over local records and the account store.</summary>
        internal TimeTrialRecorder(TrialRecordStore records, IRacingSaveStore store)
        {
            this.records = records;
            this.store = store;
        }

        /// <summary>Clears the run; <paramref name="solo"/> loads the personal best to compare with.</summary>
        internal void Reset(CourseDefinition circuit, bool solo)
        {
            Comparison = solo ? records.Load(circuit) : null;
            CheckpointDelta = null;
            Result = RecordResult.None;
            checkpointTimes.Clear();
            poses.Clear();
        }

        /// <summary>Notes a passed gate; <paramref name="index"/> counts gates across all laps.</summary>
        internal void Checkpoint(double elapsed, int index)
        {
            checkpointTimes.Add(elapsed);
            if (Comparison != null)
                CheckpointDelta = elapsed - Comparison.Checkpoints[index];
        }

        /// <summary>Adds a ghost pose; <paramref name="reset"/> marks a recovery so replay does not blend across it.</summary>
        internal void Capture(double elapsed, Kart kart, bool reset = false) =>
            poses.Add(new GhostPose(elapsed, kart.Body.position, kart.Body.rotation, reset));

        /// <summary>Saves the finished run if it is a new best, then uploads the stored record.</summary>
        internal void Finish(CourseDefinition circuit, TrialRules rules, DriverProfile driver)
        {
            Result = records.SaveResult(circuit, rules, checkpointTimes.ToArray(), poses.ToArray(),
                driver.Id, driver.DisplayName);
            if (Result == RecordResult.SaveFailed)
                return;
            TrialRecord latest = records.Load(circuit);
            if (latest != null) _ = store.SyncRecordAsync(circuit, latest);
        }
    }
}
