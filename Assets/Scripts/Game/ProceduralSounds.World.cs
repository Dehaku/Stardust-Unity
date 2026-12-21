using UnityEngine;

/// <summary>
/// The procedural sounds of the world (crashes, the laser's crack, the scan's sonar, the clamp's latch, the dock thunk, the grinder's loops). Used when
/// the imported clip (SoundBank) isn't there. Each is made once, from a seeded generator, and cached.
/// </summary>
public static partial class ProceduralSounds
{
    static AudioClip crashMetal, crashRock, sliceCrack, sonarPing, sonarEcho, dockThunk, clampLatch, clampHiss, grindCrunch, grindCut;

    static float OnePole(float hz) => 1f - Mathf.Exp(-2f * Mathf.PI * hz / Rate);

    /// <summary>A crunch of rock on a hull: a low thud and a fading shower of lowpassed grit.</summary>
    public static AudioClip CrashRock => crashRock != null ? crashRock : (crashRock = Make("Crash rock", Crash(0.9f, 21, 1400f, 75f, false), false));
    /// <summary>A crunch of metal: the same grit brighter, with a ring of dull inharmonic partials.</summary>
    public static AudioClip CrashMetal => crashMetal != null ? crashMetal : (crashMetal = Make("Crash metal", Crash(1.0f, 22, 3800f, 90f, true), false));

