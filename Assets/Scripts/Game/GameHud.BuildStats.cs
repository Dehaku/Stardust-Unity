using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Build mode's ship stats: a window on the right with which ship is being built on, what its built parts add up to, a labelled row for each figure, what the part on the cursor would change in
/// orange, and what won't work at the bottom. Its height follows its contents.
/// </summary>
public partial class GameHud
{
    const float StatsWidth = 400f, StatsRow = 27f, StatsHead = 34f, StatsPad = 18f;
    /// <summary>What a row's change is written in.</summary>
    const string PreviewHex = "FFB340";

    sealed class StatLine
    {
        public TMP_Text Name, Value;
        public string Shown;
        public void Set(string text) { if (Shown == text) return; Shown = text; Value.text = text; }
    }

    TMP_Text statShip, statNote, statPhotons, statWarnings;
    RectTransform statWarningsLine;
    StatLine statMass, statCargo, statParts, statMade, statUse;
    readonly StatLine[] statPush = new StatLine[6], statTurn = new StatLine[3];
    TMP_Text statTurnHead;
    float statsBottom, statsTall;
    static readonly string[] PushNames = { "Forward", "Backward", "Up", "Down", "Left", "Right" };
    static readonly int[] PushDirs = { 4, 5, 2, 3, 1, 0 };
    static readonly string[] TurnNames = { "Nose up and down (pitch)", "Left and right (yaw)", "Roll" };

    /// <summary>The old see-through panel's rect becomes the window.</summary>
    void MakeStatsWindow()
    {
        if (buildStats == null) return;
        foreach (Transform child in buildStats) child.gameObject.SetActive(false); // the scene's text and line
        var old = buildStats.GetComponent<UnityEngine.UI.Image>();
        if (old != null) old.enabled = true;
        buildStats.anchorMin = buildStats.anchorMax = buildStats.pivot = new Vector2(1f, 1f);
        buildStats.anchoredPosition = new Vector2(-32f, -170f);
        buildStats.sizeDelta = new Vector2(StatsWidth, 560f);
        Ui.MakeWindow(buildStats, "Build stats", 46f);
        TMP_Text title = Ui.Label(buildStats, "SHIP STATS", 22f, Ui.Accent, UiWeight.Bold);
        title.characterSpacing = 4f;
        title.rectTransform.TopBand(StatsPad, StatsPad, 9f, 30f);

        float y = 50f;
        statShip = Ui.Label(buildStats, "", 19f, Ui.Text, UiWeight.SemiBold); // which ship: any of a docked group can be built on
        statShip.rectTransform.TopBand(StatsPad, StatsPad, y, StatsRow);
        y += StatsRow + 4f;
        statMass = Line("Mass", ref y);
        statCargo = Line("Cargo space", ref y);
        statParts = Line("Parts", ref y);
        Head("ACCELERATION", "m/s² at full thrust", ref y);
        for (int i = 0; i < 6; i++) statPush[i] = Half(PushNames[i], i % 2 == 1, ref y);
        statPhotons = Note(ref y);
        statTurnHead = Head("TURNING", "", ref y);
        for (int i = 0; i < 3; i++) statTurn[i] = Line(TurnNames[i], ref y);
        Head("POWER", "kW", ref y);
        statMade = Line("Generators make", ref y);
        statUse = Line("Everything on at once uses", ref y);
        statNote = Note(ref y);
        statNote.text = "<color=#" + PreviewHex + ">Orange</color>: with the part on the cursor";
        statsBottom = y;
        statWarningsLine = Ui.Node("Warnings line", buildStats);
        Ui.Flat(statWarningsLine, new Color(1f, 1f, 1f, 0.08f));
        statWarnings = Ui.Para(buildStats, "", 17f, Ui.Amber);
        statWarnings.overflowMode = TextOverflowModes.Overflow;
    }

