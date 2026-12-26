using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Enums;
using FleetTracker.Domain.Events;
using FleetTracker.Domain.Exceptions;
using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.UnitTests;

public class TripTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid VehicleId = Guid.NewGuid();

    // Due north of each other, about 5.6 km apart
    private static readonly PlannedStop Depot = new(Guid.NewGuid(), 1, "Depot", "Skopje", 42.00, 21.40);
    private static readonly PlannedStop Customer = new(Guid.NewGuid(), 2, "Customer", "Skopje", 42.05, 21.40);

    [Fact]
    public void Starting_raises_one_event_and_puts_the_trip_in_progress()
    {
        var trip = NewTrip();

        var started = Assert.IsType<TripStarted>(Assert.Single(trip.NewEvents));
        Assert.Equal(VehicleId, started.VehicleId);
        Assert.Equal(Now, started.StartedAt);
        Assert.Equal(TripStatus.InProgress, trip.Status);
        Assert.All(trip.Stops, s => Assert.Equal(StopStatus.Pending, s.Status));
    }

    [Fact]
    public void First_update_adds_no_distance()
    {
        var trip = NewTrip();

        Drive(trip, 41.90);

        Assert.Equal(0, trip.DistanceKm);
    }

    [Fact]
    public void Later_updates_add_the_distance_from_the_previous_one()
    {
        var trip = NewTrip();

        Drive(trip, 41.90);
        Drive(trip, 41.91);
        Drive(trip, 41.93);

        Assert.Equal(3.336, trip.DistanceKm, precision: 3);     // 0.03 degrees of latitude
    }

    [Fact]
    public void Coming_within_500_m_of_the_next_stop_is_reported_once()
    {
        var trip = NewTrip();

        Drive(trip, 41.990);     // 1.1 km away
        Assert.Empty(trip.NewEvents.OfType<StopApproached>());

        Drive(trip, 41.996);     // 445 m
        Drive(trip, 41.997);     // 334 m

        Assert.Equal(Depot.StopId, Assert.Single(trip.NewEvents.OfType<StopApproached>()).StopId);
        Assert.Equal(StopStatus.Active, trip.Stops[0].Status);
    }

    [Fact]
    public void Coming_within_100_m_completes_the_stop()
    {
        var trip = NewTrip();

        Drive(trip, 41.9995);    // 56 m

        Assert.Equal(Depot.StopId, Assert.Single(trip.NewEvents.OfType<StopCompleted>()).StopId);
        Assert.Equal(StopStatus.Completed, trip.Stops[0].Status);
        Assert.Equal(1, trip.StopsCompleted);
    }

    [Fact]
    public void Stops_are_completed_in_order()
    {
        var trip = NewTrip();

        Drive(trip, Customer.Latitude);      // passes the second stop first
        Assert.Equal(0, trip.StopsCompleted);

        Drive(trip, Depot.Latitude);
        Drive(trip, Customer.Latitude);
        Assert.Equal(2, trip.StopsCompleted);
    }

    [Fact]
    public void Eta_is_the_distance_to_the_next_stop_at_the_current_speed()
    {
        var trip = NewTrip();

        Drive(trip, 41.91, speed: 50);       // 10.0 km away

        var eta = Assert.Single(trip.NewEvents.OfType<EtaChanged>());
        Assert.Equal(Depot.StopId, eta.StopId);
        Assert.Equal(12.0, (eta.NewEta - Now).TotalMinutes, precision: 1);
    }

    [Fact]
    public void Completing_a_stop_moves_the_eta_to_the_following_one()
    {
        var trip = NewTrip();

        Drive(trip, Depot.Latitude);

        Assert.Equal(Customer.StopId, Assert.Single(trip.NewEvents.OfType<EtaChanged>()).StopId);
    }

    [Fact]
    public void Each_eta_change_records_the_previous_eta()
    {
        var trip = NewTrip();

        Drive(trip, 41.90);
        Drive(trip, 41.92);

        var etas = trip.NewEvents.OfType<EtaChanged>().ToList();
        Assert.Equal(etas[0].NewEta, etas[1].PreviousEta);
    }

    [Fact]
    public void Crawling_does_not_push_the_eta_hours_away()
    {
        var trip = NewTrip();

        Drive(trip, 41.910, speed: 1);      // 10 km away

        var eta = Assert.Single(trip.NewEvents.OfType<EtaChanged>());
        Assert.Equal(30.0, (eta.NewEta - Now).TotalMinutes, precision: 1);     // at 20 km/h
    }

    [Fact]
    public void Standing_still_leaves_the_eta_alone()
    {
        var trip = NewTrip();

        Drive(trip, 41.90, speed: 0);

        Assert.Empty(trip.NewEvents.OfType<EtaChanged>());
    }

    [Fact]
    public void Ending_records_the_totals()
    {
        var trip = NewTrip();
        Drive(trip, 41.99);
        Drive(trip, Depot.Latitude);

        trip.End(Now);

        var ended = trip.NewEvents.OfType<TripEnded>().Single();
        Assert.Equal(trip.DistanceKm, ended.TotalDistance);
        Assert.Equal(1, ended.StopsCompleted);
        Assert.Equal(TripStatus.Completed, trip.Status);
    }

    [Fact]
    public void Nothing_can_happen_after_the_end()
    {
        var trip = NewTrip();
        trip.End(Now);
        var events = trip.NewEvents.Count;

        Assert.Throws<FleetRuleException>(() => trip.End(Now));
        Assert.Throws<FleetRuleException>(() => Drive(trip, 41.90));
        Assert.Throws<FleetRuleException>(() => trip.ReportHarshBrake(VehicleId, new Location(41.90, 21.40), 0.8, Now));
        Assert.Equal(events, trip.NewEvents.Count);
    }

    [Fact]
    public void Locations_a_phone_sends_again_are_skipped()
    {
        var trip = NewTrip();
        DriveAt(trip, 41.90, Now.AddMinutes(1));
        DriveAt(trip, 41.91, Now.AddMinutes(2));
        var events = trip.NewEvents.Count;

        DriveAt(trip, 41.90, Now.AddMinutes(1));
        DriveAt(trip, 41.91, Now.AddMinutes(2));

        Assert.Equal(events, trip.NewEvents.Count);
        Assert.Equal(1.112, trip.DistanceKm, precision: 3);
    }

    [Fact]
    public void Late_locations_get_the_time_they_were_measured()
    {
        var trip = NewTrip();
        DriveAt(trip, Depot.Latitude, Now.AddMinutes(10));

        Assert.Equal(Now.AddMinutes(10), trip.NewEvents.OfType<LocationUpdated>().Single().Timestamp);
        Assert.Equal(Now.AddMinutes(10), trip.NewEvents.OfType<StopCompleted>().Single().ArrivedAt);

        trip.End(Now.AddHours(1), endedAt: Now.AddMinutes(12));
        Assert.Equal(Now.AddMinutes(12), trip.NewEvents.OfType<TripEnded>().Single().EndedAt);
    }

    [Fact]
    public void A_wrong_clock_on_a_phone_cannot_put_locations_outside_the_trip()
    {
        var trip = NewTrip();
        DriveAt(trip, 41.90, Now.AddDays(-1));
        DriveAt(trip, 41.91, Now.AddDays(1));

        Assert.Equal([Now, Now.AddHours(1)], trip.NewEvents.OfType<LocationUpdated>().Select(e => e.Timestamp));
    }

    [Fact]
    public void Another_vehicle_cannot_report_on_the_trip()
    {
        var trip = NewTrip();
        var stranger = Guid.NewGuid();
        var location = new Location(41.90, 21.40);

        Assert.Throws<FleetRuleException>(() => trip.RecordLocation(stranger, location, 50, 0, Now));
        Assert.Throws<FleetRuleException>(() => trip.ReportHarshBrake(stranger, location, 0.8, Now));
    }

    [Fact]
    public void Replaying_the_events_gives_the_same_trip()
    {
        var original = NewTrip();
        Drive(original, 41.90);
        Drive(original, 41.996);
        Drive(original, Depot.Latitude);
        Drive(original, 42.047);

        var replayed = new Trip();
        var version = 0;
        foreach (var @event in original.NewEvents)
            replayed.Replay(@event, ++version);

        Assert.Equal(original.DistanceKm, replayed.DistanceKm);
        Assert.Equal(original.Status, replayed.Status);
        Assert.Equal(
            original.Stops.Select(s => (s.StopId, s.Status, s.EstimatedArrival)),
            replayed.Stops.Select(s => (s.StopId, s.Status, s.EstimatedArrival)));
        Assert.Equal(original.NewEvents.Count, replayed.StoredVersion);
        Assert.Empty(replayed.NewEvents);
    }

    private static Trip NewTrip()
        => Trip.Start(Guid.NewGuid(), VehicleId, "SK-1", "Driver", [Depot, Customer], Now);

    private static void Drive(Trip trip, double latitude, double speed = 50)
        => trip.RecordLocation(VehicleId, new Location(latitude, 21.40), speed, 0, Now);

    // It arrives an hour after the start
    private static void DriveAt(Trip trip, double latitude, DateTimeOffset measuredAt)
        => trip.RecordLocation(VehicleId, new Location(latitude, 21.40), 50, 0, Now.AddHours(1), measuredAt);
}
