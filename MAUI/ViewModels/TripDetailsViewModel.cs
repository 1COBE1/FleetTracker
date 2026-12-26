using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FleetTracker.Domain.Events;
using FleetTracker.Driving;
using MAUI.Models;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class TripDetailsViewModel : PageViewModel, IDisposable
{
    private readonly TripService _tripService;
    private readonly AlertService _alertService;
    private readonly FleetSignalRService _signalR;
    private readonly DriveTracker _tracker;

    // For the map
    public event Action? OnTripLoaded;
    public event Action? OnTripUpdated;
    public event Action<Guid, MapPosition>? OnVehicleMoved;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEnd), nameof(CanDrive))]
    public partial TripModel? Trip { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<TripStopModel> Stops { get; set; } = [];

    [ObservableProperty]
    public partial ObservableCollection<SafetyAlertModel> Alerts { get; set; } = [];

    [ObservableProperty]
    public partial bool HasNoAlerts { get; set; }

    public bool CanEnd => Trip is { IsOver: false };

    /// <summary>A PC doesn't ride along.</summary>
    public bool CanDrive => CanEnd && DeviceInfo.Idiom != DeviceIdiom.Desktop;

    /// <summary>Where the vehicle has been since the start.</summary>
    public List<MapPosition> Route { get; private set; } = [];

    public TripDetailsViewModel(TripService tripService, AlertService alertService, FleetSignalRService signalR, DriveTracker tracker)
    {
        _tripService = tripService;
        _alertService = alertService;
        _signalR = signalR;
        _tracker = tracker;

        _signalR.OnSafetyAlert += OnSafetyAlert;
        _signalR.OnTripStatusChanged += OnTripStatusChanged;
        _signalR.OnStopApproaching += OnStopApproaching;
        _signalR.OnStopCompleted += OnStopCompleted;
        _signalR.OnEtaChanged += OnEtaChanged;
        _signalR.OnLocationUpdated += OnLocationUpdated;
    }

    [RelayCommand]
    public Task LoadTripAsync(Guid tripId) => LoadAsync(async () =>
    {
        var trip = _tripService.GetByIdAsync(tripId);
        var stops = _tripService.GetStopsAsync(tripId);
        var alerts = _alertService.GetTripAlertsAsync(tripId);
        var replay = _tripService.GetTripReplayAsync(tripId);
        await Task.WhenAll(trip, stops, alerts, replay);

        TripStopModel.MarkNext(stops.Result);
        Stops = new(stops.Result);
        Alerts = new(alerts.Result);
        HasNoAlerts = Alerts.Count == 0;
        Route = replay.Result?.GetRoute() ?? [];
        Trip = trip.Result;
        OnTripLoaded?.Invoke();

        await _signalR.ConnectAsync();
    });

    public MapTrip? ForMap => Trip is null ? null : new(Trip.VehicleId, Trip.VehicleName, Trip.IsOver, Stops, Alerts);

    [RelayCommand]
    private async Task EndTripAsync()
    {
        if (Trip is null) return;

        var confirm = await Shell.Current.DisplayAlertAsync(
            "End Trip",
            $"End trip for {Trip.VehicleName}?",
            "Yes", "Cancel");

        if (!confirm) return;

        IsLoading = true;
        try
        {
            // When this phone drives it, there can be positions that have to go first
            if (_tracker.Current?.Details.TripId == Trip.TripId) await _tracker.EndAsync();
            else await _tripService.EndTripAsync(Trip.TripId);
            Trip = await _tripService.GetByIdAsync(Trip.TripId);
            OnTripUpdated?.Invoke();
        }
        catch (HttpRequestException ex)
        {
            await Shell.Current.DisplayAlertAsync("Couldn't end the trip", ex.Message, "OK");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task DriveAsync()
    {
        if (Trip is null) return;

        if (_tracker.IsEnding(Trip.TripId))
        {
            await Shell.Current.DisplayAlertAsync("Already ended", "You ended this trip. The server hears about it as soon as there is a connection.", "OK");
            return;
        }
        if (_tracker.Current is { } current && current.Details.TripId != Trip.TripId)
        {
            await Shell.Current.DisplayAlertAsync("Already driving", $"End the trip of {current.Details.VehicleName} first.", "OK");
            return;
        }

        if (_tracker.Current is null && !await _tracker.BeginAsync(new DriveDetails(
                Trip.TripId, Trip.VehicleId, Trip.VehicleName, Trip.DriverName, Trip.StartedAt,
                Stops.Select(s => new PlannedStop(s.StopId, s.SequenceNumber, s.Name, s.Address, s.Latitude, s.Longitude)).ToList(),
                Stops.Where(s => s.IsCompleted).Select(s => s.StopId).ToList(),
                Trip.DistanceTraveled)))
        {
            await DriveViewModel.ExplainPermissionAsync();
            return;
        }
        await Shell.Current.GoToAsync("drive");
    }

    [RelayCommand]
    private Task ReplayAsync()
        => Trip is null ? Task.CompletedTask : Shell.Current.GoToAsync($"tripreplay?tripId={Trip.TripId}");

    // ---- Live updates. They arrive on another thread. ----

    private void OnLocationUpdated(LocationUpdateModel update) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Trip is null || update.TripId != Trip.TripId) return;

        Trip.CurrentSpeed = update.Speed;
        Trip.DistanceTraveled += update.DistanceDelta;
        OnPropertyChanged(nameof(Trip));

        var position = new MapPosition(update.Latitude, update.Longitude, update.Speed, update.Heading, GlideSeconds: 1);
        Route.Add(position);
        OnVehicleMoved?.Invoke(Trip.VehicleId, position);
    });

    private void OnSafetyAlert(SafetyAlertModel alert) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (alert.TripId != Trip?.TripId) return;
        Alerts.Insert(0, alert);
        HasNoAlerts = false;
        OnTripUpdated?.Invoke();
    });

    private void OnTripStatusChanged(TripModel updated) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (updated.TripId != Trip?.TripId) return;
        Trip = updated;
        OnTripUpdated?.Invoke();
    });

    private void OnStopApproaching(StopApproachingModel model) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Stops.FirstOrDefault(s => s.StopId == model.StopId) is { IsCompleted: false } stop) stop.Status = "Active";
    });

    private void OnEtaChanged(EtaChangedModel model) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (Trip is null || Stops.FirstOrDefault(s => s.StopId == model.StopId) is not { } stop) return;
        stop.EstimatedArrival = model.EstimatedArrival.UtcDateTime;
        Trip.EstimatedArrival = model.EstimatedArrival.UtcDateTime;
        OnPropertyChanged(nameof(Trip));
    });

    private async void OnStopCompleted(StopCompletedModel model) => await MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (model.TripId != Trip?.TripId) return;

        if (Stops.FirstOrDefault(s => s.StopId == model.StopId) is { } stop)
        {
            stop.Status = "Completed";
            stop.ActualArrival = model.ArrivedAt;
            TripStopModel.MarkNext(Stops);
            OnTripUpdated?.Invoke();
        }

        try
        {
            Trip = await _tripService.GetByIdAsync(model.TripId);
        }
        catch (HttpRequestException)
        {
            // The stop itself is already shown
        }
    });

    public void Dispose()
    {
        _signalR.OnSafetyAlert -= OnSafetyAlert;
        _signalR.OnTripStatusChanged -= OnTripStatusChanged;
        _signalR.OnStopApproaching -= OnStopApproaching;
        _signalR.OnStopCompleted -= OnStopCompleted;
        _signalR.OnEtaChanged -= OnEtaChanged;
        _signalR.OnLocationUpdated -= OnLocationUpdated;
    }
}
