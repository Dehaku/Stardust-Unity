/// <summary>The buttons of the tools bar, in their order on it: the tools held in the hand (keys 1 to 6), then the switches.</summary>
public enum ToolSlot
{
    MassCannon,
    LaserCutter,
    ChargeLauncher,
    OozeBeam,
    VeinCharge,
    SeamCharge,
    Tether,
    Tractor,
    Clamps,
    BayDoors,
    Drills,
    Grinder,
}

/// <summary>The tools bar's layout and small decisions (ToolsBar draws it, GameHud.Tools.cs fills it in). Plain C#, tested in EditMode.</summary>
public static class ToolsBarRules
{
    public const int Slots = 12, HandTools = 6;
    /// <summary>A button's side, the gap between two, the wider gap between the hand tools and the switches, and the bar's margin, in canvas units.</summary>
    public const float Button = 48f, Gap = 5f, GroupGap = 14f, Pad = 5f;
    public const float Height = Button + 2f * Pad;

    /// <summary>The slot is picked and used with the mouse (a hand tool); the others switch something.</summary>
    public static bool IsHandTool(ToolSlot slot) => (int)slot < HandTools;

    static bool Has(int mask, int slot) => (mask & (1 << slot)) != 0;

    /// <summary>How wide the bar is with these slots on it (bit n: slot n); 0 with none.</summary>
    public static float Width(int mask)
    {
        float x = 0f;
        for (int i = 0; i < Slots; i++) if (Has(mask, i)) x = Left(mask, i) + Button + Pad;
        return x;
    }

    /// <summary>A shown slot's left edge, from the bar's.</summary>
    public static float Left(int mask, int slot)
    {
        float x = Pad;
        bool hand = false;
        for (int i = 0; i < slot; i++)
        {
            if (!Has(mask, i)) continue;
            x += Button + Gap;
            if (i < HandTools) hand = true;
        }
        return hand && slot >= HandTools ? x + GroupGap - Gap : x;
    }

    /// <summary>The tool's plate goes above the bar while the bar is in the screen's lower half (y upward), else under it.</summary>
    public static bool PlateAbove(float barMiddle, float screenHeight) => barMiddle < screenHeight * 0.5f;

    /// <summary>How much of a button is still covered: what is left of a wait, 0 (ready) to 1 (just begun).</summary>
    public static float Sweep(float left, float whole)
    {
        if (!(left > 0f) || !(whole > 0f)) return 0f;
        float v = left / whole;
        return v > 1f ? 1f : v;
    }

    /// <summary>The heat line shows from this much of the way to a part's shutdown.</summary>
    public const float HeatShown = 0.3f;

    /// <summary>An amount short enough for a button's corner: "85", "1.2k", "34k", "2.1M".</summary>
    public static string Short(float amount)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (!(amount >= 0.5f)) return "0";
        if (amount < 999.5f) return amount.ToString("0", c);
        if (amount < 9950f) return (amount / 1000f).ToString("0.0", c) + "k";
        if (amount < 999500f) return (amount / 1000f).ToString("0", c) + "k";
        return (amount / 1000000f).ToString("0.0", c) + "M";
    }
}
