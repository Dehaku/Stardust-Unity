using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// The heat panel (bottom right, above the fuel panel; flight and build mode): whether the radiators are on (N), the part closest to its
/// shutdown temperature with that temperature against its limit as a bar, what the radiators are shedding, and the parts that have shut
/// down for being too hot. The ship's heat notices (radiators switched, parts shutting down) show as the HUD's notice line.
/// While the heat overlay is on (O) a legend (a gradient from ambient to shutdown) shows at the bottom, and hovering a part with the mouse
/// shows a tooltip beside the cursor with its temperature, shutdown and restart temperatures, the heat it makes and sheds and what it holds.
/// </summary>
public partial class GameHud
{
    [Header("Heat")]
    [Tooltip("The heat panel: bottom right, above the fuel panel.")]
    [SerializeField] RectTransform heatPanel;
    [SerializeField] TMP_Text heatTitle;
    [Tooltip("The hottest part's bar: its right anchor is how far it is from ambient toward its shutdown temperature.")]
    [SerializeField] RectTransform heatFill;
    [SerializeField] Image heatFillImage;
    [SerializeField] TMP_Text heatDetail;
    [Tooltip("The legend shown while the heat overlay is on, in flight and in build mode (the heat panel itself is hidden while building).")]
    [SerializeField] RectTransform heatLegend;
    [SerializeField] TMP_Text heatLegendText;
    [Tooltip("The tooltip for the part under the mouse while the heat overlay is on. It is not a movable panel.")]
    [SerializeField] RectTransform heatTip;
    [SerializeField] TMP_Text heatTipText;

    readonly StringBuilder heatSb = new StringBuilder(160);
    readonly StringBuilder heatSb2 = new StringBuilder(256);
    readonly int[] shutdownByKind = new int[PartDef.All.Count];
    readonly StringBuilder heatTipSb = new StringBuilder(384);
    readonly RaycastHit[] heatTipHits = new RaycastHit[64];
    ShipHeat heat;
    float heatStamp = -1f, heatTipStamp = -1f;
    ShipPart heatTipPart;

    /// <summary>The farthest the tooltip's ray looks for a part, in metres.</summary>
    const float HeatTipReach = 500f;

    partial void UpdateHeat(PlayerState state)
    {
        if (heatPanel == null) return;
        if (heat == null && ship != null)
        {
            heat = ship.GetComponent<ShipHeat>();
            if (heat != null) heat.Notice += OnNotice;
        }
        ShipThermal thermal = heat != null ? heat.Thermal : null;
        UpdateHeatLegend();
        EnsureHeatTipLate();
        bool show = thermal != null && thermal.Hottest != null && !(build != null && build.Active); // the build stats panel stands here
        heatPanel.gameObject.SetActive(show);
        if (!show || Time.unscaledTime - heatStamp < 0.1f) return;
        heatStamp = Time.unscaledTime;

        ShipPart hottest = thermal.Hottest;
        float limit = PartHeat.ShutdownC(hottest.Kind);
        float fraction = thermal.Fraction(hottest);
        Color tint = fraction >= 0.85f ? alert : fraction >= 0.6f ? Color.Lerp(alert, accent, 0.4f) : accent;

        heatSb.Clear();
        heatSb.Append("<size=70%><color=#7B8794>HEAT</color></size>  <b><color=#").Append(Hex(heat.RadiatorsOn ? good : alert)).Append(">Radiators ")
              .Append(heat.RadiatorsOn ? "ON" : "OFF").Append("</color></b>  <size=70%><color=#7B8794>N</color></size>")
              .Append("   <size=70%><color=#").Append(ShipHeat.View != HeatView.Off ? Hex(accent) : "7B8794").Append(">O view ").Append(HeatViews.Name(ShipHeat.View)).Append("</color></size>");
        Put(heatTitle, heatSb);
        if (heatFill != null) heatFill.anchorMax = new Vector2(fraction, 1f);
        if (heatFillImage != null) heatFillImage.color = tint;

        heatSb2.Clear();
        heatSb2.Append(hottest.Label).Append("  <color=#").Append(Hex(tint)).Append("><b>").Append(Mathf.RoundToInt(thermal.HottestC)).Append("</b></color> / ")
               .Append(Mathf.RoundToInt(limit)).Append(" <size=80%>°C</size>");
        if (thermal.RadiatorCount == 0) heatSb2.Append("\n<color=#").Append(Hex(alert)).Append(">No radiator sees space</color>");
        else if (heat.RadiatorsOn) heatSb2.Append("\n<size=80%>Shedding ").Append(thermal.RadiatedKW.ToString("0", Culture)).Append(" kW</size>");
        else heatSb2.Append("\n<size=80%><color=#").Append(Hex(alert)).Append(">Nothing is shedding heat</color></size>");
        if (heat.EnvironmentC > PartHeat.AmbientC + 5f && heat.HeatSource != null)
        {
            // Near a star: how hot the space is and how much of it the ship is taking in (BodyEnvelope).
            Color sunTint = heat.EnvironmentC >= BodyEnvelope.HardC ? alert : Color.Lerp(accent, alert, 0.4f);
            heatSb2.Append("\n<size=80%>").Append(heat.HeatSource).Append(" <color=#").Append(Hex(sunTint)).Append("><b>")
                   .Append(Mathf.RoundToInt(heat.EnvironmentC)).Append(" °C</b></color>  taking in ")
                   .Append(thermal.SunTotalKW.ToString("0", Culture)).Append(" kW</size>");
        }
        if (thermal.ShutdownCount > 0)
        {
            System.Array.Clear(shutdownByKind, 0, shutdownByKind.Length);
            foreach (ShipPart p in thermal.Parts) if (thermal.IsShutdown(p)) shutdownByKind[(int)p.Kind]++;
            heatSb2.Append("\n<color=#").Append(Hex(alert)).Append("><b>").Append(thermal.ShutdownCount).Append(" SHUT DOWN:</b> ");
            bool first = true;
            for (int k = 0; k < shutdownByKind.Length; k++)
            {
                if (shutdownByKind[k] == 0) continue;
                heatSb2.Append(first ? "" : ", ").Append(PartDef.Of((PartKind)k).Name.ToLowerInvariant());
                if (shutdownByKind[k] > 1) heatSb2.Append(" x").Append(shutdownByKind[k]);
                first = false;
            }
            heatSb2.Append("</color>");
        }
        Put(heatDetail, heatSb2);
    }

