using UnityEngine;

/// <summary>
/// The look of a cargo bay's door (made by Stardust/Build Game Scene on the bay's part prefab): two halves that retract into the bay's
/// side walls, and the collider that stops bodies while the door is shut. CargoBays drives it from the door's state. Its halves are
/// pivots at the outer edge of each half, so scaling them along X shrinks each toward its wall.
/// </summary>
public class CargoDoorView : MonoBehaviour
{
    const float ClosedScale = 1f, OpenScale = 0.001f;

    [Tooltip("The left door half's pivot, at the half's outer edge (on the bay's own -X side).")]
    [SerializeField] Transform leftHalf;
    [Tooltip("The right door half's pivot, at the half's outer edge (on the bay's own +X side).")]
    [SerializeField] Transform rightHalf;
    [Tooltip("Blocks bodies while the doors are closed.")]
    [SerializeField] Collider doorCollider;

    float shown = -1f;

    /// <summary>Draws the doors this far open, 0 (closed) to 1 (open).</summary>
    public void SetOpen(float open)
    {
        open = Mathf.Clamp01(open);
        if (Mathf.Approximately(open, shown)) return;
        shown = open;
        float scale = Mathf.Lerp(ClosedScale, OpenScale, Mathf.SmoothStep(0f, 1f, open));
        if (leftHalf != null) leftHalf.localScale = new Vector3(scale, 1f, 1f);
        if (rightHalf != null) rightHalf.localScale = new Vector3(scale, 1f, 1f);
    }

    /// <summary>Whether the door's collider blocks bodies.</summary>
    public void SetBlocking(bool on)
    {
        if (doorCollider != null && doorCollider.enabled != on) doorCollider.enabled = on;
    }
}
