using System.Net;
using System.Net.Http.Json;
using FleetTracker.Application.ReadModels;

namespace FleetTracker.IntegrationTests;

[Collection(FleetApiCollection.Name)]
public class RebuildTests(FleetApi api)
{
    [Fact]
    public async Task Rebuilding_gives_exactly_the_same_read_models()
    {
        await DriveATripAsync(end: true);
        await DriveATripAsync(end: false);      // still driving, one stop active
        var before = await api.DumpReadModelsAsync();

        await api.ExecuteAsync(@"
            DELETE FROM TripStopsView; DELETE FROM SafetyAlertsView;
            UPDATE TripStatusView SET DistanceTraveled = 999, Status = 'Broken';
            DELETE FROM LiveMapView");
        Assert.NotEqual(before, await api.DumpReadModelsAsync());

        await api.RebuildAsync();

        Assert.Equal(before, await api.DumpReadModelsAsync());
    }

    [Fact]
    public async Task Events_from_the_first_version_can_be_rebuilt()
    {
        Guid vehicleId = Guid.NewGuid(), tripId = Guid.NewGuid(), stopId = Guid.NewGuid();
        await InsertRawAsync($"vehicle-{vehicleId}", 1, "VehicleRegistered",
            $$"""{"VehicleId":"{{vehicleId}}","LicensePlate":"Sk-123","Model":"Opel"}""");
        await InsertRawAsync($"trip-{tripId}", 1, "TripStarted",
            $$"""{"TripId":"{{tripId}}","VehicleId":"{{vehicleId}}","VehicleName":"Sk-123","DriverName":"Driver","PlannedStops":[{"StopId":"{{stopId}}","SequenceNumber":1,"Name":"Depot","Address":"Skopje","Latitude":42.0,"Longitude":21.4}],"StartedAt":"2026-02-26T01:04:00+00:00"}""");
        await InsertRawAsync($"trip-{tripId}", 2, "LocationUpdated",       // no DistanceDelta
            $$"""{"TripId":"{{tripId}}","VehicleId":"{{vehicleId}}","Latitude":41.90,"Longitude":21.4,"Speed":65,"Heading":0,"Timestamp":"2026-02-26T01:04:36+00:00"}""");
        await InsertRawAsync($"trip-{tripId}", 3, "LocationUpdated",
            $$"""{"TripId":"{{tripId}}","VehicleId":"{{vehicleId}}","Latitude":41.91,"Longitude":21.4,"Speed":65,"Heading":0,"Timestamp":"2026-02-26T01:04:37+00:00"}""");
        await InsertRawAsync($"trip-{tripId}", 4, "HarshBrakeReported",    // no VehicleName
            $$"""{"TripId":"{{tripId}}","VehicleId":"{{vehicleId}}","Latitude":41.91,"Longitude":21.4,"DecelerationG":1.05,"Timestamp":"2026-02-26T01:05:08+00:00"}""");

        await api.RebuildAsync();

        var trip = await api.GetTripAsync(tripId);
        Assert.Equal(1.112, trip.DistanceTraveled, precision: 3);
        Assert.Equal(new DateTime(2026, 2, 26, 1, 4, 0), trip.StartedAt);
        var alerts = await api.CreateClient().GetFromJsonAsync<List<SafetyAlertView>>($"/api/trips/{tripId}/alerts");
        Assert.Equal("Sk-123", Assert.Single(alerts!).VehicleName);

        // The old trip still counts as the vehicle's active one, and can carry on and end
        Assert.Equal(HttpStatusCode.Conflict, (await api.PostStartAsync(vehicleId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.PostLocationAsync(tripId, vehicleId, 41.92)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.PostEndAsync(tripId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.PostStartAsync(vehicleId)).StatusCode);
    }

    [Fact]
    public async Task A_failed_rebuild_keeps_the_old_read_models()
    {
        await DriveATripAsync(end: true);
        var before = await api.DumpReadModelsAsync();
        await InsertRawAsync("broken-stream", 1, "NotAnEvent", "{}");

        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => api.RebuildAsync());
            Assert.Equal(before, await api.DumpReadModelsAsync());
        }
        finally
        {
            await api.ExecuteAsync("DELETE FROM Events WHERE StreamId = 'broken-stream'");
        }
    }

    [Fact]
    public async Task Updates_during_a_rebuild_are_neither_lost_nor_counted_twice()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);

        var rebuilds = Task.Run(async () =>
        {
            for (var i = 0; i < 5; i++) await api.RebuildAsync();
        });
        for (var i = 0; i < 40; i++)
            (await api.PostLocationAsync(tripId, vehicleId, 41.90 + i * 0.001)).EnsureSuccessStatusCode();
        await rebuilds;

        Assert.Equal((await api.LoadTripAsync(tripId)).DistanceKm, (await api.GetTripAsync(tripId)).DistanceTraveled, precision: 9);
        var after = await api.DumpReadModelsAsync();
        await api.RebuildAsync();
        Assert.Equal(after, await api.DumpReadModelsAsync());
    }

    private async Task DriveATripAsync(bool end)
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        foreach (var latitude in new[] { 41.98, 42.00, 42.03, 42.047 })
            (await api.PostLocationAsync(tripId, vehicleId, latitude)).EnsureSuccessStatusCode();
        (await api.PostHarshBrakeAsync(tripId, vehicleId)).EnsureSuccessStatusCode();
        if (end) (await api.PostEndAsync(tripId)).EnsureSuccessStatusCode();
    }

    private Task InsertRawAsync(string streamId, int version, string eventType, string eventData)
        => api.ExecuteAsync(@"
            INSERT INTO Events (StreamId, Version, EventType, EventData)
            VALUES (@streamId, @version, @eventType, @eventData)",
            new { streamId, version, eventType, eventData });
}
