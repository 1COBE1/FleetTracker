using System.Net;
using System.Net.Http.Json;

namespace FleetTracker.Simulator;

/// <summary>What a vehicle tells the fleet system.</summary>
public interface IFleetClient
{
    Task<Guid> RegisterVehicleAsync(string licensePlate, string model);
    Task<Guid> StartTripAsync(Guid vehicleId, string vehicleName, string driverName, Route route);
    Task SendLocationAsync(Guid tripId, Guid vehicleId, double latitude, double longitude, double speed, double heading);
    Task ReportHarshBrakeAsync(Guid tripId, Guid vehicleId, double latitude, double longitude, double decelerationG);
    Task EndTripAsync(Guid tripId);
}

/// <summary>The fleet system said no, for example because someone else ended the trip.</summary>
public class RequestRejectedException(string message) : Exception(message);

/// <summary>Talks to the API over HTTP, the way a real vehicle would.</summary>
public class HttpFleetClient(HttpClient http) : IFleetClient
{
    public async Task<Guid> RegisterVehicleAsync(string licensePlate, string model)
        => (await PostAsync<VehicleCreated>("api/vehicles/register", new { licensePlate, model })).VehicleId;

    public async Task<Guid> StartTripAsync(Guid vehicleId, string vehicleName, string driverName, Route route)
    {
        var stops = route.Stops.Select(s => new
        {
            s.Name, s.Address, Latitude = route.Points[s.Point][0], Longitude = route.Points[s.Point][1]
        });
        return (await PostAsync<TripCreated>("api/trips/start", new { vehicleId, vehicleName, driverName, stops })).TripId;
    }

    public Task SendLocationAsync(
        Guid tripId, Guid vehicleId, double latitude, double longitude, double speed, double heading)
        => PostAsync("api/location/update", new { tripId, vehicleId, latitude, longitude, speed, heading });

    public Task ReportHarshBrakeAsync(
        Guid tripId, Guid vehicleId, double latitude, double longitude, double decelerationG)
        => PostAsync("api/location/harsh-brake", new { tripId, vehicleId, latitude, longitude, decelerationG });

    public Task EndTripAsync(Guid tripId) => PostAsync($"api/trips/{tripId}/end", new { });

    private async Task<T> PostAsync<T>(string path, object body)
    {
        using var response = await SendAsync(path, body);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task PostAsync(string path, object body) => (await SendAsync(path, body)).Dispose();

    private async Task<HttpResponseMessage> SendAsync(string path, object body)
    {
        var response = await http.PostAsJsonAsync(path, body);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            throw new RequestRejectedException(await response.Content.ReadAsStringAsync());

        return response.EnsureSuccessStatusCode();
    }

    private record VehicleCreated(Guid VehicleId);
    private record TripCreated(Guid TripId);
}