    // ------------------------------------------------------------------ the overlay's legend and tooltip

    /// <summary>The legend (its gradient is made by the scene builder) shows while the overlay is on; its text says how to turn it off.</summary>
    void UpdateHeatLegend()
    {
        if (heatLegend == null) return;
        bool on = heat != null && heat.OverlayOn;
        if (heatLegend.gameObject.activeSelf != on) heatLegend.gameObject.SetActive(on);
        if (on && heatLegendText != null && heatLegendText.text.Length == 0) heatLegendText.text = "<b>[M] overlay ON</b>";
    }

    HeatTipLate heatTipLate;

    /// <summary>The tooltip is placed once the camera has its final pose for the frame (see HeatTipLate), not here, before the camera has moved.</summary>
    void EnsureHeatTipLate()
    {
        if (heatTipLate != null) return;
        heatTipLate = gameObject.AddComponent<HeatTipLate>();
        heatTipLate.Hud = this;
    }

    /// <summary>Called by HeatTipLate after the camera has moved (and CameraShake has shaken it).</summary>
    internal void LateHeatTip() => UpdateHeatTip(heat != null ? heat.Thermal : null);

    /// <summary>
    /// The tooltip: while the overlay is on and the mouse is over a part of the ship (and not over a HUD panel, and the right button isn't
    /// steering), shows that part's heat numbers beside the cursor, kept on the screen. Reads only; it never takes a click.
    /// </summary>
    void UpdateHeatTip(ShipThermal thermal)
    {
        if (heatTip == null) return;
        Mouse mouse = Mouse.current;
        ShipPart part = null;
        Vector2 pointer = Vector2.zero;
        if (heat != null && heat.OverlayOn && thermal != null && mouse != null && !HudArranger.Arranging && !mouse.rightButton.isPressed && !PartPanels.PointerOver)
        {
            pointer = mouse.position.ReadValue();
            if (!PointerOverHudPanel(pointer)) part = PartUnderPointer(pointer);
        }
        if (part == null)
        {
            if (heatTip.gameObject.activeSelf) heatTip.gameObject.SetActive(false);
            heatTipPart = null;
            return;
        }

        if (!heatTip.gameObject.activeSelf) { heatTip.gameObject.SetActive(true); heatTip.SetAsLastSibling(); } // drawn over the other panels
        if (part != heatTipPart || Time.unscaledTime - heatTipStamp >= 0.1f)
        {
            bool same = part == heatTipPart;
            heatTipPart = part;
            heatTipStamp = Time.unscaledTime;
            DescribeHeat(thermal, part);
            Put(heatTipText, heatTipSb);
            // The box only grows while the same part is hovered, so changing digits don't make its edge flicker.
            Vector2 wanted = new Vector2(heatTipText.preferredWidth + 28f, heatTipText.preferredHeight + 22f);
            heatTip.sizeDelta = same ? Vector2.Max(wanted, heatTip.sizeDelta) : wanted;
        }
        PlaceHeatTip(pointer);
    }

