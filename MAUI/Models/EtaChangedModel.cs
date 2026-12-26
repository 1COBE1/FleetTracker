namespace MAUI.Models;

public class EtaChangedModel
{
    public Guid TripId { get; set; }
    public Guid StopId { get; set; }
    public DateTimeOffset EstimatedArrival { get; set; }
}
