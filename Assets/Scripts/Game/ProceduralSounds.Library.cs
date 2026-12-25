using UnityEngine;

/// <summary>
/// Synthesized candidates for the Noise Library (Assets/Scenes/NoiseLibrary.unity), made only where the owned sound packs had too few matches
/// (AGENTS.md: sounds come from assets first). By name, so the library can list them next to the imported clips.
/// </summary>
public static partial class ProceduralSounds
{
    static readonly System.Collections.Generic.Dictionary<string, AudioClip> library = new System.Collections.Generic.Dictionary<string, AudioClip>();

    /// <summary>A synthesized candidate by name (see the switch), or null for an unknown name. Made once and kept.</summary>
    public static AudioClip Library(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (library.TryGetValue(name, out AudioClip clip) && clip != null) return clip;
        float[] data;
        switch (name)
        {
            // The game's own sounds today, so they can be compared with the candidates.
            case "SonarPing": return SonarPing;
            case "SonarEcho": return SonarEcho;
            case "GrindCrunch": return GrindCrunchLoop;
            case "GrindCut": return GrindCutLoop;
            case "SliceCrack": return SliceCrack;
            case "DockThunk": return DockThunk;
            // Sonar candidates.
            case "SonarDeep": data = Sonar(3.4f, 760f, 0.22f, 9f, 2.8f, new[] { 0.36f, 0.74f, 1.15f, 1.6f }, new[] { 0.42f, 0.25f, 0.13f, 0.06f }, 0.6f); break;
            case "SonarTwin": data = Twin(Sonar(2.6f, 1180f, 0.12f, 18f, 5f, new[] { 0.3f, 0.62f }, new[] { 0.3f, 0.14f }, 0.5f), 0.17f, 0.7f); break;
            case "SonarGlass": data = Bell(2.2f, 1900f, new[] { 1f, 2.76f, 5.4f, 8.93f }, new[] { 1f, 0.42f, 0.2f, 0.08f }, new[] { 3.2f, 5.5f, 9f, 14f }, 0.45f); break;
            case "SonarChirp": data = Sonar(2.5f, 1500f, 0.85f, 3.2f, 3.6f, new[] { 0.32f, 0.66f }, new[] { 0.32f, 0.15f }, 0.55f); break;
            default: return null;
        }
        clip = Make(name, data, false);
        library[name] = clip;
        return clip;
    }

    /// <summary>The same pulse twice, the second <paramref name="gap"/> seconds later at <paramref name="second"/> of the volume.</summary>
    static float[] Twin(float[] one, float gap, float second)
    {
        int off = (int)(gap * Rate);
        var data = new float[one.Length + off];
        for (int i = 0; i < one.Length; i++) { data[i] += one[i]; data[i + off] += one[i] * second; }
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
        return data;
    }

    /// <summary>A struck bell: inharmonic sine partials, each with its own decay, and a soft attack.</summary>
    static float[] Bell(float seconds, float hz, float[] ratio, float[] amp, float[] decay, float gain)
    {
        int n = (int)(Rate * seconds);
        var data = new float[n];
        float norm = 0f;
        foreach (float a in amp) norm += a;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, v = 0f;
            for (int p = 0; p < ratio.Length; p++) v += Mathf.Sin(2f * Mathf.PI * hz * ratio[p] * t) * amp[p] * Mathf.Exp(-t * decay[p]);
            data[i] = v / norm * Mathf.Clamp01(t / 0.004f) * gain;
        }
        return data;
    }
}
