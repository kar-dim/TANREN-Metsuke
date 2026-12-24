using System;
using System.Collections.Generic;
using System.Linq;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;

namespace TANREN_Metsuke.ViewModels;

// view model for the personal records of each muscle group
public class RecordsViewModel : ViewModelBase, IBodyMapSource
{
    private Dictionary<MuscleGroup, List<ExercisePersonalRecord>> records;

    public int TotalExercisesTracked { get; }

    public event Action? DataChanged;

    public RecordsViewModel(List<WorkoutSession> sessions, bool imperial = false)
    {
        records = PersonalRecordCalculator.Compute(sessions, imperial);
        // an exercise can list several primary muscles, we count distinct exercises to not count duplicates
        TotalExercisesTracked = records.Values.SelectMany(list => list).DistinctBy(pr => pr.ExerciseId).Count();
    }

    public List<ExercisePersonalRecord> GetRecords(MuscleGroup muscle) => records.GetValueOrDefault(muscle) ?? [];

    public void UpdateImperial(bool imperial)
    {
        records = records.ToDictionary(pair => pair.Key, pair => pair.Value.Select(pr => pr with { Imperial = imperial }).ToList());
        DataChanged?.Invoke();
    }
}
