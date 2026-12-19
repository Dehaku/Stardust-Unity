using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the ship's Specialized producers (ProducerRules): each physics step a built producer that is switched on, isn't too hot and has power
/// takes its rare material's recipe inputs from the hold and puts the material in, 0.1 Mass a second a block. It stops when the inputs run out
/// or the hold is over capacity. It gives off Low heat while it works, and its glow (the view's flame) shows it is working. Reads nothing
/// positional but the part's own centre, so a floating-origin shift changes nothing. Added to every ship by HeatGenerators.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipProducers : MonoBehaviour, IPartPanelSource
{
    /// <summary>What a producer is doing, for its panel.</summary>
    enum State { Working, Off, TooHot, NoPower, NoInputs, HoldFull }

    readonly List<ShipPart> producers = new List<ShipPart>();
    readonly Dictionary<int, State> state = new Dictionary<int, State>();
    readonly Dictionary<int, float> rate = new Dictionary<int, float>();
    ShipAssembly assembly;
    Ship vessel;

    void Awake() { assembly = GetComponent<ShipAssembly>(); vessel = GetComponent<Ship>(); }
    void OnEnable() { if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        producers.Clear();
        state.Clear();
        rate.Clear();
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
            if (SpecializedProducers.Is(p.Kind) && p.Built) producers.Add(p);
    }

    void FixedUpdate()
    {
        if (producers.Count == 0 || assembly == null || vessel == null) return;
        IMatterStore hold = vessel.Storage;
        IShipHeat heat = assembly.Heat;
        IPowerSource power = assembly.Power;
        float dt = Time.fixedDeltaTime;
        foreach (ShipPart p in producers)
        {
            Matter material = SpecializedProducers.MaterialOf(p.Kind);
            State s = Step(p, material, dt, hold, heat, power, out float made);
            state[p.Id] = s;
            rate[p.Id] = dt > 0f ? made / dt : 0f;
            assembly.ViewOf(p)?.SetFlame(s == State.Working ? 1f : 0f);
        }
    }

    State Step(ShipPart p, Matter material, float dt, IMatterStore hold, IShipHeat heat, IPowerSource power, out float made)
    {
        made = 0f;
        if (!vessel.IsOn(p)) return State.Off;
        if (heat != null && heat.IsShutdown(p)) return State.TooHot;
        float budget = ProducerRules.RateFor(p.Footprint.Volume) * dt;
        float amount = ProducerRules.Possible(material, budget, hold, out ProducerStatus status);
        if (amount <= 0f) return status == ProducerStatus.StorageFull ? State.HoldFull : State.NoInputs;
        if (power != null && !(power is IPowerRequester req ? req.Draw(PowerUser.Machines, p.Id, p.PowerUse) : power.Draw(PowerUser.Machines, p.PowerUse))) return State.NoPower;
        made = ProducerRules.Make(material, amount, hold, p.Center);
        heat?.Produce(p, PartHeat.WorkKW(p) * (budget > 0f ? Mathf.Min(1f, made / budget) : 0f));
        return State.Working;
    }

    // ------------------------------------------------------------------ the part panel

    public void Describe(ShipPart part, PartPanel panel)
    {
        if (!SpecializedProducers.Is(part.Kind)) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Matter material = SpecializedProducers.MaterialOf(part.Kind);
        panel.Section("Producer");
        panel.Readout("Makes", () => MatterInfo.DisplayName(material));
        panel.Readout("Status", () =>
        {
            if (!part.Built) return "Not built yet";
            if (!state.TryGetValue(part.Id, out State s)) return "-";
            switch (s)
            {
                case State.Working: return "Working";
                case State.Off: return "Off";
                case State.TooHot: return "<color=#FF6B6B>Shut down: too hot</color>";
                case State.NoPower: return "<color=#FFB45A>No power</color>";
                case State.HoldFull: return "<color=#FFB45A>Hold full</color>";
                default: return "<color=#FFB45A>Missing input</color>";
            }
        });
        panel.Readout("Rate", () => (rate.TryGetValue(part.Id, out float r) ? r : 0f).ToString("0.00", culture) + " of " + ProducerRules.RateFor(part.Footprint.Volume).ToString("0.##", culture) + " Mass/s");
        panel.Readout("Needs", () =>
        {
            Recipe recipe = Recipes.For(material);
            if (recipe == null) return "-";
            var sb = new System.Text.StringBuilder();
            foreach (RecipePart rp in recipe.Parts)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Mathf.RoundToInt(rp.Share * 100f)).Append("% ").Append(MatterInfo.DisplayName(rp.Matter));
            }
            return sb.ToString();
        });
    }
}
