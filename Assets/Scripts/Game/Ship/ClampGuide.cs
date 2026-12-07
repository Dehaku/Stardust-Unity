using UnityEngine;

/// <summary>
/// One mooring clamp's guide beam as drawn: a thin line out of the clamp's face and a small ring where it lands. The two LineRenderers
/// are made once, with the clamp, and only moved and tinted after that (no per-frame allocation, no shadows). MooringClamps does the
/// raycasting and tells it the result through Set; Draw places it on the ship each frame, so it follows the ship between casts.
/// </summary>
public sealed class ClampGuide
{
    const int RingPoints = 14;
    static readonly Color Clear = new Color(0.62f, 0.75f, 0.9f, 0.4f);
    static readonly Color Other = new Color(1f, 0.68f, 0.18f, 0.8f);
    static readonly Color Near = new Color(0.25f, 1f, 0.4f, 1f);
    static readonly Color Far = new Color(0.78f, 0.95f, 0.22f, 0.85f);

    readonly Vector3 localOrigin, localDirection;
    readonly GameObject root;
    readonly LineRenderer beam, ring;
    readonly Transform ringTransform;
    Vector3 localNormal;
    float length;
    bool hit, shown;
    ClampBeamTint tint = (ClampBeamTint)(-1);

    /// <summary>The beam has been cast since it was last hidden, so Draw has something to show.</summary>
    public bool Valid { get; private set; }

    public ClampGuide(Transform ship, ShipPart clamp, Material material, float width, float markerRadius)
    {
        Vec3 o = ClampBeam.Origin(clamp), d = ClampBeam.Direction(clamp);
        localOrigin = new Vector3(o.X, o.Y, o.Z);
        localDirection = new Vector3(d.X, d.Y, d.Z);
        root = new GameObject("Clamp guide beam");
        root.transform.SetParent(ship, false);
        beam = Line(root, material, 2, width, true);
        var ringObject = new GameObject("Hit marker");
        ringObject.transform.SetParent(root.transform, false);
        ringTransform = ringObject.transform;
        ring = Line(ringObject, material, RingPoints, width, false);
        ring.loop = true;
        for (int i = 0; i < RingPoints; i++)
        {
            float a = i * Mathf.PI * 2f / RingPoints;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * markerRadius, Mathf.Sin(a) * markerRadius, 0f));
        }
    }

    static LineRenderer Line(GameObject go, Material material, int points, float width, bool worldSpace)
    {
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = worldSpace;
        line.positionCount = points;
        line.startWidth = line.endWidth = width;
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

    /// <summary>Where the beam starts and which way it points, in the ship's frame, for the raycast.</summary>
    public Vector3 LocalOrigin => localOrigin;
    public Vector3 LocalDirection => localDirection;

    /// <summary>Records a cast: whether it hit, how far from the face, what colour class, and the surface normal it hit in the ship's frame.</summary>
    public void Set(bool didHit, float hitDistance, ClampBeamTint newTint, Vector3 normalInShipFrame)
    {
        hit = didHit;
        length = ClampBeam.Length(didHit, hitDistance);
        localNormal = normalInShipFrame.sqrMagnitude > 1e-6f ? normalInShipFrame : -localDirection;
        if (newTint != tint)
        {
            tint = newTint;
            Color c = tint == ClampBeamTint.BodyNear ? Near : tint == ClampBeamTint.BodyFar ? Far : tint == ClampBeamTint.Other ? Other : Clear;
            Color tail = c;
            tail.a *= 0.35f; // fades in from the clamp
            beam.startColor = tail;
            beam.endColor = c;
            ring.startColor = ring.endColor = c;
        }
        Valid = true;
    }

    /// <summary>Puts the beam and ring where the last cast says, on the ship as it is now.</summary>
    public void Draw(Transform ship)
    {
        Vector3 origin = ship.TransformPoint(localOrigin);
        Vector3 end = origin + ship.TransformDirection(localDirection) * length;
        beam.SetPosition(0, origin);
        beam.SetPosition(1, end);
        if (!shown) { beam.enabled = true; shown = true; }
        if (ring.enabled != hit) ring.enabled = hit;
        if (hit) ringTransform.SetPositionAndRotation(end, Quaternion.LookRotation(ship.TransformDirection(localNormal)));
    }

    /// <summary>Hides the beam, and forgets the cast: it has to be cast again before it shows.</summary>
    public void Hide()
    {
        Valid = false;
        if (!shown) return;
        shown = false;
        beam.enabled = false;
        ring.enabled = false;
    }

    public void Destroy()
    {
        if (root != null) Object.Destroy(root);
    }
}
