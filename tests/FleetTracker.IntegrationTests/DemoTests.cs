using System.Net.Http.Json;
using FleetTracker.API.Demo;
using FleetTracker.Application.ReadModels;
using FleetTracker.Infrastructure;
using FleetTracker.Simulator;

namespace FleetTracker.IntegrationTests;

/// <summary>Has its own database, because a demo writes thousands of events.</summary>
public class DemoTests(FleetApi api) : IClassFixture<FleetApi>
{
    [Fact]
    public async Task A_demo_starts_with_an_hour_of_history_and_carries_on_live()
    {
        var now = DateTimeOffset.UtcNow;
        var vehicles = FleetSimulation.CreateFleet(4, new Random(1));

        await DemoHistory.RecordAsync(api.Services, vehicles, now);

        var completed = await GetAsync<List<TripView>>("/api/trips/completed");
        Assert.NotEmpty(completed);
        Assert.All(completed, trip =>
        {
            Assert.Equal(trip.StopsTotal, trip.StopsCompleted);
            Assert.InRange(trip.DistanceTraveled, 5, 50);
            Assert.InRange(trip.StartedAt, now.UtcDateTime.AddMinutes(-90), now.UtcDateTime);
            Assert.InRange(trip.EndedAt!.Value, trip.StartedAt.AddMinutes(10), now.UtcDateTime);
        });

        // Written as whole trips, but the read models are what the events say
        var recorded = await api.DumpReadModelsAsync();
        await api.RebuildAsync();
        Assert.Equal(recorded, await api.DumpReadModelsAsync());

        // The same vehicles go on where the history ended, now through the API
        var before = await GetAsync<FleetSummary>($"/api/dashboard/summary?since={now.UtcDateTime.AddDays(-1):O}");
        var fleet = new HttpFleetClient(api.CreateClient());
        for (var i = 0; i < 20; i++)
            await Task.WhenAll(vehicles.Select(v => v.TickAsync(fleet, TimeSpan.FromSeconds(10))));
        var after = await GetAsync<FleetSummary>($"/api/dashboard/summary?since={now.UtcDateTime.AddDays(-1):O}");
        Assert.InRange(after.DistanceKm - before.DistanceKm, 0.5, 25);
    }

    [Fact]
    public void A_demo_never_uses_the_normal_database()
    {
        var demo = DemoMode.ConnectionStringFrom("Server=somewhere;Database=FleetTrackerDB;Encrypt=False");

        Assert.Contains("Initial Catalog=FleetTrackerDemo", demo);
        Assert.Contains("Data Source=somewhere", demo);
        Assert.DoesNotContain("FleetTrackerDB", demo);
    }

    [Fact]
    public async Task Starting_again_keeps_the_data()
    {
        var vehicleId = await api.RegisterVehicleAsync();

        await DatabaseSetup.EnsureCreatedAsync(api.ConnectionString);

        Assert.Contains(await GetAsync<List<VehicleView>>("/api/vehicles"), v => v.VehicleId == vehicleId);
    }

    private async Task<T> GetAsync<T>(string path) => (await api.CreateClient().GetFromJsonAsync<T>(path))!;
}
