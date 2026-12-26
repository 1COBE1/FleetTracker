using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;

namespace FleetTracker.Domain.Aggregates;

/// <summary>Knows which trip a vehicle is on, so it can never be on two.</summary>
public class Vehicle : AggregateRoot
{
    public Guid Id { get; private set; }
    public string LicensePlate { get; private set; } = string.Empty;
    public Guid? ActiveTripId { get; private set; }

    public override string StreamId => StreamIdOf(Id);

    public static string StreamIdOf(Guid vehicleId) => $"vehicle-{vehicleId}";

    public static Vehicle Register(Guid vehicleId, string licensePlate, string model)
    {
        var vehicle = new Vehicle();
        vehicle.Raise(new VehicleRegistered(vehicleId, licensePlate, model));
        return vehicle;
    }

    public void AssignTrip(Guid tripId)
    {
        if (ActiveTripId is not null)
            throw new FleetRuleException($"{LicensePlate} already has an active trip. End it before starting a new one.");

        Raise(new TripAssigned(Id, tripId));
    }

    public void ReleaseTrip(Guid tripId)
    {
        // Trips from before vehicles tracked their trip were never assigned
        if (ActiveTripId == tripId)
            Raise(new TripReleased(Id, tripId));
    }

    protected override void Apply(DomainEvent @event)
    {
        switch (@event)
        {
            case VehicleRegistered e:
                Id = e.VehicleId;
                LicensePlate = e.LicensePlate;
                break;

            case TripAssigned e:
                ActiveTripId = e.TripId;
                break;

            case TripReleased:
                ActiveTripId = null;
                break;
        }
    }
}
