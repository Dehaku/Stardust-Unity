using UnityEngine;

/// <summary>What an autopilot asks of a ship's flight code for one physics step: an acceleration and a turn rate, both in the ship's own axes.</summary>
public struct FlightCommand
{
    /// <summary>Wanted acceleration, m/s2 (the thrusters give what they can).</summary>
    public Vector3 LocalAcceleration;
    /// <summary>Wanted turn rate about the ship's axes, rad/s (the gyroscopes give what they can).</summary>
    public Vector3 LocalTurnRate;
}

/// <summary>Flies a ship instead of the keys. ShipFlight asks it once per physics step (a fleet vessel's FleetVessel).</summary>
public interface IFlightCommander
{
    FlightCommand Command(ShipFlight flight, float dt);
}
