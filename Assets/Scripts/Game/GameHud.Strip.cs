using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Fills in the HUD strip (HudStrip): credits, the hold's colour bar, power, fuel, heat, speed with its chips, and the job tracker. Every
/// number comes from the same place the retired panels read it (ShipPower, ShipHeat/ShipThermal, the burn rate and times of GameHud.Fuel.cs, the
/// storage, the hyperdrive's speed). It runs five times a second and only sets text that changed. Nothing here keeps a world position:
/// the tracker's distances are measured from the ship to the station as it is now.
/// </summary>
public partial class GameHud
{
    HudStrip strip;
    float stripStamp = -1f;
    Vector2 warningHome;
    bool warningHomeKnown;
    float warningDown = -1f;

    readonly Color[] holdColors = new Color[HudStrip.HoldSegments];
    readonly float[] holdAmounts = new float[HudStrip.HoldSegments];
    readonly float[] holdWidths = new float[HudStrip.HoldSegments];
    readonly List<KeyValuePair<Matter, float>> holdTop = new List<KeyValuePair<Matter, float>>();
    readonly List<string> trackerLines = new List<string>();
    readonly FirstHourTracker fhTracker = new FirstHourTracker();
    readonly StringBuilder stripSb = new StringBuilder(128);
    static readonly Color Amber = new Color(1f, 0.7f, 0.25f);
    static readonly Color Yellow = new Color(1f, 0.92f, 0.2f);
    static readonly Color BadRed = new Color(1f, 0.42f, 0.36f);
    static readonly Color DimText = new Color(0.56f, 0.64f, 0.7f);

    void UpdateStrip(PlayerState state)
    {
        if (strip == null) return;
        WireStripChips();
        KeepWarningClear();
        if (Time.unscaledTime - stripStamp < 0.2f) return;
        stripStamp = Time.unscaledTime;

        StripCredits(state);
        StripHold();
        StripPower();
        StripFuel();
        StripHeat();
        StripSpeed();
        StripTracker(state);
    }

    /// <summary>The "storage full" warning sits at the top centre: with the strip along the top it is lowered under the strip and the toasts.</summary>
    void KeepWarningClear()
    {
        if (warning == null) return;
        RectTransform rt = warning.rectTransform;
        if (!warningHomeKnown) { warningHome = rt.anchoredPosition; warningHomeKnown = true; }
        float down = HudStrip.AtBottom ? 0f : HudStrip.BarHeight + 76f + ToolsBarDrop;
        if (warningDown == down) return;
        warningDown = down;
        rt.anchoredPosition = new Vector2(warningHome.x, warningHome.y - down);
    }

    bool chipsWired;
    ShipDamage damage;
    Ship damageShip;

    /// <summary>The chips that act on click do what their keys do (N, O and Z), on the ship flown now.</summary>
    void WireStripChips()
    {
        if (chipsWired) return;
        chipsWired = true;
        strip.RadChip.OnClick(() => { if (heat != null) heat.ToggleRadiators(); });
        strip.ViewChip.OnClick(() => { if (heat != null) heat.CycleView(); });
        // While docking arms pull the ship in, assist is held off by the dock: a click does nothing then.
        strip.AssistChip.OnClick(() => { ShipFlight f = ship != null ? ship.Flight : null; if (f != null && !f.AssistPaused) f.ToggleAssist(); });
    }

    string Level(string text, Color color) => "<color=#" + Hex(color) + ">" + text + "</color>";

    static Color LevelColor(StripLevel level, Color ok) => level == StripLevel.Bad ? BadRed : level == StripLevel.Warn ? Amber : ok;

    void StripCredits(PlayerState state)
    {
        stripSb.Clear();
        stripSb.Append("<b>").Append(state.Credits.ToString("N0", Culture)).Append("</b> <size=70%><color=#").Append(Hex(accent)).Append(">CR</color></size>");
        HudStrip.Put(strip.Credits, stripSb.ToString());
    }

