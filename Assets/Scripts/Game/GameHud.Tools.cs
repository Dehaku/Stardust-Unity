using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Fills in the tools bar (ToolsBar): a button for every ship tool the flown ship has, showing whether it is in hand or on, what it waits for and
/// why it can't be used, and the plate of the tool in hand (its name, what the mouse does, and the status its own component writes to
/// ShipTools.Status). A click on a button does what the tool's key does. Hidden in build mode.
/// </summary>
public partial class GameHud
{
    [Header("Tools")]
    [Tooltip("The old tool panel (bottom centre), switched off: the tools bar took its place. The fields stay, the scene wires them.")]
    [SerializeField] RectTransform toolsPanel;
    [SerializeField] TMP_Text toolsTitle;
    [SerializeField] TMP_Text toolsDetail;

    const float ToolsPoll = 0.1f;
    /// <summary>Where toasts go while the tools bar and its plate are where they used to be: over the dock prompt, in the HUD canvas's units.</summary>
    const float ToastOverPrompt = 310f;

    ToolsBar toolsBar;
    ShipTools tools;
    MassCannon toolCannon;
    LaserCutter toolLaser;
    ChargeLauncher toolCharges;
    OozeBeam toolOoze;
    DrillWork toolDrills;
    Ship toolShip;
    readonly int[] toolParts = new int[ToolsBarRules.Slots];
    readonly string[] toolWhy = new string[ToolsBarRules.Slots];
    readonly ToolsBar.Look[] toolLooks = new ToolsBar.Look[ToolsBarRules.Slots];
    readonly string[] toolKeys = new string[ToolsBarRules.Slots];
    readonly int[] toolAmounts = { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 };
    readonly StringBuilder toolSb = new StringBuilder(160);
    readonly Vector3[] toolCorners = new Vector3[4];
    int toolKeysVersion = -1, toolMask;
    bool toolBeamHasKey;
    float toolStamp = -1f;
    ToolKind shownTool;
    int shownToolCount = -1;
    string shownToolNext, shownToolTitle, shownToolUse, shownToolMissing;
    string tipWhy, tipTag, tipLine;
    int tipSlot = -1;
    bool tipOn, tipActive;

    partial void UpdateTools(PlayerState state)
    {
        if (toolsPanel != null && toolsPanel.gameObject.activeSelf) toolsPanel.gameObject.SetActive(false);
        if (strip == null || ship == null) return;
        if (toolsBar == null)
        {
            toolsBar = ToolsBar.Create(strip);
            toolsBar.Clicked += ClickTool;
        }
        if (tools == null || toolShip != ship) FindTools();
        bool show = tools != null && !(build != null && build.Active);
        toolsBar.Show(show);
        if (!show) { strip.MakeRoom(0f, 0f); return; }

        ToolKind inHand = tools.Selected;
        if (Time.unscaledTime - toolStamp >= ToolsPoll || inHand != shownTool)
        {
            toolStamp = Time.unscaledTime;
            if (toolKeysVersion != KeyBindings.Version || toolBeamHasKey != (ship.Tether != null && ship.Tether.BeamHasKey)) ReadToolKeys();
            ReadTools(inHand);
            toolsBar.Place(toolMask, HudStrip.AtBottom);
            MakeRoomForTools();
        }
        // The waits run every frame, so the sweeps are smooth.
        toolLooks[(int)ToolSlot.MassCannon].Sweep = toolCannon != null && toolCannon.Charge > 0f ? 1f - toolCannon.Charge : 0f;
        toolLooks[(int)ToolSlot.LaserCutter].Sweep = toolLaser != null && toolLaser.IsBeacon && PlanetLaser.Active != null ? PlanetLaser.Active.RechargeLeft : 0f;
        float reload = toolCharges != null ? toolCharges.ReloadLeft : 0f;
        toolLooks[(int)ToolSlot.ChargeLauncher].Sweep = toolLooks[(int)ToolSlot.VeinCharge].Sweep = toolLooks[(int)ToolSlot.SeamCharge].Sweep = reload;
        for (int i = 0; i < ToolsBarRules.Slots; i++)
            if ((toolMask & (1 << i)) != 0) toolsBar.Set((ToolSlot)i, toolLooks[i]);
        ShowToolPlate(inHand);
        toolsBar.Tip(ToolTip());
    }

