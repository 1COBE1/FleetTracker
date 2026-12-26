namespace FleetTracker.Domain.Events;

public record TripStarted(
    Guid TripId,
    Guid VehicleId,
    string VehicleName,
    string DriverName,
    List<PlannedStop> PlannedStops,
    DateTimeOffset StartedAt
) : DomainEvent;

public record LocationUpdated(
    Guid TripId,
    Guid VehicleId,
    double Latitude,
    double Longitude,
    double Speed,
    double Heading,
    double DistanceDelta,       // km since the trip's previous ping
    DateTimeOffset Timestamp,
    DateTimeOffset? MeasuredAt = null   // by the phone's own clock; null for vehicles that report live
) : DomainEvent;

public record EtaChanged(
    Guid TripId,
    Guid StopId,
    DateTimeOffset PreviousEta,
    DateTimeOffset NewEta
) : DomainEvent;

public record HarshBrakeReported(
    Guid TripId,
    Guid VehicleId,
    string VehicleName,         // stored so replay doesn't need a vehicle lookup
    double Latitude,
    double Longitude,
    double DecelerationG,
    DateTimeOffset Timestamp
) : DomainEvent;

public record TripEnded(
    Guid TripId,
    Guid VehicleId,
    double TotalDistance,
    int StopsCompleted,
    DateTimeOffset EndedAt
) : DomainEvent;

public record PlannedStop(
    Guid StopId,
    int SequenceNumber,
    string Name,
    string Address,
    double Latitude,
    double Longitude
);

public record StopApproached(
    Guid TripId,
    Guid StopId,
    int SequenceNumber,
    string StopName,
    DateTimeOffset ApproachedAt
) : DomainEvent;

public record StopCompleted(
    Guid TripId,
    Guid StopId,
    int SequenceNumber,
    string StopName,
    DateTimeOffset ArrivedAt
) : DomainEvent;
