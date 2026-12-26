namespace FleetTracker.Application.ReadModels;

// One record per read model table. All dates are UTC.

public record VehicleView
{
    public Guid VehicleId { get; init; }
    public string VehicleName { get; init; } = string.Empty;
    public string LicensePlate { get; init; } = string.Empty;
    public double Latitude { get; init; }           // (0, 0) until the first location update
    public double Longitude { get; init; }
    public double? Speed { get; init; }             // km/h
    public double? Heading { get; init; }           // degrees, 0 is north
    public string Status { get; init; } = string.Empty;
    public Guid? ActiveTripId { get; init; }
    public DateTime LastUpdateUtc { get; init; }
}

public record TripView
{
    public Guid TripId { get; init; }
    public Guid VehicleId { get; init; }
    public string VehicleName { get; init; } = string.Empty;
    public string DriverName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public DateTime? EstimatedArrival { get; init; } // at the next stop
    public double DistanceTraveled { get; init; }    // km
    public double CurrentSpeed { get; init; }        // km/h
    public int StopsTotal { get; init; }
    public int StopsCompleted { get; init; }
    public int AlertsCount { get; init; }
}

public record TripStopView
{
    public Guid StopId { get; init; }
    public Guid TripId { get; init; }
    public int SequenceNumber { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string Status { get; init; } = string.Empty;
    public DateTime? EstimatedArrival { get; init; }
    public DateTime? ActualArrival { get; init; }
}

/// <summary>A trip with everything that happened on it so far.</summary>
public record TripTimeline : TripView
{
    public IReadOnlyList<TripStopView> Stops { get; init; } = [];
    public IReadOnlyList<SafetyAlertView> Alerts { get; init; } = [];
}

/// <summary>Totals over all trips started since a moment, such as midnight.</summary>
public record FleetSummary
{
    public int Trips { get; init; }
    public double DistanceKm { get; init; }
    public int StopsCompleted { get; init; }
    public int Alerts { get; init; }
}

public record SafetyAlertView
{
    public Guid AlertId { get; init; }
    public Guid TripId { get; init; }
    public Guid VehicleId { get; init; }
    public string VehicleName { get; init; } = string.Empty;
    public string AlertType { get; init; } = string.Empty;
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public double DecelerationG { get; init; }
    public DateTime OccurredAt { get; init; }
    public bool IsAcknowledged { get; init; }
}