    void StripHold()
    {
        IMatterStore storage = ship.Storage;
        float used = storage.Used, capacity = storage.Capacity;
        storage.Top(holdTop, HudStrip.HoldSegments);
        int n = Mathf.Min(holdTop.Count, HudStrip.HoldSegments);
        for (int i = 0; i < n; i++) { holdAmounts[i] = holdTop[i].Value; holdColors[i] = AsteroidOres.UiColor(holdTop[i].Key); }
        HudStripRules.HoldWidths(holdAmounts, n, capacity, holdWidths);
        strip.SetHold(holdColors, holdWidths, n);

        stripSb.Clear();
        if (capacity <= 0f) stripSb.Append("<size=80%><color=#").Append(Hex(DimText)).Append(">no bay</color></size>");
        else
        {
            Color c = storage.IsFull ? alert : storage.Fraction >= 0.9f ? Amber : Color.white;
            stripSb.Append("<b><color=#").Append(Hex(c)).Append('>').Append(Mathf.RoundToInt(used).ToString("N0", Culture)).Append("</color></b> <size=80%><color=#")
                   .Append(Hex(DimText)).Append(">/").Append(Mathf.RoundToInt(capacity).ToString("N0", Culture)).Append("</color></size>");
        }
        HudStrip.Put(strip.HoldText, stripSb.ToString());
    }

    /// <summary>How bad the last low power warning was (HudStripRules.PowerWarning), and the ship it was for.</summary>
    int powerWarned;
    Ship powerWarnedFor;
    const float PowerAlarmSeconds = 5f;

    void WarnLowPower(float net)
    {
        int was = powerWarnedFor == ship ? powerWarned : 0;
        powerWarnedFor = ship;
        powerWarned = power.Capacity > 0f ? HudStripRules.PowerWarningAfter(was, net, power.Fraction) : 0; // a ship with no battery has none to warn of
        if (powerWarned > was) strip.WarnPower(powerWarned >= 2 ? "VERY LOW POWER" : "LOW POWER", PowerAlarmSeconds);
    }

    void StripPower()
    {
        ShipAssembly assembly = ship.Assembly;
        bool show = power != null && assembly != null && assembly.Stats != null;
        if (strip.PowerSection.activeSelf != show) strip.PowerSection.SetActive(show);
        if (!show) return;
        float net = power.Generation - power.Consumption;
        StripLevel level = HudStripRules.PowerLevel(net, power.Fraction);
        WarnLowPower(net);
        int short_ = 0;
        foreach (PowerUser user in PowerUsers) if (power.StateOf(user) == PowerState.Short) short_++;
        stripSb.Clear();
        stripSb.Append("<size=70%><color=#").Append(Hex(DimText)).Append(">").Append(power.NetworkShips > 1 ? "NET" : "PWR").Append("</color></size> <b><color=#")
               .Append(Hex(LevelColor(level, Color.white))).Append('>').Append(Mathf.RoundToInt(power.Fraction * 100f)).Append("%</color></b> <size=75%><color=#").Append(Hex(DimText)).Append(">").Append(CapacityText(power.Capacity)).Append("</color></size>  <size=75%><color=#")
               .Append(Hex(net < -0.5f ? LevelColor(level, DimText) : DimText)).Append(">+").Append(power.Generation.ToString("0", Culture)).Append(" -")
               .Append(power.Consumption.ToString("0", Culture)).Append(" kW</color></size>");
        if (short_ > 0) stripSb.Append(" <size=75%><b><color=#").Append(Hex(BadRed)).Append(">").Append(short_).Append(" off</color></b></size>");
        HudStrip.Put(strip.PowerText, stripSb.ToString());
        int batteries = 0;
        foreach (ShipPart part in assembly.Design.Parts) if (part.Kind == PartKind.Battery && part.Built) batteries++;
        strip.SetBattery(HudStripRules.BatterySegments(batteries), power.Fraction, LevelColor(level, good));
    }

    float capShown = -1f;
    string capText = "";
    /// <summary>The network's total battery capacity (kJ) as "4.8 MJ", rebuilt only when it changes at the shown precision.</summary>
    string CapacityText(float kJ)
    {
        float rounded = Mathf.Round(kJ);
        if (rounded == capShown) return capText;
        capShown = rounded;
        if (kJ >= 1000000f) capText = (kJ / 1000000f).ToString(kJ >= 10000000f ? "0" : "0.0", Culture) + " GJ";
        else if (kJ >= 1000f) capText = (kJ / 1000f).ToString(kJ >= 10000f ? "0" : "0.0", Culture) + " MJ";
        else capText = kJ.ToString("0", Culture) + " kJ";
        return capText;
    }

