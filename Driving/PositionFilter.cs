using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.Driving;

/// <summary>A place worth keeping and sending.</summary>
public record Position(DateTimeOffset MeasuredAt, double Latitude, double Longitude, double Speed, double Heading)
{
    public Location Location => new(Latitude, Longitude);
}

/// <summary>
/// Decides which GPS fixes count. A GPS never stands still: on a parked vehicle it wanders around, which would
/// add kilometers to a trip.
/// </summary>
public class PositionFilter(Position? last = null)
{
    public const double MaxInaccuracyMeters = 50;
    public const double MinDistanceMeters = 10;
    public const double MaxSpeedKmh = 250;
    private const double StandingKmh = 3;
    public static readonly TimeSpan StandingInterval = TimeSpan.FromSeconds(30);     // still there

    private const int FixesToBelieveJump = 5;

    private Position? _last = last;
    private GpsFix? _jump;          // the newest fix of a place that seemed impossible
    private int _jumpFixes;

    /// <summary>The position to keep, or null when this fix adds nothing.</summary>
    public Position? Take(GpsFix fix)
    {
        if (fix.AccuracyMeters > MaxInaccuracyMeters) return null;

        // The store keeps milliseconds
        var at = DateTimeOffset.FromUnixTimeMilliseconds(fix.MeasuredAt.ToUnixTimeMilliseconds());
        if (_last is null)
            return _last = new Position(at, fix.Latitude, fix.Longitude, fix.SpeedKmh ?? 0, fix.Heading ?? 0);

        var elapsed = at - _last.MeasuredAt;
        if (elapsed <= TimeSpan.Zero) return null;

        var location = new Location(fix.Latitude, fix.Longitude);
        var km = _last.Location.DistanceTo(location);
        var averageKmh = km / elapsed.TotalHours;
        if (averageKmh > MaxSpeedKmh && !BelieveJump(fix, location)) return null;
        _jump = null;

        // The worse the fix, the further away it has to be to mean anything
        if (km * 1000 >= Math.Max(MinDistanceMeters, fix.AccuracyMeters))
            return _last = new Position(at, fix.Latitude, fix.Longitude, fix.SpeedKmh ?? averageKmh,
                fix.Heading ?? _last.Location.HeadingTo(location));

        // Standing still: the same place again, once when it stops and then now and then
        var hasStopped = _last.Speed > StandingKmh && fix.SpeedKmh < StandingKmh;
        return hasStopped || elapsed >= StandingInterval
            ? _last = _last with { MeasuredAt = at, Speed = 0 }
            : null;
    }

    /// <summary>
    /// A reflection off a building can put a vehicle a few streets away for a moment. When the fixes keep coming
    /// from there, it was the last position that was wrong.
    /// </summary>
    private bool BelieveJump(GpsFix fix, Location location)
    {
        var isSamePlace = _jump is not null && fix.MeasuredAt > _jump.MeasuredAt
            && location.DistanceTo(new Location(_jump.Latitude, _jump.Longitude))
                / (fix.MeasuredAt - _jump.MeasuredAt).TotalHours <= MaxSpeedKmh;

        _jump = fix;
        _jumpFixes = isSamePlace ? _jumpFixes + 1 : 1;
        return _jumpFixes >= FixesToBelieveJump;
    }
}
