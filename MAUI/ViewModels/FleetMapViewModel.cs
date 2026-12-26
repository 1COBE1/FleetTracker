using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class FleetMapViewModel : PageViewModel, IDisposable
{
    private readonly VehicleService _vehicleService;
    private readonly TripService _tripService;
    private readonly DashboardService _dashboardService;
    private readonly FleetSignalRService _signalR;
    private FleetSummaryModel _today = new();
    private bool _isTodayStale;

    // For the map
    public event Action? OnVehiclesLoaded;
    public event Action<VehicleModel, MapPosition>? OnVehicleMoved;
    public event Action<VehicleModel>? OnTripUpdated;
    public event Action<VehicleModel, List<MapPosition>>? OnRouteLoaded;
    public event Action<Guid>? OnAlert;

    public List<VehicleModel> Vehicles { get; private set; } = [];

    // The figures on the sign
    [ObservableProperty]
    public partial string OnTheRoad { get; set; } = "–";

    [ObservableProperty]
    public partial string Distance { get; set; } = "–";

    [ObservableProperty]
    public partial string Stops { get; set; } = "–";

    [ObservableProperty]
    public partial string Alerts { get; set; } = "–";

    [ObservableProperty]
    public partial bool IsLive { get; set; }

    /// <summary>The vehicle that was tapped.</summary>
    [ObservableProperty]
    public partial VehicleModel? Selected { get; set; }

    public FleetMapViewModel(VehicleService vehicleService, TripService tripService,
        DashboardService dashboardService, FleetSignalRService signalR)
    {
        _vehicleService = vehicleService;
        _tripService = tripService;
        _dashboardService = dashboardService;
        _signalR = signalR;

        _signalR.OnLocationUpdated += OnLocationUpdated;
        _signalR.OnStopCompleted += OnStopCompleted;
        _signalR.OnEtaChanged += OnEtaChanged;
        _signalR.OnSafetyAlert += OnSafetyAlert;
        _signalR.OnTripStatusChanged += OnTripStatusChanged;
        _signalR.OnConnectionChanged += OnConnectionChanged;
    }

    [RelayCommand]
    public Task LoadVehiclesAsync() => LoadAsync(async () =>
    {
        await _signalR.ConnectAsync();
        IsLive = _signalR.IsConnected;

        var vehicles = _vehicleService.GetAllAsync();
        var trips = _dashboardService.GetTripsUnderWayAsync();
        var today = _dashboardService.GetTodayAsync();
        await Task.WhenAll(vehicles, trips, today);

        Vehicles = vehicles.Result;
        foreach (var vehicle in Vehicles)
            vehicle.Trip = trips.Result.FirstOrDefault(trip => trip.VehicleId == vehicle.VehicleId && !trip.IsOver);
        _today = today.Result;

        Selected = Vehicles.FirstOrDefault(v => v.VehicleId == Selected?.VehicleId);
        ShowToday();
        OnVehiclesLoaded?.Invoke();
        if (Vehicles.Count == 0) Message = "No vehicles yet. Register one under Vehicles in the menu.";
        await LoadRouteAsync();
    });

    [RelayCommand]
    private static Task NavigateToTripsAsync() => Shell.Current.GoToAsync("//core/trips");

    [RelayCommand]
    private Task OpenTripAsync()
        => Selected?.Trip is { } trip ? Shell.Current.GoToAsync($"tripdetails?tripId={trip.TripId}") : Task.CompletedTask;

    public async void Select(Guid? vehicleId)
    {
        Selected = Vehicles.FirstOrDefault(v => v.VehicleId == vehicleId);
        await LoadRouteAsync();
    }

    private async Task LoadRouteAsync()
    {
        if (Selected is not { Trip: { } trip } vehicle) return;
        try
        {
            var replay = await _tripService.GetTripReplayAsync(trip.TripId);
            if (vehicle == Selected && replay is not null) OnRouteLoaded?.Invoke(vehicle, replay.GetRoute());
        }
        catch (HttpRequestException)
        {
            // The map is useful without the route too
        }
    }

    [RelayCommand]
    private void CloseSelected() => Selected = null;

    // ---- Live updates. They arrive on another thread. ----

    private void OnLocationUpdated(LocationUpdateModel update) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Vehicles.FirstOrDefault(v => v.VehicleId == update.VehicleId) is not { } vehicle) return;

        var sinceLast = (update.Timestamp.UtcDateTime - vehicle.LastUpdateUtc).TotalSeconds;
        vehicle.Latitude = update.Latitude;
        vehicle.Longitude = update.Longitude;
        vehicle.Speed = update.Speed;
        vehicle.Heading = update.Heading;
        vehicle.LastUpdateUtc = update.Timestamp.UtcDateTime;
        vehicle.Trip?.DistanceTraveled += update.DistanceDelta;
        _today.DistanceKm += update.DistanceDelta;

        ShowToday();
        Refresh(vehicle);
        OnVehicleMoved?.Invoke(vehicle, new MapPosition(
            update.Latitude, update.Longitude, update.Speed, update.Heading, Math.Clamp(sinceLast, 0, 3)));
    });

    private void OnStopCompleted(StopCompletedModel model) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (VehicleOn(model.TripId) is not { Trip: { } trip } vehicle) return;
        if (trip.Stops.FirstOrDefault(s => s.StopId == model.StopId) is not { IsCompleted: false } stop) return;

        stop.Status = "Completed";
        stop.ActualArrival = model.ArrivedAt;
        trip.StopsCompleted++;
        trip.EstimatedArrival = null;       // that was for this stop
        Refresh(vehicle);
        OnTripUpdated?.Invoke(vehicle);
        ReloadTodaySoon();
    });

    private void OnEtaChanged(EtaChangedModel model) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (VehicleOn(model.TripId) is not { Trip: { } trip } vehicle) return;
        trip.EstimatedArrival = model.EstimatedArrival.UtcDateTime;
        Refresh(vehicle);
    });

    private void OnSafetyAlert(SafetyAlertModel alert) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (VehicleOn(alert.TripId) is not { Trip: { } trip } vehicle) return;
        trip.Alerts.Add(alert);
        trip.AlertsCount++;
        Refresh(vehicle);
        OnTripUpdated?.Invoke(vehicle);
        OnAlert?.Invoke(vehicle.VehicleId);
        ReloadTodaySoon();
    });

    private void OnTripStatusChanged(TripModel trip) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Vehicles.FirstOrDefault(v => v.VehicleId == trip.VehicleId) is not { } vehicle) return;
        vehicle.Trip = trip.IsOver ? null : trip;
        if (trip.IsOver) vehicle.Speed = 0;
        Refresh(vehicle);
        OnTripUpdated?.Invoke(vehicle);
        ShowToday();
        ReloadTodaySoon();
    });

    private void OnConnectionChanged() => MainThread.BeginInvokeOnMainThread(() => IsLive = _signalR.IsConnected);

    private VehicleModel? VehicleOn(Guid tripId) => Vehicles.FirstOrDefault(v => v.Trip?.TripId == tripId);

    /// <summary>The card binds to the selected vehicle, which doesn't tell about its own changes.</summary>
    private void Refresh(VehicleModel vehicle)
    {
        if (vehicle == Selected) OnPropertyChanged(nameof(Selected));
    }

    private void ShowToday()
    {
        OnTheRoad = $"{Vehicles.Count(v => v.Trip is not null)} of {Vehicles.Count}";
        Distance = $"{_today.DistanceKm:N0}";
        Stops = $"{_today.StopsCompleted:N0}";
        Alerts = $"{_today.Alerts:N0}";
    }

    /// <summary>Once a second at most, however many stops are reached in it.</summary>
    private async void ReloadTodaySoon()
    {
        if (_isTodayStale) return;
        _isTodayStale = true;
        await Task.Delay(1000);
        _isTodayStale = false;
        try
        {
            _today = await _dashboardService.GetTodayAsync();
            ShowToday();
        }
        catch (HttpRequestException)
        {
            // The next stop tries again
        }
    }

    public void Dispose()
    {
        _signalR.OnLocationUpdated -= OnLocationUpdated;
        _signalR.OnStopCompleted -= OnStopCompleted;
        _signalR.OnEtaChanged -= OnEtaChanged;
        _signalR.OnSafetyAlert -= OnSafetyAlert;
        _signalR.OnTripStatusChanged -= OnTripStatusChanged;
        _signalR.OnConnectionChanged -= OnConnectionChanged;
    }
}
