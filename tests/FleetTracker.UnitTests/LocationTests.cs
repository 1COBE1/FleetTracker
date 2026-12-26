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

    [Fact]
    public void Distance_to_itself_is_zero()
        => Assert.Equal(0, new Location(41.9973, 21.4280).DistanceTo(new Location(41.9973, 21.4280)));
}
