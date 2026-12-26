using System.Diagnostics;

namespace FleetTracker.Simulator;

/// <summary>Creates a fleet and drives it in real time.</summary>
public static class FleetSimulation
{
    private static readonly string[] Models = ["Ford Transit", "Mercedes Sprinter", "Volkswagen Crafter", "Renault Master"];
    private static readonly string[] Drivers =
    [
        "Ana Petrovska", "Marko Ilievski", "Elena Stojanova", "Stefan Dimov", "Ivana Trajkovska", "Nikola Georgiev",
        "Marija Nikolova", "Filip Kostov", "Sara Angelova", "Petar Mitrev", "Jana Popova", "Viktor Ristov"
    ];

    public static List<SimulatedVehicle> CreateFleet(int size, Random random)
    {
        var routes = Route.LoadAll();
        return Enumerable.Range(0, size).Select(i =>
        {
            // The rounds of one depot, beginning with a different one for each vehicle
            var first = routes[i % routes.Count];
            var depot = first.Stops[0].Name;
            var rounds = routes.Skip(i % routes.Count).Concat(routes).Where(r => r.Stops[0].Name == depot).Distinct().ToList();

            return new SimulatedVehicle(
                $"SK-{1000 + random.Next(9000)}-{(char)('A' + random.Next(26))}{(char)('A' + random.Next(26))}",
                Models[i % Models.Length],
                Drivers[i % Drivers.Length],
                rounds,
                new Random(random.Next()));     // its own, because vehicles drive at the same time
        }).ToList();
    }

    /// <summary>Drives until cancelled. Every vehicle sends one update per interval.</summary>
    /// <param name="onError">Called when an update could not be sent. The vehicle carries on.</param>
    public static Task RunAsync(
        IReadOnlyList<SimulatedVehicle> vehicles, IFleetClient fleet, TimeSpan interval,
        Action<SimulatedVehicle, Exception> onError, CancellationToken ct)
        => Task.WhenAll(vehicles.Select((vehicle, i) =>
            // Spread over the interval, so they don't all report at the same moment
            DriveAsync(vehicle, fleet, interval, interval * i / vehicles.Count, onError, ct)));

    private static async Task DriveAsync(
        SimulatedVehicle vehicle, IFleetClient fleet, TimeSpan interval, TimeSpan delay,
        Action<SimulatedVehicle, Exception> onError, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct);
            using var timer = new PeriodicTimer(interval);
            var last = Stopwatch.GetTimestamp();

            while (await timer.WaitForNextTickAsync(ct))
            {
                var elapsed = Stopwatch.GetElapsedTime(last);
                last = Stopwatch.GetTimestamp();

                try
                {
                    // After the computer slept, carry on from here instead of jumping ahead
                    await vehicle.TickAsync(fleet, elapsed < interval * 5 ? elapsed : interval);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    onError(vehicle, ex);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopped
        }
    }
}
