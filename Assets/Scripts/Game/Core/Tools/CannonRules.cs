using System;

/// <summary>What a Mass cannon shoots. Kinetic ammo is the full effect; a Regolith slug is a quarter of it.</summary>
public enum CannonAmmo
{
    None,
    Kinetic,
    Slug,
}

/// <summary>
/// The Mass cannon's numbers (PARTS.md, BODIES.md): one shot a second, and each shot chips off 5 Mass per block of cannon, a quarter of that
/// for a Regolith slug. Every effect scales with the part's block count, so a bigger cannon (tier 2 is 27 blocks, tier 3 is 125) works
/// when tiers arrive. Plain C# so it can be tested.
/// </summary>
public static class CannonRules
{
    /// <summary>Seconds from the start of one shot's charge-up to the start of the next: 1 shot a second.</summary>
    public const float ShotSeconds = 1f;
    /// <summary>The share of a shot's cycle spent charging up before it fires; the rest is the barrel easing back forward.</summary>
    public const float ChargeShare = 0.75f;
    /// <summary>Mass of rock one block of cannon chips off per shot with Kinetic ammo.</summary>
    public const float CraterMassPerBlock = 5f;
    /// <summary>How much of the full effect a Regolith slug has.</summary>
    public const float SlugEffect = 0.25f;
    /// <summary>Mass of ammo one block of cannon uses per shot. The slug that leaves the muzzle weighs this much.</summary>
    public const float AmmoPerBlock = 1f;
    /// <summary>How fast the slug leaves the muzzle, relative to the ship, in m/s. Under 1 km/s (CLAUDE.md, rule 8).</summary>
    public const float MuzzleSpeed = 300f;
    /// <summary>How deep the crater's centre sits below the surface, as a fraction of its radius, so about 84 percent of the sphere is in rock.</summary>
    public const float CraterDepth = 0.5f;
    /// <summary>
    /// The smallest crater radius, in voxel spacings. A sphere much under a voxel wide may not take out a single voxel (on the Moon's 2 m voxels
    /// a 1.9 m crater removed nothing, a 2 m one 226 Mass), so on coarse bodies (moons, planets) every shot cuts at least this, whatever its Mass:
    /// a hit always shows. The chip ledger keeps the chips near the shot's own Mass; the rest of the rock is lost.
    /// </summary>
    public const float MinCraterSpacings = 1.25f;

    /// <summary>How much of the full effect this ammo has (0 for None).</summary>
    public static float Effect(CannonAmmo ammo) => ammo == CannonAmmo.Kinetic ? 1f : ammo == CannonAmmo.Slug ? SlugEffect : 0f;

    /// <summary>Mass of rock a shot chips off with this ammo, from a cannon of this many blocks.</summary>
    public static float CraterMass(int blocks, CannonAmmo ammo) => Math.Max(0, blocks) * CraterMassPerBlock * Effect(ammo);

    /// <summary>Mass of ammo (of either kind) one shot uses.</summary>
    public static float AmmoPerShot(int blocks) => Math.Max(0, blocks) * AmmoPerBlock;

    /// <summary>The slug's Mass: all of the ammo the shot used.</summary>
    public static float SlugMass(int blocks) => AmmoPerShot(blocks);

    /// <summary>The slug's momentum at the muzzle (Mass times speed), which is the kick the ship gets and the push the target takes.</summary>
    public static float Momentum(int blocks, float muzzleSpeed = MuzzleSpeed) => SlugMass(blocks) * muzzleSpeed;

    /// <summary>
    /// The ammo a shot uses: Kinetic ammo when there is enough for it, else Regolith slugs when there is enough, else None. Amounts are in
    /// Mass; Needed is AmmoPerShot for the cannons that fire together.
    /// </summary>
    public static CannonAmmo Pick(float kinetic, float slugs, float needed)
    {
        if (kinetic >= needed - 1e-4f) return CannonAmmo.Kinetic;
        if (slugs >= needed - 1e-4f) return CannonAmmo.Slug;
        return CannonAmmo.None;
    }

    /// <summary>How many whole shots an amount of ammo gives a cannon of this many blocks.</summary>
    public static int ShotsLeft(float amount, int blocks)
    {
        float per = AmmoPerShot(blocks);
        return per > 0f ? (int)Math.Floor(amount / per + 1e-4f) : 0;
    }

    /// <summary>The fraction of a sphere that is inside a flat surface when its centre sits Depth radii below it (Depth 0: half).</summary>
    public static float InsideFraction(float depth)
    {
        depth = Math.Min(1f, Math.Max(-1f, depth));
        float h = 1f - depth; // height of the cap that sticks out, in radii
        float cap = (float)Math.PI * h * h * (3f - h) / 3f;
        return 1f - cap / (4f / 3f * (float)Math.PI);
    }

    /// <summary>
    /// The radius of the sphere to cut so that, on a flat surface, it removes Mass of rock (10 Mass per cubic metre, with the centre CraterDepth
    /// radii down). Never under MinCraterSpacings voxels of the body's spacing.
    /// </summary>
    public static float CraterRadius(float mass, float spacing)
    {
        float volume = Math.Max(0f, mass) / (float)BodyResolution.MassPerCubicMetre;
        float sphere = volume / InsideFraction(CraterDepth);
        float radius = (float)Math.Pow(sphere * 3f / (4f * Math.PI), 1.0 / 3.0);
        return Math.Max(radius, MinCraterSpacings * Math.Max(0f, spacing));
    }
}
