using FleetTracker.Domain.Enums;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;
using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.Domain.Aggregates;

/// <summary>
/// One trip along planned stops. Decides everything a location update means: distance,
/// approaching or completing a stop, and the ETA to the next one.
/// </summary>
public class Trip : AggregateRoot
{
    public const double ArrivalRadiusKm = 0.10;
    public const double ApproachRadiusKm = 0.50;

    // A vehicle crawling through a bend would otherwise seem hours away
    public const double MinEtaSpeed = 20;   // km/h

    private readonly List<TripStop> _stops = [];
    private Location? _lastLocation;
    private DateTimeOffset _lastEventAt;
    private DateTimeOffset? _lastMeasuredAt;

    public Guid Id { get; private set; }
    public Guid VehicleId { get; private set; }
    public string VehicleName { get; private set; } = string.Empty;
    public TripStatus Status { get; private set; }
    public double DistanceKm { get; private set; }
    public IReadOnlyList<TripStop> Stops => _stops;
    public int StopsCompleted => _stops.Count(s => s.Status == StopStatus.Completed);

    public override string StreamId => StreamIdOf(Id);

    public static string StreamIdOf(Guid tripId) => $"trip-{tripId}";

    public static Trip Start(
        Guid tripId, Guid vehicleId, string vehicleName, string driverName,
        List<PlannedStop> stops, DateTimeOffset now)
    {
        var trip = new Trip();
        trip.Raise(new TripStarted(tripId, vehicleId, vehicleName, driverName, stops, now));
        return trip;
    }

    /// <param name="measuredAt">
    /// For a phone that saved the location while it was offline. It also tells which locations are here
    /// already, because a phone sends them again when it never got an answer.
    /// </param>
    public void RecordLocation(
        Guid vehicleId, Location location, double speed, double heading, DateTimeOffset now, DateTimeOffset? measuredAt = null)
    {
        EnsureInProgress();
        EnsureOwnVehicle(vehicleId);

        if (measuredAt <= _lastMeasuredAt) return;
        now = PlaceInTrip(measuredAt, now);

        // The first update of a trip adds no distance, wherever the vehicle was before
        var distance = _lastLocation?.DistanceTo(location) ?? 0;

        Raise(new LocationUpdated(
            Id, VehicleId, location.Latitude, location.Longitude, speed, heading, distance, now, measuredAt));

        CheckNextStop(location, now);
        UpdateEta(location, speed, now);
    }

    public void ReportHarshBrake(Guid vehicleId, Location location, double decelerationG, DateTimeOffset now)
    {
        EnsureInProgress();
        EnsureOwnVehicle(vehicleId);

        Raise(new HarshBrakeReported(
            Id, VehicleId, VehicleName, location.Latitude, location.Longitude, decelerationG, now));
    }

    /// <param name="endedAt">For a driver who ended the trip while offline.</param>
    public void End(DateTimeOffset now, DateTimeOffset? endedAt = null)
    {
        EnsureInProgress();
        Raise(new TripEnded(Id, VehicleId, DistanceKm, StopsCompleted, PlaceInTrip(endedAt, now)));
    }

    // The clock of a phone can be wrong, but time in a trip never runs back or ahead of ours
    private DateTimeOffset PlaceInTrip(DateTimeOffset? time, DateTimeOffset now)
    {
        if (time is not { } at || at > now) return now;
        return at < _lastEventAt ? _lastEventAt : at;
    }

    /// <summary>Stops are visited in order, so only this one counts.</summary>
    public TripStop? NextStop => _stops.FirstOrDefault(s => s.Status != StopStatus.Completed);

    private void CheckNextStop(Location location, DateTimeOffset now)
    {
        if (NextStop is not { } stop) return;

        var distance = location.DistanceTo(stop.Location);

        if (distance <= ArrivalRadiusKm)
            Raise(new StopCompleted(Id, stop.StopId, stop.SequenceNumber, stop.Name, now));
        else if (distance <= ApproachRadiusKm && stop.Status == StopStatus.Pending)
            Raise(new StopApproached(Id, stop.StopId, stop.SequenceNumber, stop.Name, now));
    }

    private void UpdateEta(Location location, double speed, DateTimeOffset now)
    {
        if (NextStop is not { } stop || speed <= 0) return;

        var hours = location.DistanceTo(stop.Location) / Math.Max(speed, MinEtaSpeed);
        Raise(new EtaChanged(Id, stop.StopId, stop.EstimatedArrival ?? now, now.AddHours(hours)));
    }

    private void EnsureInProgress()
    {
        if (Status != TripStatus.InProgress)
            throw new FleetRuleException("This trip has already ended.");
    }

    private void EnsureOwnVehicle(Guid vehicleId)
    {
        if (vehicleId != VehicleId)
            throw new FleetRuleException("This trip belongs to another vehicle.");
    }

    protected override void Apply(DomainEvent @event)
    {
        switch (@event)
        {
            case TripStarted e:
                Id = e.TripId;
                VehicleId = e.VehicleId;
                VehicleName = e.VehicleName;
                Status = TripStatus.InProgress;
                _lastEventAt = e.StartedAt;
                _stops.AddRange(e.PlannedStops.OrderBy(s => s.SequenceNumber).Select(s => new TripStop(s)));
                break;

            case LocationUpdated e:
                _lastLocation = new Location(e.Latitude, e.Longitude);
                DistanceKm += e.DistanceDelta;
                _lastEventAt = e.Timestamp;
                _lastMeasuredAt = e.MeasuredAt ?? _lastMeasuredAt;
                break;

            case StopApproached e:
                Stop(e.StopId).Status = StopStatus.Active;
                break;

            case StopCompleted e:
                Stop(e.StopId).Status = StopStatus.Completed;
                break;

            case EtaChanged e:
                Stop(e.StopId).EstimatedArrival = e.NewEta;
                break;

            case TripEnded:
                Status = TripStatus.Completed;
                break;
        }
    }

    private TripStop Stop(Guid stopId) => _stops.Single(s => s.StopId == stopId);
}

public class TripStop(PlannedStop plan)
{
    public Guid StopId { get; } = plan.StopId;
    public int SequenceNumber { get; } = plan.SequenceNumber;
    public string Name { get; } = plan.Name;
    public Location Location { get; } = new(plan.Latitude, plan.Longitude);
    public StopStatus Status { get; internal set; } = StopStatus.Pending;
    public DateTimeOffset? EstimatedArrival { get; internal set; }
}
