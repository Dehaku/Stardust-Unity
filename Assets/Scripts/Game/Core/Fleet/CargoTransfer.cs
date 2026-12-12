/// <summary>Moving cargo between two holds (a ship's storage bays used as one, or a plain pool).</summary>
public static class CargoTransfer
{
    /// <summary>Moves up to Amount of a matter from one hold to another; nothing is lost or made. Returns how much moved.</summary>
    public static float Move(IMatterStore from, IMatterStore to, Matter matter, float amount)
    {
        if (from == null || to == null || ReferenceEquals(from, to) || !(amount > 0f)) return 0f;
        float wanted = System.Math.Min(amount, System.Math.Min(from.Amount(matter), to.Free));
        float taken = from.Take(matter, wanted);
        float added = to.Deposit(matter, taken, default);
        if (added < taken) from.Deposit(matter, taken - added, default);
        return added;
    }

    /// <summary>Moves everything that fits. Returns the total moved.</summary>
    public static float MoveAll(IMatterStore from, IMatterStore to)
    {
        float total = 0f;
        for (int i = 0; i < ShipStorage.MatterCount; i++) total += Move(from, to, (Matter)i, from != null ? from.Amount((Matter)i) : 0f);
        return total;
    }
}
