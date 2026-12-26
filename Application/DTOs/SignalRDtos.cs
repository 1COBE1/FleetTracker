namespace FleetTracker.Application.DTOs;

public record FleetUpdateDto(
    Guid VehicleId,
    double Latitude,
    double Longitude,
    double Speed,
    Guid TripId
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