    void StripFuel()
    {
        ShipAssembly assembly = ship.Assembly;
        ShipStats stats = assembly != null ? assembly.Stats : null;
        ShipFlight pilot = ship.Flight;
        bool show = stats != null && pilot != null && stats.Thrusters.Count > 0;
        if (strip.FuelSection.activeSelf != show) strip.FuelSection.SetActive(show);
        if (!show) return;
        float amount = ship.Storage.Amount(Matter.Propellant);
        bool creative = player.Creative;
        stripSb.Clear();
        stripSb.Append("<size=70%><color=#").Append(Hex(DimText)).Append(">FUEL</color></size>");
        if (creative) strip.CreativeChip.Set("CREATIVE", accent);
        else
        {
            strip.CreativeChip.Show(false);
            bool out_ = pilot.PropellantOut;
            Color c = out_ ? alert : amount < LowPropellant ? Amber : Color.white;
            if (stats.ChemicalCount == 0) stripSb.Append(" <size=75%><color=#").Append(Hex(DimText)).Append(">photon</color></size>");
            else
            {
                stripSb.Append(" <b><color=#").Append(Hex(c)).Append('>').Append(amount.ToString(amount < 10f ? "0.0" : "N0", Culture)).Append("</color></b>");
                if (out_) stripSb.Append(" <size=75%><b><color=#").Append(Hex(alert)).Append(">OUT</color></b></size>");
                else if (fuelBurn > 0.01f) stripSb.Append(" <size=75%><color=#").Append(Hex(accent)).Append('>').Append(Clock(ShipFuel.SecondsLeft(amount, fuelBurn))).Append("</color></size>");
                else if (amount > 0f) stripSb.Append(" <size=75%><color=#").Append(Hex(DimText)).Append('>').Append(Clock(ShipFuel.SecondsLeft(amount, FullBurn(stats)))).Append("</color></size>");
            }
        }
        HudStrip.Put(strip.FuelText, stripSb.ToString());
    }

    void StripHeat()
    {
        ShipThermal thermal = heat != null ? heat.Thermal : null;
        bool show = thermal != null && thermal.Hottest != null;
        if (strip.HeatSection.activeSelf != show) strip.HeatSection.SetActive(show);
        if (!show) return;
        ShipPart hottest = thermal.Hottest;
        float fraction = thermal.Fraction(hottest);
        StripLevel level = HudStripRules.HeatLevel(fraction);
        Color tint = LevelColor(level, good);
        stripSb.Clear();
        stripSb.Append("<size=70%><color=#").Append(Hex(DimText)).Append(">HEAT</color></size> <b><color=#").Append(Hex(tint)).Append('>').Append(Mathf.RoundToInt(thermal.HottestC))
               .Append("°</color></b><size=75%><color=#").Append(Hex(DimText)).Append(">/").Append(Mathf.RoundToInt(PartHeat.ShutdownC(hottest.Kind))).Append("</color></size>");
        if (thermal.ShutdownCount > 0) stripSb.Append(" <size=75%><b><color=#").Append(Hex(BadRed)).Append('>').Append(thermal.ShutdownCount).Append(" down</color></b></size>");
        HudStrip.Put(strip.HeatText, stripSb.ToString());
        if (thermal.RadiatorCount == 0) { strip.RadChip.Set("NO RAD", BadRed); strip.RadChip.Clickable = false; }
        else { strip.RadChip.Set(heat.RadiatorsOn ? "RAD ON" : "RAD OFF", heat.RadiatorsOn ? good : BadRed); strip.RadChip.Clickable = true; }
        HeatView view = ShipHeat.View;
        if (view == HeatView.Specific) strip.ViewChip.Set(HeatRainbow("HEAT SPECIFIC"), new Color(0.02f, 0.03f, 0.05f));
        else if (view == HeatView.Detailed) strip.ViewChip.Set(HeatRainbow("HEAT DETAIL"), new Color(0.02f, 0.03f, 0.05f)); // a dark back so the coloured letters read
        else if (view == HeatView.HotGlow) strip.ViewChip.Set("HEAT GLOW", accent);
        else strip.ViewChip.Set("HEAT OFF", DimText);
        strip.ViewChip.Clickable = true;
    }