    void FindTools()
    {
        toolShip = ship;
        tools = ship.GetComponent<ShipTools>();
        toolCannon = ship.GetComponent<MassCannon>();
        toolLaser = ship.GetComponent<LaserCutter>();
        toolCharges = ship.GetComponent<ChargeLauncher>();
        toolOoze = ship.GetComponent<OozeBeam>();
        toolDrills = ship.GetComponent<DrillWork>();
        toolStamp = -1f;
        tipSlot = -1;
    }

    static ToolKind KindOf(ToolSlot slot) => ToolsBarRules.IsHandTool(slot) ? (ToolKind)((int)slot + 1) : ToolKind.None; // the hand tools are in ToolKind's order

    void ReadToolKeys()
    {
        toolKeysVersion = KeyBindings.Version;
        for (int i = 0; i < ToolsBarRules.HandTools; i++) toolKeys[i] = KeyBindings.KeyText("Ship", "Tool" + (i + 1), (i + 1).ToString(Culture));
        toolBeamHasKey = ship.Tether != null && ship.Tether.BeamHasKey;
        toolKeys[(int)ToolSlot.Tractor] = KeyBindings.KeyText("Ship", "Tractor", "F");
        toolKeys[(int)ToolSlot.Tether] = toolBeamHasKey ? null : toolKeys[(int)ToolSlot.Tractor]; // with both, the key is the beam's
        toolKeys[(int)ToolSlot.Clamps] = KeyBindings.KeyText("Ship", "Clamp", "L");
        toolKeys[(int)ToolSlot.BayDoors] = KeyBindings.KeyText("Ship", "CargoDoors", "K");
        for (int i = 0; i < toolKeys.Length; i++) toolsBar.SetKey((ToolSlot)i, toolKeys[i] ?? "");
        shownTool = ToolKind.None; // the plate names a key, too
        tipSlot = -1;
    }

    // ------------------------------------------------------------------ what each button shows

    static int SlotOf(PartKind kind)
    {
        switch (kind)
        {
            case PartKind.MassCannon: return (int)ToolSlot.MassCannon;
            case PartKind.LaserCutter: return (int)ToolSlot.LaserCutter;
            case PartKind.ChargeLauncher: return (int)ToolSlot.ChargeLauncher;
            case PartKind.OozeBeam: return (int)ToolSlot.OozeBeam;
            case PartKind.TowingTether: return (int)ToolSlot.Tether;
            case PartKind.TractorProjector: return (int)ToolSlot.Tractor;
            case PartKind.MooringClamp: return (int)ToolSlot.Clamps;
            case PartKind.Drill: return (int)ToolSlot.Drills;
            case PartKind.Grinder: return (int)ToolSlot.Grinder;
            default: return -1;
        }
    }

