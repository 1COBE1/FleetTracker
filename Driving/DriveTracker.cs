namespace FleetTracker.Driving;

/// <summary>
/// Follows one trip with the GPS of this phone: each position is saved first and sent when there is a connection.
/// It lives as long as the app, not as long as a page. Its events can come from any thread.
/// </summary>
public class DriveTracker
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(10);

    private readonly DriveStore _store;
    private readonly DriveSender _sender;
    private readonly IGps _gps;
    private readonly TimeProvider _clock;
    private readonly Lock _changing = new();
    private readonly SemaphoreSlim _sending = new(1);
    private readonly SemaphoreSlim _somethingToSend = new(0);
    private readonly SemaphoreSlim _retryNow = new(0);
    private PositionFilter _filter = new();

    /// <summary>A position came in, or something was sent.</summary>
    public event Action? Changed;

    /// <summary>The server says the current trip is over: someone ended it elsewhere.</summary>
    public event Action? EndedElsewhere;

    public Drive? Current { get; private set; }

    /// <summary>When the GPS last knew where it was, however useful that was.</summary>
    public DateTimeOffset? LastFixAt { get; private set; }

    public bool IsOffline { get; private set; }

    /// <summary>Positions that are only on this phone so far.</summary>
    public int Unsent { get; private set; }

    public DriveTracker(DriveStore store, DriveSender sender, IGps gps, TimeProvider clock)
    {
        _store = store;
        _sender = sender;
        _gps = gps;
        _clock = clock;
        _gps.FixReceived += OnFix;
    }

    /// <summary>Call this once when the app starts. It goes on with a trip that was cut off, and sends what is left.</summary>
    public async Task RestoreAsync()
    {
        Current = _store.LoadCurrent();
        Unsent = _store.CountUnsent();
        _ = Task.Run(KeepSendingAsync);
        Wake(_somethingToSend);

        if (Current is { IsPaused: false }) await StartGpsAsync();
    }

    /// <summary>False when the GPS isn't allowed. The trip then stays as it was.</summary>
    public async Task<bool> BeginAsync(DriveDetails details)
    {
        if (Current is not null) throw new InvalidOperationException("This phone is on a trip already.");
        if (!await _gps.StartAsync(details.VehicleName)) return false;

        lock (_changing)
        {
            _store.Add(details);
            _filter = new PositionFilter();
            LastFixAt = null;
            Current = new Drive(details, []);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>The driver ended this trip already, but the server doesn't know yet.</summary>
    public bool IsEnding(Guid tripId) => _store.GetDrives().Any(d => d.TripId == tripId && d.EndedAt is not null);

    public void Pause() => SetPaused(true);

    public async Task<bool> ContinueAsync() => await StartGpsAsync();

    /// <summary>True when the server knows about it. Otherwise it hears later; for the driver the trip is over either way.</summary>
    public async Task<bool> EndAsync()
    {
        Guid tripId;
        lock (_changing)
        {
            if (Current is null) return true;
            tripId = Current.Details.TripId;
            _gps.Stop();
            _store.End(tripId, _clock.GetUtcNow());
            Current = null;
        }
        Changed?.Invoke();

        var isSent = await SendAsync();
        if (!isSent) Wake(_somethingToSend);
        return isSent;
    }

    /// <summary>There is a network again, so don't wait for the next attempt.</summary>
    public void OnNetworkAvailable() => Wake(_retryNow);

    private async Task<bool> StartGpsAsync()
    {
        if (Current is not { } drive) return false;

        _filter = new PositionFilter(drive.LastPosition);
        LastFixAt = null;
        var isAllowed = await _gps.StartAsync(drive.Details.VehicleName);
        SetPaused(!isAllowed);
        return isAllowed;
    }

    private void SetPaused(bool isPaused)
    {
        lock (_changing)
        {
            if (Current is null) return;
            if (isPaused)
            {
                _gps.Stop();
                // Otherwise the fleet map keeps showing the speed it had
                if (!Current.IsPaused && Current.LastPosition is { Speed: > 0 } last)
                    Save(Current, last with { MeasuredAt = last.MeasuredAt.AddMilliseconds(1), Speed = 0 });
            }
            Current.IsPaused = isPaused;
            _store.SetPaused(Current.Details.TripId, isPaused);
        }
        Changed?.Invoke();
    }

    private void OnFix(GpsFix fix)
    {
        lock (_changing)
        {
            if (Current is not { IsPaused: false } drive) return;       // the last one can come in after stopping

            LastFixAt = _clock.GetUtcNow();
            if (_filter.Take(fix) is { } position) Save(drive, position);
        }
        Changed?.Invoke();
    }

    private void Save(Drive drive, Position position)
    {
        _store.Add(drive.Details.TripId, position);
        drive.Add(position);
        Unsent++;
        Wake(_somethingToSend);
    }

    // ---- Sending -------------------------------------------------------------

    private async Task KeepSendingAsync()
    {
        while (true)
        {
            await _somethingToSend.WaitAsync();
            while (!await SendAsync()) await _retryNow.WaitAsync(RetryInterval);
        }
    }

    /// <summary>False when there is something left to send.</summary>
    private async Task<bool> SendAsync()
    {
        await _sending.WaitAsync();
        try
        {
            var isDone = true;
            foreach (var drive in _store.GetDrives())
            {
                var result = await _sender.SendAsync(drive);
                if (result == SendResult.NoConnection)
                {
                    isDone = false;
                    break;
                }
                if (result == SendResult.TripIsOver || drive.EndedAt is not null) Finish(drive);
            }

            IsOffline = !isDone;
            return isDone;
        }
        finally
        {
            _sending.Release();
            lock (_changing) Unsent = _store.CountUnsent();
            Changed?.Invoke();
        }
    }

    private void Finish(PendingDrive drive)
    {
        var wasCurrent = false;
        lock (_changing)
        {
            _store.Remove(drive.TripId);
            if (Current?.Details.TripId == drive.TripId)
            {
                wasCurrent = true;
                _gps.Stop();
                Current = null;
            }
        }
        if (wasCurrent) EndedElsewhere?.Invoke();
    }

    private static void Wake(SemaphoreSlim signal)
    {
        if (signal.CurrentCount == 0) signal.Release();
    }
}
