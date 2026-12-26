using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;

namespace FleetTracker.Driving;

/// <summary>What the phone needs to know about a trip to go on without a connection.</summary>
public record DriveDetails(
    Guid TripId, Guid VehicleId, string VehicleName, string DriverName, DateTimeOffset StartedAt,
    List<PlannedStop> Stops,
    List<Guid> StopsDone,       // before this phone took over
    double DistanceKm);         // also before

/// <summary>
/// The trip this phone drives. It runs the same <see cref="Domain.Aggregates.Trip"/> as the server, so stops,
/// distance and arrival times keep working offline, and both come to the same result.
/// </summary>
public class Drive
{
    private readonly List<Position> _route = [];
    private readonly Trip _trip = new();

    public DriveDetails Details { get; }
    public bool IsPaused { get; internal set; }
    public Position? LastPosition => _route.LastOrDefault();
    public IReadOnlyList<TripStop> Stops => _trip.Stops;
    public TripStop? NextStop => _trip.NextStop;
    public double DistanceKm => Details.DistanceKm + _trip.DistanceKm;

    /// <summary>In a straight line. Null before the first position and after the last stop.</summary>
    public double? KmToNextStop => LastPosition is { } position && NextStop is { } stop
        ? position.Location.DistanceTo(stop.Location)
        : null;

    /// <summary>Everywhere this phone has been on the trip.</summary>
    public IReadOnlyList<Position> Route
    {
        get { lock (_route) return [.. _route]; }
    }

    internal Drive(DriveDetails details, IEnumerable<Position> positions, bool isPaused = false)
    {
        Details = details;
        IsPaused = isPaused;

        _trip.Replay(new TripStarted(details.TripId, details.VehicleId, details.VehicleName, details.DriverName,
            details.Stops, details.StartedAt), version: 1);
        foreach (var stop in details.Stops.Where(s => details.StopsDone.Contains(s.StopId)))
            _trip.Replay(new StopCompleted(details.TripId, stop.StopId, stop.SequenceNumber, stop.Name, details.StartedAt), version: 1);

        foreach (var position in positions) Add(position);
    }

    internal void Add(Position position)
    {
        lock (_route) _route.Add(position);
        _trip.RecordLocation(Details.VehicleId, position.Location, position.Speed, position.Heading, position.MeasuredAt);
        _trip.MarkSaved();
    }
}