    /// <summary>Goes through the ship's parts once: how many of each tool there are, how hot, and whether any of them can be used now.</summary>
    void ReadTools(ToolKind inHand)
    {
        const int charge = (int)ToolSlot.ChargeLauncher, vein = (int)ToolSlot.VeinCharge, seam = (int)ToolSlot.SeamCharge;
        for (int i = 0; i < ToolsBarRules.Slots; i++)
        {
            toolParts[i] = 0;
            toolWhy[i] = null;
            toolLooks[i].Heat = 0f;
            toolLooks[i].On = false;
        }
        int ready = 0; // bit n: a part of slot n can be used
        ShipAssembly assembly = ship.Assembly;
        if (assembly != null && assembly.Design != null)
        {
            IShipHeat temperatures = assembly.Heat;
            var parts = assembly.Design.Parts;
            for (int p = 0; p < parts.Count; p++)
            {
                ShipPart part = parts[p];
                int slot = part.Built ? SlotOf(part.Kind) : -1;
                if (slot < 0) continue;
                toolParts[slot]++;
                if (temperatures != null)
                {
                    float safe = PartHeat.ShutdownC(part.Kind) - PartHeat.AmbientC;
                    toolLooks[slot].Heat = Mathf.Max(toolLooks[slot].Heat, Mathf.Clamp01((temperatures.Temperature(part) - PartHeat.AmbientC) / Mathf.Max(1f, safe)));
                }
                bool hot = temperatures != null && temperatures.IsShutdown(part);
                if (slot == charge)
                {
                    Judge(charge, ChargeWhy(part, ChargeKind.Blast), ref ready);
                    Judge(vein, ChargeWhy(part, ChargeKind.Vein), ref ready);
                    Judge(seam, ChargeWhy(part, ChargeKind.Seam), ref ready);
                }
                else Judge(slot, hot ? "Too hot" : PartWhy((ToolSlot)slot, part), ref ready);
                if ((slot == (int)ToolSlot.Drills || slot == (int)ToolSlot.Grinder) && ship.IsOn(part)) toolLooks[slot].On = true;
            }
        }
        toolParts[vein] = toolParts[seam] = toolParts[charge];
        toolLooks[vein].Heat = toolLooks[seam].Heat = toolLooks[charge].Heat;
        if (cargoBays == null) cargoBays = ship.GetComponent<CargoBays>();
        if (clampSet == null) clampSet = ship.GetComponent<MooringClamps>();
        toolParts[(int)ToolSlot.BayDoors] = cargoBays != null ? cargoBays.Count : 0;
        if (cargoBays != null && !cargoBays.AnyShutDown) ready |= 1 << (int)ToolSlot.BayDoors; else toolWhy[(int)ToolSlot.BayDoors] = "Too hot";

        toolMask = 0;
        for (int i = 0; i < ToolsBarRules.Slots; i++)
        {
            if (toolParts[i] > 0) toolMask |= 1 << i;
            bool usable = (ready & (1 << i)) != 0;
            if (usable) toolWhy[i] = null;
            toolLooks[i].Count = toolParts[i];
            toolLooks[i].Dim = !usable;
            if (i < ToolsBarRules.HandTools) { toolLooks[i].Active = (int)inHand == i + 1; toolLooks[i].On = usable; }
        }

        IMatterStore storage = ship.Storage;
        bool free = ship.Creative;
        toolLooks[(int)ToolSlot.LaserCutter].Tag = inHand == ToolKind.LaserCutter && toolLaser != null ? toolLaser.ModeTag : null;
        float explosive = storage != null ? storage.Amount(Matter.ExplosiveCharge) : 0f;
        SetToolAmount(ToolSlot.ChargeLauncher, free || toolParts[charge] == 0 ? -1 : Volleys(explosive, ChargeKind.Blast));
        SetToolAmount(ToolSlot.VeinCharge, free || toolParts[charge] == 0 ? -1 : Volleys(explosive, ChargeKind.Vein));
        SetToolAmount(ToolSlot.SeamCharge, free || toolParts[charge] == 0 ? -1 : Volleys(explosive, ChargeKind.Seam));
        SetToolAmount(ToolSlot.OozeBeam, free || storage == null ? -1 : Mathf.FloorToInt(storage.Amount(Matter.OrganicGoo)));

        TowingTether tether = ship.Tether;
        ref ToolsBar.Look pull = ref toolLooks[(int)ToolSlot.Tether];
        pull.Active = tether != null && tether.Latched;
        pull.On = pull.Active || (tether != null && tether.Target != null);
        if (pull.Active) { pull.Dim = false; toolWhy[(int)ToolSlot.Tether] = null; }
        else if (toolWhy[(int)ToolSlot.Tether] == null && tether != null && tether.Target == null) { pull.Dim = true; toolWhy[(int)ToolSlot.Tether] = "Nothing in reach"; }

        TractorGrip beam = ship.Beam;
        ref ToolsBar.Look hold = ref toolLooks[(int)ToolSlot.Tractor];
        hold.Active = beam != null && beam.Holding;
        hold.On = hold.Active || (beam != null && beam.HasAim);
        if (hold.Active) { hold.Dim = !beam.Powered; toolWhy[(int)ToolSlot.Tractor] = beam.Powered ? null : "No power"; }
        else if (toolWhy[(int)ToolSlot.Tractor] == null && beam != null && !beam.HasAim) { hold.Dim = true; toolWhy[(int)ToolSlot.Tractor] = "Nothing in reach"; }
        SetToolAmount(ToolSlot.Tractor, hold.Active ? Mathf.RoundToInt(beam.HeldMass) : -1);

        ref ToolsBar.Look grip = ref toolLooks[(int)ToolSlot.Clamps];
        grip.On = clampSet != null && clampSet.Engaged;
        grip.Active = clampSet != null && clampSet.Holding > 0;
        SetToolAmount(ToolSlot.Clamps, grip.Active ? Mathf.RoundToInt(clampSet.HeldMass) : -1);

        ref ToolsBar.Look doors = ref toolLooks[(int)ToolSlot.BayDoors];
        DoorState door = cargoBays != null ? cargoBays.State : DoorState.Closed;
        doors.On = door != DoorState.Closed;
        doors.Active = door == DoorState.Opening || door == DoorState.Closing;
        SetToolAmount(ToolSlot.BayDoors, cargoBays != null && cargoBays.WeldedCount > 0 ? Mathf.RoundToInt(cargoBays.WeldedMass) : -1);

        if (cargoBays != null && toolWhy[(int)ToolSlot.BayDoors] == null)
            toolWhy[(int)ToolSlot.BayDoors] = cargoBays.RecentlyBlocked ? "A body is in the way" : doors.Active && !cargoBays.Powered ? "No power" : null;

        ref ToolsBar.Look drills = ref toolLooks[(int)ToolSlot.Drills];
        drills.Active = toolDrills != null && toolDrills.Working;
        if (drills.On && !drills.Active && toolDrills != null && toolDrills.Touching && toolWhy[(int)ToolSlot.Drills] == null) toolWhy[(int)ToolSlot.Drills] = "Touching, but not drilling";
        ref ToolsBar.Look wheel = ref toolLooks[(int)ToolSlot.Grinder];
        wheel.Active = ship.Grinder != null && ship.Grinder.Working;
        if (wheel.On && !wheel.Dim && ship.Grinder != null && !ship.Grinder.Powered) { wheel.Dim = true; toolWhy[(int)ToolSlot.Grinder] = "No power"; }
    }

