using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Game feel: everything that answers the player with a bounce, a kick, a glow or a burst goes through here, so its strength is set in one place
/// (Settings > Graphics > Game feel). The motion comes from Feel's springs (More Mountains; JuiceRig, JuiceCamera are the only files that use it).
/// Callers say what happened (Docked, PartLost, Celebrate) and this decides how it feels. Camera kicks and screen glows only show in a game, never in the
/// main menu; the bounces of buttons and windows show everywhere. Nothing here changes the simulation: no forces, no slowed time.
/// </summary>
public static class Juice
{
    /// <summary>The settings (GameSettings keeps them): bounces and bursts, the camera's kicks and shakes (both 0 to 1.5), and bright full-screen flashes.</summary>
    public static float Bounce = 1f, Shake = 1f;
    public static bool Flashes = true;

    static JuiceRig rig;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Bounce = Shake = 1f; Flashes = true; rig = null; }

    static JuiceRig Rig
    {
        get
        {
            if (rig != null) return rig;
            var go = new GameObject("Juice");
            Object.DontDestroyOnLoad(go);
            return rig = go.AddComponent<JuiceRig>();
        }
    }

    public static bool InGame => SceneManager.GetActiveScene().name == SceneFlow.GameScene;

    // ------------------------------------------------------------------ the building blocks

    /// <summary>A bounce: the thing swells by about Amount of its size (negative: shrinks first) and springs back.</summary>
    public static void Punch(Transform t, float amount, float frequency = 4f, float damping = 0.35f)
    {
        if (t != null && Bounce > 0f && t.gameObject.activeInHierarchy) Rig.Punch(t, amount * Bounce, frequency, damping);
    }

    /// <summary>It springs into place from a little smaller.</summary>
    public static void PopIn(Transform t, float from = 0.93f)
    {
        if (t != null && Bounce > 0f && t.gameObject.activeInHierarchy) Rig.PopIn(t, (from - 1f) * Bounce);
    }

    /// <summary>Springs to a lasting size (1 is its own) and stays there until told otherwise: a button under the pointer.</summary>
    public static void Rest(Transform t, float scale)
    {
        if (t == null) return;
        if (Bounce <= 0f) scale = 1f;
        if (scale != 1f || rig != null) Rig.Rest(t, 1f + (scale - 1f) * Mathf.Min(1f, Bounce));
    }

    /// <summary>A glow round the screen's edge that swells and fades.</summary>
    public static void Edge(Color colour, float strength, float seconds)
    {
        if (Bounce > 0f && InGame) Rig.Edge(colour, Mathf.Clamp01(strength) * Mathf.Min(1f, Bounce) * (Flashes ? 1f : 0.5f), seconds);
    }

    /// <summary>The whole screen lights up for a moment. Nothing with Flashes off.</summary>
    public static void Flash(Color colour, float strength, float seconds)
    {
        if (Flashes && Bounce > 0f && InGame) Rig.Flash(colour, Mathf.Clamp01(strength) * Mathf.Min(1f, Bounce), seconds);
    }

    /// <summary>Tips the view by about these degrees (up, right, clockwise); it springs back.</summary>
    public static void Tilt(float up, float right, float roll)
    {
        if (Shake > 0f && InGame) JuiceCamera.Tilt(new Vector3(-up, right, -roll) * Shake);
    }

    /// <summary>Widens the view by about this many degrees (negative: narrows it) and springs back.</summary>
    public static void Zoom(float degrees)
    {
        if (Shake > 0f && InGame) JuiceCamera.Zoom(degrees * Shake);
    }

    // ------------------------------------------------------------------ what happened

    static bool Flown(Ship ship) => ship != null && ship.IsPiloted;
    static bool Flown(ShipAssembly ship) => ship != null && ship.TryGetComponent(out Ship s) && s.IsPiloted;

    /// <summary>How near the camera a place is: 1 close by, 0 at Far metres.</summary>
    static float Nearness(Vector3 point, float far)
    {
        Camera cam = Camera.main;
        return cam == null ? 0f : 1f - Mathf.Clamp01(Vector3.Distance(cam.transform.position, point) / far);
    }

    public static void WindowOpened(Transform window) { PopIn(window); GameSounds.Interface(GameSounds.WindowOpen, 0.7f); }

    public static void Docked(Vector3 face, bool withFlown)
    {
        CameraShake.KickFrom(face, 0.16f, 0.4f, 30f, 200f);
        JuiceSparks.Ring(face, Ui.Accent, 14, 5f, 0.5f);
        if (!withFlown) return;
        Tilt(-0.7f, 0f, Random.value < 0.5f ? 0.6f : -0.6f);
        Edge(Ui.Accent, 0.35f, 0.7f);
    }

    public static void Anchored(Ship ship, bool on)
    {
        Vector3 at = ship.Grinder != null ? ship.Grinder.transform.position : ship.transform.position;
        if (on) GameSounds.At(GameSounds.Anchor, at);
        CameraShake.KickFrom(at, on ? 0.14f : 0.05f, 0.35f, 30f, 150f);
        if (on) JuiceSparks.Ring(at, Ui.Amber, 18, 7f, 0.6f);
        if (on && Flown(ship)) Tilt(-0.9f, 0f, 0f);
    }

    /// <summary>A part finished by the builder drones: the wrench, and a small ring of sparks as large as the part.</summary>
    public static void PartBuilt(ShipAssembly ship, ShipPart part)
    {
        Vector3 at = ship.transform.TransformPoint(part.Center.ToVector3());
        GameSounds.At(GameSounds.PartBuilt, at, 1f, Random.Range(0.95f, 1.06f));
        float size = Mathf.Max(1f, part.Footprint.ToVector3().magnitude * 0.5f);
        JuiceSparks.Ring(at, Ui.Accent, 10 + Mathf.RoundToInt(size * 2f), 1.5f + size * 1.6f, 0.55f);
        if (Flown(ship)) CameraShake.KickFrom(at, 0.03f, 0.15f, 30f, 80f);
    }

    public static void PartLost(ShipAssembly ship, Vector3 at)
    {
        JuiceSparks.Burst(at, Ui.Amber, 26, 14f, 0.9f);
        CameraShake.KickFrom(at, 0.4f, 0.7f, 30f, 200f);
        if (!Flown(ship)) return;
        Edge(Ui.Bad, 0.95f, 1.3f);
        Flash(new Color(1f, 0.75f, 0.6f), 0.28f, 0.22f);
        Tilt(Random.Range(-2f, 2f), Random.Range(-2f, 2f), Random.Range(-3f, 3f));
        Zoom(4f);
    }

    /// <summary>A collision of a ship at a point (strength 0 to 1): the view is thrown the way the hit went.</summary>
    public static void Crash(Vector3 point, float strength, Vector3 velocity)
    {
        float near = Nearness(point, 150f);
        if (near <= 0f) return;
        CameraShake.Kick((0.05f + 0.3f * strength) * near, 0.25f + 0.3f * strength);
        JuiceSparks.Burst(point, Ui.Amber, 6 + Mathf.RoundToInt(18f * strength), 4f + 10f * strength, 0.6f);
        Camera cam = Camera.main;
        Vector3 way = cam != null && velocity.sqrMagnitude > 0.01f ? cam.transform.InverseTransformDirection(velocity.normalized) : Vector3.zero;
        float kick = (0.5f + 2.5f * strength) * near;
        Tilt(way.y * kick, way.x * kick, way.x * kick * 0.7f);
        if (strength > 0.3f && near > 0.5f) Edge(Ui.Amber, 0.6f * strength, 0.6f);
    }

    /// <summary>A warning (low power, too hot): the edge glows twice, over the bar's own words.</summary>
    public static void Warning(Color colour, float strength)
    {
        if (Bounce > 0f && InGame) Rig.Pulse(colour, 0.6f * strength * Mathf.Min(1f, Bounce), 0.75f, 2);
    }

    /// <summary>Something won (a goal, a job, an engine section): confetti from the toast, a glow and a small breath of the view.</summary>
    public static void Celebrate(float size, Color colour)
    {
        if (!InGame || Bounce <= 0f) return;
        Rig.Confetti(Mathf.RoundToInt(Mathf.Lerp(16f, 70f, size) * Mathf.Min(1.3f, Bounce)), colour, 0.6f + 0.6f * size);
        Edge(colour, 0.3f + 0.35f * size, 1f + size);
        Zoom(-1f - 1.5f * size);
    }

    /// <summary>A gun's kick on the flown ship: the muzzle climbs and the view widens for a moment.</summary>
    public static void Recoil(Ship ship, float strength)
    {
        if (!Flown(ship)) return;
        Tilt(0.9f * strength, Random.Range(-0.25f, 0.25f) * strength, 0f);
        Zoom(2.2f * strength);
    }

    /// <summary>A rock parted along a cut.</summary>
    public static void Split(Vector3 at)
    {
        float near = Nearness(at, 200f);
        if (near <= 0f) return;
        Zoom(2.5f * near);
        Tilt(0f, 0f, (Random.value < 0.5f ? 1f : -1f) * 1.2f * near);
        Flash(new Color(0.75f, 0.92f, 1f), 0.1f * near, 0.18f);
    }

    /// <summary>Clamps or a beam took hold, or let go.</summary>
    public static void Grip(Ship ship, bool on)
    {
        if (!Flown(ship)) return;
        Tilt(on ? -0.45f : 0.3f, 0f, 0f);
        Zoom(on ? -1f : 0.8f);
    }

    /// <summary>The hyperdrive lets go of its charge (Out: comes back to normal speed).</summary>
    public static void Jump(Ship ship, bool arriving)
    {
        if (!Flown(ship)) return;
        Zoom(arriving ? -9f : 14f);
        Edge(Ui.Accent, 0.8f, arriving ? 0.9f : 1.3f);
        Flash(new Color(0.7f, 0.9f, 1f), arriving ? 0.16f : 0.3f, 0.35f);
    }

    /// <summary>Lightning in a gas giant's clouds, before its thunder.</summary>
    public static void Lightning(float strength)
    {
        if (strength <= 0.02f || !InGame || Bounce <= 0f) return;
        if (Flashes) Rig.Flicker(new Color(0.78f, 0.86f, 1f), 0.3f * strength * Mathf.Min(1f, Bounce));
        CameraShake.Kick(0.05f * strength, 1.6f);
    }

    public static void SunStage(int stage)
    {
        float weight = Mathf.Clamp01(0.4f + 0.12f * stage);
        CameraShake.Kick(0.12f * weight, 3.5f);
        Edge(stage >= 4 ? Ui.Bad : Ui.Amber, weight, 4f);
        Zoom(3f * weight);
    }

    public static void FlareStrikes(float power)
    {
        CameraShake.Kick(0.05f + 0.25f * power, 2.5f);
        Edge(Ui.Amber, 0.4f + 0.6f * power, 3f);
        Flash(new Color(1f, 0.86f, 0.6f), 0.45f * power, 0.9f);
        Zoom(5f * power);
    }

    /// <summary>The hold has no room left.</summary>
    public static void HoldFull()
    {
        if (HudStrip.Instance != null) Punch(HudStrip.Instance.HoldText.transform, 0.35f);
        Edge(Ui.Amber, 0.3f, 0.6f);
    }
}
