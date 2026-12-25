using UnityEngine;

/// <summary>Sparks in the world for Juice: a burst every way, or a flat ring facing the camera. Drawn by ChargeFx's particles, which handle a floating-origin shift.</summary>
public static class JuiceSparks
{
    public static void Burst(Vector3 at, Color colour, int count, float speed, float seconds)
    {
        if (!Room(ref count, at)) return;
        for (int i = 0; i < count; i++)
            ChargeFx.Spark(at, Random.onUnitSphere * (speed * Random.Range(0.3f, 1f)), Random.Range(0.06f, 0.16f), seconds * Random.Range(0.5f, 1f), Bright(colour));
    }

    public static void Ring(Vector3 at, Color colour, int count, float speed, float seconds)
    {
        if (!Room(ref count, at)) return;
        Transform cam = Camera.main.transform;
        Vector3 out_ = (cam.position - at).normalized, side = Vector3.Cross(out_, cam.up).normalized, up = Vector3.Cross(side, out_);
        for (int i = 0; i < count; i++)
        {
            float a = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
            ChargeFx.Spark(at, (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * (speed * Random.Range(0.85f, 1.1f)), Random.Range(0.07f, 0.13f), seconds * Random.Range(0.7f, 1f), Bright(colour));
        }
    }

    /// <summary>None with Game feel off or too far away to be seen.</summary>
    static bool Room(ref int count, Vector3 at)
    {
        count = Mathf.RoundToInt(count * Mathf.Min(1.5f, Juice.Bounce));
        Camera cam = Camera.main;
        return count > 0 && cam != null && (cam.transform.position - at).sqrMagnitude < 400f * 400f;
    }

    static Color Bright(Color c) => new Color(c.r, c.g, c.b, 1f);
}