    bool PointerOverHudPanel(Vector2 pointer)
    {
        if (avoidRects == null) return false;
        foreach (RectTransform rect in avoidRects) if (PointerIn(rect, pointer)) return true;
        return false;
    }

    /// <summary>
    /// The part of the ship under the pointer: a physics ray from the camera through it, taking the nearest thing it hits. Anything of the ship
    /// that isn't a part's collider is ignored; anything else (an asteroid in front) hides the ship. A part's colliders are found by
    /// GetComponentInParent, so the walls of the hollow cargo bay count as the bay.
    /// </summary>
    ShipPart PartUnderPointer(Vector2 pointer)
    {
        Camera cam = Camera.main;
        ShipAssembly assembly = ship != null ? ship.Assembly : null;
        if (cam == null || assembly == null) return null;
        // The ship is drawn at its interpolated pose but its colliders are where the last physics step left them (up to a step's travel apart
        // while it moves): the ray is taken into the ship's frame as drawn and cast from the same place in the frame as physics has it.
        Ray seen = cam.ScreenPointToRay(pointer);
        Transform drawn = ship.transform;
        Rigidbody body = ship.Body;
        Matrix4x4 drawnToShip = drawn.worldToLocalMatrix;
        Matrix4x4 shipToPhysics = body != null ? Matrix4x4.TRS(body.position, body.rotation, drawn.lossyScale) : drawn.localToWorldMatrix;
        var ray = new Ray(shipToPhysics.MultiplyPoint3x4(drawnToShip.MultiplyPoint3x4(seen.origin)),
                          shipToPhysics.MultiplyVector(drawnToShip.MultiplyVector(seen.direction)));
        int count = Physics.RaycastNonAlloc(ray, heatTipHits, HeatTipReach, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        ShipPart found = null;
        for (int i = 0; i < count; i++)
        {
            if (heatTipHits[i].distance >= best) continue;
            Collider collider = heatTipHits[i].collider;
            PartView view = collider.GetComponentInParent<PartView>();
            if (view != null && view.Part != null && assembly.ViewOf(view.Part) == view) { best = heatTipHits[i].distance; found = view.Part; }
            else if (!collider.transform.IsChildOf(ship.transform)) { best = heatTipHits[i].distance; found = null; } // something else is in front
        }
        return found;
    }

    /// <summary>Puts the tooltip below and to the right of the pointer, flipped to the other side or pushed in where it would run off the screen.</summary>
    void PlaceHeatTip(Vector2 pointer)
    {
        float scale = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
        Vector2 at = pointer / scale, size = heatTip.sizeDelta, screen = new Vector2(Screen.width, Screen.height) / scale;
        const float gap = 22f;
        float x = at.x + gap + size.x > screen.x ? at.x - gap - size.x : at.x + gap;
        float y = at.y - gap - size.y < 0f ? at.y + gap : at.y - gap - size.y;
        heatTip.anchoredPosition = new Vector2(Mathf.Clamp(x, 0f, Mathf.Max(0f, screen.x - size.x)), Mathf.Clamp(y, 0f, Mathf.Max(0f, screen.y - size.y)));
    }

    /// <summary>The tooltip's text for a part: its temperature against its shutdown, whether it is down, what it makes and sheds, what it holds.</summary>
    void DescribeHeat(ShipThermal thermal, ShipPart part)
    {
        StringBuilder sb = heatTipSb;
        sb.Clear();
        sb.Append("<b>").Append(part.Label).Append("</b>");
        if (!thermal.Tracks(part))
        {
            sb.Append("\n<size=80%><color=#7B8794>Not built yet: it holds no heat</color></size>");
            return;
        }
        float celsius = thermal.Temperature(part), limit = PartHeat.ShutdownC(part.Kind), fraction = thermal.Fraction(part);
        bool down = thermal.IsShutdown(part);
        Color tint = fraction >= 0.85f ? alert : fraction >= 0.6f ? Color.Lerp(alert, accent, 0.4f) : accent;
        sb.Append("\nTemperature  <color=#").Append(Hex(tint)).Append("><b>").Append(Mathf.RoundToInt(celsius)).Append(" °C</b></color>   <size=80%>of ")
          .Append(Mathf.RoundToInt(limit)).Append(" °C shutdown (").Append(Mathf.RoundToInt(fraction * 100f)).Append("%)</size>");
        if (down)
            sb.Append("\n<color=#").Append(Hex(alert)).Append("><b>SHUT DOWN</b></color>   <size=80%>starts again at ").Append(Mathf.RoundToInt(ShipThermal.RestartC)).Append(" °C</size>");
        else
            sb.Append("\nRunning   <size=80%><color=#7B8794>if it shuts down it restarts at ").Append(Mathf.RoundToInt(ShipThermal.RestartC)).Append(" °C</color></size>");
        sb.Append("\nMaking ").Append(HeatKw(thermal.MadeKW(part))).Append(" kW   <size=80%>sheds ").Append(HeatKw(thermal.SpaceKW(part))).Append(" kW to space</size>");
        if (part.Kind == PartKind.ThermalGenerator)
            sb.Append("\nTaking ").Append(HeatKw(thermal.ExtractedKW(part))).Append(" kW of heat, ").Append(HeatKw(thermal.ExtractedKW(part) * ThermalRules.ConversionEfficiency))
              .Append(" kW electricity   <size=80%>starts at ").Append(Mathf.RoundToInt(ThermalRules.GenStartC)).Append(" °C, full at ").Append(Mathf.RoundToInt(ThermalRules.GenFullC)).Append(" °C</size>");
        else if (part.Kind == PartKind.CombustionHeater)
        {
            HeatGenerators hg = ship != null ? ship.GetComponent<HeatGenerators>() : null;
            sb.Append("\nBurning ").Append((hg != null ? hg.BurnPerSecond : 0f).ToString("0.00", Culture)).Append(" Propellant/s   <size=80%>holds near 350 °C, only beside a Thermal generator</size>");
        }
        else if (part.Kind == PartKind.RadioisotopeHeater) sb.Append("\nSteady ").Append(HeatKw(ThermalRules.RadioKW * part.OutputScale)).Append(" kW, always on");
        if (part.Kind == PartKind.Radiator)
        {
            sb.Append("\nRadiator sheds ");
            if (!thermal.IsRadiatorOn(part)) sb.Append("<color=#").Append(Hex(alert)).Append(">nothing: radiators are off</color>");
            else sb.Append(HeatKw(thermal.RadiatorKW(part))).Append(" kW   <size=80%>").Append(Mathf.RoundToInt(thermal.Exposure(part) * 100f)).Append("% clear view of space</size>");
        }
        DescribeContacts(thermal, part, sb);
        sb.Append("\nHolds ").Append(thermal.Capacity(part).ToString("0.#", Culture)).Append(" kJ/°C   <size=80%>stored ")
          .Append(thermal.StoredKJ(part).ToString("N0", Culture)).Append(" kJ above ambient</size>");
    }

    /// <summary>One or two short lines on what the part does to the heat flowing through the ship: its conductance against a plain hull block's, and what Insulation blocks.</summary>
    void DescribeContacts(ShipThermal thermal, ShipPart part, StringBuilder sb)
    {
        thermal.Contacts(part, out float conductance, out float plain, out float passing, out float blocked);
        if (plain <= 0f) return;
        bool insulation = part.Kind == PartKind.Insulation;
        sb.Append("\nPasses ").Append(HeatKw(passing)).Append(" kW to its neighbours   <size=80%>").Append(conductance.ToString("0.##", Culture)).Append(" kW/°C");
        if (conductance < plain - 1e-4f) sb.Append(" of ").Append(plain.ToString("0.##", Culture)).Append(" for plain hull");
        else if (conductance > plain + 1e-4f) sb.Append(", ").Append((conductance / plain).ToString("0.#", Culture)).Append("x plain hull");
        sb.Append("</size>");
        if (insulation)
            sb.Append("\n<color=#").Append(Hex(good)).Append(">Insulation lets ").Append(Mathf.RoundToInt(ShipThermal.InsulationFactor * 100f)).Append("% through: blocking ")
              .Append(HeatKw(blocked)).Append(" kW now</color>");
        else if (conductance < plain - 1e-4f)
            sb.Append("\n<color=#").Append(Hex(good)).Append(">Insulated: ").Append(HeatKw(blocked)).Append(" kW held back</color>");
    }

    /// <summary>A heat rate in kW with a sensible number of decimals.</summary>
    static string HeatKw(float kW) => kW >= 100f ? kW.ToString("0", Culture) : kW >= 1f ? kW.ToString("0.0", Culture) : kW.ToString("0.00", Culture);
}

/// <summary>
/// Places the heat tooltip after the camera's final pose of the frame: OrbitCamera moves in LateUpdate (order 0) and CameraShake after it (order
/// 9000), so a tooltip picked in the HUD's Update looked through last frame's camera and jumped between parts while the ship moved.
/// </summary>
[DefaultExecutionOrder(9500)]
sealed class HeatTipLate : MonoBehaviour
{
    public GameHud Hud;

    void LateUpdate()
    {
        if (Hud != null) Hud.LateHeatTip();
    }
}
