namespace MAUI.Models;

public class VehicleModel
{
    public Guid VehicleId { get; set; }
    public string VehicleName { get; set; } = string.Empty;
    public string LicensePlate { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? Speed { get; set; }
    public double? Heading { get; set; }
    public string Status { get; set; } = string.Empty;
    public Guid? ActiveTripId { get; set; }
    public DateTime LastUpdateUtc { get; set; }

    /// <summary>The trip it is on, with its stops. Null when it is parked.</summary>
    public TripModel? Trip { get; set; }

    // The API stores a new vehicle at (0, 0) until its first location update
    public bool HasPosition => Latitude is not (null or 0) || Longitude is not (null or 0);

    public string DriverText => Trip?.DriverName ?? "Between trips";
    public string SpeedText => Trip is null ? "Parked" : Speed > 0 ? $"{Speed:F0} km/h" : "At a stop";
}
