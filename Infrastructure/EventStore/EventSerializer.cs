using System.Text.Json;
using FleetTracker.Domain.Events;

namespace FleetTracker.Infrastructure.EventStore;

/// <summary>
/// Events are stored under their class name, so renaming an event class makes the ones
/// already stored unreadable.
/// </summary>
public static class EventSerializer
{
    private static readonly Dictionary<string, Type> EventTypes = typeof(DomainEvent).Assembly
        .GetTypes()
        .Where(t => t.IsSubclassOf(typeof(DomainEvent)))
        .ToDictionary(t => t.Name);

    public static (string EventType, string EventData) Serialize(DomainEvent @event)
        => (@event.GetType().Name, JsonSerializer.Serialize(@event, @event.GetType()));

    public static DomainEvent Deserialize(string eventType, string eventData)
    {
        if (!EventTypes.TryGetValue(eventType, out var type))
            throw new InvalidOperationException($"Unknown event type '{eventType}' in the event store.");

        return (DomainEvent)JsonSerializer.Deserialize(eventData, type)!;
    }
}
