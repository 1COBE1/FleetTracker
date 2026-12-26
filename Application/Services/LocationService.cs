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

    /// <summary>What a phone saved, oldest first. All of it is recorded or nothing is, and sending it again is harmless.</summary>
    public Task RecordLocationsAsync(Guid tripId, Guid vehicleId, IReadOnlyList<MeasuredLocation> locations)
        => ChangeTripAsync(tripId, trip =>
        {
            var now = clock.GetUtcNow();
            foreach (var l in locations)
                trip.RecordLocation(vehicleId, new Location(l.Latitude, l.Longitude), l.Speed, l.Heading, now, l.MeasuredAt);
        });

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

public record MeasuredLocation(double Latitude, double Longitude, double Speed, double Heading, DateTimeOffset MeasuredAt);
