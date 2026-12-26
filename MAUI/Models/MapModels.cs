namespace MAUI.Models;

/// <summary>Where a vehicle was. The map takes GlideSeconds to move its pin there.</summary>
public record MapPosition(double Latitude, double Longitude, double Speed, double Heading = 0, double GlideSeconds = 0);

/// <summary>A trip as the map draws it.</summary>
public record MapTrip(Guid VehicleId, string VehicleName, bool IsOver, IEnumerable<TripStopModel> Stops, IEnumerable<SafetyAlertModel> Alerts);

/// <summary>A place someone tapped. The address is null while it is being looked up.</summary>
public record PickedPlace(double Latitude, double Longitude, string? Address);

public enum StopState { Pending, Next, Done }
