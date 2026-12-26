using FleetTracker.Domain.Aggregates;
using FleetTracker.Domain.Events;
using FleetTracker.Infrastructure.EventStore;

namespace FleetTracker.UnitTests;

/// <summary>Events are kept forever, so what is already stored must stay readable.</summary>
public class StoredEventTests
{
    private const string TripId = "632c1a9d-cd97-4113-b8b3-1c2281858a53";
    private const string VehicleId = "4df690be-ba8d-4042-ab9b-99246390a10a";

    [Fact]
    public void Event_names_never_change()
    {
        var names = typeof(DomainEvent).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(DomainEvent)))
            .Select(t => t.Name)
            .Order();

        // Adding a name is fine. Renaming or removing one breaks existing databases.
        Assert.Equal(
            [
                "EtaChanged", "HarshBrakeReported", "LocationUpdated", "StopApproached", "StopCompleted",
                "TripAssigned", "TripEnded", "TripReleased", "TripStarted", "VehicleRegistered"
            ],
            names);
    }

    [Fact]
    public void Events_survive_being_stored()
    {
        var original = new LocationUpdated(
            Guid.NewGuid(), Guid.NewGuid(), 41.97974684146986, 21.47050053429438, 65.03, 270, 0.123456789,
            DateTimeOffset.UtcNow);

        var (eventType, eventData) = EventSerializer.Serialize(original);

        Assert.Equal(original, EventSerializer.Deserialize(eventType, eventData));
    }

    [Fact]
    public void Unknown_events_are_an_error()
        => Assert.Throws<InvalidOperationException>(() => EventSerializer.Deserialize("SomethingElse", "{}"));

    [Fact]
    public void First_version_location_updates_get_their_distance_from_the_positions()
    {
        var events = Read(
            ("LocationUpdated", $$"""{"TripId":"{{TripId}}","VehicleId":"{{VehicleId}}","Latitude":41.90,"Longitude":21.40,"Speed":65,"Heading":0,"Timestamp":"2026-02-26T01:04:36+00:00"}"""),
            ("LocationUpdated", $$"""{"TripId":"{{TripId}}","VehicleId":"{{VehicleId}}","Latitude":41.91,"Longitude":21.40,"Speed":65,"Heading":0,"Timestamp":"2026-02-26T01:04:37+00:00"}"""));

        Assert.Equal([0, 1.112], events.Cast<LocationUpdated>().Select(e => Math.Round(e.DistanceDelta, 3)));
    }

    [Fact]
    public void Second_version_first_updates_lose_the_distance_from_the_vehicles_old_position()
    {
        var events = Read(
            ("LocationUpdated", $$"""{"TripId":"{{TripId}}","VehicleId":"{{VehicleId}}","Latitude":41.90,"Longitude":21.40,"Speed":65,"Heading":0,"DistanceDelta":5146.29,"Timestamp":"2026-03-07T01:04:36+00:00"}"""));

        Assert.Equal(0, Assert.IsType<LocationUpdated>(Assert.Single(events)).DistanceDelta);
    }

    [Fact]
    public void First_version_harsh_brakes_get_the_vehicle_name_from_their_trip()
    {
        var events = Read(
            ("TripStarted", $$"""{"TripId":"{{TripId}}","VehicleId":"{{VehicleId}}","VehicleName":"Sk-123","DriverName":"Driver","PlannedStops":[],"StartedAt":"2026-02-26T01:04:00+00:00"}"""),
            ("HarshBrakeReported", $$"""{"TripId":"{{TripId}}","VehicleId":"{{VehicleId}}","Latitude":41.98,"Longitude":21.46,"DecelerationG":1.05,"Timestamp":"2026-02-26T01:05:08+00:00"}"""));

        Assert.Equal("Sk-123", Assert.IsType<HarshBrakeReported>(events[1]).VehicleName);
    }

    [Fact]
    public void Current_events_pass_through_unchanged()
    {
        var trip = Trip.Start(Guid.NewGuid(), Guid.NewGuid(), "SK-1", "Driver",
            [new PlannedStop(Guid.NewGuid(), 1, "Depot", "Skopje", 42.00, 21.40)], DateTimeOffset.UtcNow);
        foreach (var latitude in new[] { 41.9012345678, 41.9512345678, 41.9981234567, 42.0001234567 })
            trip.RecordLocation(trip.VehicleId, new(latitude, 21.4012345678), 50, 0, DateTimeOffset.UtcNow);
        trip.ReportHarshBrake(trip.VehicleId, new(42, 21.4), 0.8, DateTimeOffset.UtcNow);

        var stored = trip.NewEvents.Select(EventSerializer.Serialize).ToArray();

        Assert.Equal(trip.NewEvents.Skip(1), Read(stored).Skip(1));     // TripStarted holds a list, compared by reference
    }

    private static List<DomainEvent> Read(params (string EventType, string EventData)[] stored)
    {
        var upgrader = new EventUpgrader();
        return stored.Select(s => upgrader.Upgrade(EventSerializer.Deserialize(s.EventType, s.EventData))).ToList();
    }
}
