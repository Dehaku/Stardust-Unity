using UnityEngine;

/// <summary>
/// The Sensor Array's beam as drawn (like a mooring clamp's guide beam, ClampGuide): a soft teal line from the dish to the point it reads, widening on the way,
/// and a small ring lying on the rock there. Two LineRenderers made once and placed from this frame's positions, so a floating-origin shift needs nothing.
/// SensorArray draws it while it reads a body.
/// </summary>
public sealed class SensorBeam
{
    const int RingPoints = 20;
    const float StartWidth = 0.09f, WidthPerMetre = 0.006f, RingRadius = 0.3f, RingPerMetre = 0.007f;
    /// <summary>The sensor's colour, on its beam and on the HUD's mark and card.</summary>
    public static readonly Color Tint = new Color(0.35f, 1f, 0.82f);

    readonly GameObject root;
    readonly LineRenderer beam, ring;
    readonly Transform ringTransform;
    readonly Material own; // made here when there was none to share
    bool shown;

    public SensorBeam(Transform ship, Material material)
    {
        if (material == null)
        {
            Shader shader = Shader.Find("Sprites/Default"); // unlit, takes the line's colours
            if (shader != null) material = own = new Material(shader) { hideFlags = HideFlags.DontSave };
        }
        root = new GameObject("Sensor beam");
        root.transform.SetParent(ship, false);
        beam = Line(root, material, 2, true);
        beam.startColor = new Color(Tint.r, Tint.g, Tint.b, 0.4f);
        beam.endColor = new Color(Tint.r, Tint.g, Tint.b, 0.8f);
        var ringObject = new GameObject("Read marker");
        ringObject.transform.SetParent(root.transform, false);
        ringTransform = ringObject.transform;
        ring = Line(ringObject, material, RingPoints, false);
        ring.loop = true;
        ring.startColor = ring.endColor = new Color(Tint.r, Tint.g, Tint.b, 0.9f);
        for (int i = 0; i < RingPoints; i++)
        {
            float a = i * Mathf.PI * 2f / RingPoints;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
        }
    }

    static LineRenderer Line(GameObject go, Material material, int points, bool worldSpace)
    {
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = worldSpace;
        line.positionCount = points;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        line.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        line.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        line.enabled = false;
        return line;
    }

    /// <summary>Draws it this frame, from the dish to the point read, with the rock's normal there.</summary>
    public void Draw(Vector3 from, Vector3 to, Vector3 normal)
    {
        if (root == null) return;
        float length = Vector3.Distance(from, to), width = StartWidth + WidthPerMetre * length;
        beam.SetPosition(0, from);
        beam.SetPosition(1, to);
        beam.startWidth = StartWidth;
        beam.endWidth = width;
        ring.startWidth = ring.endWidth = width * 0.6f;
        // Just off the rock, breathing slowly: it is at work.
        float radius = (RingRadius + RingPerMetre * length) * (1f + 0.12f * Mathf.Sin(Time.time * 4f));
        ringTransform.SetPositionAndRotation(to + normal * 0.08f, Quaternion.LookRotation(normal));
        ringTransform.localScale = new Vector3(radius, radius, radius);
        if (!shown) { shown = true; beam.enabled = ring.enabled = true; }
    }

    public void Hide()
    {
        if (!shown) return;
        shown = false;
        if (root != null) beam.enabled = ring.enabled = false;
    }

    public void Destroy()
    {
        if (root != null) Object.Destroy(root);
        if (own != null) Object.Destroy(own);
    }
}