    TMP_Text Head(string name, string note, ref float y)
    {
        y += 8f;
        Ui.Divider(buildStats, y, StatsPad);
        TMP_Text t = Ui.Label(buildStats, "", 17f, Ui.Accent, UiWeight.Bold);
        SetHead(t, name, note);
        t.rectTransform.TopBand(StatsPad, StatsPad, y + 6f, 26f);
        y += StatsHead;
        return t;
    }

    static void SetHead(TMP_Text t, string name, string note)
    {
        string s = "<cspace=0.06em>" + name + "</cspace>   <size=88%><color=#" + Ui.HexDim + ">" + note + "</color></size>";
        if (t.text != s) t.text = s;
    }

    /// <summary>A figure across the whole width: its name on the left, the value on the right.</summary>
    StatLine Line(string name, ref float y)
    {
        var l = new StatLine
        {
            Name = Ui.Label(buildStats, name, 19f, Ui.Dim),
            Value = Ui.Label(buildStats, "", 20f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight),
        };
        l.Name.rectTransform.TopBand(StatsPad, 90f, y, StatsRow);
        l.Value.rectTransform.TopBand(120f, StatsPad, y, StatsRow);
        y += StatsRow;
        return l;
    }

    /// <summary>Two figures on one line, a direction and its opposite.</summary>
    StatLine Half(string name, bool right, ref float y)
    {
        const float half = (StatsWidth - StatsPad * 2f - 24f) * 0.5f;
        float x = right ? StatsPad + half + 24f : StatsPad;
        var l = new StatLine
        {
            Name = Ui.Label(buildStats, name, 19f, Ui.Dim),
            Value = Ui.Label(buildStats, "", 20f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.MidlineRight),
        };
        l.Name.rectTransform.TopLeft(x, y, half, StatsRow);
        l.Value.rectTransform.TopLeft(x, y, half, StatsRow);
        if (right) y += StatsRow;
        return l;
    }

    TMP_Text Note(ref float y)
    {
        TMP_Text t = Ui.Label(buildStats, "", 16f, Ui.Dim);
        t.rectTransform.TopBand(StatsPad, StatsPad, y, 22f);
        y += 22f;
        return t;
    }

    string Tint(string text, Color color) => "<color=#" + Hex(color) + ">" + text + "</color>";

    /// <summary>A figure, and in orange what it would be with the part on the cursor.</summary>
    string Figure(float now, float then, string format, bool zeroIsBad = false)
    {
        string s = now.ToString(format, Culture);
        if (zeroIsBad) s = Tint(s, now > 0f ? Ui.Good : Ui.Bad);
        return s + Changed(now, then, format);
    }

