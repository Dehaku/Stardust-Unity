/// <summary>The Sensor Array (milestone 16): reads a body's Mass and makeup under the reticle. The numbers; the reading itself is Unity-side (SensorArray).</summary>
public static class SensorRules
{
    /// <summary>The sensor's range, in metres: the old tractor beam's aim range, the same at every tier (the sensor is to be reworked).</summary>
    public const float Range = 60f;
    /// <summary>A sensor's draw while it is reading a body, in kW (a tier 1 part's; PartDef.PowerUse).</summary>
    public const float PowerKW = 10f;
    /// <summary>What the HUD says when the ship has no sensor.</summary>
    public const string Unknown = "No Sensor Array: mass and makeup unknown";
    public const string Unpowered = "Sensor Array unpowered";
    public const string OutOfRange = "out of sensor range";

    /// <summary>The ship can read a body: a sensor is fitted, powered and cool, and the body is within Range.</summary>
    public static bool CanRead(bool hasSensor, bool powered, bool shutdown, float distance) =>
        hasSensor && powered && !shutdown && distance >= 0f && distance <= Range;

    /// <summary>The line to show when the ship cannot read (null when it can).</summary>
    public static string WhyNot(bool hasSensor, bool powered, bool shutdown, float distance)
    {
        if (!hasSensor) return Unknown;
        if (!powered || shutdown) return Unpowered;
        return distance > Range ? OutOfRange : null;
    }
}
