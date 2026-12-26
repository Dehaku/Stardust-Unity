using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Scan tab: pick a matter bodies are made of and let the Sensor Array charge a scan pulse for it (ScanRules: 1 MJ at 100 kW). When it is
/// full, a soft green pulse spreads from the ship, and every body within 4 km holding the matter (stand-ins too) answers with one of its own.
/// The tab shows the charge, what holds it up, and what the last scan found. With no Sensor Array of its own, the ship scans with one on a ship docked
/// to it (the pulse goes out from that ship).
/// </summary>
public partial class CraftingWindow
{
    int scanPick = -1; // the matter picked, as its Matter index

    static readonly List<int> scanGroup = new List<int>();

    /// <summary>The Sensor Array that scans for the flown ship: its own when it has one fitted (or is charging), else the first one fitted on a ship docked to it.</summary>
    SensorArray Sensor
    {
        get
        {
            if (crafting == null) return null;
            SensorArray own = crafting.GetComponent<SensorArray>();
            if (own != null && (own.Installed || own.Scanning)) return own;
            Ship ship = crafting.GetComponent<Ship>();
            FleetManager fleet = FleetManager.Active;
            if (ship == null || fleet == null || DockGroups.Active == null || !DockGroups.Active.IsDocked(ship.Id)) return own;
            DockGroups.Active.GroupOf(ship.Id, scanGroup);
            foreach (int id in scanGroup)
            {
                Ship other = id == ship.Id ? null : fleet.LiveShip(id);
                if (other != null && other.Sensor != null && (other.Sensor.Installed || other.Sensor.Scanning)) return other.Sensor;
            }
            return own;
        }
    }

    /// <summary>The Sensor Array is on another ship (docked to the flown one).</summary>
    bool SensorBorrowed(SensorArray s) => s != null && crafting != null && s.gameObject != crafting.gameObject;

    /// <summary>The window closes itself when the scan it shows lets its pulse go, so the player sees the pulses (the user, 2026-12-25).</summary>
    void PulseCloses()
    {
        bool charging = false;
        tabRefresh[(int)Tab.Scan].Add(() =>
        {
            SensorArray s = Sensor;
            bool now = s != null && s.Scanning;
            if (charging && !now && s != null && s.HasScanned && Time.time - s.LastScan.Time < 1.5f && crafting != null) crafting.PanelOpen = false;
            charging = now;
        });
    }

    static string ShipName(SensorArray s) { Ship sh = s.GetComponent<Ship>(); return sh != null && sh.Record != null ? sh.Record.Name : "a docked ship"; }

