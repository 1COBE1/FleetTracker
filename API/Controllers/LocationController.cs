using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using FleetTracker.Application.Services;

namespace FleetTracker.API.Controllers;

[ApiController]
[Route("api/location")]
public class LocationController : ControllerBase
{
    private readonly LocationService _locationService;

    public LocationController(LocationService locationService)
    {
        _locationService = locationService;
    }

    [HttpPost("update")]
    public async Task<IActionResult> UpdateLocation([FromBody] UpdateLocationRequest request)
    {
        await _locationService.UpdateLocationAsync(
            request.TripId,
            request.VehicleId,
            request.Latitude,
            request.Longitude,
            request.Speed,
            request.Heading);

        return Ok();
    }

    /// <summary>For phones: they save locations while they are offline and send them later, together.</summary>
    [HttpPost("batch")]
    public async Task<IActionResult> RecordLocations([FromBody] RecordLocationsRequest request)
    {
        await _locationService.RecordLocationsAsync(request.TripId, request.VehicleId, request.Locations);
        return Ok();
    }

    [HttpPost("harsh-brake")]
    public async Task<IActionResult> ReportHarshBrake([FromBody] HarshBrakeRequest request)
    {
        await _locationService.ReportHarshBrakeAsync(
            request.TripId,
            request.VehicleId,
            request.Latitude,
            request.Longitude,
            request.DecelerationG);

        return Ok();
    }
}

public record UpdateLocationRequest(
    Guid TripId,
    Guid VehicleId,
    double Latitude,
    double Longitude,
    double Speed,
    double Heading
);

public record RecordLocationsRequest(
    Guid TripId,
    Guid VehicleId,
    [MinLength(1), MaxLength(500)] List<MeasuredLocation> Locations     // oldest first
);

public record HarshBrakeRequest(
    Guid TripId,
    Guid VehicleId,
    double Latitude,
    double Longitude,
    double DecelerationG
);
