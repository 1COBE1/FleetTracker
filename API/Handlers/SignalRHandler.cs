using FleetTracker.API.Hubs;
using FleetTracker.Application.Abstractions;
using FleetTracker.Application.DTOs;
using FleetTracker.Application.Notifications;
using FleetTracker.Domain.Enums;
using FleetTracker.Domain.Events;
using MediatR;
using Microsoft.AspNetCore.SignalR;

namespace FleetTracker.API.Handlers;

/// <summary>Pushes saved events to every connected app.</summary>
public class SignalRHandler : INotificationHandler<EventPersisted>
{
    private readonly IHubContext<FleetHub> _hub;
    private readonly IFleetQueries _queries;

    public SignalRHandler(IHubContext<FleetHub> hub, IFleetQueries queries)
    {
        _hub = hub;
        _queries = queries;
    }

    public async Task Handle(EventPersisted notification, CancellationToken ct)
    {
        switch (notification.Event)
        {
            case LocationUpdated e:
                await SendAsync("FleetUpdate",
                    new FleetUpdateDto(e.VehicleId, e.Latitude, e.Longitude, e.Speed, e.Heading,
                        e.DistanceDelta, e.Timestamp, e.TripId), ct);
                break;

            case EtaChanged e:
                await SendAsync("EtaChanged", new EtaChangedDto(e.TripId, e.StopId, e.NewEta), ct);
                break;

            case StopApproached e:
                await SendAsync("StopApproaching", new StopApproachingDto(e.TripId, e.StopId, e.StopName), ct);
                break;

            case StopCompleted e:
                await SendAsync("StopCompleted",
                    new StopCompletedDto(e.TripId, e.StopId, e.StopName, e.ArrivedAt), ct);
                break;

            case HarshBrakeReported e:
                await SendAsync("SafetyAlert",
                    new SafetyAlertDto(e.TripId, e.VehicleId, e.VehicleName, nameof(AlertType.HarshBrake),
                        e.Latitude, e.Longitude, e.DecelerationG, e.Timestamp.UtcDateTime), ct);
                break;

            case TripStarted e:
                await SendTripAsync(e.TripId, ct);
                break;

            case TripEnded e:
                await SendTripAsync(e.TripId, ct);
                break;
        }
    }

    // The read model is already up to date: it is saved together with the event
    private async Task SendTripAsync(Guid tripId, CancellationToken ct)
    {
        if (await _queries.GetTimelineAsync(tripId) is { } trip)
            await SendAsync("TripStatusChanged", trip, ct);
    }

    private Task SendAsync(string method, object payload, CancellationToken ct)
        => _hub.Clients.All.SendAsync(method, payload, ct);
}