    void BuildScan(RectTransform page)
    {
        RectTransform box = Ui.Node("Scan", page).Anchors(new Vector2(0f, 0f), new Vector2(0.6f, 1f), Vector2.zero, new Vector2(-8f, 0f));
        RectTransform body = Ui.Section(box, "SCAN PULSE", "find a matter nearby");
        var kinds = new List<Matter>();
        var names = new List<string>();
        for (int i = 0; i < MatterInfo.Count; i++)
        {
            var m = (Matter)i;
            if (MatterInfo.Group(m) == MatterGroup.Natural || AsteroidFamily.InBodies(m)) { kinds.Add(m); names.Add(MatterInfo.DisplayName(m)); }
        }
        Caption(body, "MATTER").rectTransform.TopLeft(20f, 14f, 200f, 22f);
        SearchDropdown matter = Dropdown(body, 20f, 40f, 320f, 40f, names, scanPick >= 0 ? kinds.IndexOf((Matter)scanPick) : -1, PickScan, "pick a matter...");
        void PickScan(int i) => scanPick = i >= 0 && i < kinds.Count ? (int)kinds[i] : -1;
        Matter? advised = null; // what the First Hour asks to scan for is picked once; the player can pick anything else after
        Button scan = Ui.Button(body, "Scan", UiButton.Primary, () =>
        {
            SensorArray s = Sensor;
            if (s == null) return;
            if (s.Scanning) { s.CancelScan(); return; }
            if (scanPick < 0) return;
            string why = s.StartScan((Matter)scanPick, crafting.GetComponent<Ship>());
            if (why != null && Player.Active != null) Player.Active.Say(why);
        }, 20f);
        ((RectTransform)scan.transform).TopLeft(352f, 40f, 160f, 40f);
        GuideTag.Set(scan, FirstHourGuide.ScanKey);

        Caption(body, "CHARGE").rectTransform.TopBand(20f, 20f, 100f, 22f);
        var bar = new Ui.Bar(body, false, false, 10f);
        bar.Track.TopBand(20f, 20f, 128f, 10f);
        TMP_Text charge = Ui.Label(body, "", 18f, Ui.Text, UiWeight.SemiBold);
        charge.rectTransform.TopBand(20f, 20f, 144f, 28f);

        Caption(body, "LAST SCAN").rectTransform.TopBand(20f, 20f, 190f, 22f);
        TMP_Text last = Ui.Label(body, "", 19f, Ui.Text, UiWeight.SemiBold);
        last.rectTransform.TopBand(20f, 20f, 214f, 30f);

        TMP_Text about = Ui.Para(body,
            $"A scan takes {ScanRules.EnergyKJ / 1000f:0.#} MJ, drawn at {ScanRules.ChargeKW:0} kW ({ScanRules.ChargeSeconds:0} s with power to spare). " +
            $"When it is full, a pulse spreads {ScanRules.Range / 1000.0:0.#} km from the ship, and every body within reach that holds the matter " +
            "answers with a soft green pulse as the wave reaches it, the far ones (stand-ins) too. It says which bodies hold it, not how much.",
            17f, Ui.Dim);
        about.rectTransform.Stretch(20f, 266f, 20f, 16f);

        tabRefresh[(int)Tab.Scan].Add(() =>
        {
            if (advised != FirstHourRunner.WantedScan)
            {
                advised = FirstHourRunner.WantedScan;
                if (advised is Matter m) { PickScan(kinds.IndexOf(m)); matter.Set(names, kinds.IndexOf(m), PickScan, "pick a matter..."); }
            }
            SensorArray s = Sensor;
            bool installed = s != null && s.Installed;
            Ui.LabelOf(scan).text = s != null && s.Scanning ? "Cancel" : "Scan";
            scan.interactable = installed && (s.Scanning || scanPick >= 0);
            float kj = s != null ? s.ScanCharge : 0f;
            bar.Show(kj, 0f, ScanRules.EnergyKJ, ScanRules.EnergyKJ, s != null && s.Scanning && s.ScanStall != null ? Ui.Amber : Ui.Good);
            string from = installed && SensorBorrowed(s) ? Ui.Colored("  ·  using " + ShipName(s) + "'s Sensor Array", Ui.HexDim) : "";
            if (!installed) charge.text = Ui.Colored("No Sensor Array on this ship or a ship docked to it: fit one to scan.", Ui.HexAmber);
            else if (!s.Scanning) charge.text = Ui.Colored("Idle", Ui.HexDim) + from;
            else
            {
                string line = $"{MatterInfo.DisplayName(s.ScanMatter)}  ·  {kj:N0} / {ScanRules.EnergyKJ:N0} kJ";
                charge.text = (s.ScanStall != null ? line + Ui.Colored("  ·  " + s.ScanStall, Ui.HexAmber) : line + Ui.Colored($"  ·  {ScanRules.ChargeKW:0} kW", Ui.HexDim)) + from;
            }
            if (s == null || !s.HasScanned) last.text = Ui.Colored("none yet", Ui.HexDim);
            else
            {
                SensorArray.ScanResult r = s.LastScan;
                string ago = Ui.Colored($"  ·  {Mathf.Max(0f, Time.time - r.Time):0} s ago", Ui.HexDim);
                last.text = (r.Found > 0 ? SensorArray.ScanLine(r).Replace("Scan: ", "") : Ui.Colored(SensorArray.ScanLine(r).Replace("Scan: ", ""), Ui.HexAmber)) + ago;
            }
        });
        PulseCloses();
        TopChip(Tab.Scan, () => { SensorArray s = Sensor; return s == null || !s.Installed ? "no Sensor Array" : SensorBorrowed(s) ? ShipName(s) + "'s Sensor Array" : "Sensor Array"; },
                () => Sensor != null && Sensor.Installed ? Ui.Dim : Ui.Amber);
    }
}
