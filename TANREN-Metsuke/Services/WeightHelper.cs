using System;

namespace TANREN_Metsuke.Services;

// turns the saved kg into the selected unit and formats it. Must match WeightUnits.kt in TANREN Kiroku
public static class WeightHelper
{
    private const double KgPerLb = 0.45359237;
    // older Kiroku versions saved pounds as kg with 2 decimals, that's how 135 lb came back as 134.99
    private const double OldRoundingErrorLb = 0.012;

    public static string Unit(bool imperial) => imperial ? "lb" : "kg";

    // one weight. If the pounds are only off by that old rounding, snap to the quarter pound the user typed
    public static double ToDisplayWeight(double kg, bool imperial)
    {
        if (!imperial)
            return Round(kg);
        var pounds = kg / KgPerLb;
        var quarter = Math.Round(pounds * 4) / 4;
        return Math.Abs(pounds - quarter) <= OldRoundingErrorLb ? quarter : Round(pounds);
    }

    // total volume (weight x reps), we never snap this one
    public static double ToDisplayVolume(double kg, bool imperial) => Round(imperial ? kg / KgPerLb : kg);

    // up to 2 decimals, no extra zeros at the end
    public static string FormatWeight(double kg, bool imperial) => $"{ToDisplayWeight(kg, imperial):0.##} {Unit(imperial)}";

    // whole numbers with thousands separators
    public static string FormatVolume(double kg, bool imperial) => $"{ToDisplayVolume(kg, imperial):N0} {Unit(imperial)}";

    // Kotlin rounds a half up, .NET normally goes to the nearest even digit. Tell it to do the same as Kotlin
    private static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
