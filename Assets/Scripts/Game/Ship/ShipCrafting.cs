using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The ship's refining and crafting (IDEAS.md Crafting screen). Runs Stardust.Core's CraftingBay each physics step: every built Refinery,
/// Electrolysis, Fabricator and Assembler works on one job at a time from the player's cargo at 1 Mass a second per block, drawing
/// electricity (PowerUser.Machines) and making heat while it works. The auto-production switches and stock targets are in the player's
/// state (VesselRecord.Crafting), with the orders; a machine set to Manual keeps its own recipe (PartState.Machine). It also owns the
/// Crafting key (J), which opens and closes the crafting window (CraftingWindow).
/// Ships docked with crossfeed on craft as one (CraftingPlan): any of them can order, and all their machines work on it. Settings, Machines and the
/// methods that take a machine's part cover all of those ships, whichever ship is asked.
/// Put it on the ship root, next to Ship.
/// </summary>
[RequireComponent(typeof(ShipAssembly))]
public class ShipCrafting : MonoBehaviour, IPartPanelSource
{
    [Header("Input")]
    [Tooltip("Input Actions asset (StardustControls): the Hud map's Crafting action (J) opens the crafting panel, and a tap of its Arrange action (Tab) does too.")]
    [SerializeField] InputActionAsset controls;

    readonly CraftingBay bay = new CraftingBay();
    ShipAssembly assembly;
    Ship player;
    ShipControls hudActions, tabActions;
    InputAction toggle, aTab;

    /// <summary>The ship's crafting machines and what each is doing.</summary>
    public CraftingBay Bay => bay;
    /// <summary>The crafting panel is open.</summary>
    public bool PanelOpen { get; set; }

    void Awake()
    {
        assembly = GetComponent<ShipAssembly>();
        player = GetComponent<Ship>();
        if (player != null) bay.Off = player.IsOff; // an Off machine does nothing
        bay.SetupOf = OwnSetupOf;
        bay.PartStateOf = p => player != null && player.Record != null && p != null ? player.Record.Parts.Get(p) : null;
        bay.CanBuild = CanBuild;
        bay.PartMade = p =>
        {
            QuestDesk.State?.Jobs.NotePartMade(p); // craft orders count what the player's Factories make
            GameSounds.At(GameSounds.CraftDone, transform.position);
        };
    }

    /// <summary>The player owns the part's blueprint (in Creative mode, every one).</summary>
    public static bool CanBuild(PartType part)
    {
        Player p = Player.Active;
        if (p == null || p.State == null) return true;
        return p.Creative || p.State.Blueprints.Has(part);
    }

    /// <summary>The parts a Factory can be set to make (every part that has a recipe), and the tiers of each.</summary>
    public static readonly PartKind[] FactoryKinds = MakeFactoryKinds();
    static PartKind[] MakeFactoryKinds()
    {
        var list = new System.Collections.Generic.List<PartKind>();
        foreach (PartKind k in System.Enum.GetValues(typeof(PartKind))) if (PartRecipes.CanMake(k)) list.Add(k);
        return list.ToArray();
    }

    // ------------------------------------------------------------------ Manual and Auto machines (PartState.Machine)

    /// <summary>A machine's own setup, or null: it is Auto and has never been set.</summary>
    public MachineSetup SetupOf(ShipPart part) => OwnerOf(part).OwnSetupOf(part);

    MachineSetup OwnSetupOf(ShipPart part) =>
        player != null && player.Record != null && part != null && player.Record.Parts.TryGet(PartKey.Of(part), out PartState s) ? s.Machine : null;

    /// <summary>The machine is set to Manual.</summary>
    public bool IsManual(ShipPart part) => SetupOf(part) is MachineSetup s && s.Manual;

