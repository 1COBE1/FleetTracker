using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace FleetTracker.IntegrationTests;

[Collection(FleetApiCollection.Name)]
public class LiveUpdateTests(FleetApi api)
{
    [Fact]
    public async Task Connected_apps_hear_about_everything_that_happens_on_a_trip()
    {
        var received = new ConcurrentQueue<(string Method, JsonElement Payload)>();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, "fleetHub"), options =>
            {
                options.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
        foreach (var method in new[] { "TripStatusChanged", "FleetUpdate", "EtaChanged", "StopApproaching", "StopCompleted", "SafetyAlert" })
            connection.On<JsonElement>(method, payload => received.Enqueue((method, payload)));
        await connection.StartAsync();

        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        await api.PostLocationAsync(tripId, vehicleId, 41.996);
        await api.PostLocationAsync(tripId, vehicleId, 42.00);
        await api.PostHarshBrakeAsync(tripId, vehicleId);
        await api.PostEndAsync(tripId);

        string[] expected =
        [
            "TripStatusChanged",
            "FleetUpdate", "StopApproaching", "EtaChanged",     // to the first stop
            "FleetUpdate", "StopCompleted", "EtaChanged",       // to the second one
            "SafetyAlert",
            "TripStatusChanged"
        ];
        for (var i = 0; i < 100 && received.Count < expected.Length; i++) await Task.Delay(50);

        Assert.Equal(expected, received.Select(m => m.Method));
        Assert.All(received, m => Assert.Equal(tripId, m.Payload.GetProperty("tripId").GetGuid()));
        Assert.Equal(2, received.First().Payload.GetProperty("stops").GetArrayLength());
        Assert.Equal("Completed", received.Last().Payload.GetProperty("status").GetString());
    }
}
