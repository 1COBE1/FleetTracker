using System.Net.Http.Json;
using FleetTracker.Application.ReadModels;

namespace FleetTracker.IntegrationTests;

[Collection(FleetApiCollection.Name)]
public class DashboardTests(FleetApi api)
{
    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/dashboard.js", "text/javascript")]
    [InlineData("/dashboard.css", "text/css")]
    public async Task The_api_serves_the_web_dashboard(string path, string contentType)
    {
        var response = await api.CreateClient().GetAsync(path);

        Assert.Equal(contentType, response.EnsureSuccessStatusCode().Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_summary_counts_trips_stops_kilometres_and_alerts()
    {
        var before = await GetSummaryAsync(DateTime.UtcNow.AddHours(-1));
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        await api.PostLocationAsync(tripId, vehicleId, 42.00);      // the first stop
        await api.PostLocationAsync(tripId, vehicleId, 42.01);      // 1.11 km further
        await api.PostHarshBrakeAsync(tripId, vehicleId);

        var after = await GetSummaryAsync(DateTime.UtcNow.AddHours(-1));

        Assert.Equal(1, after.Trips - before.Trips);
        Assert.Equal(1, after.StopsCompleted - before.StopsCompleted);
        Assert.Equal(1, after.Alerts - before.Alerts);
        Assert.Equal(1.11, after.DistanceKm - before.DistanceKm, precision: 2);
    }

    [Fact]
    public async Task The_summary_leaves_out_what_happened_before_the_given_time()
    {
        await api.StartTripAsync(await api.RegisterVehicleAsync());

        var summary = await GetSummaryAsync(DateTime.UtcNow.AddMinutes(1));

        Assert.Equal((0, 0.0, 0, 0), (summary.Trips, summary.DistanceKm, summary.StopsCompleted, summary.Alerts));
    }

    [Fact]
    public async Task Alerts_come_newest_first_and_no_more_than_asked_for()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        for (var i = 0; i < 3; i++) await api.PostHarshBrakeAsync(tripId, vehicleId);

        var alerts = await api.CreateClient().GetFromJsonAsync<List<SafetyAlertView>>("/api/dashboard/alerts?limit=2");

        Assert.Equal(2, alerts!.Count);
        Assert.True(alerts[0].OccurredAt >= alerts[1].OccurredAt);
    }

    private async Task<FleetSummary> GetSummaryAsync(DateTime since)
        => (await api.CreateClient().GetFromJsonAsync<FleetSummary>($"/api/dashboard/summary?since={since:O}"))!;
}
