using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

/// <summary>
/// Runs the ship's Fusion and Fission converters (ConverterRules): each physics step a built converter that is switched on, has a recipe picked and
/// isn't too hot takes the power it is set to, or what is spare, and turns elements from the hold into others at the speed that power pays for. It
/// makes heat as hard as it runs, and its glow (the view's flame) shows it is working. The recipe, power and limits are set on the part's own panel
/// here and saved with the part: nothing else on the ship picks or reads them. Reads nothing positional but the part's own centre, so a
/// floating-origin shift changes nothing. Added to every ship by HeatGenerators.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipConverters : MonoBehaviour, IPartPanelSource
{
    readonly List<ShipPart> converters = new List<ShipPart>();
    readonly Dictionary<int, ConverterRun> runs = new Dictionary<int, ConverterRun>();
    ShipAssembly assembly;
    Ship vessel;

    void Awake() { assembly = GetComponent<ShipAssembly>(); vessel = GetComponent<Ship>(); }
    void OnEnable() { if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        converters.Clear();
        if (assembly == null || assembly.Design == null) { runs.Clear(); return; }
        foreach (ShipPart p in assembly.Design.Parts) if (Conversions.IsConverter(p.Kind) && p.Built) converters.Add(p);
        if (converters.Count == 0) runs.Clear();
    }

    /// <summary>What a converter is doing (null before its first step).</summary>
    public ConverterRun RunOf(ShipPart part) => part != null && runs.TryGetValue(part.Id, out ConverterRun r) ? r : null;

    /// <summary>How hard the hardest-running converter of a kind runs, 0 to 1 of full power, and where it is on the ship (for its sound).</summary>
    public float HardestRun(PartKind kind, out Vector3 centre)
    {
        float best = 0f;
        centre = Vector3.zero;
        foreach (ShipPart p in converters)
        {
            if (p.Kind != kind || !runs.TryGetValue(p.Id, out ConverterRun run)) continue;
            float share = Mathf.Clamp01(run.PowerKW / Mathf.Max(1f, ConverterRules.PowerAt(kind, p.Tier)));
            if (share > best) { best = share; centre = p.Center.ToVector3(); }
        }
        return best;
    }

    void FixedUpdate()
    {
        if (converters.Count == 0 || assembly == null || vessel == null || vessel.Record == null) return;
        float dt = Time.fixedDeltaTime;
        foreach (ShipPart p in converters)
        {
            if (!runs.TryGetValue(p.Id, out ConverterRun run)) runs[p.Id] = run = new ConverterRun();
            float share = Step(p, run, dt);
            assembly.ViewOf(p)?.SetFlame(share > 0f ? 0.3f + 0.7f * Mathf.Sqrt(Mathf.Sqrt(share)) : 0f); // a trickle still glows
        }
    }

    /// <summary>One physics step of one converter; returns how hard it ran, 0 to 1 of full power.</summary>
    float Step(ShipPart p, ConverterRun run, float dt)
    {
        ConverterSetup setup = vessel.Record.Parts.Get(p).Converter;
        IShipHeat heat = assembly.Heat;
        bool off = !vessel.IsOn(p), hot = heat != null && heat.IsShutdown(p);
        if (off || hot)
        {
            run.Status = off ? ConverterStatus.Off : ConverterStatus.TooHot;
            run.Rate = run.PowerKW = 0f;
            return 0f;
        }
        float rate = ConverterRules.RateAt(p.Kind, p.Tier), full = ConverterRules.PowerAt(p.Kind, p.Tier);
        IMatterStore hold = vessel.Storage;
        float kW = ConverterRules.Want(run, setup != null ? Conversions.Find(p.Kind, setup.Recipe) : null, setup, hold, rate, full, dt);
        if (kW > 0f && assembly.Power is ShipPower power) kW = power.DrawUpTo(PowerUser.Machines, p.Id, kW, setup.OnSpare);
        float share = ConverterRules.Work(run, setup, kW, hold, p.Center, rate, full, dt);
        if (share > 0f) heat?.Produce(p, PartHeat.WorkKW(p) * share);
        return share;
    }

    // ------------------------------------------------------------------ the part panel

    /// <summary>Changes a converter's settings (made the first time) and saves them with the ship.</summary>
    public void ChangeSetup(ShipPart part, System.Action<ConverterSetup> change)
    {
        if (vessel == null || vessel.Record == null || part == null || !Conversions.IsConverter(part.Kind)) return;
        PartState state = vessel.Record.Parts.Get(part);
        if (state.Converter == null) state.Converter = new ConverterSetup();
        change(state.Converter);
        vessel.Fleet?.NoteChanged();
    }

    static readonly ConverterSetup unset = new ConverterSetup();
    ConverterSetup SetupOf(ShipPart part) => vessel != null && vessel.Record != null && vessel.Record.Parts.Get(part).Converter is ConverterSetup s ? s : unset;

    static readonly string[] StockNames = System.Array.ConvertAll(ConverterRules.StockSteps, v => v.ToString("N0", CultureInfo.InvariantCulture));

    static int IndexOf(IReadOnlyList<Conversion> recipes, string id)
    {
        for (int i = 0; i < recipes.Count; i++) if (recipes[i].Id == id) return i;
        return -1;
    }

    static string Percent(float share) => Mathf.Max(1, Mathf.RoundToInt(share * 100f)) + "%";

    /// <summary>
    /// A converter's panel: the recipe, its inputs and results with what the hold has of each, the power it may take, the two stock limits, and what
    /// it is doing (the On/Off switch is the Switch section's).
    /// </summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (!Conversions.IsConverter(part.Kind)) return;
        bool fusion = part.Kind == PartKind.FusionConverter;
        IReadOnlyList<Conversion> recipes = Conversions.For(part.Kind);
        var names = new List<string> { "Pick one" };
        foreach (Conversion c in recipes) names.Add(c.Name.Replace(" (", " <size=75%>(")); // the longest would not fit at full size
        float full = ConverterRules.PowerAt(part.Kind, part.Tier), rate = ConverterRules.RateAt(part.Kind, part.Tier);
        string[] powers = System.Array.ConvertAll(ConverterRules.PowerSteps, s => s > 0f ? ConverterRules.PowerText(full * s) + " (" + PartFacts.Num(s * 100f) + "%)" : "Spare power only");
        string Held(Matter m) => vessel == null || vessel.Storage == null ? "-" : vessel.Storage.Amount(m).ToString("N0", CultureInfo.InvariantCulture);

        panel.Section("Recipe");
        panel.Choice(fusion ? "Makes" : "Splits", () => names, () => IndexOf(recipes, SetupOf(part).Recipe) + 1, i => ChangeSetup(part, s => s.Recipe = i > 0 ? recipes[i - 1].Id : null));
        panel.Dynamic(() => IndexOf(recipes, SetupOf(part).Recipe), p =>
        {
            Conversion recipe = Conversions.Find(part.Kind, SetupOf(part).Recipe);
            if (recipe == null) return;
            void Side(string label, IReadOnlyList<RecipePart> side)
            {
                for (int i = 0; i < side.Count; i++)
                {
                    RecipePart r = side[i];
                    p.Readout(i == 0 ? label : "", () => MatterInfo.DisplayName(r.Matter) + (side.Count > 1 ? " " + Percent(r.Share) : "") + "  (have " + Held(r.Matter) + ")");
                }
            }
            Side("Takes", recipe.Inputs);
            Side("Gives", recipe.Outputs);
            p.Readout("At full power", () => ConverterRules.RateText(rate * recipe.Speed));
            string[] stops = System.Array.ConvertAll(StockNames, n => n + " <size=75%>" + MatterInfo.DisplayName(recipe.Main)); // which of the results it counts
            p.Choice("Stop at", () => stops, () => ConverterRules.Nearest(ConverterRules.StockSteps, SetupOf(part).StopAt),
                     i => ChangeSetup(part, s => s.StopAt = ConverterRules.StockSteps[i]));
            p.Choice("Always keep", () => StockNames, () => ConverterRules.Nearest(ConverterRules.StockSteps, SetupOf(part).Keep),
                     i => ChangeSetup(part, s => s.Keep = ConverterRules.StockSteps[i]));
        });
        panel.Section("Converter");
        panel.Choice("Power", () => powers, () => ConverterRules.Nearest(ConverterRules.PowerSteps, SetupOf(part).Power),
                     i => ChangeSetup(part, s => s.Power = ConverterRules.PowerSteps[i]));
        panel.Readout("Status", () => StatusText(part, fusion));
        panel.Readout("Draws", () => ConverterRules.PowerText(RunOf(part)?.PowerKW ?? 0f));
        panel.Readout("Rate", () => ConverterRules.RateText(RunOf(part)?.Rate ?? 0f));
    }

    string StatusText(ShipPart part, bool fusion)
    {
        if (!part.Built) return "Not built yet";
        ConverterRun run = RunOf(part);
        if (run == null) return "-";
        switch (run.Status)
        {
            case ConverterStatus.NoRecipe: return "No recipe picked";
            case ConverterStatus.Off: return "Off";
            case ConverterStatus.TooHot: return "<color=#FF6B6B>Shut down: too hot</color>";
            case ConverterStatus.Working: return fusion ? "Fusing" : "Splitting";
            case ConverterStatus.ShortOfPower: return "<color=#FFB45A>Slowed: short of power</color>";
            case ConverterStatus.NoPower: return "<color=#FFB45A>No power</color>";
            case ConverterStatus.NoSpare: return "Waiting for spare power";
            case ConverterStatus.NoInputs: return "<color=#FFB45A>Not enough " + MatterInfo.DisplayName(run.Short) + "</color>";
            case ConverterStatus.StockReached: return "Stock reached";
            default: return "<color=#FFB45A>Hold full</color>";
        }
    }
}
