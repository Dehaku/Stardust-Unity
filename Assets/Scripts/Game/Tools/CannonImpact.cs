using UnityEngine;

/// <summary>
/// What a Mass cannon's slug does where it lands. On a body it cuts a crater that removes the shot's Mass (5 per block of cannon, a quarter of
/// that for a Regolith slug), throws that Mass off as chips (ChipSpray) made of the rock that was there, and shoves the body with the slug's own
/// momentum. On anything else (a station, a loose piece of ship) it only shoves. Either way there is a spray of sparks, a puff of dust in the
/// colour of the rock, a thud and a shake of the camera that falls off with distance.
/// </summary>
public static class CannonImpact
{
    /// <summary>One shot's facts, set when it is fired (the cannon's tunables are applied then).</summary>
    public struct Shot
    {
        /// <summary>The firing cannon's block count (its effects scale with it).</summary>
        public int Blocks;
        public CannonAmmo Ammo;
        /// <summary>The slug's Mass.</summary>
        public float SlugMass;
        /// <summary>The Mass the crater removes.</summary>
        public float CraterMass;
        /// <summary>How fast chips leave the surface, in m/s.</summary>
        public float ChipSpeed;
        /// <summary>A multiplier on the slug's momentum for the push the target takes (1: all of it).</summary>
        public float PushScale;
        /// <summary>The camera shake of a hit at point blank, in metres.</summary>
        public float ShakeStrength;
        public AudioClip ImpactClip;
        public float ImpactVolume;
        /// <summary>A multiplier on the crater's radius (a sphere edit about a voxel wide removes less than its geometric volume).</summary>
        public float CraterRadiusScale;
    }

    static readonly System.Collections.Generic.List<ChipBody> made = new System.Collections.Generic.List<ChipBody>();

    /// <summary>Lands a slug moving at Velocity (world) on what the ray hit.</summary>
    public static void Strike(BodyHit hit, Vector3 velocity, Shot shot)
    {
        Vector3 point = hit.point;
        Vector3 normal = hit.normal;
        if (!(normal.sqrMagnitude > 1e-6f)) normal = -velocity;
        normal.Normalize();
        if (Vector3.Dot(normal, velocity) > 0f) normal = -normal; // the surface faces the slug

        // The shove: the slug's momentum relative to what it hit (the ship's own drift, which the target may share, is not a blow), at the point it hit.
        Rigidbody target = hit.rigidbody;
        if (target != null && !target.isKinematic)
            target.AddForceAtPosition((velocity - target.GetPointVelocity(point)) * (shot.SlugMass * shot.PushScale), point, ForceMode.Impulse);

        Color dust = new Color(0.62f, 0.6f, 0.58f);
        if (hit.body != null)
        {
            // The body's own voxel size (a guess from its Mass was 19.5 m on the 10 m-voxel Planet). The Mass sets the radius (widened by the
            // scale), but never under the smallest crater that takes out rock at this voxel size.
            float spacing = hit.chunk != null ? AsteroidPoly.VoxelSize(hit.chunk) : AsteroidPoly.SpacingFor(hit.body);
            float radius = Mathf.Max(CannonRules.CraterRadius(shot.CraterMass, 0f) * (shot.CraterRadiusScale > 0f ? shot.CraterRadiusScale : 1f),
                CannonRules.CraterRadius(0f, spacing));
            Vector3 centre = point - normal * (radius * CannonRules.CraterDepth);

            CannonMakeup makeup = CannonSampling.Makeup(hit.body, centre, radius); // before the cut: it is this rock that comes out
            float before = hit.body.VisibleMass;
            bool counted = hit.body.HasComposition;
            bool cut = hit.chunk != null ? AsteroidCutter.Cut(hit.chunk, centre, radius) : hit.collider != null && AsteroidCutter.Cut(hit.collider, centre, radius);
            if (cut)
            {
                // The chips fly at once with the crater's nominal Mass; the ledger trims them to what the body's recount says really came off.
                made.Clear();
                ChipSpray.Burst(hit.body, point, normal, shot.CraterMass, shot.ChipSpeed, makeup, made);
                if (counted) CannonChipLedger.Add(hit.body, before, shot.CraterMass, made);
                made.Clear();
            }

            Color rock = AsteroidOres.UiColor(makeup.Dominant);
            dust = Color.Lerp(new Color(rock.r, rock.g, rock.b), new Color(0.6f, 0.58f, 0.55f), 0.45f); // the rock's colour, dulled
        }

        float scale = Mathf.Pow(Mathf.Max(1, shot.Blocks), 1f / 3f);
        // Dust billows out of the crater, sparks fly off the rock.
        for (int i = 0; i < 7; i++)
        {
            Vector3 push = (normal + Random.insideUnitSphere * 0.7f).normalized * Random.Range(1.5f, 5f);
            CannonEffects.Puff(point + normal * 0.1f + Random.insideUnitSphere * 0.2f * scale, push, Random.Range(0.4f, 0.9f) * scale, Random.Range(1.2f, 2.4f),
                          new Color(dust.r, dust.g, dust.b, 0.6f));
        }
        CannonEffects.Flash(point + normal * 0.15f, 1.2f * scale, 0.12f, new Color(1f, 0.75f, 0.4f, 1f));
        CannonEffects.Sparks(point + normal * 0.1f, normal, 11f, Mathf.RoundToInt(14f * scale), new Color(1f, 0.8f, 0.45f, 1f));

        CameraShake.KickFrom(point, shot.ShakeStrength, 0.3f, 8f, 120f);
        PlayAt(shot.ImpactClip, point, shot.ImpactVolume, Random.Range(0.9f, 1.15f));
    }

    /// <summary>
    /// Plays a clip at a place in the world: heard up to 400 m away, fading with distance. It is a temporary object that removes itself.
    /// </summary>
    public static void PlayAt(AudioClip clip, Vector3 point, float volume, float pitch = 1f)
    {
        if (clip == null || volume <= 0f) return;
        var go = new GameObject("Impact sound");
        go.transform.position = point;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume);
        source.pitch = pitch;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 25f;
        source.maxDistance = 400f;
        source.dopplerLevel = 0f;
        source.Play();
        Object.Destroy(go, SoundClips.Length(clip, SoundClips.OneShotFallback) / Mathf.Max(0.1f, pitch) + 0.2f);
    }
}
