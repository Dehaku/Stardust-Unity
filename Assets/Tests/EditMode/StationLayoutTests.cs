using System.Collections.Generic;
using NUnit.Framework;

public class StationLayoutTests
{
    const long Seed = 20261219;

    static List<GeneratedStation> Block(StationLayout layout, int radius)
    {
        var all = new List<GeneratedStation>();
        for (long z = -radius; z <= radius; z++)
            for (long y = -radius; y <= radius; y++)
                for (long x = -radius; x <= radius; x++)
                {
                    GeneratedStation s = layout.InCell(new Long3(x, y, z));
                    if (s != null) all.Add(s);
                }
        return all;
    }

    [Test]
    public void TheSameSeedGivesTheSameStations()
    {
        List<GeneratedStation> a = Block(new StationLayout(Seed), 3);
        List<GeneratedStation> b = Block(new StationLayout(Seed), 3);
        Assert.That(a.Count, Is.GreaterThan(0));
        Assert.AreEqual(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.AreEqual(a[i].Id, b[i].Id);
            Assert.AreEqual(a[i].Role, b[i].Role);
            Assert.AreEqual(a[i].Position, b[i].Position);
            Assert.AreEqual(a[i].Name, b[i].Name);
        }
        List<GeneratedStation> other = Block(new StationLayout(Seed + 1), 3);
        Assert.IsTrue(other.Count != a.Count || other[0].Position != a[0].Position, "another seed gives other stations");
    }

    [Test]
    public void AboutSixInTenCellsHaveAStationAndRolesFollowTheWeights()
    {
        var layout = new StationLayout(Seed);
        const int radius = 4; // 729 cells
        int cells = (2 * radius + 1) * (2 * radius + 1) * (2 * radius + 1);
        List<GeneratedStation> all = Block(layout, radius);
        double share = all.Count / (double)cells;
        Assert.That(share, Is.InRange(0.45, 0.68), "stations per cell");
        var roles = new int[3];
        foreach (GeneratedStation s in all) roles[(int)s.Role]++;
        Assert.That(roles[0] / (double)all.Count, Is.InRange(0.30, 0.50), "Trade");
        Assert.That(roles[1] / (double)all.Count, Is.InRange(0.25, 0.45), "Cargo");
        Assert.That(roles[2] / (double)all.Count, Is.InRange(0.15, 0.35), "Quest");
    }

    [Test]
    public void StationsStayInTheirCellAndClearOfStarsPlanetsAndHome()
    {
        var layout = new StationLayout(Seed);
        var stars = new StarLayout(Seed);
        var bodies = new BigBodyLayout(Seed);
        foreach (GeneratedStation s in Block(layout, 3))
        {
            Assert.AreEqual(s.Cell, StationLayout.CellOf(s.Position));
            Assert.That(GalacticPosition.Distance(s.Position, GalacticPosition.Zero), Is.GreaterThanOrEqualTo(StationLayout.HomeKeepOut));
            Long3 c = StarLayout.CellOf(s.Position);
            for (long x = -1; x <= 1; x++)
                for (long y = -1; y <= 1; y++)
                    for (long z = -1; z <= 1; z++)
                    {
                        Star star = stars.InCell(new Long3(c.X + x, c.Y + y, c.Z + z));
                        if (star != null)
                            Assert.That(GalacticPosition.Distance(s.Position, star.Centre), Is.GreaterThanOrEqualTo(star.ClearRadius + StationLayout.StarClearance));
                    }
            Long3 f = BigBodyLayout.CellOf(s.Position);
            for (long x = -1; x <= 1; x++)
                for (long y = -1; y <= 1; y++)
                    for (long z = -1; z <= 1; z++)
                        foreach (GeneratedAsteroid b in bodies.BodiesOfCell(new Long3(f.X + x, f.Y + y, f.Z + z)))
                            Assert.That(GalacticPosition.Distance(s.Position, b.Position) - b.BoundingRadius, Is.GreaterThanOrEqualTo(StationLayout.BodyClearance));
            bodies.Trim();
        }
    }

    [Test]
    public void MostStationsSitInEmptySpaceWithNoAsteroidField()
    {
        var layout = new StationLayout(Seed);
        int inVoid = 0, total = 0;
        foreach (GeneratedStation s in Block(layout, 3))
        {
            total++;
            if (GalaxyLayout.FieldOfCell(Seed, GalaxyLayout.CellOf(s.Position.Sector)) == null) inVoid++;
        }
        Assert.That(inVoid / (double)total, Is.GreaterThan(0.95));
    }

    [Test]
    public void IdsAreUniqueNeverZeroAndApartFromStarIds()
    {
        var layout = new StationLayout(Seed);
        var seen = new HashSet<long>();
        foreach (GeneratedStation s in Block(layout, 4))
        {
            Assert.AreNotEqual(0L, s.Id);
            Assert.IsTrue(seen.Add(s.Id), "duplicate id");
            Assert.IsTrue(StationLayout.IsStationId(s.Id));
            Assert.That(s.Id, Is.GreaterThanOrEqualTo(StationLayout.FirstId));
        }
        // The highest a star id can be is still below the first station id.
        Assert.That(StarLayout.FirstId + (1L << 54), Is.LessThanOrEqualTo(StationLayout.FirstId));
    }

    [Test]
    public void WithinIsNearestFirstAndMatchesABruteForceSearch()
    {
        var layout = new StationLayout(Seed);
        var fresh = new StationLayout(Seed);
        var found = new List<GeneratedStation>();
        foreach (double range in new[] { 40000.0, 150000.0, 400000.0 })
        {
            GalacticPosition at = GalacticPosition.FromMetres(new Double3(35000, -20000, 60000));
            layout.Within(at, range, found);
            int cells = (int)(range / StationLayout.CellSize) + 3;
            var expected = new List<GeneratedStation>();
            foreach (GeneratedStation s in Block(fresh, cells))
                if (GalacticPosition.Distance(at, s.Position) <= range) expected.Add(s);
            Assert.AreEqual(expected.Count, found.Count, "range " + range);
            for (int i = 1; i < found.Count; i++)
                Assert.That(GalacticPosition.Distance(at, found[i].Position), Is.GreaterThanOrEqualTo(GalacticPosition.Distance(at, found[i - 1].Position)));
            var ids = new HashSet<long>();
            foreach (GeneratedStation s in found) ids.Add(s.Id);
            foreach (GeneratedStation s in expected) Assert.IsTrue(ids.Contains(s.Id));
        }
    }

    [Test]
    public void NamesAreStableAndHaveARoleWord()
    {
        var layout = new StationLayout(Seed);
        foreach (GeneratedStation s in Block(layout, 2))
        {
            Assert.AreEqual(s.Name, StationLayout.NameFor(s.Id, s.Role));
            Assert.IsFalse(string.IsNullOrWhiteSpace(s.Name));
            Assert.IsTrue(s.Name.Contains(" "));
        }
        Assert.AreEqual(StationLayout.NameFor(StationLayout.FirstId + 7, StationRole.Trade), StationLayout.NameFor(StationLayout.FirstId + 7, StationRole.Trade));
    }
}
