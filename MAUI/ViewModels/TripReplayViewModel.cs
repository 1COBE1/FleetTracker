using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MAUI.Models;
using MAUI.Services;

namespace MAUI.ViewModels;

public partial class TripReplayViewModel(TripService tripService) : PageViewModel
{
    private List<TripReplayEventModel> _events = [];

    // Everything but the location updates, which would flood the log
    private List<ReplayEventLogItem> _log = [];
    private ReplayEventLogItem? _currentLogItem;

    private int _currentIndex = -1;
    private CancellationTokenSource? _cts;
    private double _speedMultiplier = 1.0;
    private TimeSpan _totalDuration = TimeSpan.Zero;

    // What has happened up to the current event
    private List<TripStopModel> _stops = [];
    private readonly List<SafetyAlertModel> _alerts = [];

    [ObservableProperty]
    public partial TripReplayModel? ReplayData { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    /// <summary>Wall-clock time of the current event, like "14:32:15".</summary>
    [ObservableProperty]
    public partial string CurrentTime { get; set; } = "--:--:--";

    /// <summary>Duration of the whole trip, like "26:27".</summary>
    [ObservableProperty]
    public partial string TotalTime { get; set; } = "0:00";

    [ObservableProperty]
    public partial string SelectedSpeedLabel { get; set; } = "1×";

    /// <summary>The current event in one line.</summary>
    [ObservableProperty]
    public partial string CurrentEventDescription { get; set; } = ReadyText;

    [ObservableProperty]
    public partial ObservableCollection<ReplayEventLogItem> EventLog { get; set; } = [];

    public List<string> SpeedLabels { get; } = ["1×", "2×", "5×", "10×", "20×"];

    private const string ReadyText = "Ready to play";

    // For the map
    public event Action<MapTrip, List<MapPosition>, bool>? OnShowMoment;    // the bool: fit the whole trip in the view
    public event Action<Guid, MapPosition>? OnVehicleMoved;
    public event Action<MapTrip>? OnTripUpdated;

    /// <summary>The page scrolls its log to this row.</summary>
    public event Action<ReplayEventLogItem>? OnLogScrollRequested;

    public Task LoadTripAsync(Guid tripId) => LoadAsync(async () =>
    {
        ReplayData = await tripService.GetTripReplayAsync(tripId);
        if (ReplayData is null) return;

        _events = ReplayData.Events;
        _stops = ReplayData.PlannedStops;
        _totalDuration = _events.Count > 1 ? _events[^1].Timestamp - _events[0].Timestamp : TimeSpan.Zero;
        TotalTime = FormatDuration(_totalDuration);

        _log = _events
            .Select((e, i) => (Event: e, Index: i))
            .Where(x => x.Event.EventType is not "LocationUpdated")
            .Select(x => new ReplayEventLogItem
            {
                Time = FormatTime(x.Event),
                Description = Describe(x.Event),
                EventType = x.Event.EventType,
                EventIndex = x.Index
            })
            .ToList();
        EventLog = new(_log);

        GoToStart();
        ShowMoment(fit: true);
    });

    /// <summary>For the page: its map may have been ready later than the trip.</summary>
    public void ShowMoment(bool fit)
    {
        if (ReplayData is null) return;

        var past = _events.Take(_currentIndex + 1).ToList();
        var reached = past.Where(e => e.EventType == "StopCompleted").Select(e => e.StopId).ToHashSet();
        foreach (var stop in _stops) stop.Status = reached.Contains(stop.StopId) ? "Completed" : "Pending";

        _alerts.Clear();
        foreach (var e in past) AddAlert(e);

        // Before the start the vehicle is already where it leaves from
        var route = past.Select(e => e.ToPosition()).OfType<MapPosition>().ToList();
        if (route.Count == 0 && _events.Select(e => e.ToPosition()).OfType<MapPosition>().FirstOrDefault() is { } first)
            route.Add(first with { Speed = 0 });

        OnShowMoment?.Invoke(ForMap(), route, fit);
    }

    private MapTrip ForMap()
    {
        TripStopModel.MarkNext(_stops);
        return new(ReplayData!.TripId, ReplayData.VehicleName, IsOver: false, _stops, _alerts);
    }

    private bool AddAlert(TripReplayEventModel e)
    {
        if (e.EventType != "HarshBrakeReported" || e.Latitude is not { } latitude || e.Longitude is not { } longitude) return false;
        _alerts.Add(new SafetyAlertModel { Latitude = latitude, Longitude = longitude });
        return true;
    }

    // AllowConcurrentExecutions = true is required so the command stays
    // invokable while PlayAsync is awaiting in the background, letting the
    // user press pause while playback is running.
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task PlayPauseAsync()
    {
        if (IsPlaying)
            Pause();
        else
            await PlayAsync();
    }

    [RelayCommand]
    public void Rewind()
    {
        Pause();
        GoToStart();
        ShowMoment(fit: false);
    }

    private void GoToStart()
    {
        _currentIndex = -1;
        Progress = 0;
        CurrentEventDescription = ReadyText;
        CurrentTime = _events.Count > 0 ? FormatTime(_events[0]) : "--:--:--";
        ActivateLogItem(null);
    }

    public void Pause()
    {
        _cts?.Cancel();
        IsPlaying = false;
    }

    public async Task PlayAsync()
    {
        if (_events.Count == 0) return;

        // Guard against double-start when AllowConcurrentExecutions = true
        if (IsPlaying) return;

        IsPlaying = true;

        // Restart from beginning if playback has already reached the end
        if (_currentIndex >= _events.Count - 1)
        {
            GoToStart();
            ShowMoment(fit: false);
            await Task.Delay(150);
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        try
        {
            while (_currentIndex < _events.Count - 1 && !token.IsCancellationRequested)
            {
                _currentIndex++;
                var index = _currentIndex;
                var currentEvent = _events[index];

                // Check inside the lambda: it is queued on the main thread and may run after a seek
                // has already shown another moment.
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    if (token.IsCancellationRequested) return;
                    Apply(currentEvent, index);
                });

                if (_currentIndex < _events.Count - 1 && !token.IsCancellationRequested)
                {
                    var next = _events[_currentIndex + 1];
                    await Task.Delay((int)PlayTime(next.Timestamp - currentEvent.Timestamp).TotalMilliseconds, token);
                }
            }

            if (!token.IsCancellationRequested)
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    IsPlaying = false;
                    Progress = 1.0;
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Normal pause or seek — no-op
        }
    }

