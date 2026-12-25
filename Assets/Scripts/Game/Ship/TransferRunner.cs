using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The scene's owner of the manual transfers (milestone 18 step 5): matter or finished parts from one storage bay to another, charge from one battery to another, started
/// from two open part panels (PartTransfers). It steps its TransferBook every physics step at Transfer.MatterRate / ChargeRate and keeps going when the
/// panels close. A transfer ends when it is done (source empty or destination full), on Stop, or when it is no longer valid: a part destroyed or taken
/// off, a ship frozen, or the two ships no longer the same ship or docked together (any chain of links; crossfeed is ignored, ShipNetworks.CanTransfer).
/// Matter and charge move between the parts' states (VesselRecord.Parts) directly, so the bay and power networks see them at once. Nothing here keeps a
/// position, so an origin shift changes nothing.
/// </summary>
[DefaultExecutionOrder(900)]
public sealed class TransferRunner : MonoBehaviour
{
    public static TransferRunner Active { get; private set; }

    /// <summary>The running transfers.</summary>
    public TransferBook Book { get; } = new TransferBook();

    static readonly DockGraph NoLinks = new DockGraph();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active = null;

    /// <summary>The runner of the scene (made when the first ship wakes).</summary>
    public static TransferRunner Ensure()
    {
        if (Active != null) return Active;
        if (!Application.isPlaying) return null;
        TransferRunner found = FindAnyObjectByType<TransferRunner>();
        if (found != null) return Active = found;
        return new GameObject("Transfers").AddComponent<TransferRunner>();
    }

    void Awake() => Active = this;
    void OnEnable() => Active = this;

    void OnDisable()
    {
        Book.Clear();
        if (Active == this) Active = null;
    }

    static DockGraph Graph => DockGroups.Active != null ? DockGroups.Active.Graph : NoLinks;

    /// <summary>The ships are the same ship or docked together, whatever the crossfeed switches say.</summary>
    public static bool CanTransfer(Ship a, Ship b) => a != null && b != null && ShipNetworks.CanTransfer(Graph, a.Id, b.Id);

    /// <summary>The running transfer between two parts (either way round), or null.</summary>
    public TransferEntry Find(Ship a, ShipPart pa, Ship b, ShipPart pb) => Book.Find(a.Id, PartKey.Of(pa), b.Id, PartKey.Of(pb));

    /// <summary>Starts moving matter from one bay to another (one Matter, or null for all of it). Null when either part has no state or the ships can't transfer.</summary>
    public TransferEntry StartMatter(Ship from, ShipPart fromPart, Ship to, ShipPart toPart, Matter? matter)
    {
        if (!Usable(from, fromPart, to, toPart)) return null;
        PartState f = from.Record.Parts.Get(fromPart), t = to.Record.Parts.Get(toPart);
        Transfer transfer = matter.HasValue ? Transfer.OfMatter(f, t, toPart.Storage, matter.Value) : Transfer.OfAllMatter(f, t, toPart.Storage);
        return Book.Start(Entry(from, fromPart, to, toPart, f, t, transfer, matter.HasValue ? MatterInfo.DisplayName(matter.Value) : "all matter"));
    }

    /// <summary>Starts moving finished parts from one bay to another (one type, or null for all of them).</summary>
    public TransferEntry StartParts(Ship from, ShipPart fromPart, Ship to, ShipPart toPart, PartType? part)
    {
        if (!Usable(from, fromPart, to, toPart)) return null;
        PartState f = from.Record.Parts.Get(fromPart), t = to.Record.Parts.Get(toPart);
        return Book.Start(Entry(from, fromPart, to, toPart, f, t, Transfer.OfParts(f, t, toPart.Storage, part), part.HasValue ? part.Value.Name : "all parts"));
    }

    /// <summary>Starts moving charge from one battery to another.</summary>
    public TransferEntry StartCharge(Ship from, ShipPart fromPart, Ship to, ShipPart toPart)
    {
        if (!Usable(from, fromPart, to, toPart)) return null;
        PartState f = from.Record.Parts.Get(fromPart), t = to.Record.Parts.Get(toPart);
        Transfer transfer = Transfer.OfCharge(f, fromPart.EnergyCapacity, t, toPart.EnergyCapacity);
        return Book.Start(Entry(from, fromPart, to, toPart, f, t, transfer, "charge"));
    }

    /// <summary>Stops the transfer between two parts. False when none ran.</summary>
    public bool Stop(Ship a, ShipPart pa, Ship b, ShipPart pb) => Book.Stop(a.Id, PartKey.Of(pa), b.Id, PartKey.Of(pb));

    static bool Usable(Ship from, ShipPart fromPart, Ship to, ShipPart toPart) =>
        from != null && to != null && fromPart != null && toPart != null && from.Record != null && to.Record != null && fromPart.Built && toPart.Built && CanTransfer(from, to);

    static TransferEntry Entry(Ship from, ShipPart fromPart, Ship to, ShipPart toPart, PartState f, PartState t, Transfer transfer, string what) => new TransferEntry
    {
        FromShip = from.Id, ToShip = to.Id, FromKey = PartKey.Of(fromPart), ToKey = PartKey.Of(toPart), FromState = f, ToState = t,
        FromPart = fromPart, ToPart = toPart, Transfer = transfer, What = what,
    };

    /// <summary>Both ships are live and can still transfer, and both parts are still on them with the states the transfer moves between.</summary>
    bool Valid(TransferEntry e)
    {
        Ship a = Ship.Find(e.FromShip), b = Ship.Find(e.ToShip);
        if (a == null || b == null || a.Record == null || b.Record == null || a.Assembly == null || b.Assembly == null) return false;
        if (!ShipNetworks.CanTransfer(Graph, a.Id, b.Id)) return false;
        if (a.Assembly.ViewOf(e.FromPart) == null || b.Assembly.ViewOf(e.ToPart) == null) return false;
        return a.Record.Parts.TryGet(e.FromKey, out PartState f) && ReferenceEquals(f, e.FromState) && b.Record.Parts.TryGet(e.ToKey, out PartState t) && ReferenceEquals(t, e.ToState);
    }

    System.Func<TransferEntry, bool> valid;

    static readonly Unity.Profiling.ProfilerMarker ProfileFixedUpdate = new Unity.Profiling.ProfilerMarker("Stardust.TransferRunner.FixedUpdate");
    void FixedUpdate()
    {
        using var profileFixedUpdate = ProfileFixedUpdate.Auto();
        if (Book.Count == 0) return;
        Book.Step(Time.fixedDeltaTime, valid ??= Valid);
    }
}
