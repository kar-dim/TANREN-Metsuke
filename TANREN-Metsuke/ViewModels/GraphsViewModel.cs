using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using ReactiveUI;
using SkiaSharp;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;
using TANREN_Metsuke.Theme;

namespace TANREN_Metsuke.ViewModels;

public enum ChartMetric { MaxWeight, MaxReps, Volume }
public enum ChartRange { Week, Month, ThreeMonths, SixMonths, All, Custom }

// view model for the graphs tab, prepares the data and the look of all the charts
public class GraphsViewModel : ViewModelBase
{
    private static readonly SKColor AccentColor = SKColor.Parse(Palette.Accent);
    private static readonly SKColor SecondaryColor = SKColor.Parse(Palette.Secondary);
    private static readonly SKColor CardBg = SKColor.Parse(Palette.CardBg);
    private static readonly SKColor TextMuted = SKColor.Parse(Palette.TextMuted);
    private static readonly SKColor TextCaption = SKColor.Parse(Palette.TextCaption);
    private static readonly SKColor DividerColor = SKColor.Parse(Palette.Divider);

    private static readonly (string Label, MuscleGroup[] Muscles)[] RadarSpokes =
    [
        ("Shoulders", [MuscleGroup.Shoulders]),
        ("Chest", [MuscleGroup.Chest]),
        ("Arms", [MuscleGroup.Biceps, MuscleGroup.Triceps, MuscleGroup.Forearms]),
        ("Core", [MuscleGroup.Core]),
        ("Back", [MuscleGroup.Back, MuscleGroup.Traps]),
        ("Legs", [MuscleGroup.Quads, MuscleGroup.Hamstrings, MuscleGroup.Calves, MuscleGroup.Shins]),
        ("Glutes", [MuscleGroup.Glutes]),
    ];

    private List<WorkoutSession> sessions;
    private Dictionary<string, List<(DateOnly Date, List<WorkoutSet> Sets)>> exerciseHistory = [];
    private double secondaryWeight;
    private ChartMetric metric;
    private ChartRange range = ChartRange.Month;
    private WorkoutSession? pendingClickedSession;

    public bool Imperial { get; private set; }
    public int SelectedChartTabIndex { get; set; }

    public event Action<WorkoutSession>? WorkoutSessionClicked;

    public bool IsRange7d { get => range == ChartRange.Week; set { if (value) SetRange(ChartRange.Week); } }
    public bool IsRange1m { get => range == ChartRange.Month; set { if (value) SetRange(ChartRange.Month); } }
    public bool IsRange3m { get => range == ChartRange.ThreeMonths; set { if (value) SetRange(ChartRange.ThreeMonths); } }
    public bool IsRange6m { get => range == ChartRange.SixMonths; set { if (value) SetRange(ChartRange.SixMonths); } }
    public bool IsRangeAll { get => range == ChartRange.All; set { if (value) SetRange(ChartRange.All); } }
    public bool IsRangeCustom { get => range == ChartRange.Custom; set { if (value) SetRange(ChartRange.Custom); } }

    // the custom range starts as "everything up to today" and follows new data until the user picks a date
    private DateTime? defaultStartDate;
    private DateTime? defaultEndDate;

    private DateTime? customStartDate;
    public DateTime? CustomStartDate
    {
        get => customStartDate;
        set { this.RaiseAndSetIfChanged(ref customStartDate, value); OnCustomDateChanged(); }
    }

    private DateTime? customEndDate;
    public DateTime? CustomEndDate
    {
        get => customEndDate;
        set { this.RaiseAndSetIfChanged(ref customEndDate, value); OnCustomDateChanged(); }
    }

    private void OnCustomDateChanged()
    {
        if (range == ChartRange.Custom)
            RefreshAllCharts();
    }

