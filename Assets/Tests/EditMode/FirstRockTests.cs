using System.Collections.Generic;
using NUnit.Framework;

/// <summary>The rock placed near the start of a new First Hour game.</summary>
public class FirstRockTests
{
    [Test] public void EveryGalaxyGetsAClearSmallRockNearTheStart()
    {
        for (long seed = 1; seed <= 25; seed++)
        {
            var generator = new AsteroidGenerator(seed * 7919);
            var world = new WorldRecords(seed * 7919);
            BodyRecord rock = FirstRock.Make(generator, world.NewId);
            Assert.IsNotNull(rock, "seed " + seed);
            Assert.IsFalse(rock.Id.IsGenerated);
            double far = GalacticPosition.Distance(rock.Position, GalacticPosition.Zero);
            Assert.That(far, Is.InRange(FirstRock.Distance - 1, FirstRock.Distance + 81));
            foreach (Double3 s in GalaxyRules.HomeStations)
                Assert.Greater(GalacticPosition.Distance(rock.Position, new GalacticPosition(Long3.Zero, s)), FirstRock.StationRoom);
            foreach (GeneratedAsteroid a in generator.Generate(Long3.Zero))
                Assert.Greater(GalacticPosition.Distance(rock.Position, a.Position) - a.BoundingRadius - rock.Spec.BoundingRadius, 20.0, "seed " + seed);
            Assert.AreEqual(FirstRock.Mass, rock.Spec.mass, 0.01);
            Assert.Less(rock.Spec.BoundingRadius, 2.9f, "fits the grinder's 5 m mouth");
            Assert.Greater(rock.Spec.palette.Length, 0);
        }
    }

    [Test] public void ATakenPlaceIsPassedOver()
    {
        GalacticPosition first = FirstRock.Place(null).Value;
        GalacticPosition? next = FirstRock.Place((p, room) => GalacticPosition.Distance(p, first) < room);
        Assert.IsNotNull(next);
        Assert.Greater(GalacticPosition.Distance(next.Value, first), FirstRock.RockRoom);
        Assert.IsNull(FirstRock.Place((p, room) => true));
    }

    [Test] public void ItIsKeptInTheWorldAndFoundInItsSector()
    {
        var world = new WorldRecords(42);
        BodyRecord rock = FirstRock.Make(new AsteroidGenerator(42), world.NewId);
        world.Put(rock);
        WorldRecords back = WorldRecords.FromData(world.ToData(), 42);
        Assert.Contains(rock.Id, new List<BodyId>(back.InSector(Long3.Zero)));
        Assert.AreEqual(rock.Spec.worldSeed, back.Get(rock.Id).Spec.worldSeed);
    }
}
