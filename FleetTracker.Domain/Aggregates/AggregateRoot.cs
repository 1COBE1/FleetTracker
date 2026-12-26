using FleetTracker.Domain.Events;

namespace FleetTracker.Domain.Aggregates;

/// <summary>
/// An object whose state comes only from its events. Public methods check the rules and raise
/// events; <see cref="Apply"/> is the only place state changes, so replaying history and
/// handling a new request always end in the same state.
/// </summary>
public abstract class AggregateRoot
{
    private readonly List<DomainEvent> _newEvents = [];

    public abstract string StreamId { get; }

    /// <summary>Version of the last event in the store when this was loaded; 0 for a new stream.</summary>
    public int StoredVersion { get; private set; }

    /// <summary>Events raised since loading, not saved yet.</summary>
    public IReadOnlyList<DomainEvent> NewEvents => _newEvents;

    public void Replay(DomainEvent @event, int version)
    {
        Apply(@event);
        StoredVersion = version;
    }

    public void MarkSaved()
    {
        StoredVersion += _newEvents.Count;
        _newEvents.Clear();
    }

    protected void Raise(DomainEvent @event)
    {
        Apply(@event);
        _newEvents.Add(@event);
    }

    protected abstract void Apply(DomainEvent @event);
}
