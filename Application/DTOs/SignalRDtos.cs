namespace FleetTracker.Application.DTOs;

public record FleetUpdateDto(
    Guid VehicleId,
    double Latitude,
    double Longitude,
    double Speed,
    double Heading,             // degrees, 0 is north
    double DistanceDelta,       // km since the previous update
    DateTimeOffset Timestamp,
    Guid TripId
);

public record EtaChangedDto(
    Guid TripId,
    Guid StopId,
    DateTimeOffset EstimatedArrival
);

public record StopApproachingDto(
    Guid TripId,
    Guid StopId,
    string StopName
);

public record StopCompletedDto(
    Guid TripId,
    Guid StopId,
    string StopName,
    DateTimeOffset ArrivedAt
);

public record SafetyAlertDto(
    Guid TripId,
    Guid VehicleId,
    string VehicleName,
    string AlertType,
    double Latitude,
    double Longitude,
    double DecelerationG,
    DateTime OccurredAt         // UTC, same shape as GET /api/trips/{tripId}/alerts
);
