namespace FleetTracker.Simulator;

/// <summary>
/// One drive along a route. The vehicle speeds up and slows down like a real one: it brakes in
/// time for bends and stops, waits at every stop, and now and then brakes harshly.
/// </summary>
public class Drive
{
    private const double Acceleration = 1.5;        // m/s²
    private const double Braking = 2.0;
    private const double Cornering = 2.5;           // sideways, in bends
    private const double Gravity = 9.81;
    private const double CrawlSpeed = 0.75;         // m/s, for the last bit before a stop
    private const double StepSeconds = 0.5;
    private const double HarshBrakesPerKm = 0.1;    // more than a real driver, so a demo shows some

    private readonly Route _route;
    private readonly Random _random;
    private readonly double _pace;                  // some drivers are quicker than others
    private readonly double[] _maxSpeed;            // m/s at every point, low enough to brake for what follows

    private double _distance;                       // metres from the start
    private double _speed;                          // m/s
    private int _nextStop = 1;
    private double _waitSeconds;
    private double? _harshBraking;                  // m/s², while it lasts

    public Drive(Route route, Random random)
    {
        _route = route;
        _random = random;
        _pace = 0.95 + random.NextDouble() * 0.2;
        _maxSpeed = PlanSpeeds();
        _waitSeconds = LoadingTime();
    }

    public double Latitude => Between(0);
    public double Longitude => Between(1);
    public double SpeedKmh => _speed * 3.6;
    public double Heading => _route.HeadingAt(_route.PieceAt(_distance));
    public bool IsFinished => _nextStop == _route.Stops.Count;

    /// <returns>The deceleration in g if the driver braked harshly, otherwise null.</returns>
    public double? Advance(TimeSpan elapsed)
    {
        double? harshBrake = null;
        for (var seconds = elapsed.TotalSeconds; seconds > 0 && !IsFinished; seconds -= StepSeconds)
            harshBrake = Step(Math.Min(seconds, StepSeconds)) ?? harshBrake;
        return harshBrake;
    }

    private double? Step(double seconds)
    {
        if (_waitSeconds > 0)
        {
            _waitSeconds -= seconds;
            return null;
        }

        double? started = null;
        if (_harshBraking is null && SpeedKmh > 40
            && _random.NextDouble() < HarshBrakesPerKm * _speed * seconds / 1000)
        {
            started = 0.6 + _random.NextDouble() * 0.35;
            _harshBraking = started * Gravity;
        }

        _speed = _harshBraking is { } braking
            ? _speed - braking * seconds
            : Math.Min(_speed + Acceleration * seconds, AllowedSpeed());
        if (_harshBraking is not null && _speed < 4) _harshBraking = null;
        _speed = Math.Max(_speed, CrawlSpeed);

        _distance += _speed * seconds;

        var stop = _route.DistanceAt(_route.Stops[_nextStop].Point);
        if (_distance >= stop)
        {
            _distance = stop;
            _speed = 0;
            _nextStop++;
            _waitSeconds = LoadingTime();
        }
        return started;
    }

    private double AllowedSpeed()
    {
        var piece = _route.PieceAt(_distance);
        return Math.Min(
            Limit(piece),
            SpeedToBrakeFrom(_maxSpeed[piece + 1], _route.DistanceAt(piece + 1) - _distance));
    }

    // From the end to the start, so every point knows what comes after it
    private double[] PlanSpeeds()
    {
        var last = _route.Points.Length - 1;
        var speeds = new double[last + 1];
        for (var i = last - 1; i > 0; i--)
        {
            speeds[i] = new[]
            {
                Limit(i - 1), Limit(i), BendSpeed(i),
                SpeedToBrakeFrom(speeds[i + 1], _route.DistanceAt(i + 1) - _route.DistanceAt(i))
            }.Min();

            if (_route.Stops.Any(s => s.Point == i)) speeds[i] = 0;
        }
        return speeds;
    }

    private double Limit(int piece) => Math.Max(_route.Points[piece][2] / 3.6 * _pace, CrawlSpeed);

    private double BendSpeed(int point)
    {
        var turn = Math.Abs(_route.HeadingAt(point) - _route.HeadingAt(point - 1));
        if (turn > 180) turn = 360 - turn;
        if (turn < 1) return double.MaxValue;

        // The drawn road has corners where the real one has curves, so assume a curve this long
        var length = Math.Min(25, Math.Min(
            _route.DistanceAt(point) - _route.DistanceAt(point - 1),
            _route.DistanceAt(point + 1) - _route.DistanceAt(point)) + 10);
        var radius = length / (turn * Math.PI / 180);
        return Math.Sqrt(Cornering * radius);
    }

    private static double SpeedToBrakeFrom(double speed, double metres)
        => Math.Sqrt(speed * speed + 2 * Braking * metres);

    private double LoadingTime() => 20 + _random.NextDouble() * 40;

    private double Between(int coordinate)
    {
        var piece = _route.PieceAt(_distance);
        double from = _route.DistanceAt(piece), to = _route.DistanceAt(piece + 1);
        var part = to > from ? (_distance - from) / (to - from) : 0;
        return _route.Points[piece][coordinate]
            + part * (_route.Points[piece + 1][coordinate] - _route.Points[piece][coordinate]);
    }
}
