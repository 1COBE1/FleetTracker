using System.Text.Json;
using MAUI.Models;

namespace MAUI.Controls;

/// <summary>
/// The map of the web dashboard, in the app. Both use API/wwwroot/map.js, so they can't differ.
/// Messages go to and come from Resources/Raw/map/app-map.js.
/// </summary>
public class MapView : HybridWebView
{
    private bool _isReady;

    /// <summary>The map can draw now. What was sent before this is lost, so draw everything here.</summary>
    public event Action? Ready;

    /// <summary>A vehicle was tapped, or with null, the map beside them.</summary>
    public event Action<Guid?>? VehicleSelected;

    /// <summary>Only after <see cref="PickPlace"/>. It comes twice: the address takes a moment longer.</summary>
    public event Action<PickedPlace>? PlacePicked;

    public MapView()
    {
        HybridRoot = "map";
        RawMessageReceived += (_, e) => OnMessage(JsonSerializer.Deserialize<Message>(e.Message!, JsonSerializerOptions.Web)!);
        Application.Current!.RequestedThemeChanged += OnThemeChanged;       // a weak event: it doesn't keep the map alive
    }

    /// <summary>All vehicles at once. The view moves to them the first time.</summary>
    public void ShowVehicles(IEnumerable<VehicleModel> vehicles) => Send("showVehicles", vehicles);

    /// <summary>A vehicle left, arrived at a stop or finished.</summary>
    public void UpdateVehicle(VehicleModel vehicle) => Send("updateVehicle", vehicle);

    public void Move(Guid vehicleId, MapPosition position) => Send("move", vehicleId, position);

    /// <summary>Where the selected vehicle has been on its trip. It grows with every <see cref="Move"/>.</summary>
    public void ShowRoute(Guid vehicleId, IEnumerable<MapPosition> route) => Send("showRoute", vehicleId, route);

    /// <summary>Keeps this vehicle in view, until someone drags the map away.</summary>
    public void Follow(Guid vehicleId) => Send("follow", vehicleId);

    public void ShowAlert(Guid vehicleId) => Send("showAlert", vehicleId);

    public void ClearSelection() => Send("clearSelection");

    /// <summary>One trip: its stops, its alerts, the route so far and the vehicle at the end of it.</summary>
    public void ShowTrip(MapTrip trip, IEnumerable<MapPosition> route, bool fit) => Send("showTrip", trip, route, fit);

    /// <summary>The stops or alerts of the trip changed.</summary>
    public void UpdateTrip(MapTrip trip) => Send("updateTrip", trip);

    /// <summary>From now on a tap chooses the place of a stop with this number.</summary>
    public void PickPlace(int stopNumber) => Send("pickPlace", stopNumber);

    private void Send(string action, params object[] arguments)
    {
        if (_isReady) Post(action, arguments);
    }

    private void Post(string action, params object[] arguments)
    {
        var message = JsonSerializer.Serialize(new { action, arguments }, JsonSerializerOptions.Web);
        Dispatcher.Dispatch(() =>
        {
            if (Handler is not null) SendRawMessage(message);       // it is null once the page is closed
        });
    }

    private static bool IsNight => Application.Current!.RequestedTheme == AppTheme.Dark;

    private void OnThemeChanged(object? sender, AppThemeChangedEventArgs e) => Send("setNight", IsNight);

    private void OnMessage(Message message)
    {
        switch (message.Type)
        {
            case "loaded":      // the page is there, the map isn't yet
                _isReady = false;
                Post("start", IsNight);
                break;
            case "ready":
                _isReady = true;
                Dispatcher.Dispatch(() => Ready?.Invoke());
                break;
            case "selected":
                Dispatcher.Dispatch(() => VehicleSelected?.Invoke(message.VehicleId));
                break;
            case "picked":
                Dispatcher.Dispatch(() => PlacePicked?.Invoke(new PickedPlace(message.Latitude, message.Longitude, message.Address)));
                break;
        }
    }

    private record Message(string Type, Guid? VehicleId, double Latitude, double Longitude, string? Address);
}
