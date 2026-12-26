using FleetTracker.Application.Abstractions;
using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Exceptions;
using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.Application.Services;

/// <summary>What a vehicle reports while it drives.</summary>
public class LocationService(IEventStore eventStore, TimeProvider clock)
{
    public Task UpdateLocationAsync(
        Guid tripId, Guid vehicleId, double latitude, double longitude, double speed, double heading)
        => ChangeTripAsync(tripId, trip => trip.RecordLocation(
            vehicleId, new Location(latitude, longitude), speed, heading, clock.GetUtcNow()));

    public Task ReportHarshBrakeAsync(
        Guid tripId, Guid vehicleId, double latitude, double longitude, double decelerationG)
        => ChangeTripAsync(tripId, trip => trip.ReportHarshBrake(
            vehicleId, new Location(latitude, longitude), decelerationG, clock.GetUtcNow()));

    private Task ChangeTripAsync(Guid tripId, Action<Trip> change)
        => ConflictRetry.RunAsync(async () =>
        {
            var trip = await eventStore.LoadAsync<Trip>(Trip.StreamIdOf(tripId))
                ?? throw new EntityNotFoundException($"Trip {tripId} not found.");

            change(trip);
            await eventStore.SaveAsync(trip);
        });
}
