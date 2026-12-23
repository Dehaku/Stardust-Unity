using System;
using System.Collections.Generic;

/// <summary>The Mining station's part of StationBook: when each Mining station finishes processing the body it took (real UTC, so it counts down while the game is closed).</summary>
public sealed partial class StationBook
{
    readonly Dictionary<string, long> cargoBusyUntil = new Dictionary<string, long>();

    /// <summary>How long this Mining station is still busy with the last body it took (zero when it is free).</summary>
    public TimeSpan CargoRemaining(string stationKey)
    {
        if (stationKey == null || !cargoBusyUntil.TryGetValue(stationKey, out long until)) return TimeSpan.Zero;
        return CargoIntake.Remaining(until, Now());
    }

    /// <summary>Whether this Mining station can take a body now.</summary>
    public bool CargoFree(string stationKey) => CargoRemaining(stationKey) <= TimeSpan.Zero;

    /// <summary>The station took a body: it is busy for CargoIntake.ProcessSeconds from now.</summary>
    public void BeginCargoProcessing(string stationKey)
    {
        if (stationKey == null) return;
        cargoBusyUntil[stationKey] = Now().AddSeconds(CargoIntake.ProcessSeconds).Ticks;
    }

    partial void SaveCargo(StationBookData data)
    {
        var list = new List<CargoIntakeEntry>();
        long now = Now().Ticks;
        foreach (KeyValuePair<string, long> pair in cargoBusyUntil)
            if (pair.Value > now) list.Add(new CargoIntakeEntry { station = pair.Key, busyUntilTicks = pair.Value }); // finished ones aren't worth keeping
        data.cargoIntake = list.ToArray();
    }

    partial void LoadCargo(StationBookData data)
    {
        cargoBusyUntil.Clear();
        if (data.cargoIntake == null) return;
        foreach (CargoIntakeEntry entry in data.cargoIntake)
            if (entry != null && !string.IsNullOrEmpty(entry.station)) cargoBusyUntil[entry.station] = entry.busyUntilTicks;
    }

    partial void ClearCargo() => cargoBusyUntil.Clear();
}

/// <summary>One Mining station's busy-until time in the save.</summary>
[Serializable]
public sealed class CargoIntakeEntry
{
    public string station;
    /// <summary>When it finishes processing, as UTC ticks.</summary>
    public long busyUntilTicks;
}

public sealed partial class StationBookData
{
    /// <summary>The Mining stations still processing a body (absent in a save from before).</summary>
    public CargoIntakeEntry[] cargoIntake;
}
