using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.ViewModels;

namespace TANREN_Metsuke.Views;

public partial class GraphsView : UserControl
{
    // if the mouse moves less than this (in pixels) between press and release it's a click, not a pan
    private const double ClickThreshold = 5;

    private GraphsViewModel? viewModel;
    private Point workoutPressPosition;

    public GraphsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;

        // runs before the chart handles the pan. We forget the old bar here, then ChartPointPointerDown
        // saves the one under the cursor (on release we see if it was a click or a pan)
        WorkoutChart.AddHandler(PointerPressedEvent, OnWorkoutPointerPressed, RoutingStrategies.Tunnel);
        WorkoutChart.AddHandler(PointerReleasedEvent, OnWorkoutPointerReleased, RoutingStrategies.Bubble);
    }

    private void OnWorkoutPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        workoutPressPosition = e.GetPosition(WorkoutChart);
        viewModel?.ClearPendingWorkoutClick();
    }

    private void OnWorkoutPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var delta = e.GetPosition(WorkoutChart) - workoutPressPosition;
        if (delta.X * delta.X + delta.Y * delta.Y <= ClickThreshold * ClickThreshold)
            viewModel?.CommitWorkoutClickIfPending();
        else
            viewModel?.ClearPendingWorkoutClick();
    }

    // unsubscribe from the old view model first, the handlers would leak if it ever gets replaced
    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        viewModel?.WorkoutSessionClicked -= OpenWorkoutDetail;
        viewModel = DataContext as GraphsViewModel;
        viewModel?.WorkoutSessionClicked += OpenWorkoutDetail;
    }

    private void OpenWorkoutDetail(WorkoutSession session)
    {
        var dialog = new WorkoutDetailWindow(session, viewModel?.Imperial ?? false);
        if (TopLevel.GetTopLevel(this) is Window owner)
            dialog.ShowDialog(owner);
        else
            dialog.Show();
    }
}