    /// <summary>The label with each letter a step along the heat palette (blue to red), for the Detailed view's chip.</summary>
    string HeatRainbow(string label)
    {
        stripSb.Clear();
        int letters = 0;
        foreach (char c in label) if (c != ' ') letters++;
        int at = 0;
        foreach (char c in label)
        {
            if (c == ' ') { stripSb.Append(c); continue; }
            Vec3 rgb = HeatPalette.Rgb(0.2f + 0.8f * (letters > 1 ? (float)at++ / (letters - 1) : 0f)); // from light blue, not the darkest
            stripSb.Append("<color=#").Append(Hex(Color.Lerp(new Color(rgb.X, rgb.Y, rgb.Z), Color.white, 0.25f))).Append('>').Append(c).Append("</color>");
        }
        return stripSb.ToString();
    }

    void StripSpeed()
    {
        float speed = DisplaySpeed();
        if (damage == null || damageShip != ship) { damageShip = ship; damage = ship.GetComponent<ShipDamage>(); }
        bool hyperSpeed = hyper != null && hyper.Speed > 0f;
        bool tooFast = damage != null && !hyperSpeed && speed > damage.DestroySpeed;
        string open = tooFast ? "<color=#" + Hex(Yellow) + ">" : "", close = tooFast ? "</color>" : "";
        stripSb.Clear();
        if (speed >= 1000f) stripSb.Append("<b>").Append((speed / 1000f).ToString("0.00", Culture)).Append("</b> <size=70%><color=#").Append(Hex(DimText)).Append(">km/s</color></size>");
        else stripSb.Append(open).Append("<b>").Append(speed.ToString("0.0", Culture)).Append("</b>").Append(close).Append(" <size=70%><color=#").Append(Hex(DimText)).Append(">m/s</color></size>");
        HudStrip.Put(strip.SpeedText, stripSb.ToString());

        bool building = build != null && build.Active;
        ShipFlight flight = ship.Flight;
        if (building || flight == null) strip.AssistChip.Show(false);
        else if (flight.AssistPaused) { strip.AssistChip.Set("DOCKING", Amber); strip.AssistChip.Clickable = false; }
        else
        {
            if (flight.FlightAssist) strip.AssistChip.Set("ASSIST ON", good); else strip.AssistChip.Set("ASSIST OFF", DimText);
            strip.AssistChip.Clickable = true;
            // Assist brakes a ship that could coast: the chip blinks, so the player tries it off.
            if (tooFast && flight.AssistBraking) UiPulse.Keep((RectTransform)strip.AssistChip.Root.transform, Yellow);
        }

        if (building) strip.ModeChip.Set("BUILD MODE", accent);
        else if (hyper != null && hyper.Installed && hyper.State == HyperState.Engaged) strip.ModeChip.Set("HYPERDRIVE", accent);
        else if (hyper != null && hyper.Installed && hyper.State == HyperState.Spooling) strip.ModeChip.Set("SPOOLING", Amber);
        else if (hyper != null && hyper.Installed && hyper.State == HyperState.Dropping) strip.ModeChip.Set("DROPPING", Amber);
        else if (ship.Beam != null && ship.Beam.Holding) strip.ModeChip.Set(ship.Beam.Feeding ? "FEEDING" : ship.Beam.Steering ? "STEERING" : "GRIPPING", new Color(0.45f, 0.95f, 1f));
        else if (ship.Tether != null && ship.Tether.Latched) strip.ModeChip.Set("TOWING", new Color(1f, 0.78f, 0.35f));
        else strip.ModeChip.Show(false);
    }

