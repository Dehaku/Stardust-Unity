using System;
using System.Collections.Generic;

/// <summary>
/// The ship's heat (IDEAS.md Heat, PARTS.md): every built part holds heat, and its temperature is that heat over its heat capacity
/// (PartHeat.Capacity, from its Mass; a heat sink holds far more). Parts that work add heat (AddHeat). Each step the heat does three things:
/// - it spreads between parts that share a face, in proportion to the temperature difference and the number of shared faces
///   (FaceKWPerC); an Insulation part on either side of a contact lets only 5% through (InsulationFactor), and a Heat sink on either side
///   (and no Insulation) passes HeatSinkConductFactor times as much, so a sink draws heat out of the parts round it;
/// - every face that looks onto empty space loses a little to it (SpaceKWPerFaceC), so a part on the outside of the ship cools slowly;
/// - each Radiator sheds heat to space (RadiatorFullKWPerC) in proportion to how clear its facing face is (ShipExposure, 5 rays), while
///   the radiators are on (RadiatorsOn); switched off they shed nothing.
/// A part shuts down when it reaches its PartHeat.ShutdownC and starts again only once it has cooled to within HysteresisC of
/// ambient (PartHeat.AmbientC). Rebuild after the design changes: parts that survive keep their heat (by part Id). Scaffolds are not
/// built, so they hold no heat and carry none. Plain C#, so the maths is tested without Unity.
/// </summary>
public sealed class ShipThermal
{
    /// <summary>A shut-down part starts again once it is this many degrees (or less) above ambient: 21 + 30 = 51°C.</summary>
    public const float HysteresisC = 30f;
    /// <summary>Share of the heat that crosses a contact with an Insulation part on either side (PARTS.md: it resists 95%).</summary>
    public const float InsulationFactor = 0.05f;
    /// <summary>A contact with a Heat sink on either side (and no Insulation) passes this many times as much heat as a plain one.</summary>
    public const float HeatSinkConductFactor = 4f;
    /// <summary>Heat that flows between two parts per shared face and per degree of difference, in kW.</summary>
    public const float FaceKWPerC = 1f;
    /// <summary>Heat a face that looks onto empty space loses, per degree above ambient, in kW. Small, so radiators matter.</summary>
    public const float SpaceKWPerFaceC = 0.0005f;
    /// <summary>Heat a radiator with a fully clear face sheds, per degree above ambient, in kW.</summary>
    public const float RadiatorFullKWPerC = 3f;
    /// <summary>A part starts to glow at this temperature, in °C, and is at full glow at its shutdown temperature.</summary>
    public const float GlowStartC = 100f;

    /// <summary>The time, in seconds, over which <see cref="MadeKW"/> follows what a part makes, so a flickering thruster reads steadily.</summary>
    public const float ReadoutSeconds = 0.5f;

    const int MaxSubsteps = 64;

