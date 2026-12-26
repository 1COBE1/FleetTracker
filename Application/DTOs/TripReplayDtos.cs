namespace FleetTracker.Application.DTOs;

public record TripStopDto(
    Guid StopId,
    int SequenceNumber,
    string Name,
    string Address,
    double Latitude,
    double Longitude
);

public record TripReplayEventDto(string EventType, DateTimeOffset Timestamp)
{
    public double? Latitude { get; init; }
    public double? Longitude { get; init; }
    public double? Speed { get; init; }
    public double? Heading { get; init; }
    public Guid? StopId { get; init; }
    public string? StopName { get; init; }
    public int? SequenceNumber { get; init; }
    public double? DecelerationG { get; init; }
}

public record TripReplayDto(
    Guid TripId,
    string VehicleName,
    string DriverName,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    List<TripStopDto> PlannedStops,
    List<TripReplayEventDto> Events
);
