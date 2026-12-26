using FleetTracker.Application.ReadModels;

namespace FleetTracker.Application.Abstractions;

/// <summary>The read side: everything the screens show, straight from the read models.</summary>
public interface IFleetQueries
{
    Task<IEnumerable<VehicleView>> GetVehiclesAsync();
    Task<FleetSummary> GetSummaryAsync(DateTime sinceUtc);

    Task<TripView?> GetTripAsync(Guid tripId);
    Task<IEnumerable<TripView>> GetActiveTripsAsync();
    Task<IEnumerable<TripView>> GetCompletedTripsAsync();
    Task<bool> HasActiveTripAsync(Guid vehicleId);
    Task<IEnumerable<TripStopView>> GetStopsAsync(Guid tripId);

    Task<IReadOnlyList<TripTimeline>> GetTimelineAsync(DateTime sinceUtc);     // trips that were under way at or after it
    Task<TripTimeline?> GetTimelineAsync(Guid tripId);

    Task<IEnumerable<SafetyAlertView>> GetAlertsAsync(int limit);     // the latest ones
    Task<IEnumerable<SafetyAlertView>> GetAlertsAsync(Guid tripId);
}
