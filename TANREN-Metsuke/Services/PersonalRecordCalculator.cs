using System;
using System.Collections.Generic;
using System.Linq;
using TANREN_Metsuke.Models;

namespace TANREN_Metsuke.Services;

// finds the personal records of every exercise from the workouts
public static class PersonalRecordCalculator
{
    // Kiroku used to save pounds with 2 kg decimals and now uses 4. The same lb weight can be off by up to
    // 0.0054 kg because of this. That's not a new record. The smallest real step (0.25 lb = 0.113 kg) is way bigger
    private const double SameWeightKg = 0.006;

    private sealed class Best
    {
        public SetRecord? Weight, SetVolume, Reps;
        public SessionVolumeRecord? Session;
        public int SessionReps;
    }

    // sessions must be sorted by date, on a tie the first date stays
    public static Dictionary<MuscleGroup, List<ExercisePersonalRecord>> Compute(List<WorkoutSession> sessions, bool imperial = false)
    {
        var bests = new Dictionary<string, Best>();
        foreach (var session in sessions)
            foreach (var group in session.Entries.GroupBy(e => e.ExerciseId))
            {
                if (!bests.TryGetValue(group.Key, out var best))
                    bests[group.Key] = best = new Best();
                AddSession(best, session.Date, group.SelectMany(e => e.Sets));
            }

        var result = new Dictionary<MuscleGroup, List<ExercisePersonalRecord>>();
        foreach (var (id, best) in bests)
        {
            if (best.Reps == null || ExerciseCatalog.Get(id) is not { } def)
                continue;

            var pr = new ExercisePersonalRecord(id, def.Name, best.Weight, best.SetVolume, best.Reps, best.Session, imperial);
            foreach (var muscle in def.PrimaryMuscles)
            {
                if (!result.TryGetValue(muscle, out var list))
                    result[muscle] = list = [];
                list.Add(pr);
            }
        }

        foreach (var list in result.Values)
            list.Sort((a, b) => string.Compare(a.ExerciseName, b.ExerciseName, StringComparison.OrdinalIgnoreCase));

        return result;
    }

    private static void AddSession(Best best, DateOnly date, IEnumerable<WorkoutSet> sets)
    {
        double volume = 0;
        var weightedReps = 0;
        foreach (var set in sets)
        {
            if (set.Kg < 0 || !double.IsFinite(set.Kg) || set.Reps <= 0)
                continue;
            var record = new SetRecord(set.Kg, set.Reps, date);
            if (best.Reps == null || set.Reps > best.Reps.Reps || (set.Reps == best.Reps.Reps && IsHeavier(set.Kg, best.Reps.Kg)))
                best.Reps = record;
            if (set.Kg == 0)
                continue;
            volume += record.Volume;
            weightedReps += set.Reps;
            // heavier wins, same weight needs more reps
            if (best.Weight == null || IsHeavier(set.Kg, best.Weight.Kg) || (!IsHeavier(best.Weight.Kg, set.Kg) && set.Reps > best.Weight.Reps))
                best.Weight = record;
            if (best.SetVolume == null || IsMoreVolume(record.Volume, set.Reps, best.SetVolume.Volume, best.SetVolume.Reps))
                best.SetVolume = record;
        }
        if (volume > 0 && (best.Session == null || IsMoreVolume(volume, weightedReps, best.Session.Volume, best.SessionReps)))
        {
            best.Session = new SessionVolumeRecord(volume, date);
            best.SessionReps = weightedReps;
        }
    }

    private static bool IsHeavier(double kg, double bestKg) => kg - bestKg > SameWeightKg;

    // every rep can have that small rounding difference, on both sides. That's why we use the bigger rep count
    private static bool IsMoreVolume(double volume, int reps, double bestVolume, int bestReps) =>
        volume - bestVolume > SameWeightKg * Math.Max(reps, bestReps);
}
