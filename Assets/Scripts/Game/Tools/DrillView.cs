using UnityEngine;

/// <summary>
/// The look of a working Mining Drill: its bit spins and a glow around the tip brightens while it takes rock (DrillWork sets the level every
/// frame). Everything is local to the part, so a shift of the floating origin changes nothing. Made by Stardust/Build Game Scene.
/// </summary>
public class DrillView : MonoBehaviour
{
    [SerializeField] Transform bit;
    [SerializeField] Renderer glow;
    [Tooltip("The faint dome of the dampener field ahead of the face (DrillDampener sets its level).")]
    [SerializeField] Renderer field;
    [SerializeField, ColorUsage(true, false)] Color fieldColor = new Color(0.45f, 0.8f, 1f, 0.1f);
    [Tooltip("Degrees a second the bit turns at full work.")]
    [SerializeField] float spinSpeed = 900f;
    [SerializeField, ColorUsage(false, true)] Color glowColor = new Color(1f, 0.55f, 0.15f) * 2.5f;

    MaterialPropertyBlock block;
    float spin;
    static readonly int Emission = Shader.PropertyToID("_EmissionColor");

    /// <summary>Level 0 to 1: how strongly the dampener field is acting on a body now. Local to the part, so nothing here cares about the origin.</summary>
    public void SetField(float level)
    {
        if (field == null) return;
        bool show = level > 0.01f;
        if (field.enabled != show) field.enabled = show;
        if (!show) return;
        block ??= new MaterialPropertyBlock();
        field.GetPropertyBlock(block);
        Color c = fieldColor; c.a *= level;
        block.SetColor("_BaseColor", c);
        block.SetColor("_Color", c);
        field.SetPropertyBlock(block);
    }

    /// <summary>The bit's tip now (where the glow is), and the way it points.</summary>
    public Vector3 Tip => glow != null ? glow.transform.position : transform.position + transform.forward * 0.5f;
    public Vector3 Facing => bit != null ? bit.forward : transform.forward;

    /// <summary>Level 0 to 1: how hard the drill is working.</summary>
    public void SetWorking(float level, bool taking)
    {
        if (bit != null && level > 0.001f)
        {
            spin = (spin + spinSpeed * level * Time.deltaTime) % 360f;
            bit.localRotation = Quaternion.Euler(0f, 0f, spin);
        }
        if (glow == null) return;
        bool show = level > 0.01f;
        if (glow.enabled != show) glow.enabled = show;
        if (!show) return;
        block ??= new MaterialPropertyBlock();
        glow.GetPropertyBlock(block);
        block.SetColor(Emission, glowColor * level * (taking ? 1f : 0.6f));
        glow.SetPropertyBlock(block);
    }
}
