/// <summary>
/// Somewhere matter is kept: a ship's storage bays used as one hold (BayNetwork, or a ship's view of it) or a plain pooled hold (ShipStorage, in tests).
/// Every system that stores or takes matter works through this, so it doesn't care how many bays there are. The From position of the
/// positioned calls is where the matter comes from or goes to, in the frame of whatever is asked (a ship's hold takes ship-local metres); a hold
/// with one pool ignores it. Plain C#.
/// </summary>
public interface IMatterStore : IHarvestSink
{
    /// <summary>The most Mass the bays hold together.</summary>
    float Capacity { get; }
    /// <summary>The Mass held.</summary>
    float Used { get; }
    /// <summary>The Mass there is room for.</summary>
    float Free { get; }
    /// <summary>Nothing is held.</summary>
    bool IsEmpty { get; }
    /// <summary>The Mass held of a kind of matter.</summary>
    float Amount(Matter matter);
    /// <summary>Takes up to Amount out, in the order of the bays; returns how much was taken.</summary>
    /// <summary>Used / Capacity, 0 to 1 (1 with no capacity).</summary>
    float Fraction { get; }
    /// <summary>Fills Into with the Count kinds of matter held in the largest amounts, largest first.</summary>
    void Top(System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Matter, float>> into, int count);
    float Take(Matter matter, float amount);
    /// <summary>Takes up to Amount out, from the bays nearest From first; returns how much was taken.</summary>
    float Take(Matter matter, float amount, Vec3 from);
    /// <summary>Stores up to Amount, in the bay nearest From with room first and then the next nearest; returns how much fitted.</summary>
    float Deposit(Matter matter, float amount, Vec3 from);
}

/// <summary>An electricity source whose users each ask under an id of their own (a part, or a system of a ship), so two drills on a ship each get their own answer. PowerNetwork's ports and a ship's power are these.</summary>
public interface IPowerRequester : IPowerSource
{
    /// <summary>Asks for kW this step as requester id of a user (see PowerNetwork.Draw).</summary>
    bool Draw(PowerUser user, int id, float kW);
}
