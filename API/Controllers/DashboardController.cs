using Microsoft.AspNetCore.Mvc;
using FleetTracker.Application.Abstractions;

namespace FleetTracker.API.Controllers;

[ApiController]
[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly IFleetQueries _queries;

    public DashboardController(IFleetQueries queries)
    {
        _queries = queries;
    }

    [HttpGet("live-map")]
    public async Task<IActionResult> GetLiveMap()
    {
        var positions = await _queries.GetVehiclesAsync();
        return Ok(positions);
    }

    [HttpGet("alerts")]
    public async Task<IActionResult> GetAlerts()
    {
        var alerts = await _queries.GetAlertsAsync();
        return Ok(alerts);
    }
}
