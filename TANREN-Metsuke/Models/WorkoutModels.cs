using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace TANREN_Metsuke.Models;

// [JsonRequired] = if the field is missing we reject the file, instead of loading it as 0 or empty
public class WorkoutSet
{
    [JsonRequired]
    public int Reps { get; set; }
    [JsonRequired]
    public double Kg { get; set; }

    [JsonIgnore]
    public double Volume => Reps * Kg;
}

public class WorkoutEntry
{
    [JsonRequired]
    public string ExerciseId { get; set; } = "";
    [JsonRequired]
    public List<WorkoutSet> Sets { get; set; } = [];

    [JsonIgnore]
    public double Volume => Sets.Sum(s => s.Volume);
}

public class WorkoutSession
{
    [JsonRequired]
    public DateOnly Date { get; set; }
    [JsonRequired]
    public List<WorkoutEntry> Entries { get; set; } = [];

    [JsonIgnore]
    public double TotalVolume => Entries.Sum(e => e.Volume);
}
