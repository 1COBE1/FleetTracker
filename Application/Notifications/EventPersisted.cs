using FleetTracker.Domain.Events;
using MediatR;

namespace FleetTracker.Application.Notifications;

/// <summary>Published once an event and its read models are committed.</summary>
public record EventPersisted(DomainEvent Event) : INotification;
