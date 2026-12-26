using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using FleetTracker.Simulator;

// Adds vehicles to a running API and measures how fast it answers:
//
//     dotnet run --project Simulator -c Release -- --vehicles 100 --seconds 60

var url = Option("--url", "http://localhost:5108");
var vehicleCount = int.Parse(Option("--vehicles", "50"), CultureInfo.InvariantCulture);
var interval = TimeSpan.FromSeconds(double.Parse(Option("--interval", "1"), CultureInfo.InvariantCulture));
var duration = TimeSpan.FromSeconds(double.Parse(Option("--seconds", "60"), CultureInfo.InvariantCulture));

var timing = new TimingHandler { InnerHandler = new SocketsHttpHandler() };
using var http = new HttpClient(timing) { BaseAddress = new Uri(url) };
var fleet = new HttpFleetClient(http);
var vehicles = FleetSimulation.CreateFleet(vehicleCount, Random.Shared);

try
{
    foreach (var vehicle in vehicles)
        await vehicle.RegisterAsync(fleet);
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"No answer from {url}. Start the API first.\n{ex.Message}");
    return 1;
}

Console.WriteLine($"{vehicleCount} vehicles, one update every {interval.TotalSeconds:0.##} s, for {duration.TotalSeconds:0} s...");

var failed = 0;
using (var stop = new CancellationTokenSource(duration))
{
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
    await FleetSimulation.RunAsync(vehicles, fleet, interval, (_, _) => Interlocked.Increment(ref failed), stop.Token);
}

var times = timing.LocationUpdates.Order().ToArray();
if (times.Length > 0)
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"""
        Location updates  {times.Length} ({times.Length / timing.Elapsed.TotalSeconds:0} per second), {failed} failed
        Response time     half within {Percentile(0.5):0.0} ms, 95% within {Percentile(0.95):0.0} ms, 99% within {Percentile(0.99):0.0} ms
        """));

foreach (var vehicle in vehicles)
    await vehicle.EndTripAsync(fleet);

return failed == 0 ? 0 : 1;

double Percentile(double part) => times[(int)((times.Length - 1) * part)];

string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
}

/// <summary>Times every location update, from sending it to the full response.</summary>
internal class TimingHandler : DelegatingHandler
{
    private long _first;
    private long _last;

    public ConcurrentBag<double> LocationUpdates { get; } = [];
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(_first, _last);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri!.AbsolutePath != "/api/location/update") return await base.SendAsync(request, ct);

        var start = Stopwatch.GetTimestamp();
        Interlocked.CompareExchange(ref _first, start, 0);

        var response = await base.SendAsync(request, ct);

        _last = Stopwatch.GetTimestamp();
        if (response.IsSuccessStatusCode)
            LocationUpdates.Add(Stopwatch.GetElapsedTime(start, _last).TotalMilliseconds);
        return response;
    }
}
