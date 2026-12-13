using System;

/// <summary>
/// The Sensor Array's scan pulse (the crafting window's Scan tab): pick an element (or a natural material), and the sensor charges EnergyKJ at
/// ChargeKW, then lets out a pulse that spreads from the ship at WaveSpeed out to Range. Every body within Range that holds the matter answers
/// with a pulse of its own as the wave reaches it, stand-ins included (what a body holds is known from how it was made: its makeup, or its
/// saved palette). It says whether a body holds the matter, not how much.
/// </summary>
public static class ScanRules
{
    /// <summary>One scan's energy, in kJ (1 MJ).</summary>
    public const float EnergyKJ = 1000f;
    /// <summary>What the sensor draws while it charges a scan, in kW.</summary>
    public const float ChargeKW = 100f;
    /// <summary>How far the pulse reaches, in metres (from the ship to a body's surface): the streamer's view radius, where stand-ins end.</summary>
    public const double Range = 4000.0;
    /// <summary>How fast the pulse spreads, in metres a second.</summary>
    public const double WaveSpeed = 2000.0;

    /// <summary>Seconds a full charge takes when the sensor gets all it asks for.</summary>
    public static float ChargeSeconds => EnergyKJ / ChargeKW;

    /// <summary>Seconds the pulse takes to reach its full Range.</summary>
    public static double SweepSeconds => Range / WaveSpeed;

    /// <summary>What can be scanned for: what bodies are made of (natural materials and elements), not what is made from them.</summary>
    public static bool Scannable(Matter m) => MatterInfo.Group(m) != MatterGroup.Material;

    /// <summary>A body whose centre is CentreDistance away, of this radius, is within reach: its surface is within Range.</summary>
    public static bool InRange(double centreDistance, double radius) => centreDistance - Math.Max(0.0, radius) <= Range;

    /// <summary>Seconds after the pulse leaves the ship that it reaches a body's surface.</summary>
    public static double Delay(double centreDistance, double radius) => Math.Max(0.0, centreDistance - Math.Max(0.0, radius)) / WaveSpeed;

    /// <summary>The makeup holds the matter (its natural material or one of its elements).</summary>
    public static bool Holds(AsteroidMakeup makeup, Matter m)
    {
        if (makeup == null) return false;
        if (makeup.Natural == m) return true;
        foreach (Matter e in makeup.Elements) if (e == m) return true;
        return false;
    }

    /// <summary>A saved palette (Matter indexes, as BodySpec keeps them) holds the matter.</summary>
    public static bool Holds(int[] palette, Matter m)
    {
        if (palette == null) return false;
        foreach (int p in palette) if (p == (int)m) return true;
        return false;
    }

    /// <summary>Charge after Seconds of being granted ChargeKW, from Charge (kJ), capped at EnergyKJ.</summary>
    public static float Charged(float charge, float seconds) => Math.Min(EnergyKJ, Math.Max(0f, charge) + ChargeKW * Math.Max(0f, seconds));
}
