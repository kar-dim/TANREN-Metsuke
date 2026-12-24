using System.Collections.Generic;
using System.Linq;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;

namespace TANREN_Metsuke.ViewModels;

public class WorkoutSetRow(int index, WorkoutSet set, bool imperial = false)
{
    public string SetLabel { get; } = $"Set {index}";
    public string Reps { get; } = set.Reps.ToString();
    public string Kg { get; } = WeightHelper.FormatWeight(set.Kg, imperial);
}

public class WorkoutEntryRow
{
    public string ExerciseName { get; }
    public List<WorkoutSetRow> Sets { get; }

    public WorkoutEntryRow(WorkoutEntry entry, bool imperial)
    {
        ExerciseName = ExerciseCatalog.Get(entry.ExerciseId)?.Name ?? entry.ExerciseId;
        Sets = [.. entry.Sets.Select((s, i) => new WorkoutSetRow(i + 1, s, imperial))];
    }
}

// view model for one workout: date, total volume and the exercises
public class WorkoutDetailViewModel
{
    public string DateString { get; }
    public string TotalVolume { get; }
    public List<WorkoutEntryRow> Entries { get; }

    public WorkoutDetailViewModel(WorkoutSession session, bool imperial = false)
    {
        DateString = session.Date.ToString("dddd, d MMMM yyyy");
        TotalVolume = $"Total volume: {WeightHelper.FormatVolume(session.TotalVolume, imperial)}";
        Entries = [.. session.Entries.Select(e => new WorkoutEntryRow(e, imperial))];
    }
}
