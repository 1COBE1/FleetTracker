#if !ANDROID
using FleetTracker.Driving;

namespace MAUI.Services;

/// <summary>For every platform except Android, which has its own. This one only works while the app is open.</summary>
public class DeviceGps : IGps
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    public event Action<GpsFix>? FixReceived;

    public DeviceGps() => Geolocation.Default.LocationChanged += (_, e) => FixReceived?.Invoke(new GpsFix(
        e.Location.Timestamp, e.Location.Latitude, e.Location.Longitude,
        e.Location.Accuracy ?? 0, e.Location.Speed * 3.6, e.Location.Course));

    public Task<bool> StartAsync(string vehicleName) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted) return false;
        return Geolocation.Default.IsListeningForeground
            || await Geolocation.Default.StartListeningForegroundAsync(new(GeolocationAccuracy.Best, Interval));
    });

    public void Stop() => MainThread.BeginInvokeOnMainThread(Geolocation.Default.StopListeningForeground);
}
#endif
