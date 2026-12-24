using System;
using Avalonia.Media;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;
using TANREN_Metsuke.Theme;
using TANREN_Metsuke.ViewModels;

namespace TANREN_Metsuke.Views;

public partial class SummaryView : BodyMapView
{
    private static readonly Color HeatGreen = Color.Parse(Palette.HeatGreen);
    private static readonly Color HeatYellowGreen = Color.Parse(Palette.HeatYellowGreen);
    private static readonly Color HeatAmber = Color.Parse(Palette.HeatAmber);
    private static readonly Color HeatOrange = Color.Parse(Palette.HeatOrange);
    private static readonly Color HeatRed = Color.Parse(Palette.HeatRed);

    private SummaryViewModel? ViewModel => DataContext as SummaryViewModel;

    public SummaryView()
    {
        InitializeComponent();
        AttachBodyMap();
    }

    protected override Color ColorForGroup(MuscleGroup group) => HeatColor(ViewModel?.Intensity(group) ?? 0);

    protected override string HoverTextFor(MuscleGroup group)
    {
        var volume = WeightHelper.FormatVolume(ViewModel?.VolumeOf(group) ?? 0, ViewModel?.IsImperial ?? false);
        return $"{group}  |  {volume} total volume  (click for history)";
    }

    protected override string DefaultHoverText => "Hover over a muscle group for details (click to see history)";

    protected override bool CanOpenDetail(MuscleGroup group) => ViewModel != null;

    protected override void PopulateDetail(MuscleGroup group)
    {
        if (ViewModel == null)
            return;
        var detailVm = ViewModel.CreateDetailViewModel(group);
        DetailTitle.Text = detailVm.Title;
        DetailVolume.Text = detailVm.TotalVolumeDisplay;
        DetailDaysList.ItemsSource = detailVm.Days;
    }

    // picks the heat color from the % of the max volume (just a mix of the two closest colors)
    private static Color HeatColor(double t)
    {
        if (t < 0.01)
            return BodyMapHelper.MuscleInactive;
        if (t < 0.25)
            return Lerp(HeatGreen, HeatYellowGreen, t / 0.25);
        if (t < 0.50)
            return Lerp(HeatYellowGreen, HeatAmber, (t - 0.25) / 0.25);
        if (t < 0.75)
            return Lerp(HeatAmber, HeatOrange, (t - 0.50) / 0.25);
        return Lerp(HeatOrange, HeatRed, (t - 0.75) / 0.25);
    }

    // mixes two colors
    private static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }
}
