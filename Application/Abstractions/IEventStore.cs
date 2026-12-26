using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;

namespace FleetTracker.Application.Abstractions;

public interface IEventStore
{
    /// <summary>Rebuilds an aggregate from its stream, or returns null if the stream is empty.</summary>
    Task<T?> LoadAsync<T>(string streamId) where T : AggregateRoot, new();

    /// <summary>
    /// Saves the new events of every given aggregate, or none of them. Throws
    /// <see cref="ConcurrencyException"/> if any stream has grown since it was loaded.
    /// </summary>
    Task SaveAsync(params AggregateRoot[] aggregates);

    Task<IReadOnlyList<DomainEvent>> ReadStreamAsync(string streamId);
}