    void BuildStats()
    {
        ShipAssembly on = BuiltOn;
        if (statMass == null || on == null || on.Stats == null) return;
        ShipStats stats = on.Stats;
        if (build != null && statShip.text != build.BuildingOn) statShip.text = build.BuildingOn;
        UpdatePreview();
        bool p = Previewing;
        float cargo = on.CargoMass;
        string mass = stats.Mass.ToString("N0", Culture);
        if (cargo > 0.5f) mass = "<size=84%><color=#" + Ui.HexDim + ">" + cargo.ToString("N0", Culture) + " of it cargo</color></size>   " + mass;
        statMass.Set(mass + (p ? Changed(stats.Mass, stats.Mass + previewAfter.Mass - previewBefore.Mass, "N0") : ""));
        statCargo.Set(Figure(stats.StorageCapacity, p ? stats.StorageCapacity + previewAfter.StorageCapacity - previewBefore.StorageCapacity : 0f, "N0"));
        int scaffolds = on.ScaffoldCount;
        statParts.Set((scaffolds > 0 ? "<size=84%>" + Tint(scaffolds + " being built", Ui.Accent) + "</size>   " : "") + stats.PartCount.ToString(Culture));

        for (int i = 0; i < 6; i++)
        {
            float push = stats.MaxAcceleration(PushDirs[i]);
            statPush[i].Set(Figure(push, p ? PreviewAcceleration(stats, PushDirs[i]) : 0f, push < 1f ? "0.00" : "0.0", true)); // a heavy ship's directions would all read 0.1
        }
        sb.Clear();
        if (stats.PhotonCount > 0)
        {
            int ways = 0; float least = float.MaxValue, most = 0f;
            for (int i = 0; i < 6; i++)
            {
                float a = stats.MaxPhotonAcceleration(PushDirs[i]);
                if (a <= 0f) continue;
                ways++; least = Mathf.Min(least, a); most = Mathf.Max(most, a);
                sb.Append(sb.Length == 0 ? "Out of propellant: " : ", ").Append(PushNames[i].ToLowerInvariant()).Append(' ').Append(a.ToString("0.00", Culture));
            }
            if (ways > 2) // more don't fit on the line
            {
                string lo = least.ToString("0.00", Culture), hi = most.ToString("0.00", Culture);
                sb.Clear().Append("Out of propellant: ").Append(lo);
                if (hi != lo) sb.Append(" to ").Append(hi);
                sb.Append(ways == 6 ? ", every direction" : ", " + ways.ToString(Culture) + " directions");
            }
        }
        Put(statPhotons, sb);

        SetHead(statTurnHead, "TURNING", "degrees/s², from " + stats.GyroCount.ToString(Culture) + (stats.GyroCount == 1 ? " gyroscope" : " gyroscopes"));
        for (int axis = 0; axis < 3; axis++)
            statTurn[axis].Set(Figure(stats.MaxAngularAcceleration(axis) * Mathf.Rad2Deg, p ? PreviewTurning(stats, axis) * Mathf.Rad2Deg : 0f, "N0", true));

        float made = stats.SolarOutput + stats.ThermalOutput;
        statMade.Set(Figure(made, p ? made + previewAfter.SolarOutput + previewAfter.ThermalOutput - previewBefore.SolarOutput - previewBefore.ThermalOutput : 0f, "N0"));
        statUse.Set(Figure(stats.PeakPowerUse, p ? stats.PeakPowerUse + previewAfter.PeakPowerUse - previewBefore.PeakPowerUse : 0f, "N0"));
        if (statNote.gameObject.activeSelf != p) statNote.gameObject.SetActive(p);

        // Things that won't work.
        sb.Clear();
        if (!stats.HasGrinder) Warn("No grinder: nothing to mine with");
        if (stats.StorageCapacity <= 0f) Warn("No storage bay: the grinder can't harvest");
        if (!stats.HasTether) Warn("No towing tether: nothing to tow with");
        if (stats.GyroCount == 0) Warn("No gyroscope: the ship can't turn");
        if (stats.BlockedThrusters > 0) Warn(stats.BlockedThrusters.ToString(Culture) + (stats.BlockedThrusters == 1 ? " thruster is" : " thrusters are") + " blocked: clear the space behind the nozzle");
        for (int i = 0; i < 6; i++) if (stats.ThrustCapacity[PushDirs[i]] <= 0f) Warn("No thruster pushes " + PushNames[i].ToLowerInvariant());
        Put(statWarnings, sb);

        bool any = sb.Length > 0;
        if (statWarnings.gameObject.activeSelf != any) { statWarnings.gameObject.SetActive(any); statWarningsLine.gameObject.SetActive(any); }
        float top = statsBottom - (p ? 0f : 22f), tall = top + 14f;
        if (any)
        {
            float h = statWarnings.GetPreferredValues(statWarnings.text, StatsWidth - StatsPad * 2f, 0f).y;
            statWarningsLine.TopBand(StatsPad, StatsPad, top + 8f, 1f);
            statWarnings.rectTransform.TopBand(StatsPad, StatsPad, top + 16f, h + 4f);
            tall = top + 16f + h + 18f;
        }
        if (Mathf.Abs(tall - statsTall) < 0.5f) return;
        statsTall = tall;
        buildStats.sizeDelta = new Vector2(StatsWidth, tall);
    }

    void Warn(string line) => sb.Append(sb.Length > 0 ? "\n" : "").Append(line);
}