    /// <summary>Changes a machine's setup (made when it has none), then has the ship saved soon.</summary>
    public void ChangeSetup(ShipPart part, System.Action<MachineSetup> change)
    {
        ShipCrafting owner = OwnerOf(part);
        if (owner != this) { owner.ChangeSetup(part, change); return; }
        if (player == null || player.Record == null || part == null || !Recipes.TryMachine(part.Kind, out _)) return;
        PartState s = player.Record.Parts.Get(part);
        if (s.Machine == null) s.Machine = new MachineSetup();
        change(s.Machine);
        player.Fleet?.NoteChanged();
    }

    /// <summary>Switches a machine to Manual or Auto. A machine first set to Manual with no recipe gets the first one it can make.</summary>
    public void SetManual(ShipPart part, bool manual) => ChangeSetup(part, s =>
    {
        s.Manual = manual;
        if (!manual || s.HasRecipe || !Recipes.TryMachine(part.Kind, out CraftMachine kind)) return;
        if (kind == CraftMachine.Factory)
        {
            s.Recipe = new PartType(PartKind.Hull, 1).Slot; // a Factory starts on a Hull, keeping 1 to 2
            s.Max = 2f; s.Min = 1f;
        }
        else if (Recipes.ForMachine(kind).Count > 0) s.Recipe = (int)Recipes.ForMachine(kind)[0].Subject;
    });

    /// <summary>The ship's parts held in cargo (its storage network).</summary>
    public IPartStore Parts => player != null ? player.Hold : null;

    /// <summary>The orders and Auto stock rules of this ship and the ships it shares storage with (null before the ship has a record).</summary>
    public ICraftingPlan Settings => Plan;

    readonly System.Collections.Generic.List<ShipCrafting> crew = new System.Collections.Generic.List<ShipCrafting>();
    CraftingPlan alone; // when it has no network

    /// <summary>This ship's crafting together with that of the ships it shares storage with.</summary>
    CraftingPlan Plan
    {
        get
        {
            if (player == null || player.Record == null) return null;
            ShipNet net = player.Net;
            CraftingPlan plan = net != null ? net.Crafting : alone;
            Crew(net);
            if (plan == null || !Matches(plan))
            {
                var members = new System.Collections.Generic.List<CraftingMember>();
                foreach (ShipCrafting c in crew) members.Add(new CraftingMember(c.player.Id, c.player.Record.Crafting, c.bay, c.player.Storage, c.assembly.Power, c.assembly.Heat));
                plan = new CraftingPlan(members);
                if (net != null) net.Crafting = plan; else alone = plan;
            }
            return plan;
        }
    }

    /// <summary>Fills crew with the crafting of every ship on the network (at least this one).</summary>
    void Crew(ShipNet net)
    {
        crew.Clear();
        if (net != null)
            for (int i = 0; i < net.Ships.Count; i++)
                if (net.Ships[i] != null && net.Ships[i].Record != null && net.Ships[i].TryGetComponent(out ShipCrafting c) && c.isActiveAndEnabled && c.assembly != null) crew.Add(c);
        if (!crew.Contains(this)) crew.Add(this);
    }

    bool Matches(CraftingPlan plan)
    {
        System.Collections.Generic.IReadOnlyList<CraftingMember> members = plan.Members;
        if (members.Count != crew.Count) return false;
        for (int i = 0; i < members.Count; i++)
        {
            CraftingMember m = members[i];
            bool found = false;
            for (int j = 0; j < crew.Count && !found; j++)
            {
                ShipCrafting c = crew[j];
                found = m.Bay == c.bay && m.Settings == c.player.Record.Crafting && m.Storage == c.player.Storage && m.Power == c.assembly.Power && m.Heat == c.assembly.Heat;
            }
            if (!found) return false;
        }
        return true;
    }

