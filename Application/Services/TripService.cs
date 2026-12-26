using FleetTracker.Application.Abstractions;
using FleetTracker.Application.DTOs;
using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;

namespace FleetTracker.Application.Services;

public class TripService(IEventStore eventStore, IFleetQueries queries, TimeProvider clock)
{
    public async Task<Guid> StartTripAsync(
        Guid vehicleId, string vehicleName, string driverName, List<PlannedStop> stops)
    {
        // Vehicles didn't always record their trip; those older trips are only in the read model
        if (await queries.HasActiveTripAsync(vehicleId))
            throw new FleetRuleException($"{vehicleName} already has an active trip. End it before starting a new one.");

        var tripId = Guid.NewGuid();

        await ConflictRetry.RunAsync(async () =>
        {
            var vehicle = await eventStore.LoadAsync<Vehicle>(Vehicle.StreamIdOf(vehicleId))
                ?? throw new EntityNotFoundException($"Vehicle {vehicleId} not found.");

            vehicle.AssignTrip(tripId);
            var trip = Trip.Start(tripId, vehicleId, vehicleName, driverName, stops, clock.GetUtcNow());

            // Two requests at once: both see a free vehicle, but only one can add the next event
            // to its stream. The other one retries and finds the vehicle taken.
            await eventStore.SaveAsync(vehicle, trip);
        });

        return tripId;
    }

    public Task EndTripAsync(Guid tripId, DateTimeOffset? endedAt = null)
        => ConflictRetry.RunAsync(async () =>
        {
            var trip = await eventStore.LoadAsync<Trip>(Trip.StreamIdOf(tripId))
                ?? throw new EntityNotFoundException($"Trip {tripId} not found.");
            var vehicle = await eventStore.LoadAsync<Vehicle>(Vehicle.StreamIdOf(trip.VehicleId))
                ?? throw new EntityNotFoundException($"Vehicle {trip.VehicleId} not found.");

            trip.End(clock.GetUtcNow(), endedAt);
            vehicle.ReleaseTrip(tripId);

            await eventStore.SaveAsync(vehicle, trip);
        });

    /// <summary>Reads the trip's events, not the read models: the stream is the recording.</summary>
    public async Task<TripReplayDto?> GetTripReplayAsync(Guid tripId)
    {
        var events = await eventStore.ReadStreamAsync(Trip.StreamIdOf(tripId));
        if (events.OfType<TripStarted>().FirstOrDefault() is not { } started) return null;

        return new TripReplayDto(
            tripId,
            started.VehicleName,
            started.DriverName,
            started.StartedAt,
            events.OfType<TripEnded>().LastOrDefault()?.EndedAt,
            started.PlannedStops
                .Select(s => new TripStopDto(s.StopId, s.SequenceNumber, s.Name, s.Address, s.Latitude, s.Longitude))
                .ToList(),
            events.Select(ToReplayEvent).OfType<TripReplayEventDto>().ToList());
    }

    private static TripReplayEventDto? ToReplayEvent(DomainEvent @event) => @event switch
    {
        TripStarted e => new(nameof(TripStarted), e.StartedAt),
        LocationUpdated e => new(nameof(LocationUpdated), e.Timestamp)
        {
            Latitude = e.Latitude, Longitude = e.Longitude, Speed = e.Speed, Heading = e.Heading
        },
        StopCompleted e => new(nameof(StopCompleted), e.ArrivedAt)
        {
            StopId = e.StopId, StopName = e.StopName, SequenceNumber = e.SequenceNumber
        },
        HarshBrakeReported e => new(nameof(HarshBrakeReported), e.Timestamp)
        {
            Latitude = e.Latitude, Longitude = e.Longitude, DecelerationG = e.DecelerationG
        },
        TripEnded e => new(nameof(TripEnded), e.EndedAt),
        _ => null
    };
}
