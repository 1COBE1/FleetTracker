namespace MAUI.Models;

/// <summary>Totals over all trips that started today.</summary>
public class FleetSummaryModel
{
    public int Trips { get; set; }
    public double DistanceKm { get; set; }
    public int StopsCompleted { get; set; }
    public int Alerts { get; set; }
}
