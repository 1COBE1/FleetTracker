using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;
using FleetTracker.Domain.ValueObjects;
using FleetTracker.Infrastructure.EventStore;
using FleetTracker.Infrastructure.Repositories;
using FleetTracker.API.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace FleetTracker.API.Services;

public class LocationService
{
    private readonly SqlEventStore _eventStore;
    private readonly TripRepository _tripRepository;
    private readonly LocationRepository _locationRepository;
    private readonly IHubContext<FleetHub> _hubContext; // only for StopApproaching

    public LocationService(
        SqlEventStore eventStore,
        TripRepository tripRepository,
        LocationRepository locationRepository,
        IHubContext<FleetHub> hubContext)
    {
        _eventStore = eventStore;
        _tripRepository = tripRepository;
        _locationRepository = locationRepository;
        _hubContext = hubContext;
    }

    public async Task UpdateLocationAsync(
        Guid tripId, Guid vehicleId,
        double latitude, double longitude,
        double speed, double heading)
    {
        await EnsureTripInProgressAsync(tripId);

        // Measure from this trip's previous ping, not the vehicle's last known position:
        // the first ping of a trip must add no distance, wherever the vehicle was before.
        var previous = await _eventStore.ReadLastAsync<LocationUpdated>($"trip-{tripId}");
        var distanceDelta = previous is null
            ? 0
            : new Location(previous.Latitude, previous.Longitude)
                .DistanceTo(new Location(latitude, longitude));

        // Persist → ReadModelHandler updates LiveMapView + TripStatusView
        //         → SignalRHandler pushes FleetUpdate to MAUI
        await _eventStore.AppendAsync($"trip-{tripId}",
            new LocationUpdated(tripId, vehicleId, latitude, longitude,
                speed, heading, distanceDelta, DateTimeOffset.UtcNow));

        await CheckStopArrivalAsync(tripId, latitude, longitude, speed);
    }

    public async Task ReportHarshBrakeAsync(
        Guid tripId, Guid vehicleId, string vehicleName,
        double latitude, double longitude, double decelerationG)
    {
        await EnsureTripInProgressAsync(tripId);

        // Persist → ReadModelHandler: InsertAlertAsync + IncrementAlertsCountAsync
        //         → SignalRHandler: pushes SafetyAlert to MAUI
        await _eventStore.AppendAsync($"trip-{tripId}",
            new HarshBrakeReported(tripId, vehicleId, vehicleName,
                latitude, longitude, decelerationG, DateTimeOffset.UtcNow));
    }

    public async Task<IEnumerable<dynamic>> GetAllVehiclePositionsAsync()
        => await _locationRepository.GetAllVehiclePositionsAsync();

    public async Task<IEnumerable<dynamic>> GetSafetyAlertsAsync()
        => await _locationRepository.GetSafetyAlertsAsync();

    // -------------------------------------------------------------------------

    private async Task EnsureTripInProgressAsync(Guid tripId)
    {
        var status = await _tripRepository.GetTripStatusAsync(tripId)
            ?? throw new EntityNotFoundException($"Trip {tripId} not found.");

        if (status != "InProgress")
            throw new FleetRuleException("This trip has already ended.");
    }

    private async Task CheckStopArrivalAsync(
        Guid tripId, double latitude, double longitude, double speed)
    {
        const double ArrivalRadiusKm = 0.10;
        const double ApproachRadiusKm = 0.50;

        var stops = await _tripRepository.GetStopsByTripIdAsync(tripId);
        var currentLoc = new Location(latitude, longitude);

        var nextStop = stops.Cast<dynamic>()
            .Where(s => S(s.Status) == "Pending" || S(s.Status) == "Active")
            .OrderBy(s => I(s.SequenceNumber))
            .FirstOrDefault();

        if (nextStop == null) return;

        var stopLoc = new Location(D(nextStop.Latitude), D(nextStop.Longitude));
        var distance = currentLoc.DistanceTo(stopLoc);

        if (distance <= ArrivalRadiusKm)
        {
            // Persist → ReadModelHandler: UpdateStopStatus + IncrementStopsCompleted
            //         → SignalRHandler: pushes StopCompleted to MAUI
            await _eventStore.AppendAsync($"trip-{tripId}",
                new StopCompleted(
                    tripId, G(nextStop.StopId), I(nextStop.SequenceNumber),
                    S(nextStop.Name), DateTimeOffset.UtcNow));

            // Re-fetch — ReadModelHandler has already marked the stop Completed
            stops = await _tripRepository.GetStopsByTripIdAsync(tripId);
            nextStop = stops.Cast<dynamic>()
                .Where(s => S(s.Status) == "Pending")
                .OrderBy(s => I(s.SequenceNumber))
                .FirstOrDefault();
        }
        else if (distance <= ApproachRadiusKm && S(nextStop.Status) == "Pending")
        {
            // StopApproaching has no domain event — direct write + direct push
            await _tripRepository.UpdateStopStatusAsync(G(nextStop.StopId), "Active");
            await _hubContext.Clients.All.SendAsync("StopApproaching", new
            {
                TripId = tripId,
                StopId = G(nextStop.StopId),
                StopName = S(nextStop.Name)
            });
        }

        // ETA recalculation
        if (nextStop is null || speed <= 0) return;

        var nextStopLoc = new Location(D(nextStop.Latitude), D(nextStop.Longitude));
        var distToNext = currentLoc.DistanceTo(nextStopLoc);
        var now = DateTimeOffset.UtcNow;
        var prevEta = nextStop.EstimatedArrival is DateTime prev
            ? new DateTimeOffset(prev, TimeSpan.Zero)
            : now;

        await _eventStore.AppendAsync($"trip-{tripId}",
            new EtaChanged(tripId, G(nextStop.StopId), prevEta, now.AddHours(distToNext / speed)));
    }

    private static double D(object v) => v == null || v is DBNull ? 0.0 : Convert.ToDouble(v);
    private static int I(object v) => v == null || v is DBNull ? 0 : Convert.ToInt32(v);
    private static string S(object v) => v == null || v is DBNull ? "" : v.ToString()!;
    private static Guid G(object v) => v == null || v is DBNull ? Guid.Empty : (Guid)v;
}