    /// <summary>The job tracker: the nearest Quest station's body request, then each accepted job (title, progress, station and how far) and the target blueprint, at most five lines.</summary>
    void StripTracker(PlayerState state)
    {
        trackerLines.Clear();
        Vector3 at = ship.transform.position;
        string dim = Hex(DimText);
        QuestStation quest = QuestStation.Active;
        BodyRequest request = quest != null ? quest.Request : null;
        IReadOnlyList<ActiveJob> jobs = state.Jobs.Active;
        string firstHour1 = null, firstHour2 = null;
        bool hasFirstHour = fhTracker.Lines(state.FirstHour, state.Stations.Engine, Hex(accent), dim, out firstHour1, out firstHour2);
        int fhLines = hasFirstHour ? 2 : 0;
        string target = TargetLine(state);
        int targetLines = target != null ? 1 : 0;
        int total = fhLines + (request != null ? 1 : 0) + jobs.Count + targetLines;
        int room = HudStripRules.TrackerShown(total) - fhLines - targetLines; // the First Hour's lines and the target's count toward the limit
        if (hasFirstHour) { trackerLines.Add(firstHour1); trackerLines.Add(firstHour2); }
        if (room < 0) room = 0;
        if (request != null && room > 0)
        {
            room--;
            trackerLines.Add("Body " + request.MinMass.ToString("N0", Culture) + " Mass with <color=#" + Hex(AsteroidOres.UiColor(request.Wanted)) + "><b>"
                             + MatterInfo.DisplayName(request.Wanted) + "</b></color>  <color=#" + dim + ">" + HudStripRules.Distance(Vector3.Distance(at, quest.MarkerPosition)) + "</color>");
        }
        for (int i = 0; i < jobs.Count && room > 0; i++, room--)
        {
            ActiveJob job = jobs[i];
            stripSb.Clear();
            stripSb.Append(QuestDesk.Title(job, true)).Append("  <b>").Append(job.Progress.ToString("0", Culture)).Append('/').Append(job.Total.ToString(Culture)).Append("</b>");
            stripSb.Append("  <color=#").Append(dim).Append("> ").Append(job.StationName);
            QuestStation at_ = JobStation(job.StationKey);
            if (at_ != null) stripSb.Append(' ').Append(HudStripRules.Distance(Vector3.Distance(at, at_.MarkerPosition)));
            stripSb.Append("</color>");
            trackerLines.Add(stripSb.ToString());
        }
        if (target != null) trackerLines.Add(target);
        int more = HudStripRules.TrackerMore(total);
        if (more > 0) trackerLines.Add("<color=#" + dim + ">+" + more + " more  -  Jobs tab</color>");
        strip.SetTracker(trackerLines, hasFirstHour);
    }

    BlueprintTarget targetSeen;
    int targetCredits, targetPoints;
    bool targetVisited;
    string targetHead;

    /// <summary>The target blueprint's line: what is still needed, then the station and how far (when it was visited). Null when there is no target.</summary>
    string TargetLine(PlayerState state)
    {
        BlueprintTarget t = state.Stations.Target;
        if (t == null || state.Blueprints.Has(t.Part)) return null;
        QuestRecord q = state.Stations.QuestOf(t.StationKey);
        if (t != targetSeen || state.Credits != targetCredits || q.Points != targetPoints || q.Visited != targetVisited)
        {
            targetSeen = t; targetCredits = state.Credits; targetPoints = q.Points; targetVisited = q.Visited;
            targetHead = BlueprintFinder.TargetProgress(state, out PartType part, out _, out string need, out _) ? "Target: " + part.Name + " blueprint  <b>" + need + "</b>" : null;
        }
        if (targetHead == null) return null;
        stripSb.Clear();
        stripSb.Append(targetHead);
        if (q.Name != q.Key) // a station never docked at has only its key for a name
        {
            stripSb.Append("  <color=#").Append(Hex(DimText)).Append("> ").Append(q.Name);
            if (q.Visited) stripSb.Append(' ').Append(HudStripRules.Distance(GalacticPosition.Distance(WorldOrigin.ToGalactic(ship.transform.position), q.At)));
            stripSb.Append("</color>");
        }
        return stripSb.ToString();
    }

    static QuestStation JobStation(string key)
    {
        foreach (Station s in Station.All) if (s is QuestStation q && q != null && q.JobKey == key) return q;
        return null;
    }
}