    /// <summary>Notes whether a part can be used: any one that can is enough, else the first one's reason is shown.</summary>
    void Judge(int slot, string why, ref int ready)
    {
        if (why == null) ready |= 1 << slot;
        else if (toolWhy[slot] == null) toolWhy[slot] = why;
    }

    string ChargeWhy(ShipPart part, ChargeKind kind)
    {
        string why = toolCharges != null ? toolCharges.FireRefusal(part, kind) : null;
        return why == "Reloading" ? null : why; // the sweep shows that
    }

    /// <summary>Why this part can't be used now (it isn't too hot), or null.</summary>
    string PartWhy(ToolSlot slot, ShipPart part)
    {
        switch (slot)
        {
            case ToolSlot.MassCannon:
                string why = toolCannon != null ? toolCannon.FireRefusal(part) : null;
                return why == "Firing" ? null : why;
            case ToolSlot.LaserCutter:
                PlanetLaser planet = PlanetLaser.Active;
                return toolLaser == null || !toolLaser.IsBeacon || planet == null ? null : planet.Busy ? "The planet laser is firing" : planet.RechargeLeft > 0f ? "The planet laser is recharging" : null;
            case ToolSlot.OozeBeam:
                return ship.Creative || (ship.Storage != null && ship.Storage.Amount(Matter.OrganicGoo) > 0f) ? null : "Needs Organic Goo";
            case ToolSlot.Clamps:
                return clampSet != null && clampSet.LostPowerRecently ? "Let go: no power" : null;
            case ToolSlot.Drills:
                if (toolDrills == null || !ship.IsOn(part)) return null;
                return toolDrills.Stall == DrillStall.NoPower ? "No power" : toolDrills.Stall == DrillStall.Hot ? "Too hot" : null;
            default:
                return null;
        }
    }

