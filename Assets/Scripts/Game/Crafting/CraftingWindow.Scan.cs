using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Scan tab: pick a matter bodies are made of and let the Sensor Array charge a scan pulse for it (ScanRules: 1 MJ at 100 kW). When it is
/// full, a soft green pulse spreads from the ship, and every body within 4 km holding the matter (stand-ins too) answers with one of its own.
/// The tab shows the charge, what holds it up, and what the last scan found.
/// </summary>
public partial class CraftingWindow
{
    int scanPick = -1; // the matter picked, as its Matter index

    SensorArray Sensor => crafting != null ? crafting.GetComponent<SensorArray>() : null;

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
        Dropdown(body, 20f, 40f, 320f, 40f, names, scanPick >= 0 ? kinds.IndexOf((Matter)scanPick) : -1, i => scanPick = i >= 0 && i < kinds.Count ? (int)kinds[i] : -1, "pick a matter...");
        Button scan = Ui.Button(body, "Scan", UiButton.Primary, () =>
        {
            SensorArray s = Sensor;
            if (s == null) return;
            if (s.Scanning) { s.CancelScan(); return; }
            if (scanPick < 0) return;
            string why = s.StartScan((Matter)scanPick);
            if (why != null && Player.Active != null) Player.Active.Say(why);
        }, 20f);
        ((RectTransform)scan.transform).TopLeft(352f, 40f, 160f, 40f);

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
            SensorArray s = Sensor;
            bool installed = s != null && s.Installed;
            Ui.LabelOf(scan).text = s != null && s.Scanning ? "Cancel" : "Scan";
            scan.interactable = installed && (s.Scanning || scanPick >= 0);
            float kj = s != null ? s.ScanCharge : 0f;
            bar.Show(kj, 0f, ScanRules.EnergyKJ, ScanRules.EnergyKJ, s != null && s.Scanning && s.ScanStall != null ? Ui.Amber : Ui.Good);
            if (!installed) charge.text = Ui.Colored("No Sensor Array on this ship: fit one to scan.", Ui.HexAmber);
            else if (!s.Scanning) charge.text = Ui.Colored("Idle", Ui.HexDim);
            else
            {
                string line = $"{MatterInfo.DisplayName(s.ScanMatter)}  ·  {kj:N0} / {ScanRules.EnergyKJ:N0} kJ";
                charge.text = s.ScanStall != null ? line + Ui.Colored("  ·  " + s.ScanStall, Ui.HexAmber) : line + Ui.Colored($"  ·  {ScanRules.ChargeKW:0} kW", Ui.HexDim);
            }
            if (s == null || !s.HasScanned) last.text = Ui.Colored("none yet", Ui.HexDim);
            else
            {
                SensorArray.ScanResult r = s.LastScan;
                string ago = Ui.Colored($"  ·  {Mathf.Max(0f, Time.time - r.Time):0} s ago", Ui.HexDim);
                last.text = (r.Found > 0 ? SensorArray.ScanLine(r).Replace("Scan: ", "") : Ui.Colored(SensorArray.ScanLine(r).Replace("Scan: ", ""), Ui.HexAmber)) + ago;
            }
        });
        TopChip(Tab.Scan, () => Sensor != null && Sensor.Installed ? "Sensor Array" : "no Sensor Array", () => Sensor != null && Sensor.Installed ? Ui.Dim : Ui.Amber);
    }
}
