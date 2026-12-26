using CommunityToolkit.Mvvm.ComponentModel;

namespace MAUI.Models;

public class TripReplayModel
{
    public Guid TripId { get; set; }
    public string VehicleName { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public List<TripStopModel> PlannedStops { get; set; } = new();
    public List<TripReplayEventModel> Events { get; set; } = new();

    /// <summary>Everywhere the vehicle has been on this trip.</summary>
    public List<MapPosition> GetRoute() => Events.Select(e => e.ToPosition()).OfType<MapPosition>().ToList();
}

public class TripReplayEventModel
{
    public string EventType { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? Speed { get; set; }
    public double? Heading { get; set; }
    public Guid? StopId { get; set; }
    public string? StopName { get; set; }
    public int? SequenceNumber { get; set; }
    public double? DecelerationG { get; set; }

    /// <summary>Null when this event isn't about driving.</summary>
    public MapPosition? ToPosition(double glideSeconds = 0)
        => EventType == "LocationUpdated" && Latitude is { } latitude && Longitude is { } longitude
            ? new MapPosition(latitude, longitude, Speed ?? 0, Heading ?? 0, glideSeconds)
            : null;
}

// Represents one row in the event log panel
public partial class ReplayEventLogItem : ObservableObject
{
    // Highlights when this event is the one currently active during playback
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    public string Time { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;

    // Index into the full _events list so the VM can look it up during seek
    public int EventIndex { get; init; }
}
