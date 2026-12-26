using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.Services;
using FleetTracker.Domain.Events;

namespace FleetTracker.API.Controllers;

[ApiController]
[Route("api/trips")]
public class TripsController : ControllerBase
{
    private readonly TripService _tripService;
    private readonly IFleetQueries _queries;

    public TripsController(TripService tripService, IFleetQueries queries)
    {
        _tripService = tripService;
        _queries = queries;
    }

    [HttpGet("active")]
    public async Task<IActionResult> GetActiveTrips()
    {
        var trips = await _queries.GetActiveTripsAsync();
        return Ok(trips);
    }

    [HttpGet("completed")]
    public async Task<IActionResult> GetCompletedTrips()
    {
        var trips = await _queries.GetCompletedTripsAsync();
        return Ok(trips);
    }

    [HttpGet("{tripId}")]
    public async Task<IActionResult> GetTrip(Guid tripId)
    {
        var trip = await _queries.GetTripAsync(tripId);
        if (trip == null) return NotFound();
        return Ok(trip);
    }

    [HttpGet("{tripId}/stops")]
    public async Task<IActionResult> GetStops(Guid tripId)
    {
        var stops = await _queries.GetStopsAsync(tripId);
        return Ok(stops);
    }

    [HttpGet("{tripId}/alerts")]
    public async Task<IActionResult> GetAlerts(Guid tripId)
    {
        var alerts = await _queries.GetAlertsAsync(tripId);
        return Ok(alerts);
    }

    [HttpPost("start")]
    public async Task<IActionResult> StartTrip([FromBody] StartTripRequest request)
    {
        var stops = request.Stops.Select((s, index) => new PlannedStop(
            Guid.NewGuid(),
            index + 1,
            s.Name,
            s.Address,
            s.Latitude,
            s.Longitude
        )).ToList();

        var tripId = await _tripService.StartTripAsync(
            request.VehicleId,
            request.VehicleName,
            request.DriverName,
            stops);

        return Ok(new { tripId });
    }

    [HttpPost("{tripId}/end")]
    public async Task<IActionResult> EndTrip(
        Guid tripId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EndTripRequest? request)
    {
        await _tripService.EndTripAsync(tripId, request?.EndedAt);
        return Ok();
    }

    [HttpGet("{tripId}/replay")]
    public async Task<IActionResult> GetReplay(Guid tripId)
    {
        var replay = await _tripService.GetTripReplayAsync(tripId);
        if (replay == null) return NotFound();
        return Ok(replay);
    }
}

public record StartTripRequest(
    Guid VehicleId,
    string VehicleName,
    string DriverName,
    List<StopRequest> Stops
);

/// <summary>Without a time, the trip ends now.</summary>
public record EndTripRequest(DateTimeOffset? EndedAt);

public record StopRequest(
    string Name,
    string Address,
    double Latitude,
    double Longitude
);