    int Volleys(float explosive, ChargeKind kind)
    {
        float cost = 0f;
        var parts = ship.Assembly.Design.Parts;
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Built && parts[i].Kind == PartKind.ChargeLauncher) cost += ChargeRules.CostFor(Mathf.Max(1, parts[i].Footprint.Volume), kind);
        return Mathf.FloorToInt(explosive / Mathf.Max(1f, cost) + 1e-4f);
    }

    /// <summary>The number in a button's corner (below 0: none); its text is made only when it changes.</summary>
    void SetToolAmount(ToolSlot slot, int amount)
    {
        int i = (int)slot;
        if (toolAmounts[i] == amount) return;
        toolAmounts[i] = amount;
        toolLooks[i].Tag = amount < 0 ? null : ToolsBarRules.Short(amount);
    }

    // ------------------------------------------------------------------ a click

    /// <summary>A button does what its key does; the drills and the grinder, which have none, are switched like in their panels.</summary>
    void ClickTool(ToolSlot slot)
    {
        if (ship == null || tools == null) return;
        toolStamp = -1f;
        switch (slot)
        {
            case ToolSlot.Tether:
                if (ship.Tether == null) break;
                if (ship.Tether.Latched) ship.Tether.Release(); else ship.Tether.TryLatch();
                break;
            case ToolSlot.Tractor:
                if (ship.Beam == null) break;
                if (ship.Beam.Holding) ship.Beam.Release(); else ship.Beam.TryGrip();
                break;
            case ToolSlot.Clamps: if (clampSet != null) clampSet.Toggle(); break;
            case ToolSlot.BayDoors: if (cargoBays != null) cargoBays.Toggle(); break;
            case ToolSlot.Drills: SwitchAll(PartKind.Drill); break;
            case ToolSlot.Grinder: SwitchAll(PartKind.Grinder); break;
            default: tools.PressKey(KindOf(slot)); break;
        }
    }

    void SwitchAll(PartKind kind)
    {
        if (ship.Record == null || ship.Assembly == null || ship.Assembly.Design == null) return;
        PartSwitches.Count(ship.Assembly.Design, ship.Record.Parts, kind, out int on, out int _);
        ship.SetAllOn(kind, on == 0); // the button is lit while any is on: a click puts them all off
    }

    // ------------------------------------------------------------------ the plate and the tooltip

    /// <summary>What the left mouse button does with a tool in hand.</summary>
    string UseOf(ToolKind tool)
    {
        switch (tool)
        {
            case ToolKind.MassCannon: return "hold to charge and fire";
            case ToolKind.LaserCutter: return toolLaser != null && toolLaser.IsBeacon ? "click to call the laser" : "hold to cut";
            case ToolKind.OozeBeam: return "click to lock on";
            default: return "click to throw";
        }
    }

    void ShowToolPlate(ToolKind tool)
    {
        if (tool == ToolKind.None) { shownTool = tool; toolsBar.SetPlate(null, null, null); return; }
        int count = toolParts[(int)tool - 1];
        string next = tool == ToolKind.LaserCutter ? LaserCutter.KeyHintOf(tools) : "put away";
        if (tool != shownTool || count != shownToolCount || next != shownToolNext)
        {
            shownTool = tool; shownToolCount = count; shownToolNext = next;
            string name = ShipTools.NameOf(tool);
            shownToolTitle = count > 1 ? name + "  <size=75%><color=#" + Ui.HexDim + ">x" + count + "</color></size>" : name;
            shownToolUse = "Left mouse: " + UseOf(tool) + "\u2003<color=#" + Ui.HexAccent + ">" + toolKeys[(int)tool - 1] + "</color> " + next;
            shownToolMissing = "<color=#" + Hex(alert) + ">No " + name + " on the ship.</color>\n<size=85%><color=#" + Ui.HexDim + ">Build one facing where you want to work.</color></size>";
        }
        toolsBar.SetPlate(shownToolTitle, shownToolUse, count == 0 ? shownToolMissing : tools.Status);
    }

    /// <summary>The hovered button's tooltip; made again only when something it says changed.</summary>
    string ToolTip()
    {
        int i = toolsBar.Hovered;
        if (i < 0 || (toolMask & (1 << i)) == 0) { tipSlot = -1; return null; }
        ToolsBar.Look look = toolLooks[i];
        if (i == tipSlot && toolWhy[i] == tipWhy && look.Tag == tipTag && look.On == tipOn && look.Active == tipActive) return tipLine;
        tipSlot = i; tipWhy = toolWhy[i]; tipTag = look.Tag; tipOn = look.On; tipActive = look.Active;
        var slot = (ToolSlot)i;
        toolSb.Clear();
        toolSb.Append("<b>").Append(TipName(slot)).Append("</b>");
        if (!string.IsNullOrEmpty(toolKeys[i])) toolSb.Append("  <color=#").Append(Ui.HexAccent).Append(">[").Append(toolKeys[i]).Append("]</color>");
        toolSb.Append("\n<size=88%><color=#").Append(Ui.HexDim).Append('>').Append(TipUse(slot, look)).Append("</color></size>");
        if (tipWhy != null) toolSb.Append("\n<color=#").Append(Ui.HexAmber).Append('>').Append(tipWhy).Append("</color>");
        return tipLine = toolSb.ToString();
    }

    static string TipName(ToolSlot slot)
    {
        switch (slot)
        {
            case ToolSlot.Tether: return PartDef.Of(PartKind.TowingTether).Name;
            case ToolSlot.Tractor: return PartDef.Of(PartKind.TractorProjector).Name;
            case ToolSlot.Clamps: return "Mooring clamps";
            case ToolSlot.BayDoors: return "Bay doors";
            case ToolSlot.Drills: return "Drills";
            case ToolSlot.Grinder: return "Grinder";
            default: return ShipTools.NameOf(KindOf(slot));
        }
    }

    string TipUse(ToolSlot slot, in ToolsBar.Look look)
    {
        switch (slot)
        {
            case ToolSlot.Tether: return look.Active ? "Towing. Click to let go" : "Click to latch on to what you aim at";
            case ToolSlot.Tractor: return look.Active ? "Gripping " + look.Tag + " Mass. Click to let go" : "Click to grip the body or ship you aim at";
            case ToolSlot.Clamps: return look.Active ? "Holding " + look.Tag + " Mass. Click to let go" : look.On ? "Engaged, nothing touching. Click to switch off" : "Off. Click to grip what touches them";
            case ToolSlot.BayDoors: return (look.Active ? "Moving. " : look.On ? "Open. " : "Closed. ") + (look.Tag != null ? "Carrying " + look.Tag + " Mass. " : "") + (look.On ? "Click to close" : "Click to open");
            case ToolSlot.Drills:
            case ToolSlot.Grinder: return look.Active ? "Working. Click to switch off" : look.On ? "On. Click to switch off" : "Off. Click to switch on";
        }
        string use = look.Active ? "In hand" : "Click to take in hand";
        if (slot == ToolSlot.OozeBeam && look.Tag != null) use += ". " + look.Tag + " Organic Goo";
        else if (look.Tag != null && slot != ToolSlot.LaserCutter) use += ". Enough for " + look.Tag;
        return use;
    }

    // ------------------------------------------------------------------ room for it

    /// <summary>
    /// While the bar is where it hangs by default, the job tracker ends short of it and toasts go past it and its plate (over the dock prompt); moved
    /// away by the player, both are as before.
    /// </summary>
    void MakeRoomForTools()
    {
        float trackerEnd = 0f, toastAt = 0f;
        float scale = Mathf.Max(0.01f, strip.Canvas.scaleFactor);
        if (toolsBar.Showing)
        {
            toolsBar.Bar.GetWorldCorners(toolCorners); // an overlay canvas: screen pixels
            float near = (HudStrip.BarHeight + ToolsBarRules.Height) * scale;
            bool docked = HudStrip.AtBottom ? toolCorners[0].y < near : toolCorners[1].y > Screen.height - near;
            if (docked)
            {
                trackerEnd = toolCorners[0].x / scale - 8f;
                float hudScale = prompt != null && prompt.canvas != null ? prompt.canvas.scaleFactor : scale;
                toastAt = HudStrip.AtBottom ? ToastOverPrompt * hudScale / scale : HudStrip.BarHeight + ToolsBarRules.Height + 62f;
            }
        }
        strip.MakeRoom(trackerEnd, toastAt);
    }

    /// <summary>The bar and its plate are up under a strip along the top: how much lower what stood there goes.</summary>
    float ToolsBarDrop => toolsBar != null && toolsBar.Showing && !HudStrip.AtBottom ? ToolsBarRules.Height + 58f : 0f;
}
