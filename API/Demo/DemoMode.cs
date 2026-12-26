using System.Diagnostics;
using FleetTracker.Infrastructure;
using FleetTracker.Simulator;
using Microsoft.Data.SqlClient;

namespace FleetTracker.API.Demo;

/// <summary>
/// dotnet run --project API -- demo
///
/// Starts with a fresh database of its own, fills it with the last hour of a small fleet, and
/// keeps that fleet driving. The normal database is never touched.
/// </summary>
public static class DemoMode
{
    private const int FleetSize = 12;
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(2);

    public static string ConnectionStringFrom(string connectionString)
        => new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "FleetTrackerDemo" }.ConnectionString;

    public static async Task<IReadOnlyList<SimulatedVehicle>> PrepareAsync(WebApplication app, string connectionString)
    {
        Console.WriteLine("Preparing the demo...");
        await DatabaseSetup.DropAsync(connectionString);
        await DatabaseSetup.EnsureCreatedAsync(connectionString);

        var vehicles = FleetSimulation.CreateFleet(FleetSize, new Random());
        await DemoHistory.RecordAsync(app.Services, vehicles, DateTimeOffset.UtcNow);
        return vehicles;
    }

    public static async Task RunAsync(WebApplication app, IReadOnlyList<SimulatedVehicle> vehicles, bool openBrowser)
    {
        await app.StartAsync();
        var url = new UriBuilder(app.Urls.First()) { Host = "localhost" }.Uri;
        Console.WriteLine($"\n  {vehicles.Count} vehicles are on the road: {url}\n  Press Ctrl+C to stop.\n");
        if (openBrowser) OpenBrowser(url);

        // From here on the vehicles use the public API, like real ones would
        using var http = new HttpClient { BaseAddress = url };
        await FleetSimulation.RunAsync(vehicles, new HttpFleetClient(http), UpdateInterval,
            (vehicle, ex) => app.Logger.LogWarning("{Vehicle} could not send an update: {Reason}", vehicle.LicensePlate, ex.Message),
            app.Lifetime.ApplicationStopping);

        await app.WaitForShutdownAsync();
    }

    private static void OpenBrowser(Uri url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url.ToString()) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // No browser here; the address is on the screen
        }
    }
}