    private void UpdateDefaultCustomRange()
    {
        var start = sessions.Count > 0 ? ToDateTime(sessions[0].Date) : DateTime.Today.AddMonths(-1);
        if (customStartDate == defaultStartDate)
            this.RaiseAndSetIfChanged(ref customStartDate, start, nameof(CustomStartDate));
        if (customEndDate == defaultEndDate)
            this.RaiseAndSetIfChanged(ref customEndDate, DateTime.Today, nameof(CustomEndDate));
        (defaultStartDate, defaultEndDate) = (start, DateTime.Today);
    }

    private void SetRange(ChartRange r)
    {
        range = r;
        this.RaisePropertyChanged(nameof(IsRange7d));
        this.RaisePropertyChanged(nameof(IsRange1m));
        this.RaisePropertyChanged(nameof(IsRange3m));
        this.RaisePropertyChanged(nameof(IsRange6m));
        this.RaisePropertyChanged(nameof(IsRangeAll));
        this.RaisePropertyChanged(nameof(IsRangeCustom));
        RefreshAllCharts();
    }

    public void RefreshAllCharts()
    {
        var filtered = FilteredSessions();
        UpdateExerciseChart();
        UpdateWorkoutChart(filtered);
        UpdateWeeklyChart(filtered);
        UpdateRadarChart(filtered);
    }

