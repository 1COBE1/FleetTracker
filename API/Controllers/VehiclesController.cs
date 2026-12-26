using Microsoft.AspNetCore.Mvc;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.Services;

namespace FleetTracker.API.Controllers;

[ApiController]
[Route("api/vehicles")]
public class VehiclesController : ControllerBase
{
    private readonly VehicleService _vehicleService;
    private readonly IFleetQueries _queries;

    public VehiclesController(VehicleService vehicleService, IFleetQueries queries)
    {
        _vehicleService = vehicleService;
        _queries = queries;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var vehicles = await _queries.GetVehiclesAsync();
        return Ok(vehicles);
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterVehicleRequest request)
    {
        var vehicleId = await _vehicleService.RegisterVehicleAsync(request.LicensePlate, request.Model);
        return Ok(new { vehicleId });
    }
}

public record RegisterVehicleRequest(string LicensePlate, string Model);
