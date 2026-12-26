using FleetTracker.Domain.Events;
using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.Infrastructure.EventStore;

/// <summary>
/// Brings events written by older versions up to date while they are read; the stored JSON is
/// never changed. Use one instance per pass, and give it each trip's events in order.
/// </summary>
public class EventUpgrader
{
    private readonly Dictionary<Guid, string> _vehicleNames = [];
    private readonly Dictionary<Guid, Location> _lastLocations = [];

    public DomainEvent Upgrade(DomainEvent @event)
    {
        switch (@event)
        {
            case TripStarted e:
                _vehicleNames[e.TripId] = e.VehicleName;
                return e;

            // The first version had no distance, and the second measured a trip's first update
            // from the vehicle's old position. The positions were always right, so use those.
            case LocationUpdated e:
                var location = new Location(e.Latitude, e.Longitude);
                var distance = _lastLocations.TryGetValue(e.TripId, out var last) ? last.DistanceTo(location) : 0;
                _lastLocations[e.TripId] = location;
                return e with { DistanceDelta = distance };

            // The first version had no vehicle name
            case HarshBrakeReported { VehicleName: null } e:
                return e with { VehicleName = _vehicleNames[e.TripId] };

            default:
                return @event;
        }
    }
}
