using System.Text.Json;

namespace FleetTracker.Simulator;

/// <param name="Point">Index of the route point where the vehicle stops.</param>
public record RouteStop(string Name, string Address, int Point);

/// <summary>A delivery round along real streets. The first and last stop are the same depot.</summary>
public class Route
{
    private const double EarthRadius = 6_371_000;

    private readonly double[] _distance;    // metres from the start, for every point

    /// <param name="points">Latitude, longitude and usual speed in km/h, in driving order.</param>
    public Route(IReadOnlyList<RouteStop> stops, double[][] points)
    {
        Stops = stops;
        Points = points;

        _distance = new double[points.Length];
        for (var i = 1; i < points.Length; i++)
            _distance[i] = _distance[i - 1] + MetresBetween(points[i - 1], points[i]);
    }

    public IReadOnlyList<RouteStop> Stops { get; }
    public double[][] Points { get; }
    public double Length => _distance[^1];

    public double DistanceAt(int point) => _distance[point];

    /// <summary>The piece of road at a distance from the start: from this point to the next one.</summary>
    public int PieceAt(double distance)
    {
        var index = Array.BinarySearch(_distance, distance);
        if (index < 0) index = ~index - 1;
        return Math.Clamp(index, 0, Points.Length - 2);
    }

    /// <summary>Direction of travel in degrees, 0 is north.</summary>
    public double HeadingAt(int piece)
    {
        double[] from = Points[piece], to = Points[piece + 1];
        var north = to[0] - from[0];
        var east = (to[1] - from[1]) * Math.Cos(Radians(from[0]));
        return (Math.Atan2(east, north) * 180 / Math.PI + 360) % 360;
    }

    /// <summary>The rounds in Routes/skopje.json, which tools/FetchRoutes.cs creates.</summary>
    public static IReadOnlyList<Route> LoadAll()
    {
        using var stream = typeof(Route).Assembly.GetManifestResourceStream("skopje.json")!;
        return JsonSerializer.Deserialize<RouteFile>(stream, JsonSerializerOptions.Web)!.Routes;
    }

    // Close enough at the scale of a city
    private static double MetresBetween(double[] a, double[] b)
    {
        var north = Radians(b[0] - a[0]);
        var east = Radians(b[1] - a[1]) * Math.Cos(Radians(a[0]));
        return Math.Sqrt(north * north + east * east) * EarthRadius;
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    private record RouteFile(List<Route> Routes);
}
