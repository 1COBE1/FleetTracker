using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;

namespace FleetTracker.UnitTests;

public class VehicleTests
{
    private readonly Vehicle _vehicle = Vehicle.Register(Guid.NewGuid(), "SK-1", "Van");

    [Fact]
    public void Cannot_be_on_two_trips()
    {
        _vehicle.AssignTrip(Guid.NewGuid());

        Assert.Throws<FleetRuleException>(() => _vehicle.AssignTrip(Guid.NewGuid()));
    }

    [Fact]
    public void Is_free_again_once_its_trip_is_released()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        _vehicle.AssignTrip(first);
        _vehicle.ReleaseTrip(first);
        _vehicle.AssignTrip(second);

        Assert.Equal(second, _vehicle.ActiveTripId);
    }

    [Fact]
    public void Releasing_a_trip_it_is_not_on_changes_nothing()
    {
        var current = Guid.NewGuid();
        _vehicle.AssignTrip(current);

        _vehicle.ReleaseTrip(Guid.NewGuid());

        Assert.Equal(current, _vehicle.ActiveTripId);
        Assert.Empty(_vehicle.NewEvents.OfType<TripReleased>());
    }
}
