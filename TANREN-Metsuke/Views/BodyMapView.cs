using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.ViewModels;

namespace TANREN_Metsuke.Views;

// the clickable body map: draws the muscles over body.png, does the hover highlight and the sliding panel.
// Each view that uses it gives its own colors, hover text and what goes in the panel
public abstract class BodyMapView : UserControl
{
    // left and right side of a muscle are separate shapes, but they share one brush
    private sealed record Region(SolidColorBrush Fill, List<Path> Paths);

    private const byte NormalAlpha = 115;
    protected virtual byte HoverAlpha => 175;

    private readonly Dictionary<MuscleGroup, Region> regions = [];
    private Viewbox bodyViewbox = null!;
    private Border detailPanel = null!;
    private TextBlock hoverInfo = null!;
    private MuscleGroup? openMuscle;
    private IBodyMapSource? source;

    // each view fills in its own version of these
    protected abstract Color ColorForGroup(MuscleGroup group);
    protected abstract string HoverTextFor(MuscleGroup group);
    protected abstract string DefaultHoverText { get; }
    protected abstract bool CanOpenDetail(MuscleGroup group);
    protected abstract void PopulateDetail(MuscleGroup group);

    // called by the subclass constructor (after InitializeComponent)
    protected void AttachBodyMap()
    {
        bodyViewbox = this.FindControl<Viewbox>("BodyViewbox")!;
        detailPanel = this.FindControl<Border>("DetailPanel")!;
        hoverInfo = this.FindControl<TextBlock>("HoverInfo")!;
        hoverInfo.Text = DefaultHoverText;
        this.FindControl<Button>("CloseDetailBtn")!.Click += (_, _) => CloseDetail();

        var duration = TimeSpan.FromMilliseconds(350);
        var ease = new CubicEaseInOut();
        bodyViewbox.Transitions = [new ThicknessTransition { Property = MarginProperty, Duration = duration, Easing = ease }];
        detailPanel.Transitions = [new DoubleTransition { Property = WidthProperty, Duration = duration, Easing = ease }];

        BuildBodyMap(this.FindControl<Canvas>("OverlayCanvas")!);
    }

    // keep the open panel at half the window, no animation while resizing
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (openMuscle == null)
            return;
        var (panelTransitions, bodyTransitions) = (detailPanel.Transitions, bodyViewbox.Transitions);
        detailPanel.Transitions = bodyViewbox.Transitions = null;
        SetDetailWidth(HalfWidth);
        (detailPanel.Transitions, bodyViewbox.Transitions) = (panelTransitions, bodyTransitions);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        source?.DataChanged -= Refresh;
        source = DataContext as IBodyMapSource;
        source?.DataChanged += Refresh;
        Refresh();
    }

    // redraw the muscles and the open panel with the current data
    private void Refresh()
    {
        foreach (var (group, region) in regions)
            region.Fill.Color = ColorWithAlpha(group, NormalAlpha);
        if (openMuscle is { } muscle)
            PopulateDetail(muscle);
    }

    private double HalfWidth => Math.Max(0, (Bounds.Width - 40) / 2); // use Max for not crashing when the window is too narrow

    private void SetDetailWidth(double width)
    {
        detailPanel.Width = width;
        bodyViewbox.Margin = new Thickness(0, 0, width, 0);
    }

    private void CloseDetail()
    {
        openMuscle = null;
        SetDetailWidth(0);
    }

    private void BuildBodyMap(Canvas canvas)
    {
        AddLabel(canvas, "FRONT", 120, 55);
        AddLabel(canvas, "BACK", 775, 55);

        var hand = new Cursor(StandardCursorType.Hand);
        foreach (var def in BodyMapHelper.AllRegions())
        {
            if (!regions.TryGetValue(def.Group, out var region))
                regions[def.Group] = region = new Region(new SolidColorBrush(ColorWithAlpha(def.Group, NormalAlpha)), []);
            var path = BuildPath(def, region.Fill, hand);
            region.Paths.Add(path);
            canvas.Children.Add(path);
        }

        foreach (var region in regions.Values)
            region.Fill.Transitions = [new ColorTransition { Property = SolidColorBrush.ColorProperty, Duration = TimeSpan.FromMilliseconds(160) }];
    }

    private static void AddLabel(Canvas canvas, string text, double x, double y)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 22,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(BodyMapHelper.BodyLabelGray),
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
        canvas.Children.Add(label);
    }

    private Path BuildPath(RegionDef d, SolidColorBrush fill, Cursor cursor)
    {
        var path = new Path
        {
            Data = BodyMapHelper.MakeGeometry(d.Shape, d.W, d.H),
            Fill = fill,
            Cursor = cursor,
            Transitions = [new DoubleTransition { Property = Shape.StrokeThicknessProperty, Duration = TimeSpan.FromMilliseconds(160) }]
        };
        Canvas.SetLeft(path, d.X);
        Canvas.SetTop(path, d.Y);

        if (d.Mirror || d.Rotation != 0)
        {
            var tg = new TransformGroup();
            if (d.Rotation != 0)
                tg.Children.Add(new RotateTransform(d.Rotation));
            if (d.Mirror)
                tg.Children.Add(new ScaleTransform(-1, 1));
            path.RenderTransform = tg;
            path.RenderTransformOrigin = RelativePoint.Center;
        }

        path.PointerEntered += (_, _) => { SetHighlight(d.Group, true); hoverInfo.Text = HoverTextFor(d.Group); };
        path.PointerExited += (_, _) => { SetHighlight(d.Group, false); hoverInfo.Text = DefaultHoverText; };
        path.PointerPressed += (_, _) => OpenDetail(d.Group);
        return path;
    }

    private void SetHighlight(MuscleGroup group, bool highlighted)
    {
        var (fill, paths) = regions[group];
        fill.Color = ColorWithAlpha(group, highlighted ? HoverAlpha : NormalAlpha);
        foreach (var path in paths)
        {
            path.StrokeThickness = highlighted ? 2 : 0;
            path.Stroke = highlighted ? Brushes.White : null;
        }
    }

    private void OpenDetail(MuscleGroup group)
    {
        if (!CanOpenDetail(group))
            return;
        openMuscle = group;
        PopulateDetail(group);
        SetDetailWidth(HalfWidth);
    }

    private Color ColorWithAlpha(MuscleGroup group, byte alpha)
    {
        var c = ColorForGroup(group);
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }
}
