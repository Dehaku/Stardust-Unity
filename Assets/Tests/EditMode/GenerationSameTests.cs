using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// The quick ways the generators use give the same answers as the plain ones, and the galaxy is still the one players have saves in: change how
/// it is worked out as you like, but never what comes out.
/// </summary>
public class GenerationSameTests
{
    const long Seed = 20260701;

    [Test]
    public void AnyWithinAgreesWithGeneratingTheSectorsAround()
    {
        var generator = new AsteroidGenerator(Seed);
        var plain = new AsteroidGenerator(Seed);
        var rng = new Rng(11);
        int near = 0, clear = 0;
        for (int i = 0; i < 120; i++)
        {
            GalaxyField field = GalaxyLayout.FieldOfCell(Seed, new Long3(rng.Range(-3, 4), rng.Range(-3, 4), rng.Range(-3, 4)));
            if (field == null) continue;
            FieldLobe lobe = field.Lobes[rng.Range(0, field.Lobes.Length)];
            GalacticPosition p = field.Centre + lobe.Offset + rng.Direction() * (lobe.Radius * rng.Range(0.2, 1.1));
            bool expected = false;
            for (long x = -1; x <= 1; x++)
                for (long y = -1; y <= 1; y++)
                    for (long z = -1; z <= 1; z++)
                        foreach (GeneratedAsteroid a in plain.Generate(new Long3(p.Sector.X + x, p.Sector.Y + y, p.Sector.Z + z)))
                            if (GalacticPosition.Distance(p, a.Position) - a.BoundingRadius < 45.0) expected = true;
            Assert.AreEqual(expected, generator.AnyWithin(p, 45.0), "at try " + i);
            if (expected) near++; else clear++;
        }
        Assert.That(near, Is.GreaterThan(5));
        Assert.That(clear, Is.GreaterThan(5));
    }

    [Test]
    public void AnyWithinSeesAPlanetsSatellites()
    {
        var generator = new AsteroidGenerator(Seed);
        int seen = 0;
        for (long x = -3; x <= 3; x++)
            for (long y = -3; y <= 3; y++)
            {
                var cell = new Long3(x, y, 1);
                foreach (GeneratedAsteroid a in generator.SatellitesOfCell(cell))
                {
                    if (GalaxyLayout.CellOf(a.Position.Sector) != cell) continue;
                    Assert.IsTrue(generator.AnyWithin(a.Position, 45.0));
                    seen++;
                }
            }
        Assert.That(seen, Is.GreaterThan(0));
    }

    [Test]
    public void AMaskIsTheSameWithOrWithoutTheMakeup()
    {
        for (ulong id = 1; id < 60; id++)
            foreach (AsteroidFamily family in new[] { AsteroidFamily.Make(id * 67UL), AsteroidFamily.Make(id * 67UL, moon: true), AsteroidFamily.MakeWide(id * 73UL) })
                for (ulong p = 1; p < 20; p++)
                {
                    AsteroidMakeup makeup = family.MakeupFor(p * 7919UL, out byte mask);
                    Matter[] elements = (Matter[])makeup.Elements.Clone();
                    Assert.AreEqual(mask, family.MaskFor(p * 7919UL));
                    family.MaskFor(p * 104729UL);
                    CollectionAssert.AreEqual(elements, makeup.Elements, "a makeup never shares the working lists");
                }
    }

    [Test]
    public void AStationSweepFindsWhatWithinAllDoes()
    {
        var at = new GalacticPosition(new Long3(120, -45, 310), new Double3(10, 20, 30));
        var all = new List<GeneratedStation>();
        new StationLayout(Seed).WithinAll(at, 300000.0, all);
        Assert.That(all.Count, Is.GreaterThan(5));
        var sweep = new StationLayout.Sweep(new StationLayout(Seed), at, 300000.0, new List<GeneratedStation> { all[0] });
        int steps = 0;
        while (!sweep.Step(7)) Assert.That(++steps, Is.LessThan(10000));
        Assert.That(steps, Is.GreaterThan(3), "a step does only its cells");
        Assert.IsTrue(sweep.Step(7), "stays done");
        Assert.AreEqual(all.Count, sweep.Found.Count);
        for (int i = 0; i < all.Count; i++)
        {
            Assert.AreEqual(all[i].Id, sweep.Found[i].Id);
            Assert.AreEqual(all[i].Position, sweep.Found[i].Position);
        }
    }

    /// <summary>
    /// If one of these changes, things move, or are made of something else, in every existing save. The asteroids' number covers what they hold too:
    /// it was changed on purpose when fields got their second ore (2026-12-22), and no asteroid moved.
    /// </summary>
    [Test]
    public void TheGalaxyIsTheSameAsBefore()
    {
        Assert.AreEqual("2352 asteroids 1e9d1e51d260d0db, 227 derelicts feb1eb752c9d9370, moons and planets b9860bc2716bd499, 35 stations a78cdfbccca8ffe7", Fingerprint());
    }

    static string Fingerprint()
    {
        ulong rocks = 1, wrecks = 1, posts = 1, bodies = 1;
        int rockCount = 0, wreckCount = 0;
        var generator = new AsteroidGenerator(Seed);
        for (long x = -2; x <= 2; x++)
            for (long y = -2; y <= 2; y++)
                for (long z = -2; z <= 2; z++)
                    foreach (GeneratedAsteroid a in generator.Generate(new Long3(x, y, z)))
                    {
                        rocks = Mix(Mix(rocks, a.Id.Index), a.Position);
                        rocks = Mix(rocks, a.ElementMask);
                        rockCount++;
                    }
        var derelicts = new DerelictLayout(Seed);
        var moons = new BigBodyLayout(Seed);
        for (long x = -3; x <= 3; x++)
            for (long y = -3; y <= 3; y++)
                for (long z = -3; z <= 3; z++)
                {
                    foreach (GeneratedDerelict d in derelicts.OfFieldCell(new Long3(x, y, z))) { wrecks = Mix(Mix(wrecks, (long)d.Kind), d.Position); wreckCount++; }
                    foreach (GeneratedAsteroid b in moons.BodiesOfCell(new Long3(x, y, z))) bodies = Mix(Mix(bodies, b.Id.Index), b.Position);
                }
        var stations = new List<GeneratedStation>();
        new StationLayout(Seed).WithinAll(GalacticPosition.Zero, 300000.0, stations);
        foreach (GeneratedStation s in stations) posts = Mix(Mix(posts, (long)s.Role), s.Position);
        return rockCount + " asteroids " + rocks.ToString("x") + ", " + wreckCount + " derelicts " + wrecks.ToString("x") + ", moons and planets " + bodies.ToString("x")
             + ", " + stations.Count + " stations " + posts.ToString("x");
    }

    static ulong Mix(ulong hash, long value) => SeedHash.Combine(hash, value);

    /// <summary>To the metre, so the last bits of a sine don't matter.</summary>
    static ulong Mix(ulong hash, GalacticPosition p)
    {
        Double3 m = p - GalacticPosition.Zero;
        return Mix(Mix(Mix(hash, (long)Math.Round(m.X)), (long)Math.Round(m.Y)), (long)Math.Round(m.Z));
    }
}
