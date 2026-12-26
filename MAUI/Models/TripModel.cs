namespace MAUI.Models;

public class TripModel
{
    public Guid TripId { get; set; }
    public Guid VehicleId { get; set; }
    public string VehicleName { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    // The API sends UTC; the app shows local time
    public DateTime StartedAt { get; set => field = value.ToLocalTime(); }
    public DateTime? EndedAt { get; set => field = value?.ToLocalTime(); }
    public DateTime? EstimatedArrival { get; set => field = value?.ToLocalTime(); }

    public double DistanceTraveled { get; set; }
    public double CurrentSpeed { get; set; }
    public int StopsTotal { get; set; }
    public int StopsCompleted { get; set; }
    public int AlertsCount { get; set; }

    // Only in live updates and in the timeline of the dashboard
    public List<TripStopModel> Stops { get; set; } = [];
    public List<SafetyAlertModel> Alerts { get; set; } = [];

    public bool IsOver => EndedAt is not null;

    public string StatusText => Status switch
    {
        "InProgress" => "On the road",
        "Completed" => "Finished",
        _ => Status
    };

    public string StopsText => $"{StopsCompleted} of {StopsTotal}";

    /// <summary>"Stop 3 of 5, about 14:50"</summary>
    public string NextStopText => IsOver ? $"{StopsText} stops done"
        : StopsCompleted >= StopsTotal ? "All stops done"
        : $"Stop {StopsCompleted + 1} of {StopsTotal}" + (EstimatedArrival is { } time ? $", about {time:HH:mm}" : string.Empty);

    /// <summary>"Sat 26 Dec, 14:05 to 14:47"</summary>
    public string PeriodText => $"{StartedAt:ddd d MMM, HH:mm}" + (EndedAt is { } end ? $" to {end:HH:mm}" : string.Empty);

    public string ArrivalText => EstimatedArrival is { } time && !IsOver ? $"{time:HH:mm}" : "–";
}
