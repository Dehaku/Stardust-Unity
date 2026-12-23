using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Laser cutter as a beacon (ENDGAME.md): once the engine site has the Planet laser, pressing the tool's key again goes from the ship's own beam to
/// calling the planet's laser down on the same line, then to dicing with it (once that is built), then puts the tool away. A beacon marks bodies much
/// farther off, uses no power and makes no heat; a click calls the laser (PlanetLaser does the cutting).
/// </summary>
public partial class LaserCutter
{
    enum Mode { Beam, Planet, Dice }

    Mode mode;
    readonly List<LaserPlaneView> diceViews = new List<LaserPlaneView>();
    readonly List<(Vector3 point, Vector3 normal)> dicePlanes = new List<(Vector3, Vector3)>();
    AsteroidBody diceBody;
    float dicePlanned = -10f;

    /// <summary>The tool calls the planet's laser instead of firing its own beam.</summary>
    public bool IsBeacon => Selected && mode != Mode.Beam;
    /// <summary>The beam's glowing material and its hum, for the planet's laser when it isn't called with a beacon.</summary>
    public Material Glow => glowMaterial;
    public AudioClip Hum => humLoop;
    float AimRange => IsBeacon ? PlanetLaserRules.BeaconRange : range;

    /// <summary>The tool's key was pressed with it in hand: goes to the next thing it can do, or answers false when there is none (then it is put away).</summary>
    public bool NextMode()
    {
        if (mode == Mode.Beam && PlanetLaser.Built) mode = Mode.Planet;
        else if (mode == Mode.Planet && PlanetLaser.CanDice) mode = Mode.Dice;
        else { mode = Mode.Beam; return false; }
        foreach (LaserBeam b in beams) b.Reset();
        nextStatus = 0f;
        return true;
    }

    /// <summary>What pressing the tool's key does next, for the tool's line.</summary>
    public static string KeyHintOf(ShipTools tools) => tools.TryGetComponent(out LaserCutter cutter) ? cutter.KeyHint : "put away";
    string KeyHint => mode == Mode.Beam && PlanetLaser.Built ? "planet laser" : mode == Mode.Planet && PlanetLaser.CanDice ? "dicing" : "put away";

    /// <summary>The first beam with a body on it.</summary>
    LaserBeam MarkedBeam()
    {
        foreach (LaserBeam b in beams) if (b.Body != null) return b;
        return null;
    }

    static Vector3 LocalDirectionOn(LaserBeam b, Transform ship) => b.Body.transform.InverseTransformDirection(ship.TransformDirection(b.LocalDirection)).normalized;

    void UpdateBeacon()
    {
        if (!IsBeacon) { mode = Selected ? mode : Mode.Beam; HideDice(); return; }
        LaserBeam b = MarkedBeam();
        PlanetLaser laser = PlanetLaser.Active;
        if (tools.FirePressed && laser != null)
        {
            string why = b == null ? "No body marked" : laser.Fire(b.Body, b.HitLocal, b.Body.transform.InverseTransformDirection(transform.TransformDirection(b.LocalNormal)).normalized, LocalDirectionOn(b, transform), mode == Mode.Dice, glowMaterial, humLoop);
            if (why != null) assembly?.Announce(why);
            else if (lineUpClip != null) oneShot.PlayOneShot(lineUpClip, oneShotVolume * SoundLevels.Of(lineUpClip));
        }
        if (mode != Mode.Dice || b == null || laser == null || laser.Busy) { HideDice(); return; }
        if (diceBody != b.Body || Time.time - dicePlanned > 0.3f)
        {
            diceBody = b.Body;
            dicePlanned = Time.time;
            if (!b.Body.Settled || !PlanetLaser.PlanDice(b.Body, b.Body.transform.InverseTransformDirection(transform.TransformDirection(b.LocalNormal)), LocalDirectionOn(b, transform), dicePlanes)) dicePlanes.Clear();
        }
        float radius = BodyRadius(b.Body) / Mathf.Max(1e-4f, b.Body.transform.lossyScale.x);
        for (int i = 0; i < dicePlanes.Count; i++)
        {
            while (diceViews.Count <= i) diceViews.Add(new LaserPlaneView($"Dice plane {diceViews.Count}", glowMaterial, viewParent));
            var look = new LaserPlaneView.Look { Disc = previewColor, Burned = scarColor, Rest = outlineColor, Pin = Color.clear };
            diceViews[i].Show(b.Body.transform, dicePlanes[i].point, dicePlanes[i].normal, null, 0f, 0f, look, radius);
        }
        for (int i = dicePlanes.Count; i < diceViews.Count; i++) diceViews[i].Hide();
    }

    void HideDice() { foreach (LaserPlaneView v in diceViews) v.Hide(); }

    void DestroyDice() { foreach (LaserPlaneView v in diceViews) v.Destroy(); diceViews.Clear(); }

    string BeaconStatus()
    {
        PlanetLaser laser = PlanetLaser.Active;
        LaserBeam b = MarkedBeam();
        string head = mode == Mode.Dice ? "<b>PLANET LASER: DICING</b>" : "<b>PLANET LASER</b>";
        if (laser == null) return head;
        if (laser.Busy) return head + $"   <color={Good}>{laser.Progress}</color>";
        string why = laser.Refusal(b != null ? b.Body : null, mode == Mode.Dice);
        if (b == null) return head + $"   <color={Dim}>Aim at a body, up to {PlanetLaserRules.BeaconRange:N0} m.</color>";
        if (why != null) return head + $"   <color={Warn}>{why}</color>";
        return head + $"   <color={Good}>Click to {(mode == Mode.Dice ? "cut it 3 x 3" : "cut along the plane")}</color>";
    }

    /// <summary>A Laser cutter's panel in the beacon's part: what pressing its key again does.</summary>
    void DescribeBeacon(PartPanel panel) => panel.Readout("Planet laser", () => !PlanetLaser.Built ? "Not built" : PlanetLaser.CanDice ? "Cut or dice: press the tool's key again" : "Cut: press the tool's key again");
}
