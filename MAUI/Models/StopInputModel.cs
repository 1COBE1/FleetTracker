using CommunityToolkit.Mvvm.ComponentModel;

namespace MAUI.Models;

public partial class StopInputModel : ObservableObject
{
    /// <summary>Its place in the trip. Changes when a stop before it is removed.</summary>
    [ObservableProperty]
    public partial int Number { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}
