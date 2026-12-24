using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the ship's Scoops (ScoopRules): a few times a second it finds the envelope bodies around the ship (Envelopes: stars now, gas
/// giants later), works out what one full Scoop gathers there (EnvelopeRules.ScoopPerSecond), and puts each working Scoop's share
/// (its exposure x its size bonus) into the hold, nearest the Scoop first. A Scoop that is switched off, shut down by heat or unbuilt
/// gathers nothing. Needs no power. The Scoop's glow (its view's flame) shows how hard it is gathering. Galactic doubles throughout, so a
/// forced shift changes nothing. Added to every ship by HeatGenerators (and by the scene builder).
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipScoops : MonoBehaviour, IPartPanelSource
{
    /// <summary>Seconds between gathers.</summary>
    const float TickSeconds = 0.25f;
    /// <summary>The glow is full at this many Mass a second per Scoop.</summary>
    const float FullGlowRate = 0.5f;

    readonly List<ShipPart> scoops = new List<ShipPart>();
    readonly Dictionary<int, float> strength = new Dictionary<int, float>();
    readonly Dictionary<int, float> rateOf = new Dictionary<int, float>();
    readonly List<EnvelopeBody> near = new List<EnvelopeBody>();
    float[] perSecond = new float[0], waiting = new float[0];
    /// <summary>What the ship's Scoops actually put into the hold over the last minute (runtime only; shown on the Scoop's panel).</summary>
    readonly IntakeWindow intake = new IntakeWindow(MatterInfo.Count);
    ShipAssembly assembly;
    Ship vessel;
    float timer;
    bool full;

    /// <summary>What one full Scoop gathers each second here, all matters together (as of the last gather).</summary>
    public float RatePerScoop { get; private set; }
    /// <summary>What all the ship's Scoops gather each second now.</summary>
    public float TotalRate { get; private set; }
    /// <summary>The envelope body the richest gathering comes from, or null in open space.</summary>
    public string Source { get; private set; }

    void Awake() { assembly = GetComponent<ShipAssembly>(); vessel = GetComponent<Ship>(); }
    void OnEnable() { if (assembly != null) { assembly.Changed += Rescan; Rescan(); } }
    void OnDisable() { if (assembly != null) assembly.Changed -= Rescan; }

    void Rescan()
    {
        scoops.Clear();
        strength.Clear();
        if (assembly == null || assembly.Design == null) return;
        foreach (ShipPart p in assembly.Design.Parts)
            if (p.Kind == PartKind.Scoop && p.Built) { scoops.Add(p); strength[p.Id] = ScoopRules.Strength(assembly.Design, p); }
    }

    void FixedUpdate()
    {
        if (scoops.Count == 0 || assembly == null) return;
        timer -= Time.fixedDeltaTime;
        if (timer > 0f) return;
        float dt = TickSeconds - timer;
        timer = TickSeconds;

        if (perSecond.Length < MatterInfo.Count) { perSecond = new float[MatterInfo.Count]; waiting = new float[MatterInfo.Count]; }
        GalacticPosition at = WorldOrigin.ToGalactic(transform.position);
        Envelopes.Near(at, near);
        RatePerScoop = (float)EnvelopeRules.ScoopPerSecond(at, near, perSecond);
        Source = null;
        double best = EnvelopeRules.TraceScoopRate;
        foreach (EnvelopeBody b in near)
        {
            double r = b.Envelope.ScoopRate(b.Altitude(at));
            if (r > best) { best = r; Source = b.Name; }
        }
        // A solar flare blows gas past the ship: more to gather, with Helium-3 in it.
        float wind = SunRunner.FlareAt(at) * FlareRules.ScoopRate;
        if (wind > 0f) wind *= 1f - SunShadow.Hidden(at, SunRunner.Home);
        if (wind > 0f)
        {
            foreach (KeyValuePair<Matter, float> kv in FlareRules.ScoopMix) perSecond[(int)kv.Key] += wind * kv.Value;
            RatePerScoop += wind;
            if (wind > best) Source = "a solar flare";
        }

        IMatterStore hold = vessel != null ? vessel.Storage : null;
        IShipHeat heat = assembly.Heat;
        float working = 0f;
        Vec3 from = Vec3.Zero;
        rateOf.Clear();
        foreach (ShipPart p in scoops)
        {
            bool on = (vessel == null || vessel.IsOn(p)) && (heat == null || !heat.IsShutdown(p));
            float s = on && hold != null ? strength[p.Id] : 0f;
            rateOf[p.Id] = RatePerScoop * s;
            assembly.ViewOf(p)?.SetFlame(Mathf.Clamp01(RatePerScoop * s / FullGlowRate));
            if (s > 0f) { working += s; from = p.Center; }
        }
        TotalRate = RatePerScoop * working;
        if (working <= 0f || hold == null) return;

        bool roomLeft = true;
        for (int m = 0; m < MatterInfo.Count; m++)
        {
            if (perSecond[m] <= 0f) continue;
            waiting[m] += perSecond[m] * working * dt;
            if (waiting[m] < ScoopRules.DepositStep) continue;
            float put = hold.Deposit((Matter)m, waiting[m], from);
            if (put > 0f) intake.Add(m, put, Time.timeAsDouble);
            if (put < waiting[m] - 1e-4f) roomLeft = false;
            waiting[m] = roomLeft ? waiting[m] - put : 0f; // a full hold: what didn't fit is lost to space, not kept waiting forever
        }
        if (!roomLeft && !full && vessel != null && vessel.IsPiloted) assembly.Announce("Scoops: the hold is full");
        full = !roomLeft;
    }

    // ------------------------------------------------------------------ the part panel

    public void Describe(ShipPart part, PartPanel panel)
    {
        if (part.Kind != PartKind.Scoop) return;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        panel.Section("Scoop");
        panel.Readout("Gathering", () =>
        {
            if (!part.Built) return "Not built yet";
            float r = rateOf.TryGetValue(part.Id, out float v) ? v : 0f;
            return r >= 0.1f ? r.ToString("0.00", culture) + " Mass a second" : (r * 3600f).ToString("0.0", culture) + " Mass an hour";
        });
        panel.Readout("From", () => Source ?? "open space (a trickle)");
        panel.Readout("View of space", () => part.Built && assembly != null ? Mathf.RoundToInt(ScoopRules.Exposure(assembly.Design, part) * 100f) + "%" : "-");

        // What the ship's Scoops put into the hold, all together (they share the hold), per matter.
        panel.Section("Recent intake (last minute)");
        panel.Readout("Matter", () => "per second  |  per minute");
        panel.Dynamic(() => intake.Signature(Time.timeAsDouble), p =>
        {
            if (!intake.Any(Time.timeAsDouble)) { p.Readout("Nothing collected", () => "-"); return; }
            for (int m = 0; m < MatterInfo.Count; m++)
            {
                if (intake.Total(m, Time.timeAsDouble) <= 0f) continue;
                int matter = m;
                p.Readout(MatterInfo.DisplayName((Matter)m), () => Amount(intake.PerSecond(matter, Time.timeAsDouble)) + "  |  " + Amount(intake.Total(matter, Time.timeAsDouble)));
            }
        });
    }

    static string Amount(float v)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return v >= 10f ? v.ToString("0.0", culture) : v >= 0.01f ? v.ToString("0.00", culture) : v.ToString("0.000", culture);
    }
}
