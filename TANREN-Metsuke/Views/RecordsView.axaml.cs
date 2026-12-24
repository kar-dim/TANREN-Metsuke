using Avalonia.Media;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Theme;
using TANREN_Metsuke.ViewModels;

namespace TANREN_Metsuke.Views;

public partial class RecordsView : BodyMapView
{
    // accent cyan for muscles with records, gray for none
    private static readonly Color AccentColor = Color.Parse(Palette.Accent);

    protected override byte HoverAlpha => 185;

    private RecordsViewModel? ViewModel => DataContext as RecordsViewModel;

    public RecordsView()
    {
        InitializeComponent();
        AttachBodyMap();
    }

    private int RecordCount(MuscleGroup group) => ViewModel?.GetRecords(group).Count ?? 0;

    protected override Color ColorForGroup(MuscleGroup group) => RecordCount(group) > 0 ? AccentColor : BodyMapHelper.MuscleInactive;

    protected override string HoverTextFor(MuscleGroup group)
    {
        var count = RecordCount(group);
        return count == 0
            ? $"{group}  |  no exercises logged yet"
            : $"{group}  |  {count} exercise{(count == 1 ? "" : "s")} tracked  (click to view records)";
    }

    protected override string DefaultHoverText => "Hover over a muscle group (click to see personal records)";

    protected override bool CanOpenDetail(MuscleGroup group) => RecordCount(group) > 0;

    protected override void PopulateDetail(MuscleGroup group)
    {
        DetailTitle.Text = group.ToString();
        ExerciseRecordsList.ItemsSource = ViewModel?.GetRecords(group);
    }
}
