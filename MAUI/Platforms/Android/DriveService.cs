using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;

namespace MAUI;

/// <summary>
/// Android stops an app in the background from using the GPS, unless it runs a service like this one, with a
/// notification that tells the driver about it.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeLocation)]
public class DriveService : Service
{
    private const string Channel = "drive";
    private const string VehicleName = "vehicleName";
    private const int NotificationId = 1;

    public static void Start(Context context, string vehicleName) => ContextCompat.StartForegroundService(
        context, new Intent(context, typeof(DriveService)).PutExtra(VehicleName, vehicleName));

    public static void Stop(Context context) => context.StopService(new Intent(context, typeof(DriveService)));

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        NotificationManagerCompat.From(this)!.CreateNotificationChannel(
            new NotificationChannelCompat.Builder(Channel, NotificationManagerCompat.ImportanceLow)
                .SetName("Driving")!.Build()!);

        // A tap on it opens the app where it was
        var open = PendingIntentCompat.GetActivity(this, 0,
            new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop), 0, isMutable: false);

        var notification = new NotificationCompat.Builder(this, Channel)
            .SetContentTitle($"Driving {intent?.GetStringExtra(VehicleName)}")!
            .SetContentText("Your location is shared until you pause or end the trip.")!
            .SetSmallIcon(Resource.Drawable.vehicle)!
            .SetContentIntent(open)!
            .SetOngoing(true)!
            .Build();

        ServiceCompat.StartForeground(this, NotificationId, notification!,
            OperatingSystem.IsAndroidVersionAtLeast(29) ? (int)ForegroundService.TypeLocation : 0);

        // When Android ends the app, only the driver can start the GPS again, by opening it
        return StartCommandResult.NotSticky;
    }
}
