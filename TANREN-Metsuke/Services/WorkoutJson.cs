using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using TANREN_Metsuke.Models;

namespace TANREN_Metsuke.Services;

// same checks for files that come from sync and files already on disk
public static class WorkoutJson
{
    public const string CustomExercisesFilename = "custom_exercises.json";

    // only plain date names, this way an upload can't sneak in a folder or a path
    public static bool IsWorkoutFilename(string? name) =>
        name is { Length: 15 } && name.EndsWith(".json", StringComparison.Ordinal) &&
        DateOnly.TryParseExact(name[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
        date != DateOnly.MinValue;

    public static bool IsSyncableFilename(string? name) =>
        IsWorkoutFilename(name) || name == CustomExercisesFilename;

    public static WorkoutSession ReadWorkout(string filename, string json)
    {
        if (!IsWorkoutFilename(filename))
            throw new InvalidDataException("Expected a dated workout filename.");
        // required fields are marked on the models, a missing kg must not turn into 0
        var session = Deserialize<WorkoutSession>(json);
        if (session.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != filename[..10])
            throw new InvalidDataException("The workout date must match its filename.");
        if (session.Entries == null)
            throw new InvalidDataException("Workout entries cannot be null.");
        foreach (var entry in session.Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.ExerciseId) || entry.Sets == null)
                throw new InvalidDataException("Every entry needs an exercise ID and a set list.");
            foreach (var set in entry.Sets)
                if (set == null || set.Reps <= 0 || !double.IsFinite(set.Kg) || set.Kg < 0 || !double.IsFinite(set.Volume))
                    throw new InvalidDataException("Sets require positive reps and a finite, nonnegative weight.");
        }
        // every set can be fine and the total can still be too big
        if (!double.IsFinite(session.TotalVolume))
            throw new InvalidDataException("Workout volume is too large.");
        // older files can have empty entries, no harm, but they don't count as workouts
        session.Entries.RemoveAll(e => e.Sets.Count == 0);
        return session;
    }

    public static List<ExerciseDefinition> ReadCustomExercises(string json)
    {
        var dtos = Deserialize<List<CustomExerciseDto>>(json);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var definitions = new List<ExerciseDefinition>();
        foreach (var dto in dtos)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Id) || string.IsNullOrWhiteSpace(dto.Name) || !ids.Add(dto.Id) ||
                dto.PrimaryMuscles == null || dto.SecondaryMuscles == null || dto.PrimaryMuscles.Count == 0)
                throw new InvalidDataException("Custom exercises require unique IDs, names and primary muscles.");
            // drop repeated muscles, one exercise shouldn't count the same muscle twice
            var primary = dto.PrimaryMuscles.Select(ParseMuscle).Distinct().ToList();
            var secondary = dto.SecondaryMuscles.Select(ParseMuscle).Distinct().ToList();
            if (primary.Intersect(secondary).Any())
                throw new InvalidDataException("A muscle cannot be both primary and secondary.");
            definitions.Add(new ExerciseDefinition { Id = dto.Id, Name = dto.Name, PrimaryMuscles = primary, SecondaryMuscles = secondary });
        }
        return definitions;
    }

    public static void Validate(string filename, string json)
    {
        if (filename == CustomExercisesFilename)
            _ = ReadCustomExercises(json);
        else
            _ = ReadWorkout(filename, json);
    }

    private static MuscleGroup ParseMuscle(string name) =>
        Enum.TryParse<MuscleGroup>(name, true, out var muscle) && Enum.IsDefined(muscle)
            ? muscle : throw new InvalidDataException($"Unknown muscle: {name}");

    private static T Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonDefaults.CaseInsensitive) ?? throw new InvalidDataException("The file cannot be null.");
        }
        catch (JsonException ex) { throw new InvalidDataException($"Invalid JSON: {ex.Message}", ex); }
    }
}

// read the muscle names as text first, then we check that we know each one
file sealed class CustomExerciseDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<string> PrimaryMuscles { get; set; } = [];
    public List<string> SecondaryMuscles { get; set; } = [];
}
