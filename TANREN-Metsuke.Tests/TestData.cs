using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TANREN_Metsuke.Services;
using Xunit;

// don't run the tests at the same time, they all share the exercise catalog and the chart settings
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace TANREN_Metsuke.Tests;

// fake workouts go in the test output folder, never touch the user's real data
internal sealed class TestData : IDisposable
{
    public string Root { get; } = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
    public string Workouts => Path.Combine(Root, "workouts");
    public TestData() => Directory.CreateDirectory(Workouts);
    public void Write(string name, string json) => File.WriteAllText(Path.Combine(Workouts, name), json, new UTF8Encoding(false));
    public static string Workout(string date, int reps = 10, double kg = 30) =>
        JsonSerializer.Serialize(new { date, entries = new[] { new { exerciseId = "bench_press", sets = new[] { new { reps, kg } } } } });
    // hash the same UTF-8 text that the upload will send
    public static SyncFileMetadata Metadata(string name, string json) => new(name, 0, Hash(json));
    public static string Hash(string json) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    public static JsonElement Content(string json) => JsonDocument.Parse(json).RootElement.Clone();
    public void Dispose()
    {
        // delete only the folder that this test made
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }
}
