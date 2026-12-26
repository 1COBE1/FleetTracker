using CommunityToolkit.Mvvm.ComponentModel;

namespace MAUI.Models;

public partial class TripStopModel : ObservableObject
{
    public Guid StopId { get; set; }
    public Guid TripId { get; set; }
    public int SequenceNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(State), nameof(TimeText))]
    public partial string Status { get; set; } = string.Empty;

    /// <summary>The first stop that isn't done. See <see cref="MarkNext"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(State))]
    public partial bool IsNext { get; set; }

    // The API sends UTC; the app shows local time
    public DateTime? EstimatedArrival
    {
        get;
        set { field = value?.ToLocalTime(); OnPropertyChanged(nameof(TimeText)); }
    }

    public DateTime? ActualArrival
    {
        get;
        set { field = value?.ToLocalTime(); OnPropertyChanged(nameof(TimeText)); }
    }

    public bool IsCompleted => Status == "Completed";

    public StopState State => IsCompleted ? StopState.Done : IsNext ? StopState.Next : StopState.Pending;

    public string TimeText => Status switch
    {
        "Completed" => $"Arrived {ActualArrival:HH:mm}",
        "Active" => "Arriving now",
        _ => EstimatedArrival is { } time ? $"About {time:HH:mm}" : string.Empty
    };

    public static void MarkNext(IEnumerable<TripStopModel> stops)
    {
        var isBehind = true;
        foreach (var stop in stops)
        {
            stop.IsNext = isBehind && !stop.IsCompleted;
            isBehind = isBehind && stop.IsCompleted;
        }
    }
}
