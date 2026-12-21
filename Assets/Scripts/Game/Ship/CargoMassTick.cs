using UnityEngine;

/// <summary>
/// Keeps a ship's Rigidbody in step with what its storage bays hold: a few times a second it asks ShipAssembly.RefreshCargo, which acts only when the
/// carried Mass has moved by more than half a percent (or 1 Mass). So a ship that grinds grows heavier and slower as its hold fills. Added by Ship to every ship.
/// </summary>
[DefaultExecutionOrder(50)]
public sealed class CargoMassTick : MonoBehaviour
{
    const float Interval = 0.25f;
    ShipAssembly assembly;
    float next;

    void Awake() { assembly = GetComponent<ShipAssembly>(); next = Random.value * Interval; }

    void FixedUpdate()
    {
        if (assembly == null || Time.time < next) return;
        next = Time.time + Interval;
        assembly.RefreshCargo();
    }
}
