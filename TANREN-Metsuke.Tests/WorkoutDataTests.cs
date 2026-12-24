using System.Net;
using System.Text.Json;
using TANREN_Metsuke.Services;
using Xunit;

namespace TANREN_Metsuke.Tests;

// bad files must be rejected, but sets with 0 weight are fine
public sealed class WorkoutDataTests
{
    [Theory]
    [InlineData("../2026-10-06.json")]
    [InlineData("2026-02-30.json")]
    [InlineData("0001-01-01.json")]
    [InlineData("settings.json")]
    [InlineData("2026-10-06.JSON")]
    public void InvalidFilenamesAreNotWorkouts(string filename) => Assert.False(WorkoutJson.IsWorkoutFilename(filename));

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"date\":\"2026-10-05\",\"entries\":[]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":null}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[{\"exerciseId\":\"bench_press\",\"sets\":null}]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[{\"exerciseId\":\"bench_press\",\"sets\":[{\"reps\":10}]}]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[null]}")]
    [InlineData("{\"entries\":[]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[{\"sets\":[]}]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[{\"exerciseId\":\"bench_press\"}]}")]
    [InlineData("{\"date\":\"2026-10-06\",\"entries\":[{\"exerciseId\":\"bench_press\",\"sets\":[{\"kg\":10}]}]}")]
    public void InvalidWorkoutsAreRejected(string json) => Assert.ThrowsAny<Exception>(() => WorkoutJson.ReadWorkout("2026-10-06.json", json));

    [Theory]
    [InlineData(-1, 30)]
    [InlineData(0, 30)]
    [InlineData(10, -1)]
    public void InvalidSetValuesAreRejected(int reps, double kg) =>
        Assert.Throws<InvalidDataException>(() => WorkoutJson.ReadWorkout("2026-10-06.json", TestData.Workout("2026-10-06", reps, kg)));

    [Fact]
    public void ZeroLoadIsValidAndEmptyEntriesAreIgnored()
    {
        var workout = WorkoutJson.ReadWorkout("2026-10-06.json", TestData.Workout("2026-10-06", 20, 0));
        Assert.Equal(20, workout.Entries[0].Sets[0].Reps);
        Assert.Equal(0, workout.TotalVolume);
        var empty = WorkoutJson.ReadWorkout("2026-10-06.json", "{\"date\":\"2026-10-06\",\"entries\":[{\"exerciseId\":\"bench_press\",\"sets\":[]}]}");
        Assert.Empty(empty.Entries);
    }

    [Fact]
    public void RepositorySkipsBadDataAndReportsIt()
    {
        using var data = new TestData();
        data.Write("2026-10-06.json", TestData.Workout("2026-10-06"));
        data.Write("2026-10-05.json", "{}");
        data.Write("2026-10-04.json", "{\"date\":\"2026-10-04\",\"entries\":null}");
        data.Write("unrelated.json", "{}");
        data.Write("custom_exercises.json", "[]");
        List<string> warnings = [];
        var sessions = new JsonWorkoutRepository(data.Workouts, warnings.Add).LoadAll();
        Assert.Single(sessions);
        Assert.Equal(300, sessions[0].TotalVolume);
        Assert.Equal(2, warnings.Count);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[{\"id\":\"custom_a\",\"name\":\"A\",\"primaryMuscles\":[\"unknown\"]}]")]
    [InlineData("[{\"id\":\"custom_a\",\"name\":\"A\",\"primaryMuscles\":[\"Chest\"],\"secondaryMuscles\":[\"Chest\"]}]")]
    [InlineData("[{\"id\":\"custom_a\",\"name\":\"A\",\"primaryMuscles\":[]}]")]
    public void InvalidCustomExercisesAreRejected(string json) => Assert.ThrowsAny<Exception>(() => WorkoutJson.ReadCustomExercises(json));

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.10", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::1", false)]
    [InlineData("192.168.1.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.1.1", true)]
    [InlineData("172.32.1.1", false)]
    public void LanDetectionNeverAdvertisesLoopback(string address, bool usable) =>
        Assert.Equal(usable, LanAddressDetector.IsLanAddress(IPAddress.Parse(address)));

    [Fact]
    public void AdaptersWithAGatewayComeBeforeVirtualSwitches()
    {
        var ranked = LanAddressDetector.Rank(
        [
            new("172.20.0.1", "vEthernet (WSL)", Physical: true, HasGateway: false),
            new("10.8.0.2", "A VPN", Physical: false, HasGateway: true),
            new("192.168.1.20", "Wi-Fi", Physical: true, HasGateway: true),
            new("192.168.56.1", "Ethernet 2", Physical: true, HasGateway: false),
        ]);
        Assert.Equal(["Wi-Fi", "A VPN", "Ethernet 2", "vEthernet (WSL)"], ranked.Select(a => a.AdapterName));
    }
}
