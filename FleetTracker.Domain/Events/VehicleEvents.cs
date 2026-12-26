namespace FleetTracker.Domain.Events;

public record VehicleRegistered(
    Guid VehicleId,
    string LicensePlate,
    string Model
) : DomainEvent;

public record TripAssigned(
    Guid VehicleId,
    Guid TripId
) : DomainEvent;

public record TripReleased(
    Guid VehicleId,
    Guid TripId
) : DomainEvent;
