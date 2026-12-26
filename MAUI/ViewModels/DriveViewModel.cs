using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FleetTracker.Domain.Enums;
using FleetTracker.Driving;
using MAUI.Models;

namespace MAUI.ViewModels;

/// <summary>What the driver sees. Everything comes from the phone itself, so it works offline.</summary>
public partial class DriveViewModel(DriveTracker tracker) : ObservableObject
{
    private static readonly TimeSpan SignalTimeout = TimeSpan.FromSeconds(20);

    // For the map
    public event Action<Guid, MapPosition>? OnMoved;
    public event Action? OnStopDone;

    private Position? _shownPosition;
    private int _shownStopsDone;

    // The next stop, on the sign
    [ObservableProperty]
    public partial int NextNumber { get; set; }

    [ObservableProperty]
    public partial bool HasNext { get; set; }

    [ObservableProperty]
    public partial string NextName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NextAddress { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NextDistance { get; set; } = "–";

    [ObservableProperty]
    public partial string NextArrival { get; set; } = "–";

    // The trip so far
    [ObservableProperty]
    public partial string VehicleName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Speed { get; set; } = "–";

    [ObservableProperty]
    public partial string Driven { get; set; } = "–";

    [ObservableProperty]
    public partial int StopsTotal { get; set; }

    [ObservableProperty]
    public partial int StopsDone { get; set; }

    // GPS and connection
    [ObservableProperty]
    public partial string GpsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsGpsGood { get; set; }

    [ObservableProperty]
    public partial string SendingText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSendingGood { get; set; }

    [ObservableProperty]
    public partial string PauseText { get; set; } = string.Empty;

    /// <summary>Only while the page is open: the tracker lives longer than this.</summary>
    public void Open()
    {
        tracker.Changed += OnChanged;
        Refresh();
    }

    public void Close() => tracker.Changed -= OnChanged;

    private void OnChanged() => MainThread.BeginInvokeOnMainThread(Refresh);

    public void Refresh()
    {
        if (tracker.Current is not { } drive) return;

        var next = drive.NextStop;
        HasNext = next is not null;
        NextNumber = next?.SequenceNumber ?? 0;
        NextName = next?.Name ?? "All stops done";
        NextAddress = next is null ? "End the trip when you are finished." : AddressOf(drive, next.StopId);
        NextDistance = drive.KmToNextStop is { } km ? km < 1 ? $"{km * 1000:F0} m" : $"{km:F1} km" : "–";
        NextArrival = next?.EstimatedArrival is { } time ? $"{time.ToLocalTime():HH:mm}" : "–";

        var hasSignal = !drive.IsPaused && DateTimeOffset.UtcNow - tracker.LastFixAt < SignalTimeout;
        VehicleName = drive.Details.VehicleName;
        Speed = hasSignal && drive.LastPosition is { } last ? $"{last.Speed:F0}" : "–";
        Driven = $"{drive.DistanceKm:F1}";
        StopsTotal = drive.Stops.Count;
        StopsDone = drive.Stops.Count(s => s.Status == StopStatus.Completed);

        IsGpsGood = hasSignal;
        GpsText = drive.IsPaused ? "Paused. Your location is not shared."
            : hasSignal ? "GPS works"
            : "Looking for a GPS signal";
        // While driving there is nearly always one on its way
        IsSendingGood = !tracker.IsOffline && tracker.Unsent <= 1;
        SendingText = IsSendingGood ? "Connection works"
            : !tracker.IsOffline ? $"Sending {tracker.Unsent} positions"
            : tracker.Unsent == 0 ? "No connection"
            : $"No connection. {tracker.Unsent} {(tracker.Unsent == 1 ? "position is" : "positions are")} saved on this phone.";
        PauseText = drive.IsPaused ? "Continue" : "Pause";

        if (drive.LastPosition is { } position && position != _shownPosition)
        {
            _shownPosition = position;
            OnMoved?.Invoke(drive.Details.VehicleId, ToMap(position) with { GlideSeconds = 2 });
        }
        if (StopsDone != _shownStopsDone)
        {
            _shownStopsDone = StopsDone;
            OnStopDone?.Invoke();
        }
    }

    public MapTrip? ForMap
    {
        get
        {
            if (tracker.Current is not { } drive) return null;
            var stops = drive.Stops.Select(s => new TripStopModel
            {
                StopId = s.StopId, SequenceNumber = s.SequenceNumber, Name = s.Name,
                Latitude = s.Location.Latitude, Longitude = s.Location.Longitude, Status = s.Status.ToString()
            });
            return new MapTrip(drive.Details.VehicleId, drive.Details.VehicleName, IsOver: false, stops.ToList(), []);
        }
    }

    public List<MapPosition> Route => tracker.Current?.Route.Select(ToMap).ToList() ?? [];

    private static MapPosition ToMap(Position p) => new(p.Latitude, p.Longitude, p.Speed, p.Heading);

    private static string AddressOf(Drive drive, Guid stopId) => drive.Details.Stops.First(s => s.StopId == stopId).Address;

    [RelayCommand]
    private async Task PauseAsync()
    {
        if (tracker.Current is not { } drive) return;
        if (!drive.IsPaused) tracker.Pause();
        else if (!await tracker.ContinueAsync()) await ExplainPermissionAsync();
    }

    [RelayCommand]
    private async Task EndAsync()
    {
        if (!await Shell.Current.DisplayAlertAsync("End trip", $"End the trip of {VehicleName}?", "End trip", "Cancel")) return;

        if (!await tracker.EndAsync())
            await Shell.Current.DisplayAlertAsync("Saved on this phone",
                "There is no connection now. The rest of the trip is sent when there is one and the app is open.", "OK");
        if (Shell.Current.CurrentPage is Views.DrivePage) await Shell.Current.GoToAsync("..");
    }

    public static async Task ExplainPermissionAsync()
    {
        if (await Shell.Current.DisplayAlertAsync("Location needed",
                "Driving a trip needs your precise location. You can allow it in the settings of your phone.", "Open settings", "Not now"))
            AppInfo.Current.ShowSettingsUI();
    }
}
