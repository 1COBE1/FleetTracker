using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Exceptions;

namespace FleetTracker.IntegrationTests;

[Collection(FleetApiCollection.Name)]
public class EventStoreTests(FleetApi api)
{
    [Fact]
    public async Task Saving_from_an_old_version_is_rejected_and_leaves_no_trace()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        var first = await api.LoadTripAsync(tripId);
        var second = await api.LoadTripAsync(tripId);

        first.RecordLocation(vehicleId, new(41.90, 21.40), 50, 0, DateTimeOffset.UtcNow);
        await SaveAsync(first);
        var readModels = await api.DumpReadModelsAsync();

        second.ReportHarshBrake(vehicleId, new(41.90, 21.40), 0.8, DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<ConcurrencyException>(() => SaveAsync(second));

        Assert.Equal(first.StoredVersion, (await api.LoadTripAsync(tripId)).StoredVersion);
        Assert.Equal(readModels, await api.DumpReadModelsAsync());
    }

    [Fact]
    public async Task Several_streams_are_saved_together_or_not_at_all()
    {
        var vehicleId = await api.RegisterVehicleAsync();
        var tripId = await api.StartTripAsync(vehicleId);
        var staleTrip = await api.LoadTripAsync(tripId);
        await api.PostLocationAsync(tripId, vehicleId, 41.90);
        var readModels = await api.DumpReadModelsAsync();

        // The vehicle would be fine on its own; the trip is one version behind
        var vehicle = await api.WithEventStoreAsync(s => s.LoadAsync<Vehicle>(Vehicle.StreamIdOf(vehicleId)));
        vehicle!.ReleaseTrip(tripId);
        staleTrip.End(DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<ConcurrencyException>(() => SaveAsync(vehicle, staleTrip));

        var reloaded = await api.WithEventStoreAsync(s => s.LoadAsync<Vehicle>(Vehicle.StreamIdOf(vehicleId)));
        Assert.Equal(tripId, reloaded!.ActiveTripId);
        Assert.Equal(readModels, await api.DumpReadModelsAsync());
    }

    [Fact]
    public async Task Loading_an_empty_stream_gives_null()
        => Assert.Null(await api.WithEventStoreAsync(s => s.LoadAsync<Trip>(Trip.StreamIdOf(Guid.NewGuid()))));

    private Task<bool> SaveAsync(params AggregateRoot[] aggregates)
        => api.WithEventStoreAsync(async store =>
        {
            await store.SaveAsync(aggregates);
            return true;
        });
}