    // first and last date (inclusive) of the selected range
    private (DateOnly Start, DateOnly End) SelectedDates()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return range switch
        {
            ChartRange.Week => (today.AddDays(-6), today),
            ChartRange.Month => (today.AddMonths(-1), today),
            ChartRange.ThreeMonths => (today.AddMonths(-3), today),
            ChartRange.SixMonths => (today.AddMonths(-6), today),
            ChartRange.Custom => (
                customStartDate is { } start ? DateOnly.FromDateTime(start) : DateOnly.MinValue,
                customEndDate is { } end ? DateOnly.FromDateTime(end) : DateOnly.MaxValue),
            _ => (DateOnly.MinValue, DateOnly.MaxValue)
        };
    }

    private List<WorkoutSession> FilteredSessions()
    {
        var (start, end) = SelectedDates();
        return sessions.Where(s => s.Date >= start && s.Date <= end).ToList();
    }

    // By Exercise
    public List<ExerciseDefinition> AvailableExercises { get; private set => this.RaiseAndSetIfChanged(ref field, value); } = [];

    private ExerciseDefinition? selectedExercise;
    public ExerciseDefinition? SelectedExercise
    {
        get => selectedExercise;
        set { this.RaiseAndSetIfChanged(ref selectedExercise, value); UpdateExerciseChart(); }
    }

    public bool IsMaxWeight { get => metric == ChartMetric.MaxWeight; set { if (value) SetMetric(ChartMetric.MaxWeight); } }
    public bool IsMaxReps { get => metric == ChartMetric.MaxReps; set { if (value) SetMetric(ChartMetric.MaxReps); } }
    public bool IsVolume { get => metric == ChartMetric.Volume; set { if (value) SetMetric(ChartMetric.Volume); } }

    private void SetMetric(ChartMetric m)
    {
        metric = m;
        this.RaisePropertyChanged(nameof(IsMaxWeight));
        this.RaisePropertyChanged(nameof(IsMaxReps));
        this.RaisePropertyChanged(nameof(IsVolume));
        UpdateExerciseChart();
    }

    public ISeries[] ExerciseSeries { get; private set => SetSeries(ref field, value, nameof(ExerciseSeries), nameof(HasExerciseData)); } = [];
    public bool HasExerciseData => ExerciseSeries.Length > 0;
    public Axis[] ExerciseXAxes { get; }
    public Axis[] ExerciseYAxes { get; }

    // By Workout
    public ISeries[] WorkoutSeries { get; private set => SetSeries(ref field, value, nameof(WorkoutSeries), nameof(HasWorkoutData)); } = [];
    public bool HasWorkoutData => WorkoutSeries.Length > 0;
    public Axis[] WorkoutXAxes { get; }
    public Axis[] WorkoutYAxes { get; }

    // Weekly
    public ISeries[] WeeklySeries { get; private set => SetSeries(ref field, value, nameof(WeeklySeries), nameof(HasWeeklyData)); } = [];
    public bool HasWeeklyData => WeeklySeries.Length > 0;
    public Axis[] WeeklyXAxes { get; }
    public Axis[] WeeklyYAxes { get; }

    // Muscle Radar
    public ISeries[] RadarSeries { get; private set => SetSeries(ref field, value, nameof(RadarSeries), nameof(HasRadarData)); } = [];
    public bool HasRadarData => RadarSeries.Length > 0;
    public bool HasSecondary => secondaryWeight > 0;
    public PolarAxis[] RadarAngleAxes { get; }
    public PolarAxis[] RadarRadiusAxes { get; }

    private void SetSeries(ref ISeries[] series, ISeries[] value, string seriesName, string hasDataName)
    {
        this.RaiseAndSetIfChanged(ref series, value, seriesName);
        this.RaisePropertyChanged(hasDataName);
    }

    // initialize the view model (all charts are initialized here)
    public GraphsViewModel(List<WorkoutSession> sessions, bool imperial = false, double secondaryWeight = 0)
    {
        Imperial = imperial;
        this.secondaryWeight = secondaryWeight;

        var labelPaint = new SolidColorPaint(TextMuted);
        var gridPaint = new SolidColorPaint(DividerColor);
        var captionPaint = new SolidColorPaint(TextCaption);

        var dayTicks = TimeSpan.FromDays(1).Ticks;
        var weekTicks = TimeSpan.FromDays(7).Ticks;

        // axes initialization per chart type
        ExerciseXAxes = [MakeDateAxis("dd MMM yy", dayTicks, labelPaint, gridPaint)];
        ExerciseYAxes = [MakeValueAxis(labelPaint, gridPaint, captionPaint)];

        WorkoutXAxes = [MakeDateAxis("dd MMM yy", dayTicks, labelPaint, gridPaint)];
        WorkoutYAxes = [MakeValueAxis(labelPaint, gridPaint, captionPaint)];

        WeeklyXAxes = [MakeDateAxis("d MMM yy", weekTicks, labelPaint, gridPaint)];
        WeeklyYAxes = [MakeValueAxis(labelPaint, gridPaint, captionPaint)];
        NameVolumeAxes();

        RadarAngleAxes =
        [
            new PolarAxis
            {
                Labels = [.. RadarSpokes.Select(s => s.Label)],
                TextSize = 13,
                LabelsPaint = labelPaint,
                SeparatorsPaint = gridPaint,
            }
        ];

        RadarRadiusAxes =
        [
            new PolarAxis
            {
                MinLimit = 0,
                TextSize = 11,
                LabelsPaint = captionPaint,
                SeparatorsPaint = gridPaint,
                Labeler = v => $"{v:F0} sets",
            }
        ];

        UpdateSessions(sessions);
    }

    [MemberNotNull(nameof(sessions))]
    public void UpdateSessions(List<WorkoutSession> updated)
    {
        var selectedId = selectedExercise?.Id;
        sessions = updated.OrderBy(s => s.Date).ToList();
        pendingClickedSession = null;
        // the same exercise can be there twice in a day, it's still one point on the chart
        exerciseHistory = sessions.SelectMany(s => s.Entries.Where(e => e.Sets.Count > 0).Select(e => (s.Date, Entry: e)))
            .GroupBy(x => x.Entry.ExerciseId)
            .ToDictionary(g => g.Key, g => g.GroupBy(x => x.Date).Select(day => (day.Key, day.SelectMany(x => x.Entry.Sets).ToList())).ToList());
        AvailableExercises = exerciseHistory.Keys.Select(id => ExerciseCatalog.Get(id) ?? new ExerciseDefinition { Id = id, Name = id })
            .OrderBy(e => e.Name).ToList();
        selectedExercise = AvailableExercises.FirstOrDefault(e => e.Id == selectedId) ?? AvailableExercises.FirstOrDefault();
        this.RaisePropertyChanged(nameof(SelectedExercise));
        UpdateDefaultCustomRange();
        RefreshAllCharts();
    }

    public void UpdateImperial(bool useImperial)
    {
        if (Imperial == useImperial)
            return;
        Imperial = useImperial;
        NameVolumeAxes();
        RefreshAllCharts();
    }

    private void NameVolumeAxes() => WorkoutYAxes[0].Name = WeeklyYAxes[0].Name = $"Load Volume ({WeightHelper.Unit(Imperial)})";

    // cleared on pointer down and after a pan, we fire the click only when the press was a real click
    public void ClearPendingWorkoutClick() => pendingClickedSession = null;

    public void CommitWorkoutClickIfPending()
    {
        if (pendingClickedSession is { } session)
        {
            pendingClickedSession = null;
            WorkoutSessionClicked?.Invoke(session);
        }
    }

    public void UpdateSecondaryWeight(double weight)
    {
        secondaryWeight = weight;
        this.RaisePropertyChanged(nameof(HasSecondary));
        UpdateRadarChart(FilteredSessions());
    }

    private static Axis MakeDateAxis(string format, long unitTicks, SolidColorPaint labels, SolidColorPaint grid) =>
        new()
        {
            Labeler = v => { var t = (long)v; return t >= DateTime.MinValue.Ticks && t <= DateTime.MaxValue.Ticks ? new DateTime(t).ToString(format) : string.Empty; },
            UnitWidth = unitTicks,
            MinStep = unitTicks,
            TextSize = 11,
            LabelsPaint = labels,
            SeparatorsPaint = grid,
        };

    private static Axis MakeValueAxis(SolidColorPaint labels, SolidColorPaint grid, SolidColorPaint caption) =>
        new()
        {
            NamePaint = caption,
            NameTextSize = 12,
            TextSize = 11,
            LabelsPaint = labels,
            SeparatorsPaint = grid,
            MinLimit = 0,
        };

    private static ColumnSeries<DateTimePoint> MakeColumns(string name, DateTimePoint[] points, double maxBarWidth) =>
        new()
        {
            Name = name,
            Values = points,
            Fill = new SolidColorPaint(AccentColor.WithAlpha(190)),
            Stroke = null,
            MaxBarWidth = maxBarWidth,
        };

    private static PolarLineSeries<double> MakeRadarLine(string name, double[] values, SKColor color, byte fillAlpha) =>
        new()
        {
            Name = name,
            Values = values,
            IsClosed = true,
            Fill = new SolidColorPaint(color.WithAlpha(fillAlpha)),
            Stroke = new SolidColorPaint(color, 2),
            GeometrySize = 0,
            LineSmoothness = 0,
        };

    private static DateTime ToDateTime(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);

    private DateTimePoint VolumePoint(DateOnly date, double kg) => new(ToDateTime(date), WeightHelper.ToDisplayVolume(kg, Imperial));

    private void UpdateExerciseChart()
    {
        if (SelectedExercise == null)
        {
            ExerciseSeries = [];
            return;
        }

        ExerciseYAxes[0].Name = metric switch
        {
            ChartMetric.MaxWeight => $"Max Weight ({WeightHelper.Unit(Imperial)})",
            ChartMetric.MaxReps => "Max Reps",
            _ => $"Total Volume ({WeightHelper.Unit(Imperial)})"
        };

        var (start, end) = SelectedDates();
        var points = exerciseHistory.GetValueOrDefault(SelectedExercise.Id, [])
            .Where(x => x.Date >= start && x.Date <= end)
            .Select(x => metric switch
            {
                ChartMetric.MaxWeight => new DateTimePoint(ToDateTime(x.Date), WeightHelper.ToDisplayWeight(x.Sets.Max(set => set.Kg), Imperial)),
                ChartMetric.MaxReps => new DateTimePoint(ToDateTime(x.Date), x.Sets.Max(set => set.Reps)),
                _ => VolumePoint(x.Date, x.Sets.Sum(set => set.Volume))
            })
            .ToArray();

        ExerciseSeries = points.Length == 0 ? [] :
        [
            new LineSeries<DateTimePoint>
            {
                Name = SelectedExercise.Name,
                Values = points,
                Fill = new SolidColorPaint(AccentColor.WithAlpha(25)),
                Stroke = new SolidColorPaint(AccentColor, 2),
                GeometrySize = 8,
                GeometryStroke = new SolidColorPaint(AccentColor, 2),
                GeometryFill = new SolidColorPaint(CardBg),
                LineSmoothness = 0,
            }
        ];
    }

    private void UpdateWeeklyChart(List<WorkoutSession> filtered)
    {
        var points = filtered
            .GroupBy(s => s.Date.AddDays(-(((int)s.Date.DayOfWeek + 6) % 7))) // weekly chart groups by Monday
            .Select(week => VolumePoint(week.Key, week.Sum(s => s.TotalVolume)))
            .ToArray();
        WeeklySeries = points.Length == 0 ? [] : [MakeColumns($"Weekly Volume ({WeightHelper.Unit(Imperial)})", points, maxBarWidth: 32)];
    }

    private void UpdateWorkoutChart(List<WorkoutSession> filtered)
    {
        if (filtered.Count == 0)
        {
            WorkoutSeries = [];
            return;
        }

        var points = filtered.Select(s => VolumePoint(s.Date, s.TotalVolume)).ToArray();
        var series = MakeColumns($"Total Volume ({WeightHelper.Unit(Imperial)})", points, maxBarWidth: 22);
        // on pointer down we only remember which bar is under the cursor, the view opens it on release.
        // This way a drag that starts on a bar doesn't open the workout dialog
        series.ChartPointPointerDown += (_, point) =>
        {
            if (point.Context.DataSource is not DateTimePoint dtp)
                return;
            var date = DateOnly.FromDateTime(dtp.DateTime);
            pendingClickedSession = filtered.FirstOrDefault(s => s.Date == date);
        };
        WorkoutSeries = [series];
    }

    private void UpdateRadarChart(List<WorkoutSession> filtered)
    {
        var (primary, secondary) = CountSpokeSets(filtered);
        if (primary.Sum() <= 0)
        {
            RadarSeries = [];
            return;
        }

        var primaryLine = MakeRadarLine("Primary", primary, AccentColor, fillAlpha: 60);
        if (!HasSecondary)
        {
            RadarSeries = [primaryLine];
            return;
        }
        // draw the one with secondary behind, it's never smaller than the primary one
        var combined = primary.Zip(secondary, (p, s) => p + s * secondaryWeight).ToArray();
        RadarSeries = [MakeRadarLine("With Secondary", combined, SecondaryColor, fillAlpha: 40), primaryLine];
    }

    // a spoke has several muscles, but an exercise counts its sets once per spoke (as primary if any muscle is primary)
    private static (double[] Primary, double[] Secondary) CountSpokeSets(List<WorkoutSession> filtered)
    {
        var primary = new double[RadarSpokes.Length];
        var secondary = new double[RadarSpokes.Length];
        foreach (var session in filtered)
            foreach (var entry in session.Entries)
            {
                var exercise = ExerciseCatalog.Get(entry.ExerciseId);
                if (exercise == null)
                    continue;
                for (var i = 0; i < RadarSpokes.Length; i++)
                {
                    if (ContainsAny(exercise.PrimaryMuscles, RadarSpokes[i].Muscles))
                        primary[i] += entry.Sets.Count;
                    else if (ContainsAny(exercise.SecondaryMuscles, RadarSpokes[i].Muscles))
                        secondary[i] += entry.Sets.Count;
                }
            }
        return (primary, secondary);
    }

    private static bool ContainsAny(List<MuscleGroup> trained, MuscleGroup[] spoke)
    {
        foreach (var muscle in spoke)
            if (trained.Contains(muscle))
                return true;
        return false;
    }
}