    private TimeSpan PlayTime(TimeSpan realTime)
        => TimeSpan.FromMilliseconds(Math.Clamp(realTime.TotalMilliseconds / _speedMultiplier, 50, 3000));

    private void Apply(TripReplayEventModel e, int index)
    {
        Progress = _totalDuration > TimeSpan.Zero ? Math.Clamp((e.Timestamp - _events[0].Timestamp) / _totalDuration, 0, 1) : 0;
        CurrentTime = FormatTime(e);
        CurrentEventDescription = DescribeNow(e);

        // The pin glides for as long as the drive from the previous position took
        var previous = _events.Take(index).LastOrDefault(p => p.EventType == "LocationUpdated");
        var glide = previous is null ? TimeSpan.Zero : PlayTime(e.Timestamp - previous.Timestamp);
        if (e.ToPosition(glide.TotalSeconds) is { } position)
        {
            OnVehicleMoved?.Invoke(ReplayData!.TripId, position);
            return;
        }

        var stop = e.EventType == "StopCompleted" ? _stops.FirstOrDefault(s => s.StopId == e.StopId) : null;
        stop?.Status = "Completed";
        if (AddAlert(e) || stop is not null) OnTripUpdated?.Invoke(ForMap());

        ActivateLogItem(_log.FirstOrDefault(item => item.EventIndex == index));
    }

    public void SeekTo(double targetProgress)
    {
        if (_events.Count == 0) return;

        _cts?.Cancel();
        _currentIndex = Math.Clamp((int)Math.Round(targetProgress * (_events.Count - 1)), 0, _events.Count - 1);
        ShowMoment(fit: false);

        var targetEvent = _events[_currentIndex];
        Progress = targetProgress;
        CurrentTime = FormatTime(targetEvent);
        CurrentEventDescription = DescribeNow(targetEvent);
        ActivateLogItem(_log.LastOrDefault(item => item.EventIndex <= _currentIndex));
    }

    partial void OnSelectedSpeedLabelChanged(string value)
        => _speedMultiplier = int.TryParse(value?.TrimEnd('×'), out var speed) ? speed : 1;

    private void ActivateLogItem(ReplayEventLogItem? item)
    {
        if (_currentLogItem == item) return;

        _currentLogItem?.IsCurrent = false;
        _currentLogItem = item;
        if (item is null) return;

        item.IsCurrent = true;
        OnLogScrollRequested?.Invoke(item);
    }

    /// <summary>What is happening, for the line above the log.</summary>
    private static string DescribeNow(TripReplayEventModel e) => e.EventType switch
    {
        "LocationUpdated" when e.Speed is > 0 => $"{e.Speed:F0} km/h, heading {HeadingLabel(e.Heading)}",
        "LocationUpdated" => "Standing still",
        "StopCompleted" => $"Arrived at stop {e.SequenceNumber}, {e.StopName}",
        _ => Describe(e)
    };

    private static string Describe(TripReplayEventModel e) => e.EventType switch
    {
        "StopCompleted" => $"Stop {e.SequenceNumber}, {e.StopName}",
        "HarshBrakeReported" => $"Harsh braking, {e.DecelerationG:F1} g",
        "TripStarted" => "Trip started",
        "TripEnded" => "Trip ended",
        _ => e.EventType
    };

    private static string HeadingLabel(double? heading)
    {
        string[] names = ["north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest"];
        return names[(int)Math.Round((heading ?? 0) / 45) % 8];
    }

    private static string FormatTime(TripReplayEventModel e) => $"{e.Timestamp.ToLocalTime():HH:mm:ss}";

    private static string FormatDuration(TimeSpan duration)
        => duration.TotalHours >= 1 ? $"{(int)duration.TotalHours}:{duration:mm\\:ss}" : $"{duration.Minutes}:{duration:ss}";
}
