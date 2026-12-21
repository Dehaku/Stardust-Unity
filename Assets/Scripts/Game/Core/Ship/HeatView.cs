/// <summary>
/// What the heat view (O) shows: nothing, the glow of hot parts, or every part coloured by its temperature. O steps through them in this
/// order and wraps round. Plain C#; ShipHeat keeps the choice (and saves it) and draws it.
/// </summary>
public enum HeatView
{
    /// <summary>No heat on the parts' looks at all.</summary>
    Off,
    /// <summary>Hot parts glow, dull red to near white as they near their shutdown temperature; a shut-down part pulses dark red.</summary>
    HotGlow,
    /// <summary>The heat overlay: every built part in one flat colour by how near it is to its shutdown temperature, with a legend.</summary>
    Detailed,
    /// <summary>Like Detailed, but the colour is the part's actual temperature on a fixed scale (HeatPalette.SpecificFraction), not its share of shutdown.</summary>
    Specific,
}

public static class HeatViews
{
    /// <summary>The mode a new player starts in (the look before there were modes).</summary>
    public const HeatView Default = HeatView.HotGlow;

    /// <summary>The mode O goes to next: Off, Hot glow, Detailed, Specific, then Off again.</summary>
    public static HeatView Next(HeatView view) => view == HeatView.Off ? HeatView.HotGlow : view == HeatView.HotGlow ? HeatView.Detailed : view == HeatView.Detailed ? HeatView.Specific : HeatView.Off;

    /// <summary>The short name the HUD shows.</summary>
    public static string Name(HeatView view) => view == HeatView.Off ? "OFF" : view == HeatView.HotGlow ? "HOT GLOW" : view == HeatView.Detailed ? "DETAILED" : "SPECIFIC";

    /// <summary>A saved mode number, or the default when it is not one.</summary>
    public static HeatView FromSaved(int saved) => saved >= (int)HeatView.Off && saved <= (int)HeatView.Specific ? (HeatView)saved : Default;

    /// <summary>What a press of M says.</summary>
    public static string Notice(HeatView view) =>
        view == HeatView.Off ? "Heat view off: no glow on the parts"
        : view == HeatView.HotGlow ? "Heat view: hot glow (hot parts glow)"
        : view == HeatView.Detailed ? "Heat view: detailed (every part coloured by how near it is to shutdown)"
        : "Heat view: specific (every part coloured by its actual temperature, 21 to 1000 °C)";

    /// <summary>True for the views that colour every part flat (the overlay): Detailed and Specific.</summary>
    public static bool IsOverlay(HeatView view) => view == HeatView.Detailed || view == HeatView.Specific;
}
