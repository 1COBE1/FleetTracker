namespace FleetTracker.Driving;

/// <summary>The GPS of this device.</summary>
public interface IGps
{
    event Action<GpsFix>? FixReceived;

    /// <summary>Asks for permission if needed. False when the driver says no.</summary>
    Task<bool> StartAsync(string vehicleName);

    void Stop();
}

/// <summary>One measurement. Speed and heading are null when the device can't tell, for example while standing still.</summary>
public record GpsFix(
    DateTimeOffset MeasuredAt, double Latitude, double Longitude, double AccuracyMeters, double? SpeedKmh, double? Heading);
