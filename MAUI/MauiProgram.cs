using CommunityToolkit.Maui;
using FleetTracker.Driving;
using MAUI.Services;
using MAUI.ViewModels;
using MAUI.Views;
using Microsoft.Extensions.Logging;

using MAUI;

namespace MAUI;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Overpass-Regular.ttf", "Overpass");
                fonts.AddFont("Overpass-SemiBold.ttf", "OverpassSemiBold");
                fonts.AddFont("Overpass-Bold.ttf", "OverpassBold");
            });

#if WINDOWS
        WinUI.ShellTabs.SelectOnlyTheOpenOne();
#endif

        var backendUrl = ServerAddress.Current;

        // Services (Singleton - one instance for app lifetime)
        builder.Services.AddHttpClient<VehicleService>(client =>
            client.BaseAddress = new Uri(backendUrl));

        builder.Services.AddHttpClient<TripService>(client =>
            client.BaseAddress = new Uri(backendUrl));

        builder.Services.AddHttpClient<AlertService>(client =>
            client.BaseAddress = new Uri(backendUrl));

        builder.Services.AddHttpClient<DashboardService>(client =>
            client.BaseAddress = new Uri(backendUrl));

        builder.Services.AddSingleton(new FleetSignalRService($"{backendUrl}/fleetHub"));

        // Driving a trip with this phone: goes on whatever page is open
#if ANDROID
        builder.Services.AddSingleton<IGps, AndroidGps>();
#else
        builder.Services.AddSingleton<IGps, DeviceGps>();
#endif
        builder.Services.AddSingleton(_ => new DriveStore(Path.Combine(FileSystem.AppDataDirectory, "drives.db")));
        builder.Services.AddSingleton(sp => new DriveTracker(
            sp.GetRequiredService<DriveStore>(),
            new DriveSender(
                new HttpClient { BaseAddress = new Uri(backendUrl), Timeout = TimeSpan.FromSeconds(15) },
                sp.GetRequiredService<DriveStore>()),
            sp.GetRequiredService<IGps>(),
            TimeProvider.System));
        builder.Services.AddTransient<DriveViewModel>();
        builder.Services.AddTransient<DrivePage>();

        // ViewModels (Transient - new instance per page)
        builder.Services.AddTransient<FleetMapViewModel>();
        builder.Services.AddTransient<TripListViewModel>();
        builder.Services.AddTransient<TripDetailsViewModel>();
        builder.Services.AddTransient<TripHistoryViewModel>();
        builder.Services.AddTransient<TripReplayViewModel>();

        // Pages (Transient - new instance per navigation)
        builder.Services.AddTransient<Views.MainPage>();
        builder.Services.AddTransient<TripListPage>();
        builder.Services.AddTransient<TripDetailsPage>();
        builder.Services.AddTransient<TripHistoryPage>();
        builder.Services.AddTransient<TripReplayPage>();

        builder.Services.AddSingleton<StopPickerService>();

        builder.Services.AddTransient<RegisterVehicleViewModel>();
        builder.Services.AddTransient<RegisterVehiclePage>();
        builder.Services.AddTransient<StartTripViewModel>();
        builder.Services.AddTransient<StartTripPage>();
        builder.Services.AddTransient<StopPickerPage>();

        // Register named client
        builder.Services.AddHttpClient("SimulatorClient", client =>
            client.BaseAddress = new Uri(backendUrl));

        // Keep as singleton
        builder.Services.AddSingleton<SimulatorService>();
        builder.Services.AddTransient<SimulatorViewModel>();
        builder.Services.AddTransient<SimulatorPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
