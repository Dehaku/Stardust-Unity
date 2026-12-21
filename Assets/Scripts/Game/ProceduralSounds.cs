using UnityEngine;

/// <summary>
/// Small sounds made in code at first use (no asset to import, so they work in the web build and in the menu's vignettes alike): a heavy
/// chunk for a mooring clamp taking hold of or letting go of a body, and a quiet techy loop for a Builder drone at work. Each clip is made once
/// and cached. They are played through 3D sources set up by ShipSound.
/// </summary>
public static partial class ProceduralSounds
{
    const int Rate = 32000;
    static AudioClip clunk, clunkRelease, droneLoop;

    /// <summary>
    /// A heavy, dull industrial chunk for a clamp taking hold: a few-millisecond band-passed noise transient (metal contact), a low body thump
    /// that barely changes pitch, and a few dense inharmonic partials that die within about 50 ms, all softly saturated and low-passed.
    /// Seeded noise, so it is the same every time.
    /// </summary>
    public static AudioClip Clunk
    {
        get
        {
            if (clunk != null) return clunk;
            clunk = Make("Clamp grab", Chunk(0.32f, 7, 95f, 0.03f, 26f, new[] { 410f, 1130f, 1870f, 2950f }, new[] { 70f, 90f, 110f, 140f },
                new[] { 0.22f, 0.16f, 0.10f, 0.06f }, 300f, 0f, 0.9f), false);
            return clunk;
        }
    }

    /// <summary>A lighter, shorter mechanical clack for a clamp letting go, with a brief hiss of air.</summary>
    public static AudioClip ClunkRelease
    {
        get
        {
            if (clunkRelease != null) return clunkRelease;
            clunkRelease = Make("Clamp release", Chunk(0.26f, 11, 140f, 0.02f, 45f, new[] { 620f, 1540f, 2410f }, new[] { 110f, 140f, 170f },
                new[] { 0.18f, 0.12f, 0.07f }, 450f, 0.16f, 0.65f), false);
            return clunkRelease;
        }
    }

    static float[] Chunk(float seconds, int seed, float thumpHz, float thumpDrop, float thumpDecay, float[] partHz, float[] partDecay,
        float[] partAmp, float clickDecay, float hiss, float gain)
    {
        int n = (int)(Rate * seconds);
        var data = new float[n];
        var rng = new System.Random(seed);
        var detune = new float[partHz.Length];
        for (int k = 0; k < detune.Length; k++) detune[k] = 1f + ((float)rng.NextDouble() - 0.5f) * 0.06f;
        float lpA = 0f, lpB = 0f, hissLp = 0f, outLp = 0f, phase = 0f;
        float aA = 1f - Mathf.Exp(-2f * Mathf.PI * 3000f / Rate), aB = 1f - Mathf.Exp(-2f * Mathf.PI * 900f / Rate);
        float aH = 1f - Mathf.Exp(-2f * Mathf.PI * 2500f / Rate), aOut = 1f - Mathf.Exp(-2f * Mathf.PI * 5500f / Rate);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            lpA += (white - lpA) * aA; lpB += (white - lpB) * aB;
            float click = (lpA - lpB) * 3f * Mathf.Exp(-t * clickDecay);
            phase += 2f * Mathf.PI * thumpHz * (1f + thumpDrop * Mathf.Exp(-t * 25f)) / Rate;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t * thumpDecay);
            float ring = 0f;
            for (int k = 0; k < partHz.Length; k++) ring += Mathf.Sin(2f * Mathf.PI * partHz[k] * detune[k] * t) * Mathf.Exp(-t * partDecay[k]) * partAmp[k];
            float air = 0f;
            if (hiss > 0f && t < 0.15f)
            {
                hissLp += (white - hissLp) * aH;
                air = (white - hissLp) * hiss * Mathf.Sin(Mathf.PI * t / 0.15f) * Mathf.Exp(-t * 6f);
            }
            float v = (float)System.Math.Tanh((thump * 0.9f + click * 0.7f + ring) * 1.6f) * Mathf.Clamp01(t / 0.0004f) + air;
            outLp += (v - outLp) * aOut;
            data[i] = Mathf.Clamp(outLp, -1f, 1f) * gain;
        }
        return data;
    }

    /// <summary>
    /// A soft, seamless two-second loop: a low whir under three gentle, rounded sine blips (low, slow attack and release, irregular times and
    /// pitches), so a working drone hums and now and then murmurs instead of piping.
    /// </summary>
    public static AudioClip DroneLoop
    {
        get
        {
            if (droneLoop != null) return droneLoop;
            const float seconds = 2f;
            int n = (int)(Rate * seconds);
            var data = new float[n];
            float[] blipAt = { 0.15f, 0.88f, 1.42f };
            float[] blipHz = { 392f, 523f, 349f };
            const float blipLength = 0.22f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                // Whole numbers of cycles over the loop, so it joins without a click.
                float v = Mathf.Sin(2f * Mathf.PI * 140f * t + 1.5f * Mathf.Sin(2f * Mathf.PI * 7f * t)) * 0.35f;
                for (int c = 0; c < blipAt.Length; c++)
                {
                    float u = t - blipAt[c];
                    if (u < 0f || u > blipLength) continue;
                    float x = u / blipLength;
                    float env = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * x); // raised cosine: soft attack and release
                    float hz = blipHz[c] * (1f + 0.04f * x);
                    v += Mathf.Sin(2f * Mathf.PI * hz * u) * env * env * 0.1f;
                }
                data[i] = Mathf.Clamp(v, -1f, 1f) * 0.7f;
            }
            droneLoop = Make("Drone work loop", data, true);
            return droneLoop;
        }
    }

    static AudioClip Make(string name, float[] data, bool loop)
    {
        AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
