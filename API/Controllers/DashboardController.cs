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

    /// <summary>Totals since a moment the caller picks, such as its own midnight.</summary>
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary([FromQuery] DateTimeOffset since)
    {
        var summary = await _queries.GetSummaryAsync(since.UtcDateTime);
        return Ok(summary);
    }

    /// <summary>Every trip that was under way at or after a moment, with its stops and alerts.</summary>
    [HttpGet("timeline")]
    public async Task<IActionResult> GetTimeline([FromQuery] DateTimeOffset since)
    {
        var trips = await _queries.GetTimelineAsync(since.UtcDateTime);
        return Ok(trips);
    }

    [HttpGet("alerts")]
    public async Task<IActionResult> GetAlerts([FromQuery] int limit = 100)
    {
        var alerts = await _queries.GetAlertsAsync(limit);
        return Ok(alerts);
    }
}
