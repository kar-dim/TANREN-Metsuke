using System;
using System.Collections.Generic;
using System.Linq;
using ReactiveUI;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;

namespace TANREN_Metsuke.ViewModels;

// view model for the home page, shows the total volume and the volume of each muscle group
public class SummaryViewModel : ViewModelBase, IBodyMapSource
{
    private readonly List<WorkoutSession> sessions;
    private readonly double totalVolume;
    private double secondaryWeight;
    private Dictionary<MuscleGroup, double> muscleVolumes = [];
    private double maxMuscleVolume;

    public bool IsImperial { get; private set; }

    public string StatsDisplay =>
        $"{sessions.Count} sessions  |  {WeightHelper.FormatVolume(totalVolume, IsImperial)} total volume";

    public event Action? DataChanged;

    public SummaryViewModel(List<WorkoutSession> sessions, double secondaryWeight, bool imperial = false)
    {
        this.sessions = sessions;
        IsImperial = imperial;
        totalVolume = sessions.Sum(s => s.TotalVolume);
        Recompute(secondaryWeight);
    }

    public void Recompute(double weight)
    {
        secondaryWeight = weight;
        muscleVolumes = VolumeCalculator.ComputeVolumes(sessions, weight);
        maxMuscleVolume = muscleVolumes.Values.DefaultIfEmpty(0).Max();
        DataChanged?.Invoke();
    }

    public void UpdateImperial(bool useImperial)
    {
        IsImperial = useImperial;
        this.RaisePropertyChanged(nameof(StatsDisplay));
        DataChanged?.Invoke();
    }

    public double VolumeOf(MuscleGroup muscle) => muscleVolumes.GetValueOrDefault(muscle);

    // volume compared to the most trained muscle (0 to 1), for the heat map
    public double Intensity(MuscleGroup muscle) => maxMuscleVolume > 0 ? VolumeOf(muscle) / maxMuscleVolume : 0;

    public MuscleDetailViewModel CreateDetailViewModel(MuscleGroup muscle)
    {
        var history = VolumeCalculator.GetHistoryForMuscle(sessions, muscle, includeSecondary: secondaryWeight > 0);
        return new MuscleDetailViewModel(muscle, VolumeOf(muscle), history, IsImperial);
    }
}