    static readonly Int3[] Neighbours =
    {
        new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1),
    };

    ShipPart[] parts = new ShipPart[0];
    Dictionary<int, int> index = new Dictionary<int, int>();
    float[] capacity = new float[0], temp = new float[0], pending = new float[0], spaceG = new float[0], radiatorG = new float[0], flow = new float[0], made = new float[0], extracted = new float[0], extractedKW = new float[0];
    bool[] down = new bool[0];
    int[] edgeA = new int[0], edgeB = new int[0];
    float[] edgeG = new float[0], edgePlainG = new float[0];
    float maxStep = 0.1f;
    float radiatedKW;
    bool radiatorsOn = true;
    bool[] radiatorOff = new bool[0];
    int[] radiatorIndex = new int[0];
    float[] sunG = new float[0], sunTaken = new float[0], sunKW = new float[0];
    float environmentC = PartHeat.AmbientC, sunTotalKW;

    /// <summary>The built parts the simulation tracks.</summary>
    public IReadOnlyList<ShipPart> Parts => parts;
    /// <summary>Radiators shed heat only while on.</summary>
    public bool RadiatorsOn { get => radiatorsOn; set => radiatorsOn = value; }
    /// <summary>Says a part is switched Off (PartState.On). An Off radiator sheds nothing. Asked once per radiator each Step. Null: none is.</summary>
    public Func<ShipPart, bool> PartOff { get; set; }

    /// <summary>The radiator is on: the radiators as a whole are on and this one is not switched Off (as of the last Step).</summary>
    public bool IsRadiatorOn(ShipPart part) => radiatorsOn && part != null && index.TryGetValue(part.Id, out int i) && !radiatorOff[i];
    /// <summary>How many radiators the ship has (built, with a clear view of space).</summary>
    public int RadiatorCount { get; private set; }
    /// <summary>What the radiators are shedding now (as of the last step), in kW.</summary>
    public float RadiatedKW => radiatedKW;
    /// <summary>The most the radiators could shed per degree above ambient, in kW (all of them, at their clearness).</summary>
    public float RadiatorKWPerC { get; private set; }
    /// <summary>How many parts are shut down.</summary>
    public int ShutdownCount { get; private set; }
    /// <summary>The part closest to its shutdown temperature (by the share of the way from ambient), or null with no parts.</summary>
    public ShipPart Hottest { get; private set; }
    /// <summary>Its temperature, in °C.</summary>
    public float HottestC { get; private set; }

    /// <summary>True if the part has a place in the simulation (it is built and in the design last given to Rebuild).</summary>
    public bool Tracks(ShipPart part) => part != null && index.ContainsKey(part.Id);

    /// <summary>The part's temperature, in °C (ambient for a part that isn't tracked).</summary>
    public float Temperature(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? temp[i] : PartHeat.AmbientC;

    /// <summary>The part has reached its shutdown temperature and has not cooled down enough to start again.</summary>
    public bool IsShutdown(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) && down[i];

    /// <summary>The part's heat capacity, in kJ per °C (0 for a part that isn't tracked).</summary>
    public float Capacity(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? capacity[i] : 0f;

    /// <summary>The temperature a shut-down part starts again at, in °C: ambient plus <see cref="HysteresisC"/> (51°C).</summary>
    public static float RestartC => PartHeat.AmbientC + HysteresisC;

    /// <summary>The heat above ambient the part holds, in kJ (its capacity times its rise; 0 for a part that isn't tracked).</summary>
    public float StoredKJ(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? capacity[i] * (temp[i] - PartHeat.AmbientC) : 0f;

    /// <summary>The heat the part is making, in kW: what it added over the last few steps, smoothed over <see cref="ReadoutSeconds"/> (0 for a part that isn't tracked).</summary>
    public float MadeKW(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? made[i] : 0f;

    /// <summary>Takes heat out of a part at once (a Thermal generator turns it into electricity), in kJ; never below ambient. Returns what it took.</summary>
    public float Extract(ShipPart part, float kJ)
    {
        if (!(kJ > 0f) || part == null || !index.TryGetValue(part.Id, out int i) || capacity[i] <= 0f) return 0f;
        float take = Math.Min(kJ, capacity[i] * (temp[i] - PartHeat.AmbientC));
        if (take <= 0f) return 0f;
        temp[i] -= take / capacity[i];
        extracted[i] += take;
        return take;
    }

    /// <summary>The heat taken out of the part now, in kW, smoothed over <see cref="ReadoutSeconds"/> like <see cref="MadeKW"/> (0 for a part that isn't tracked).</summary>
    public float ExtractedKW(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? extractedKW[i] : 0f;

    /// <summary>The heat the part's faces onto empty space lose now, in kW (0 for a part that isn't tracked).</summary>
    public float SpaceKW(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? spaceG[i] * (temp[i] - PartHeat.AmbientC) : 0f;

    /// <summary>The heat a radiator sheds now, in kW: 0 for any other part, and 0 while the radiators are off.</summary>
    public float RadiatorKW(ShipPart part) =>
        radiatorsOn && part != null && index.TryGetValue(part.Id, out int i) && !radiatorOff[i] ? radiatorG[i] * (temp[i] - PartHeat.AmbientC) : 0f;

    /// <summary>
    /// What the part's contacts with the parts it touches let through: its conductance to them in kW per °C, the same with every contact plain
    /// (a hull block's), the heat crossing them now in kW (either way), and the heat Insulation keeps from crossing them now in kW. Zeros for a
    /// part that isn't tracked.
    /// </summary>
    public void Contacts(ShipPart part, out float conductance, out float plainConductance, out float passingKW, out float blockedKW)
    {
        conductance = plainConductance = passingKW = blockedKW = 0f;
        if (part == null || !index.TryGetValue(part.Id, out int i)) return;
        for (int k = 0; k < edgeA.Length; k++)
        {
            if (edgeA[k] != i && edgeB[k] != i) continue;
            float difference = Math.Abs(temp[edgeA[k]] - temp[edgeB[k]]);
            conductance += edgeG[k];
            plainConductance += edgePlainG[k];
            passingKW += edgeG[k] * difference;
            blockedKW += Math.Max(0f, edgePlainG[k] - edgeG[k]) * difference;
        }
    }

    /// <summary>How clear a radiator's facing face is, 0 to 1 (ShipExposure); 0 for any other part.</summary>
    public float Exposure(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? radiatorG[i] / (RadiatorFullKWPerC * part.OutputScale) : 0f;

    /// <summary>How far toward shutdown the part is: 0 at ambient, 1 at its shutdown temperature.</summary>
    public float Fraction(ShipPart part) => FractionOf(part, Temperature(part));

    /// <summary>How hot the part glows, 0 at <see cref="GlowStartC"/> up to 1 at its shutdown temperature (0 below the glow start).</summary>
    public float Glow(ShipPart part)
    {
        float shutdown = PartHeat.ShutdownC(part.Kind);
        return Clamp01((Temperature(part) - GlowStartC) / Math.Max(1f, shutdown - GlowStartC));
    }

    /// <summary>
    /// The temperature of the space around the ship, in °C (a star's envelope, EnvelopeRules): parts whose faces look toward it are pulled
    /// toward it by their SunCoupling. Ambient (the default) means nothing comes in from outside. It never cools a part.
    /// </summary>
    public float EnvironmentC { get => environmentC; set => environmentC = Math.Max(PartHeat.AmbientC, value); }

    /// <summary>How strongly the environment pulls on a part, kW per °C (EnvelopeRules.SunCoupling); set again whenever the design or the way to the star turns.</summary>
    public void SetSunCoupling(ShipPart part, float kwPerC)
    {
        if (part != null && index.TryGetValue(part.Id, out int i)) sunG[i] = Math.Max(0f, kwPerC);
    }

    /// <summary>A part's coupling to the environment, kW per °C.</summary>
    public float SunCoupling(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? sunG[i] : 0f;

    /// <summary>The heat coming into a part from outside now, in kW (as of the last step).</summary>
    public float SunKW(ShipPart part) => part != null && index.TryGetValue(part.Id, out int i) ? sunKW[i] : 0f;

    /// <summary>The heat coming into the whole ship from outside now, in kW (as of the last step).</summary>
    public float SunTotalKW => sunTotalKW;

    /// <summary>Sets a part's temperature outright (a part that starts hot, in tests or after a flare). A part set past shutdown is shut down.</summary>
    public void SetTemperature(ShipPart part, float celsius)
    {
        if (part == null || !index.TryGetValue(part.Id, out int i)) return;
        temp[i] = Math.Max(PartHeat.AmbientC, celsius);
        UpdateShutdown(i);
        Summarise();
    }

    /// <summary>A part makes this much heat, in kJ (kW x seconds): it is added to the part at the next Step.</summary>
    public void AddHeat(ShipPart part, float kJ)
    {
        if (kJ <= 0f || part == null || !index.TryGetValue(part.Id, out int i)) return;
        pending[i] += kJ;
    }

    /// <summary>Forgets every part and its heat (the design was replaced: its part Ids mean something else now).</summary>
    public void Clear()
    {
        parts = new ShipPart[0];
        index = new Dictionary<int, int>();
        capacity = temp = pending = spaceG = radiatorG = flow = made = extracted = extractedKW = sunG = sunTaken = sunKW = new float[0];
        sunTotalKW = 0f;
        down = new bool[0];
        radiatorOff = new bool[0];
        radiatorIndex = new int[0];
        edgeA = edgeB = new int[0];
        edgeG = edgePlainG = new float[0];
        RadiatorCount = 0;
        RadiatorKWPerC = 0f;
        radiatedKW = 0f;
        Summarise();
    }

    /// <summary>
    /// Builds the thermal graph for a design: a part per built part, a contact per pair of built parts that share a face, the radiators'
    /// exposure and the faces that look onto empty space. Parts that were in the last design keep their heat and shutdown state by Id.
    /// </summary>
    public void Rebuild(ShipDesign design)
    {
        var kept = new Dictionary<int, (float temp, bool down, float pending, float made, float extractedKW)>(parts.Length);
        for (int i = 0; i < parts.Length; i++) kept[parts[i].Id] = (temp[i], down[i], pending[i], made[i], extractedKW[i]);

        var list = new List<ShipPart>(design.Count);
        foreach (ShipPart p in design.Parts) if (p.Built) list.Add(p);
        int n = list.Count;
        parts = list.ToArray();
        index = new Dictionary<int, int>(n);
        capacity = new float[n]; temp = new float[n]; pending = new float[n]; spaceG = new float[n]; radiatorG = new float[n]; flow = new float[n]; made = new float[n]; extracted = new float[n]; extractedKW = new float[n]; down = new bool[n]; radiatorOff = new bool[n];
        sunG = new float[n]; sunTaken = new float[n]; sunKW = new float[n]; // set again by whoever knows the way to the star (SetSunCoupling)
        for (int i = 0; i < n; i++)
        {
            ShipPart p = parts[i];
            index[p.Id] = i;
            capacity[i] = PartHeat.Capacity(p);
            if (kept.TryGetValue(p.Id, out var old)) { temp[i] = old.temp; down[i] = old.down; pending[i] = old.pending; made[i] = old.made; extractedKW[i] = old.extractedKW; }
            else temp[i] = PartHeat.AmbientC;
        }

        // Contacts and open faces: for every cell of every part, look at its six neighbours.
        var contacts = new Dictionary<long, int>();
        for (int i = 0; i < n; i++)
        {
            ShipPart p = parts[i];
            foreach (Int3 cell in p.Cells())
                foreach (Int3 step in Neighbours)
                {
                    Int3 next = cell + step;
                    ShipPart q = design.PartAt(next);
                    if (q == p) continue;
                    if (q == null || !q.Built)
                    {
                        if (!p.InHollow(next)) spaceG[i] += SpaceKWPerFaceC; // a face onto the inside of its own hollow shell sees no space
                        continue;
                    }
                    int j = index[q.Id];
                    if (j < i) continue; // each pair once, from the lower index
                    contacts.TryGetValue(((long)i << 32) | (uint)j, out int faces);
                    contacts[((long)i << 32) | (uint)j] = faces + 1;
                }
        }
        edgeA = new int[contacts.Count]; edgeB = new int[contacts.Count]; edgeG = new float[contacts.Count]; edgePlainG = new float[contacts.Count];
        int e = 0;
        foreach (KeyValuePair<long, int> c in contacts)
        {
            int a = (int)(c.Key >> 32), b = (int)(c.Key & 0xffffffffL);
            bool insulated = parts[a].Kind == PartKind.Insulation || parts[b].Kind == PartKind.Insulation;
            bool sink = parts[a].Kind == PartKind.HeatSink || parts[b].Kind == PartKind.HeatSink;
            edgeA[e] = a; edgeB[e] = b;
            edgePlainG[e] = c.Value * FaceKWPerC;
            edgeG[e] = edgePlainG[e] * (insulated ? InsulationFactor : sink ? HeatSinkConductFactor : 1f);
            e++;
        }

        // Radiators: each sheds by how clear its facing face is.
        RadiatorCount = 0;
        RadiatorKWPerC = 0f;
        var radiators = new List<int>();
        for (int i = 0; i < n; i++)
        {
            ShipPart p = parts[i];
            if (p.Kind != PartKind.Radiator) continue;
            radiators.Add(i);
            float exposure = ShipExposure.Radiator(design, p);
            radiatorG[i] = RadiatorFullKWPerC * p.OutputScale * exposure;
            if (exposure > 0f) { RadiatorCount++; RadiatorKWPerC += radiatorG[i]; }
        }
        radiatorIndex = radiators.ToArray();

        // The longest step that keeps the explicit update stable and fairly exact: a quarter of the shortest time constant of any part.
        var total = new float[n];
        for (int k = 0; k < edgeA.Length; k++) { total[edgeA[k]] += edgeG[k]; total[edgeB[k]] += edgeG[k]; }
        maxStep = 1f;
        for (int i = 0; i < n; i++)
        {
            float g = total[i] + spaceG[i] + radiatorG[i];
            if (g > 0f && capacity[i] > 0f) maxStep = Math.Min(maxStep, 0.25f * capacity[i] / g);
        }

        for (int i = 0; i < n; i++) UpdateShutdown(i);
        Summarise();
    }

    /// <summary>Moves the heat on by dt seconds: adds what parts made since the last step, spreads it, and lets it out to space.</summary>
    public void Step(float dt)
    {
        int n = parts.Length;
        if (n == 0 || dt <= 0f) return;
        for (int k = 0; k < radiatorIndex.Length; k++) radiatorOff[radiatorIndex[k]] = PartOff != null && PartOff(parts[radiatorIndex[k]]);
        int substeps = Math.Min(MaxSubsteps, Math.Max(1, (int)Math.Ceiling(dt / maxStep)));
        float h = dt / substeps;
        float shed = 0f;
        for (int s = 0; s < substeps; s++)
        {
            Array.Clear(flow, 0, n);
            for (int k = 0; k < edgeA.Length; k++)
            {
                float q = edgeG[k] * (temp[edgeA[k]] - temp[edgeB[k]]) * h;
                flow[edgeA[k]] -= q;
                flow[edgeB[k]] += q;
            }
            for (int i = 0; i < n; i++)
            {
                float above = temp[i] - PartHeat.AmbientC;
                float lost = spaceG[i] * above;
                if (radiatorsOn && !radiatorOff[i]) { float r = radiatorG[i] * above; lost += r; shed += r; }
                float heat = flow[i] + pending[i] / substeps - lost * h;
                if (capacity[i] > 0f) temp[i] = Math.Max(PartHeat.AmbientC, temp[i] + heat / capacity[i]);
                // The environment pulls the part toward its temperature, never past it (exact for this substep, however strong the pull).
                if (sunG[i] > 0f && environmentC > temp[i] && capacity[i] > 0f)
                {
                    float rise = (environmentC - temp[i]) * (1f - (float)Math.Exp(-sunG[i] * h / capacity[i]));
                    temp[i] += rise;
                    sunTaken[i] += rise * capacity[i];
                }
            }
        }
        radiatedKW = shed / substeps;
        float follow = 1f - (float)Math.Exp(-dt / ReadoutSeconds);
        for (int i = 0; i < n; i++) { made[i] += (pending[i] / dt - made[i]) * follow; extractedKW[i] += (extracted[i] / dt - extractedKW[i]) * follow; }
        sunTotalKW = 0f;
        for (int i = 0; i < n; i++) { sunKW[i] += (sunTaken[i] / dt - sunKW[i]) * follow; sunTotalKW += sunKW[i]; }
        Array.Clear(sunTaken, 0, n);
        Array.Clear(pending, 0, n);
        Array.Clear(extracted, 0, n);
        for (int i = 0; i < n; i++) UpdateShutdown(i);
        Summarise();
    }

    void UpdateShutdown(int i)
    {
        float limit = PartHeat.ShutdownC(parts[i].Kind);
        if (!down[i] && temp[i] >= limit) down[i] = true;
        else if (down[i] && temp[i] <= PartHeat.AmbientC + HysteresisC) down[i] = false;
    }

    void Summarise()
    {
        ShutdownCount = 0;
        Hottest = null;
        HottestC = PartHeat.AmbientC;
        float best = -1f;
        for (int i = 0; i < parts.Length; i++)
        {
            if (down[i]) ShutdownCount++;
            float f = FractionOf(parts[i], temp[i]);
            if (f > best) { best = f; Hottest = parts[i]; HottestC = temp[i]; }
        }
    }

    static float FractionOf(ShipPart part, float celsius) =>
        Clamp01((celsius - PartHeat.AmbientC) / Math.Max(1f, PartHeat.ShutdownC(part.Kind) - PartHeat.AmbientC));

    static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}
