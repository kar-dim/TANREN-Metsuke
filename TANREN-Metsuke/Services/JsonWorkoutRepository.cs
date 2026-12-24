using System;
using System.Collections.Generic;
using System.IO;
using TANREN_Metsuke.Models;

namespace TANREN_Metsuke.Services;

// loads the workouts from the JSON files of a folder,
// each file has one WorkoutSession in it
public class JsonWorkoutRepository(string folder, Action<string>? onWarning = null)
{
    public List<WorkoutSession> LoadAll()
    {
        lock (WorkoutStorage.Gate)
        {
            WorkoutStorage.Recover(folder);
            return LoadSnapshot();
        }
    }

    private List<WorkoutSession> LoadSnapshot()
    {
        List<WorkoutSession> sessions = [];
        if (!Directory.Exists(folder))
            return sessions;

        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            var name = Path.GetFileName(file);
            if (!WorkoutJson.IsWorkoutFilename(name))
                continue;
            try
            {
                var session = WorkoutJson.ReadWorkout(name, File.ReadAllText(file));
                if (session.Entries.Count > 0)
                    sessions.Add(session);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                onWarning?.Invoke($"Skipped {name}: {ex.Message}");
            }
        }
        sessions.Sort((a, b) => a.Date.CompareTo(b.Date));
        return sessions;
    }
}
