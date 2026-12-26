using FleetTracker.Driving;

namespace FleetTracker.UnitTests;

public class PositionFilterTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 15, 8, 0, 0, TimeSpan.Zero);
    private const double Meter = 1 / 111_195.0;     // in degrees of latitude

    private readonly PositionFilter _filter = new();

    [Fact]
    public void A_moving_vehicle_is_kept_with_every_fix()
    {
        for (var i = 0; i < 5; i++)
            Assert.NotNull(_filter.Take(Fix(i * 3, i * 40)));
    }

    [Fact]
    public void A_parked_vehicle_does_not_drive_kilometers()
    {
        var wander = new Random(1);
        var kept = Enumerable.Range(0, 600)      // half an hour
            .Select(i => _filter.Take(Fix(i * 3, wander.NextDouble() * 9, speed: 0.5)))
            .OfType<Position>().ToList();

        Assert.Single(kept.Select(p => p.Latitude).Distinct());
        Assert.InRange(kept.Count, 55, 61);     // twice a minute, to show that it is still there
    }

    [Fact]
    public void Stopping_is_noticed_straight_away()
    {
        _filter.Take(Fix(0, 0));

        var stopped = _filter.Take(Fix(3, 4, speed: 0));

        Assert.Equal(0, stopped!.Speed);
        Assert.Null(_filter.Take(Fix(6, 4, speed: 0)));
    }

    [Fact]
    public void Inaccurate_fixes_are_ignored()
        => Assert.Null(_filter.Take(Fix(0, 0, accuracy: 80)));

    [Fact]
    public void A_poor_fix_has_to_be_further_away()
    {
        _filter.Take(Fix(0, 0));

        Assert.Null(_filter.Take(Fix(3, 25, accuracy: 40)));
        Assert.NotNull(_filter.Take(Fix(6, 60, accuracy: 40)));
    }

    [Fact]
    public void A_jump_that_no_vehicle_can_make_is_ignored()
    {
        _filter.Take(Fix(0, 0));

        Assert.Null(_filter.Take(Fix(3, 2000)));
        Assert.NotNull(_filter.Take(Fix(6, 80)));
        Assert.NotNull(_filter.Take(Fix(126, 2000)));       // but after a tunnel it is fine
    }

    [Fact]
    public void A_wrong_first_fix_does_not_block_the_rest()
    {
        _filter.Take(Fix(0, -5_000_000));

        var kept = Enumerable.Range(1, 10).Select(i => _filter.Take(Fix(i * 3, i * 40))).ToList();

        Assert.Equal(6, kept.OfType<Position>().Count());       // from the fifth on
    }

    [Fact]
    public void Jumps_to_all_sides_are_never_believed()
    {
        _filter.Take(Fix(0, 0));

        for (var i = 1; i <= 20; i++)
            Assert.Null(_filter.Take(Fix(i * 3, i % 2 == 0 ? 20_000 : -20_000)));
    }

    [Fact]
    public void Old_fixes_are_ignored()
    {
        _filter.Take(Fix(10, 0));

        Assert.Null(_filter.Take(Fix(10, 100)));
        Assert.Null(_filter.Take(Fix(5, 100)));
    }

    [Fact]
    public void Speed_and_heading_are_worked_out_when_the_phone_has_none()
    {
        _filter.Take(Fix(0, 0) with { Heading = 90 });

        var position = _filter.Take(Fix(3, -50) with { SpeedKmh = null, Heading = null });

        Assert.Equal(60, position!.Speed, precision: 1);
        Assert.Equal(180, position.Heading, precision: 6);
    }

    private static GpsFix Fix(double seconds, double metersNorth, double speed = 48, double accuracy = 5)
        => new(Start.AddSeconds(seconds), 42 + metersNorth * Meter, 21.40, accuracy, speed, 0);
}