    readonly System.Collections.Generic.List<CraftingMachine> machines = new System.Collections.Generic.List<CraftingMachine>();
    /// <summary>Every crafting machine that works on these orders: this ship's, and those of the ships it shares storage with.</summary>
    public System.Collections.Generic.IReadOnlyList<CraftingMachine> Machines
    {
        get
        {
            CraftingPlan plan = Plan;
            if (plan == null || plan.Members.Count < 2) return bay.Machines;
            int n = 0;
            bool same = true;
            foreach (CraftingMember m in plan.Members)
                foreach (CraftingMachine machine in m.Bay.Machines) { same = same && n < machines.Count && machines[n] == machine; n++; }
            if (same && n == machines.Count) return machines;
            machines.Clear();
            foreach (CraftingMember m in plan.Members) machines.AddRange(m.Bay.Machines);
            return machines;
        }
    }

    /// <summary>Whether this ship or one it shares storage with has a machine of a kind.</summary>
    public bool HasMachine(CraftMachine kind)
    {
        foreach (CraftingMachine m in Machines) if (m.Kind == kind) return true;
        return false;
    }

    /// <summary>The crafting of the ship a machine is on, among those this ship shares storage with (this one when none has it).</summary>
    ShipCrafting OwnerOf(ShipPart part)
    {
        if (part == null || OwnMachineOf(part) != null || player == null || player.Record == null) return this;
        ShipNet net = player.Net;
        if (net == null || !net.Shared) return this;
        Crew(net);
        foreach (ShipCrafting c in crew) if (c.OwnMachineOf(part) != null) return c;
        return this;
    }

    /// <summary>The name of the ship a machine is on when that is not this ship, else null.</summary>
    public string OtherShipOf(ShipPart part)
    {
        ShipCrafting owner = OwnerOf(part);
        return owner == this || owner.player.Record == null ? null : owner.player.Record.Name;
    }

    /// <summary>The machine is switched off.</summary>
    public bool IsOff(ShipPart part)
    {
        ShipCrafting owner = OwnerOf(part);
        return owner.player != null && owner.player.IsOff(part);
    }

    /// <summary>The crafting window opens on the flown ship: from a machine of a ship that shares storage with it, too.</summary>
    ShipCrafting Flown
    {
        get
        {
            Ship flown = Pilot.Ship;
            if (flown == null || player == null) return null;
            if (flown == player) return this;
            return player.Net != null && flown.Net == player.Net ? flown.GetComponent<ShipCrafting>() : null;
        }
    }
    void OpenWindow() { ShipCrafting c = Flown; if (c != null) c.PanelOpen = true; }

    /// <summary>The ship's cargo (its storage network).</summary>
    public IMatterStore Storage => player != null ? player.Storage : null;

    void OnEnable()
    {
        assembly.Changed += OnPartsChanged;
        OnPartsChanged();
        if (controls == null) return;
        hudActions = ShipControls.Shared(controls, "Hud");
        toggle = hudActions["Crafting"];
        hudActions.Enable();
        tabActions = ShipControls.Shared(controls, "Hud", true); // exempt, like the HUD arranger's: a tap still closes the window with a list open in it
        aTab = tabActions["Arrange"];
    }

    void OnDisable()
    {
        assembly.Changed -= OnPartsChanged;
        hudActions?.Dispose();
        tabActions?.Dispose();
        hudActions = tabActions = null;
        toggle = aTab = null;
    }

    void OnPartsChanged()
    {
        if (assembly.Design != null) bay.Sync(assembly.Design.Parts);
    }

    void Update()
    {
        if (toggle != null && player != null && player.IsPiloted && toggle.WasPressedThisFrame()) Toggle();
        UpdateTabKey();
    }

    /// <summary>The key: opens or closes the window. A Quest station's window is drawn over this one, so opening closes that.</summary>
    void Toggle()
    {
        PanelOpen = !PanelOpen;
        if (PanelOpen && QuestPanel.IsOpen) QuestPanel.Close();
    }

    float tabDownTime;
    bool tabIsTap;