    static float[] Crash(float seconds, int seed, float gritHz, float thumpHz, bool metal)
    {
        int n = (int)(Rate * seconds);
        var data = new float[n];
        var rng = new System.Random(seed);
        float[] ringHz = { 330f, 910f, 1480f, 2290f }, ringDecay = { 7f, 9f, 12f, 16f }, ringAmp = { 0.2f, 0.14f, 0.09f, 0.05f };
        float g = 0f, lp = 0f, lp2 = 0f, a = OnePole(gritHz), phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            float white = (float)rng.NextDouble() * 2f - 1f;
            // Grains of grit arrive less often as it dies away; each is a short decaying burst of noise.
            if (rng.NextDouble() < 1100.0 * Mathf.Exp(-t * 3.2f) / Rate) g = 0.5f + (float)rng.NextDouble() * 0.5f;
            g *= 0.9965f;
            lp += (white * g - lp) * a; lp2 += (lp - lp2) * a;
            float body = lp2 * 3.2f + (t < 0.05f ? white * Mathf.Exp(-t * 90f) * 0.5f : 0f);
            phase += 2f * Mathf.PI * thumpHz * (1f + 0.5f * Mathf.Exp(-t * 20f)) / Rate;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 9f) * 0.8f;
            float ring = 0f;
            if (metal) for (int k = 0; k < ringHz.Length; k++) ring += Mathf.Sin(2f * Mathf.PI * ringHz[k] * t) * Mathf.Exp(-t * ringDecay[k]) * ringAmp[k];
            float v = (float)System.Math.Tanh((body + thump + ring) * 1.4f) * Mathf.Clamp01(t / 0.001f) * Mathf.Exp(-t * 1.6f);
            data[i] = Mathf.Clamp(v, -1f, 1f) * 0.9f;
        }
        return data;
    }

    /// <summary>The crack of a body parting: a hard broadband snap, a low knock, then a few falling grains.</summary>
    public static AudioClip SliceCrack
    {
        get
        {
            if (sliceCrack != null) return sliceCrack;
            int n = (int)(Rate * 0.8f);
            var data = new float[n];
            var rng = new System.Random(31);
            float lpHi = 0f, lpLo = 0f, g = 0f, grit = 0f, phase = 0f, aHi = OnePole(900f), aLo = OnePole(2600f), aG = OnePole(2200f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                lpHi += (white - lpHi) * aHi;
                float snap = (white - lpHi) * Mathf.Exp(-t * 160f);                    // bright, ~10 ms
                lpLo += (white - lpLo) * aLo;
                float crack = lpLo * Mathf.Exp(-t * 45f) * 0.8f;                        // mid body of the crack
                phase += 2f * Mathf.PI * 110f * (1f + 0.6f * Mathf.Exp(-t * 30f)) / Rate;
                float knock = Mathf.Sin(phase) * Mathf.Exp(-t * 18f) * 0.7f;
                if (rng.NextDouble() < 260.0 * Mathf.Exp(-t * 5f) / Rate) g = 0.3f + (float)rng.NextDouble() * 0.4f;
                g *= 0.996f;
                grit += (white * g - grit) * aG;
                float v = (float)System.Math.Tanh((snap * 1.1f + crack + knock + grit * 2f) * 1.3f) * Mathf.Clamp01(t / 0.0003f);
                data[i] = Mathf.Clamp(v, -1f, 1f) * 0.9f;
            }
            return sliceCrack = Make("Slice crack", data, false);
        }
    }

    /// <summary>
    /// A sonar ping: a clean sine that drops quickly in pitch, with a long, soft echo tail (three fading, slightly lower repeats).
    /// </summary>
    public static AudioClip SonarPing => sonarPing != null ? sonarPing : (sonarPing = Make("Sonar ping", Sonar(2.6f, 1250f, 0.3f, 14f, 4.5f, new[] { 0.28f, 0.58f, 0.95f }, new[] { 0.34f, 0.18f, 0.08f }, 0.55f), false));
    /// <summary>The answer from a body: a shorter, higher, softer ping with one faint repeat.</summary>
    public static AudioClip SonarEcho => sonarEcho != null ? sonarEcho : (sonarEcho = Make("Sonar echo", Sonar(1.1f, 1700f, 0.18f, 16f, 8f, new[] { 0.2f }, new[] { 0.25f }, 0.5f), false));

    static float[] Sonar(float seconds, float hz, float drop, float dropRate, float decay, float[] echoAt, float[] echoAmp, float gain)
    {
        int n = (int)(Rate * seconds);
        var data = new float[n];
        float lp = 0f, a = OnePole(4200f);
        float[] pulse = new float[n];
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate;
            phase += 2f * Mathf.PI * hz * (1f + drop * Mathf.Exp(-t * dropRate)) / Rate;
            pulse[i] = Mathf.Sin(phase) * Mathf.Clamp01(t / 0.006f) * Mathf.Exp(-t * decay);
        }
        for (int i = 0; i < n; i++)
        {
            float v = pulse[i];
            for (int e = 0; e < echoAt.Length; e++)
            {
                int j = i - (int)(echoAt[e] * Rate);
                if (j >= 0) v += pulse[j] * echoAmp[e];
            }
            lp += (v - lp) * a;
            data[i] = Mathf.Clamp(lp, -1f, 1f) * gain;
        }
        return data;
    }

    /// <summary>A deep thunk for two ships docking: a low sine that sags in pitch, a padded knock, and a short dull metallic ring.</summary>
    public static AudioClip DockThunk
    {
        get
        {
            if (dockThunk != null) return dockThunk;
            int n = (int)(Rate * 1.0f);
            var data = new float[n];
            var rng = new System.Random(41);
            float[] ringHz = { 212f, 547f, 903f }, ringDecay = { 9f, 13f, 18f }, ringAmp = { 0.2f, 0.12f, 0.07f };
            float phase = 0f, lp = 0f, a = OnePole(260f), out1 = 0f, aOut = OnePole(3000f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                phase += 2f * Mathf.PI * (46f + 40f * Mathf.Exp(-t * 14f)) / Rate;
                float low = Mathf.Sin(phase) * Mathf.Exp(-t * 5.5f);
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * a;
                float knock = lp * 4f * Mathf.Exp(-t * 38f);
                float ring = 0f;
                for (int k = 0; k < ringHz.Length; k++) ring += Mathf.Sin(2f * Mathf.PI * ringHz[k] * t) * Mathf.Exp(-t * ringDecay[k]) * ringAmp[k];
                float v = (float)System.Math.Tanh((low * 1.3f + knock + ring) * 1.4f) * Mathf.Clamp01(t / 0.002f);
                out1 += (v - out1) * aOut;
                data[i] = Mathf.Clamp(out1, -1f, 1f) * 0.95f;
            }
            return dockThunk = Make("Dock thunk", data, false);
        }
    }

    /// <summary>A clamp's latch: a heavy metal knock (short low thump, a hard click, a few ringing steel partials) with a little air let out after.</summary>
    public static AudioClip ClampLatch
    {
        get
        {
            if (clampLatch != null) return clampLatch;
            int n = (int)(Rate * 0.55f);
            var data = new float[n];
            var rng = new System.Random(51);
            float[] ringHz = { 640f, 1710f, 2630f, 3890f }, ringDecay = { 14f, 20f, 26f, 34f }, ringAmp = { 0.26f, 0.18f, 0.1f, 0.06f };
            float lpA = 0f, lpB = 0f, phase = 0f, aA = OnePole(4500f), aB = OnePole(700f), hissLp = 0f, aH = OnePole(2200f), aOut = OnePole(6500f), outLp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                lpA += (white - lpA) * aA; lpB += (white - lpB) * aB;
                float click = (lpA - lpB) * 3.2f * Mathf.Exp(-t * 260f);
                phase += 2f * Mathf.PI * 68f * (1f + 0.25f * Mathf.Exp(-t * 30f)) / Rate;
                float thump = Mathf.Sin(phase) * Mathf.Exp(-t * 28f) * 0.9f;
                float ring = 0f;
                for (int k = 0; k < ringHz.Length; k++) ring += Mathf.Sin(2f * Mathf.PI * ringHz[k] * t) * Mathf.Exp(-t * ringDecay[k]) * ringAmp[k];
                hissLp += (white - hissLp) * aH;
                float air = t > 0.05f ? (white - hissLp) * 0.1f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.05f) / 0.4f)) : 0f;
                float v = (float)System.Math.Tanh((thump + click * 0.7f + ring) * 1.5f) * Mathf.Clamp01(t / 0.0004f) + air;
                outLp += (v - outLp) * aOut;
                data[i] = Mathf.Clamp(outLp, -1f, 1f) * 0.9f;
            }
            return clampLatch = Make("Clamp latch", data, false);
        }
    }

    /// <summary>A soft hydraulic hiss: band-passed noise that swells and fades over about half a second.</summary>
    public static AudioClip ClampHiss
    {
        get
        {
            if (clampHiss != null) return clampHiss;
            int n = (int)(Rate * 0.55f);
            var data = new float[n];
            var rng = new System.Random(52);
            float lp1 = 0f, lp2 = 0f, a1 = OnePole(5200f), a2 = OnePole(1300f);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate, u = t / 0.55f;
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp1 += (white - lp1) * a1; lp2 += (white - lp2) * a2;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.6f)) * (1f - u);
                data[i] = (lp1 - lp2) * 1.4f * env * 0.5f;
            }
            return clampHiss = Make("Clamp hiss", data, false);
        }
    }

    /// <summary>A loop of crumbling rock for the grinder: grains of grit in steady supply, lowpassed. Seamless (the tail is crossfaded into the head).</summary>
    public static AudioClip GrindCrunchLoop
    {
        get
        {
            if (grindCrunch != null) return grindCrunch;
            const int fade = 3200;
            int n = Rate * 2, total = n + fade;
            var raw = new float[total];
            var rng = new System.Random(61);
            float g = 0f, lp = 0f, lp2 = 0f, a = OnePole(1700f);
            for (int i = 0; i < total; i++)
            {
                float white = (float)rng.NextDouble() * 2f - 1f;
                if (rng.NextDouble() < 70.0 / Rate * 10f) g = 0.4f + (float)rng.NextDouble() * 0.6f;
                g *= 0.9955f;
                lp += (white * g - lp) * a; lp2 += (lp - lp2) * a;
                float low = Mathf.Sin(2f * Mathf.PI * 58f * i / Rate) * 0.12f;
                raw[i] = (float)System.Math.Tanh(lp2 * 5f + low);
            }
            return grindCrunch = Make("Grind crunch", Seamless(raw, n, fade), true);
        }
    }

    /// <summary>A loop of steel being cut for the grinder: a rasping, uneven saw buzz over a bright scrape.</summary>
    public static AudioClip GrindCutLoop
    {
        get
        {
            if (grindCut != null) return grindCut;
            const int fade = 3200;
            int n = Rate * 2, total = n + fade;
            var raw = new float[total];
            var rng = new System.Random(62);
            float lp = 0f, lp2 = 0f, a = OnePole(7000f), a2 = OnePole(1800f);
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                float white = (float)rng.NextDouble() * 2f - 1f;
                lp += (white - lp) * a; lp2 += (lp - lp2) * a2;
                float saw = 2f * ((t * 173f) % 1f) - 1f;
                float wobble = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 11f * t + 2f * Mathf.Sin(2f * Mathf.PI * 3f * t));
                raw[i] = (float)System.Math.Tanh((saw * 0.35f * wobble + (lp - lp2) * 2.2f) * 1.6f) * 0.6f;
            }
            return grindCut = Make("Grind cut", Seamless(raw, n, fade), true);
        }
    }

    /// <summary>The first n samples with the extra samples after n faded in over the start, so the loop's end meets its beginning.</summary>
    static float[] Seamless(float[] raw, int n, int fade)
    {
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = i < fade ? Mathf.Lerp(raw[n + i], raw[i], i / (float)fade) : raw[i];
        return data;
    }
}
