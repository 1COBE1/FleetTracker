using Android.Content;
using Android.Content.PM;
using Android.Locations;
using Android.OS;
using Android.Runtime;
using AndroidX.Core.Content;
using FleetTracker.Driving;
using AndroidLocation = Android.Locations.Location;

namespace MAUI;

/// <summary>
/// The GPS itself, not the network location, which is too coarse for a vehicle. <see cref="DriveService"/> keeps
/// it going while the screen is off or another app is open.
/// </summary>
public class AndroidGps : Java.Lang.Object, ILocationListener, IGps
{
    private const long IntervalMs = 3000;

    private readonly Context _context = Android.App.Application.Context;

    public event Action<GpsFix>? FixReceived;

    public Task<bool> StartAsync(string vehicleName) => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

        // Someone can also allow only the approximate location, which is off by kilometers
        if (ContextCompat.CheckSelfPermission(_context, Android.Manifest.Permission.AccessFineLocation) != Permission.Granted)
            return false;

        // Without this permission it works too, but the notification stays hidden
        if (OperatingSystem.IsAndroidVersionAtLeast(33)) await Permissions.RequestAsync<Permissions.PostNotifications>();

        DriveService.Start(_context, vehicleName);
        Manager.RemoveUpdates(this);
        Manager.RequestLocationUpdates(LocationManager.GpsProvider, IntervalMs, 0, this, Looper.MainLooper);
        return true;
    });

    public void Stop()
    {
        Manager.RemoveUpdates(this);
        DriveService.Stop(_context);
    }

    private LocationManager Manager => (LocationManager)_context.GetSystemService(Context.LocationService)!;

    public void OnLocationChanged(AndroidLocation location) => FixReceived?.Invoke(new GpsFix(
        DateTimeOffset.FromUnixTimeMilliseconds(location.Time),
        location.Latitude,
        location.Longitude,
        location.HasAccuracy ? location.Accuracy : 0,
        location.HasSpeed ? location.Speed * 3.6 : null,
        location is { HasBearing: true, Bearing: not 0 } ? location.Bearing : null));     // 0 can also mean "no idea"

    public void OnProviderEnabled(string provider) { }
    public void OnProviderDisabled(string provider) { }
    public void OnStatusChanged(string? provider, [GeneratedEnum] Availability status, Bundle? extras) { }
}