    /// <summary>
    /// A tap of Tab (the Hud map's Arrange action, whatever it is bound to) also opens and closes the window: released within HudArrangement.TapSeconds, with no mouse button meanwhile and no text
    /// field being typed in. Holding Tab is still the HUD arranger's (HudArranger), and the camera mode moved to Caps Lock to make room.
    /// </summary>
    void UpdateTabKey()
    {
        if (aTab == null || player == null || !player.IsPiloted) { tabIsTap = false; return; }
        if (aTab.WasPressedThisFrame()) { tabDownTime = Time.unscaledTime; tabIsTap = !TypingInField(); }
        if (aTab.IsPressed() && Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed)) tabIsTap = false;
        if (!aTab.WasReleasedThisFrame()) return;
        if (tabIsTap && Time.unscaledTime - tabDownTime < HudArrangement.TapSeconds && !HudArranger.Arranging) Toggle();
        tabIsTap = false;
    }

    static bool TypingInField()
    {
        GameObject selected = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        return selected != null && selected.TryGetComponent(out TMPro.TMP_InputField field) && field.isFocused;
    }

    static readonly string[] ModeNames = { "Auto", "Manual" };
    /// <summary>The stock limits a part panel steps through (the crafting window takes any number).</summary>
    static readonly float[] LimitSteps = { 0f, 1f, 2f, 5f, 10f, 15f, 20f, 25f, 30f, 40f, 50f, 75f, 100f, 150f, 200f, 250f, 300f, 400f, 500f, 750f, 1000f, 1500f, 2000f, 3000f, 5000f };
    /// <summary>A limit stepper's choices: the steps, with the value it has now among them (a value typed in the crafting window shows as it is).</summary>
    sealed class Limits
    {
        public readonly System.Collections.Generic.List<float> Values = new System.Collections.Generic.List<float>();
        public readonly System.Collections.Generic.List<string> Names = new System.Collections.Generic.List<string>();
        float current = float.NaN;

        public System.Collections.Generic.IReadOnlyList<string> For(float value)
        {
            if (value == current) return Names;
            current = value;
            Values.Clear(); Names.Clear();
            Values.AddRange(LimitSteps);
            if (!Values.Contains(value)) { Values.Add(value); Values.Sort(); }
            foreach (float v in Values) Names.Add(v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
            return Names;
        }

        public int IndexOf(float value) { For(value); return Values.IndexOf(value); }
    }

    /// <summary>A crafting machine's names for its recipes (what it makes, or for a Refinery or Electrolysis what it breaks down).</summary>
    public static string[] RecipeNames(CraftMachine kind)
    {
        System.Collections.Generic.IReadOnlyList<Recipe> list = Recipes.ForMachine(kind);
        var names = new string[list.Count];
        for (int i = 0; i < names.Length; i++) names[i] = MatterInfo.DisplayName(list[i].Subject);
        return names;
    }

    /// <summary>
    /// A crafting machine's panel: Manual or Auto; on Manual its recipe and the stock to keep (a Refinery or Electrolysis: the matter it
    /// breaks down); what it is doing now and, on Auto, which order it works for (the On/Off switch is the Switch section's).
    /// </summary>
    public void Describe(ShipPart part, PartPanel panel)
    {
        if (!Recipes.TryMachine(part.Kind, out CraftMachine kind)) return;
        if (kind == CraftMachine.Factory) { DescribeFactory(part, panel); return; }
        string[] recipes = RecipeNames(kind);
        bool breaks = kind == CraftMachine.Refinery || kind == CraftMachine.Electrolysis;
        panel.Section("Recipe");
        panel.Choice("Mode", () => ModeNames, () => IsManual(part) ? 1 : 0, i => SetManual(part, i == 1));
        panel.Dynamic(() => IsManual(part) ? 1 : 0, p =>
        {
            if (IsManual(part))
            {
                p.Choice(breaks ? "Breaks down" : "Makes", () => recipes, () => RecipeIndex(part, kind),
                         i => ChangeSetup(part, s => { s.Recipe = (int)Recipes.ForMachine(kind)[i].Subject; s.Making = false; }));
                if (!breaks)
                {
                    var lows = new Limits();
                    var highs = new Limits();
                    float Low() => SetupOf(part)?.Min ?? MachineSetup.DefaultMin;
                    float High() => SetupOf(part)?.Max ?? MachineSetup.DefaultMax;
                    p.Choice("Keep at least", () => lows.For(Low()), () => lows.IndexOf(Low()),
                             i => { float v = lows.Values[i]; ChangeSetup(part, s => { s.SetMax(Mathf.Max(s.Max, v)); s.SetMin(v); }); });
                    p.Choice("Up to", () => highs.For(High()), () => highs.IndexOf(High()),
                             i => { float v = highs.Values[i]; ChangeSetup(part, s => { s.SetMin(Mathf.Min(s.Min, v)); s.SetMax(v); }); });
                    p.Readout("Have", () => StockText(part));
                }
            }
            else p.Readout("Works on", () => AutoText(part));
        });
        panel.Section("Machine");
        panel.Readout("Status", () => MachineText(part));
        panel.Readout("Job", () =>
        {
            CraftingMachine m = MachineOf(part);
            if (m == null || m.Job == null) return "-";
            return (m.Job.Breaks ? "Breaking down " : "Making ") + MatterInfo.DisplayName(m.Job.Subject);
        });
        panel.Readout("Rate", () => (MachineOf(part) is CraftingMachine m ? m.Rate : 0f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass/s");
        panel.Button("Open Operations (" + KeyBindings.KeyText("Hud", "Arrange", "Tab") + ")", OpenWindow, null, () => Flown != null);
    }

    static readonly string[] FactoryKindNames = System.Array.ConvertAll(FactoryKinds, k => PartDef.Of(k).Name);
    static readonly System.Collections.Generic.List<string>[] TierNames = MakeTierNames();
    static System.Collections.Generic.List<string>[] MakeTierNames()
    {
        var t = new System.Collections.Generic.List<string>[FactoryKinds.Length];
        for (int i = 0; i < t.Length; i++)
        {
            t[i] = new System.Collections.Generic.List<string>();
            for (int tier = 1; tier <= PartDef.Of(FactoryKinds[i]).MaxTier; tier++) t[i].Add("T" + tier);
        }
        return t;
    }

    PartType FactoryPart(ShipPart part) => SetupOf(part) is MachineSetup s && s.TryPart(out PartType p) ? p : new PartType(PartKind.Hull, 1);
    int FactoryKindIndex(ShipPart part) => System.Math.Max(0, System.Array.IndexOf(FactoryKinds, FactoryPart(part).Kind));

    /// <summary>A Factory's panel: Manual or Auto; on Manual its part, tier and how many to keep; what it is making and how far along.</summary>
    void DescribeFactory(ShipPart part, PartPanel panel)
    {
        panel.Section("Part");
        panel.Choice("Mode", () => ModeNames, () => IsManual(part) ? 1 : 0, i => SetManual(part, i == 1));
        panel.Dynamic(() => IsManual(part) ? 1 + FactoryKindIndex(part) : 0, p =>
        {
            if (IsManual(part))
            {
                p.Choice("Makes", () => FactoryKindNames, () => FactoryKindIndex(part),
                         i => ChangeSetup(part, s => { s.Recipe = new PartType(FactoryKinds[i], FactoryPart(part).Tier).Slot; s.Making = false; }));
                p.Choice("Tier", () => TierNames[FactoryKindIndex(part)], () => FactoryPart(part).Tier - 1,
                         i => ChangeSetup(part, s => { s.Recipe = new PartType(FactoryPart(part).Kind, i + 1).Slot; s.Making = false; }));
                var lows = new Limits();
                var highs = new Limits();
                float Low() => SetupOf(part)?.Min ?? 1f;
                float High() => SetupOf(part)?.Max ?? 2f;
                p.Choice("Keep at least", () => lows.For(Low()), () => lows.IndexOf(Low()),
                         i => { float v = lows.Values[i]; ChangeSetup(part, s => { s.SetMax(Mathf.Max(s.Max, v)); s.SetMin(v); }); });
                p.Choice("Up to", () => highs.For(High()), () => highs.IndexOf(High()),
                         i => { float v = highs.Values[i]; ChangeSetup(part, s => { s.SetMin(Mathf.Min(s.Min, v)); s.SetMax(v); }); });
                p.Readout("Have", () => Parts != null ? Parts.PartCount(FactoryPart(part)).ToString() : "-");
            }
            else p.Readout("Works on", () => AutoText(part));
        });
        panel.Section("Machine");
        panel.Readout("Status", () => MachineText(part));
        panel.Readout("Job", () =>
        {
            CraftingMachine m = MachineOf(part);
            if (m == null || !m.HasPartJob) return "-";
            return "Making " + m.PartJob.Name + " · " + Mathf.RoundToInt(m.PartProgress * 100f) + "%";
        });
        panel.Readout("Rate", () => (MachineOf(part) is CraftingMachine m ? m.Rate : 0f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " Mass/s");
        panel.Button("Open Operations (" + KeyBindings.KeyText("Hud", "Arrange", "Tab") + ")", OpenWindow, null, () => Flown != null);
    }

    int RecipeIndex(ShipPart part, CraftMachine kind)
    {
        MachineSetup s = SetupOf(part);
        System.Collections.Generic.IReadOnlyList<Recipe> list = Recipes.ForMachine(kind);
        for (int i = 0; i < list.Count; i++) if (s != null && (int)list[i].Subject == s.Recipe) return i;
        return 0;
    }

    string StockText(ShipPart part)
    {
        MachineSetup s = SetupOf(part);
        if (s == null || !s.HasRecipe || Storage == null) return "-";
        return Storage.Amount(s.Subject).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>What an Auto machine works on: the order its job is for, or the stock rules.</summary>
    public string AutoText(ShipPart part)
    {
        CraftingMachine m = MachineOf(part);
        ICraftingPlan settings = Settings;
        if (m != null && settings != null && m.ForOrder >= 0 && m.ForOrder < settings.Orders.Count)
        {
            CraftOrder o = settings.Orders[m.ForOrder];
            return "Order: " + o.Name + " " + o.Amount.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }
        return "Orders and stock rules";
    }

    /// <summary>The machine on a part (null when the part is not a built crafting machine).</summary>
    public CraftingMachine MachineOf(ShipPart part) => OwnerOf(part).OwnMachineOf(part);

    CraftingMachine OwnMachineOf(ShipPart part)
    {
        for (int i = 0; i < bay.Machines.Count; i++) if (bay.Machines[i].Part == part) return bay.Machines[i];
        return null;
    }

    /// <summary>A machine's status in a few words (rich text).</summary>
    public string MachineText(ShipPart part)
    {
        if (!part.Built) return "Not built yet";
        if (IsOff(part)) return "Off";
        CraftingMachine m = MachineOf(part);
        if (m == null) return "-";
        switch (m.Status)
        {
            case MachineStatus.Working: return "Working";
            case MachineStatus.NoPower: return "<color=#FFB45A>No power</color>";
            case MachineStatus.TooHot: return "<color=#FF6B6B>Shut down: too hot</color>";
            case MachineStatus.NoInputs: return "Waiting for inputs";
            case MachineStatus.StorageFull: return "<color=#FFB45A>Storage full</color>";
            case MachineStatus.NoRecipe: return "<color=#FFB45A>Pick a recipe</color>";
            case MachineStatus.NoBlueprint: return "<color=#FFB45A>Needs the blueprint</color>";
            default: return "Idle";
        }
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.Crafting.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (player == null || player.Record == null) return;
        CraftingPlan plan = Plan;
        if (plan.Members[0].Bay == bay) plan.Step(Time.fixedDeltaTime); // one ship steps the machines of all the ships it shares storage with
        for (int i = 0; i < bay.Machines.Count; i++) // a machine glows while it works
            assembly.ViewOf(bay.Machines[i].Part)?.SetFlame(bay.Machines[i].Status == MachineStatus.Working ? 1f : 0f);
    }
}
