using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FleetTracker.Application.DTOs;
using FleetTracker.Application.ReadModels;
using Microsoft.AspNetCore.Mvc;

namespace FleetTracker.IntegrationTests;

[Collection(FleetApiCollection.Name)]
public class TripApiTests(FleetApi api)
{
    [Fact]
    public async Task A_whole_trip_ends_up_in_the_read_models_and_the_replay()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);

        foreach (var latitude in new[] { 41.98, 41.996, 42.00, 42.03, 42.05 })
            (await api.PostLocationAsync(tripId, vehicleId, latitude)).EnsureSuccessStatusCode();
        (await api.PostHarshBrakeAsync(tripId, vehicleId)).EnsureSuccessStatusCode();
        (await api.PostEndAsync(tripId)).EnsureSuccessStatusCode();

        var trip = await api.GetTripAsync(tripId);
        Assert.Equal("Completed", trip.Status);
        Assert.Equal(7.784, trip.DistanceTraveled, precision: 3);       // 0.07 degrees of latitude
        Assert.Equal((2, 2, 1), (trip.StopsTotal, trip.StopsCompleted, trip.AlertsCount));

        var stops = await api.CreateClient().GetFromJsonAsync<List<TripStopView>>($"/api/trips/{tripId}/stops");
        Assert.All(stops!, s => Assert.Equal("Completed", s.Status));

        var vehicles = await api.CreateClient().GetFromJsonAsync<List<VehicleView>>("/api/vehicles");
        var vehicle = Assert.Single(vehicles!, v => v.VehicleId == vehicleId);
        Assert.Equal(("Idle", null, 42.05), (vehicle.Status, vehicle.ActiveTripId, vehicle.Latitude));

        var replay = await api.CreateClient().GetFromJsonAsync<TripReplayDto>($"/api/trips/{tripId}/replay");
        Assert.Equal(
            [
                "TripStarted", "LocationUpdated", "LocationUpdated", "LocationUpdated", "StopCompleted",
                "LocationUpdated", "LocationUpdated", "StopCompleted", "HarshBrakeReported", "TripEnded"
            ],
            replay!.Events.Select(e => e.EventType));
        Assert.NotNull(replay.EndedAt);
    }

    [Fact]
    public async Task The_next_stop_turns_active_when_the_vehicle_comes_close()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);

        await api.PostLocationAsync(tripId, vehicleId, 41.996);

        var stops = await api.CreateClient().GetFromJsonAsync<List<TripStopView>>($"/api/trips/{tripId}/stops");
        Assert.Equal(["Active", "Pending"], stops!.Select(s => s.Status));
        Assert.NotNull(stops![0].EstimatedArrival);
    }

    [Fact]
    public async Task Requests_at_the_same_moment_can_start_only_one_trip()
    {
        for (var round = 0; round < 5; round++)
        {
            var vehicleId = await api.RegisterVehicleAsync();

            var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => api.PostStartAsync(vehicleId)));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            Assert.Equal(1, await api.ScalarAsync<int>(
                "SELECT COUNT(*) FROM TripStatusView WHERE VehicleId = @vehicleId", new { vehicleId }));
        }
    }

    [Fact]
    public async Task Reports_at_the_same_moment_are_all_kept()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);

        var responses = await Task.WhenAll(
            api.PostLocationAsync(tripId, vehicleId, 41.90),
            api.PostLocationAsync(tripId, vehicleId, 41.91),
            api.PostHarshBrakeAsync(tripId, vehicleId),
            api.PostHarshBrakeAsync(tripId, vehicleId));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var trip = await api.GetTripAsync(tripId);
        Assert.Equal(2, trip.AlertsCount);
        Assert.Equal(1.112, trip.DistanceTraveled, precision: 3);
    }

    [Fact]
    public async Task A_vehicle_can_start_again_after_its_trip_ended()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        await api.PostEndAsync(await api.StartTripAsync(vehicleId));

        Assert.Equal(HttpStatusCode.OK, (await api.PostStartAsync(vehicleId)).StatusCode);
    }

    [Fact]
    public async Task Broken_rules_are_a_409_with_the_reason()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var otherVehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);

        await AssertProblemAsync(await api.PostStartAsync(vehicleId), HttpStatusCode.Conflict, "already has an active trip");
        await AssertProblemAsync(await api.PostLocationAsync(tripId, otherVehicleId, 41.9), HttpStatusCode.Conflict, "another vehicle");

        await api.PostEndAsync(tripId);
        await AssertProblemAsync(await api.PostEndAsync(tripId), HttpStatusCode.Conflict, "already ended");
        await AssertProblemAsync(await api.PostLocationAsync(tripId, vehicleId, 41.9), HttpStatusCode.Conflict, "already ended");
        await AssertProblemAsync(await api.PostHarshBrakeAsync(tripId, vehicleId), HttpStatusCode.Conflict, "already ended");
    }

    [Fact]
    public async Task Unknown_trips_and_vehicles_are_a_404()
    {
        var unknown = Guid.NewGuid();

        await AssertProblemAsync(await api.PostStartAsync(unknown), HttpStatusCode.NotFound, "not found");
        await AssertProblemAsync(await api.PostLocationAsync(unknown, unknown, 41.9), HttpStatusCode.NotFound, "not found");
        await AssertProblemAsync(await api.PostEndAsync(unknown), HttpStatusCode.NotFound, "not found");
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().GetAsync($"/api/trips/{unknown}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().GetAsync($"/api/trips/{unknown}/replay")).StatusCode);
    }

    [Fact]
    public async Task Dates_are_marked_as_utc()
    {
        var tripId = await api.StartTripAsync(await api.RegisterVehicleAsync());

        var json = await api.CreateClient().GetFromJsonAsync<JsonElement>($"/api/trips/{tripId}");

        Assert.EndsWith("Z", json.GetProperty("startedAt").GetString());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string reason)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(reason, (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
    }
}
