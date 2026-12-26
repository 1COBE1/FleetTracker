using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;
using System.Collections.ObjectModel;

namespace MAUI.ViewModels;

public partial class SimulatorViewModel : PageViewModel, IDisposable
{
    private readonly TripService _tripService;
    private readonly SimulatorService _simulatorService;
    private readonly FleetSignalRService _signalR;

    [ObservableProperty]
    public partial ObservableCollection<TripModel> ActiveTrips { get; set; } = [];

    [ObservableProperty]
    public partial TripModel? SelectedTrip { get; set; }

    [ObservableProperty]
    public partial int SpeedMultiplier { get; set; } = 5;

    [ObservableProperty]
    public partial bool IsRunning { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Select a trip to simulate";

    [ObservableProperty]
    public partial int WaypointProgress { get; set; }

    [ObservableProperty]
    public partial int WaypointTotal { get; set; }

    [ObservableProperty]
    public partial string PositionText { get; set; } = string.Empty;

    // The trip whose stops are loaded. Another one may be selected meanwhile.
    private TripModel? _loadedTrip;
    private List<TripStopModel> _stops = [];

    public MapTrip? ForMap => _loadedTrip is null ? null
        : new(_loadedTrip.VehicleId, _loadedTrip.VehicleName, IsOver: false, _stops, []);

    public double WaypointRatio => WaypointTotal == 0 ? 0 : (double)WaypointProgress / WaypointTotal;

    partial void OnWaypointProgressChanged(int value)
        => OnPropertyChanged(nameof(WaypointRatio));

    partial void OnWaypointTotalChanged(int value)
        => OnPropertyChanged(nameof(WaypointRatio));

    // For the map
    public event Action<Guid, MapPosition>? OnPositionChanged;
    public event Action? OnStopsLoaded;
    public event Action? OnStopReached;

    public bool IsNotRunning => !IsRunning;

    partial void OnIsRunningChanged(bool value)
        => OnPropertyChanged(nameof(IsNotRunning));

    public SimulatorViewModel(TripService tripService, SimulatorService simulatorService, FleetSignalRService signalR)
    {
        _tripService = tripService;
        _simulatorService = simulatorService;
        _signalR = signalR;

        _signalR.OnStopCompleted += OnStopCompleted;
        _simulatorService.OnPositionChanged += OnSimulatorPositionChanged;
        _simulatorService.OnSimulationCompleted += OnSimulationCompleted;
        _simulatorService.OnSimulationFailed += OnSimulationFailed;
    }

    [RelayCommand]
    public Task LoadTripsAsync() => LoadAsync(async () =>
    {
        ActiveTrips = new(await _tripService.GetActiveTripsAsync());
        if (ActiveTrips.Count == 0) StatusText = "Nobody is on the road. Start a trip first.";
        await _signalR.ConnectAsync();
    });

    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (SelectedTrip is null)
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Select a trip first.", "OK");
            return;
        }

        IsLoading = true;
        try
        {
            var stops = await _tripService.GetStopsAsync(SelectedTrip.TripId);

            if (stops.Count < 2)
            {
                await Shell.Current.DisplayAlertAsync("Validation", "Trip needs at least 2 stops to simulate.", "OK");
                return;
            }

            _simulatorService.Initialize(SelectedTrip, stops);

            WaypointTotal = _simulatorService.WaypointCount;
            WaypointProgress = 0;
            StatusText = $"Ready: {stops.Count} stops, {WaypointTotal} waypoints";

            TripStopModel.MarkNext(stops);
            _stops = stops;
            _loadedTrip = SelectedTrip;
            OnStopsLoaded?.Invoke();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        if (_simulatorService.IsRunning) return;

        if (SelectedTrip is null || _simulatorService.WaypointCount == 0)
        {
            await Shell.Current.DisplayAlertAsync("Validation", "Select a trip and load its stops first.", "OK");
            return;
        }

        IsRunning = true;
        StatusText = $"Driving at {SpeedMultiplier}× speed";

        _ = Task.Run(async () =>
        {
            await _simulatorService.StartAsync(SpeedMultiplier);
        });
    }

    [RelayCommand]
    private void Stop()
    {
        _simulatorService.Stop();
        IsRunning = false;
        StatusText = "Stopped";
    }

    [RelayCommand]
    private void Reset()
    {
        _simulatorService.Reset();
        IsRunning = false;
        WaypointProgress = 0;
        StatusText = "Back at the first stop, ready to start again";
        OnStopsLoaded?.Invoke();
    }

    private void OnSimulatorPositionChanged(SimulatorWaypoint waypoint)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            PositionText = $"{waypoint.Latitude:F5}, {waypoint.Longitude:F5}";
            WaypointProgress++;
            // The last update can arrive just after Stop; keep the "Stopped" text then
            if (IsRunning) StatusText = $"Driving at {waypoint.Speed:F0} km/h";

            if (_loadedTrip is null) return;
            OnPositionChanged?.Invoke(_loadedTrip.VehicleId, new MapPosition(
                waypoint.Latitude, waypoint.Longitude, waypoint.Speed, waypoint.Heading, 1.0 / SpeedMultiplier));
        });
    }

    private void OnSimulationCompleted()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            IsRunning = false;
            StatusText = "Finished: every stop was visited";
        });
    }

    private void OnSimulationFailed(string reason)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            IsRunning = false;
            StatusText = $"Simulation stopped: {reason}";
        });
    }

    private void OnStopCompleted(StopCompletedModel model) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (_stops.FirstOrDefault(s => s.StopId == model.StopId) is not { } stop) return;
        stop.Status = "Completed";
        TripStopModel.MarkNext(_stops);
        OnStopReached?.Invoke();
    });

    public void Dispose()
    {
        _signalR.OnStopCompleted -= OnStopCompleted;
        _simulatorService.OnPositionChanged -= OnSimulatorPositionChanged;
        _simulatorService.OnSimulationCompleted -= OnSimulationCompleted;
        _simulatorService.OnSimulationFailed -= OnSimulationFailed;
    }
}
