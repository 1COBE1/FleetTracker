namespace FleetTracker.Domain.ValueObjects;

public record Location(double Latitude, double Longitude)
{
    public double DistanceTo(Location other)
    {
        const double R = 6371;
        var dLat = ToRadians(other.Latitude - Latitude);
        var dLon = ToRadians(other.Longitude - Longitude);

        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(Latitude)) * Math.Cos(ToRadians(other.Latitude)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return R * c;
    }

    /// <summary>The direction to go, in degrees. 0 is north, 90 is east.</summary>
    public double HeadingTo(Location other)
    {
        var dLon = ToRadians(other.Longitude - Longitude);
        var (from, to) = (ToRadians(Latitude), ToRadians(other.Latitude));

        var east = Math.Sin(dLon) * Math.Cos(to);
        var north = Math.Cos(from) * Math.Sin(to) - Math.Sin(from) * Math.Cos(to) * Math.Cos(dLon);
        return (Math.Atan2(east, north) * 180 / Math.PI + 360) % 360;
    }

    private static double ToRadians(double degrees)
        => degrees * Math.PI / 180;
}
