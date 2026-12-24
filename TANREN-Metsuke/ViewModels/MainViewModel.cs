using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ReactiveUI;
using TANREN_Metsuke.Models;
using TANREN_Metsuke.Services;

namespace TANREN_Metsuke.ViewModels;

// order must match the TabItem order in MainView.axaml
public enum AppTab { Home, Graphs, Records, Settings, Sync, Info }

// the main view model, has the view models of all the tabs and connects them
public class MainViewModel : ViewModelBase, IDisposable
{
    public SettingsViewModel Settings { get; }
    public SyncViewModel Sync { get; }

    private List<WorkoutSession> sessions = [];
    private readonly SemaphoreSlim reloadGate = new(1);
    private bool disposed;
    public bool HasWorkouts => sessions.Count > 0;

    public string DataWarning
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasDataWarning));
        }
    } = "";
    public bool HasDataWarning => DataWarning.Length > 0;

    public int SelectedTabIndex
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            // the sync server only runs while its tab is open
            _ = Sync.SetPageOpenAsync(value == (int)AppTab.Sync);
        }
    }

    public SummaryViewModel Summary { get; private set => this.RaiseAndSetIfChanged(ref field, value); }
    public RecordsViewModel Records { get; private set => this.RaiseAndSetIfChanged(ref field, value); }
    // we keep the same one all the time, or else a sync would reset the selected exercise and dates
    public GraphsViewModel Graphs { get; }

    // initialize the main model: load settings, create sync view model and load workout sessions
    public MainViewModel(List<WorkoutSession> sessions, AppSettings settings)
    {
        Settings = new SettingsViewModel(settings, OnSecondaryChanged, OnUnitChanged);

        Sync = new SyncViewModel(
            getFolder: () => SettingsService.WorkoutsFolder,
            onSyncCompleted: ReloadAsync);

        this.sessions = sessions;
        Summary = new SummaryViewModel(sessions, Settings.CurrentSecondaryWeight, Settings.UseImperial);
        Graphs = new GraphsViewModel(sessions, Settings.UseImperial, Settings.CurrentSecondaryWeight);
        Records = new RecordsViewModel(sessions, Settings.UseImperial);
    }

    private void OnSecondaryChanged(double weight)
    {
        Summary.Recompute(weight);
        Graphs.UpdateSecondaryWeight(weight);
    }

    private void OnUnitChanged()
    {
        Summary.UpdateImperial(Settings.UseImperial);
        Graphs.UpdateImperial(Settings.UseImperial);
        Records.UpdateImperial(Settings.UseImperial);
    }

    private void Load(List<WorkoutSession> loaded)
    {
        sessions = loaded;
        Summary = new SummaryViewModel(loaded, Settings.CurrentSecondaryWeight, Settings.UseImperial);
        Graphs.UpdateSessions(loaded);
        Records = new RecordsViewModel(loaded, Settings.UseImperial);
    }

    public async Task ReloadAsync()
    {
        await reloadGate.WaitAsync();
        try
        {
            if (disposed)
                return;
            var snapshot = await Task.Run(() =>
            {
                lock (WorkoutStorage.Gate)
                {
                    List<string> warnings = [];
                    var loaded = new JsonWorkoutRepository(SettingsService.WorkoutsFolder, warnings.Add).LoadAll();
                    var custom = ExerciseCatalog.ReadCustomExercises(SettingsService.WorkoutsFolder, warnings.Add);
                    return (loaded, custom, warnings);
                }
            });
            if (disposed)
                return;
            ExerciseCatalog.SetCustomExercises(snapshot.custom);
            Load(snapshot.loaded);
            DataWarning = string.Join(Environment.NewLine, snapshot.warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DataWarning = $"Could not reload workouts: {ex.Message}. The displayed data has been retained.";
        }
        finally { reloadGate.Release(); }
    }

    public void Dispose()
    {
        disposed = true;
        Sync.Dispose();
    }
}
