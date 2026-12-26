using FleetTracker.Domain.ValueObjects;

namespace FleetTracker.UnitTests;

public class LocationTests
{
    [Fact]
    public void Distance_matches_a_known_pair_of_cities()
    {
        var skopje = new Location(41.9973, 21.4280);
        var belgrade = new Location(44.7866, 20.4489);

        Assert.InRange(skopje.DistanceTo(belgrade), 318, 324);
        Assert.Equal(skopje.DistanceTo(belgrade), belgrade.DistanceTo(skopje), precision: 9);
    }

    [Theory]
    [InlineData(42.1, 21.4, 0)]
    [InlineData(42.0, 21.5, 90)]
    [InlineData(41.9, 21.4, 180)]
    [InlineData(42.0, 21.3, 270)]
    public void Heading_is_clockwise_from_north(double latitude, double longitude, double expected)
        => Assert.Equal(expected, new Location(42.0, 21.4).HeadingTo(new Location(latitude, longitude)), tolerance: 0.1);

    [Fact]
    public void Distance_to_itself_is_zero()
        => Assert.Equal(0, new Location(41.9973, 21.4280).DistanceTo(new Location(41.9973, 21.4280)));
}
