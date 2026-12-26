using FleetTracker.Domain.Events;

namespace FleetTracker.Infrastructure.EventStore;

/// <summary>An event plus what the store knows about it.</summary>
public record StoredEvent(string StreamId, int Version, DateTime RecordedAtUtc, DomainEvent Event);
