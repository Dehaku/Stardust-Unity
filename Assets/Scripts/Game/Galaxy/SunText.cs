/// <summary>The dying sun in words, for the map, the HUD and the settings.</summary>
public static class SunText
{
    /// <summary>"stage 3 of 6, next stage in 24 min".</summary>
    public static string Stage(SunClock clock)
    {
        if (clock.Stage >= DyingSun.CollapseStage) return clock.Collapsed ? "what is left of our sun" : "collapsing";
        return "stage " + (clock.Stage + 1) + " of " + DyingSun.CollapseStage + ", " + Short(clock);
    }

    /// <summary>"next stage in 24 min".</summary>
    public static string Short(SunClock clock)
    {
        if (clock.Stage >= DyingSun.CollapseStage) return clock.Collapsed ? "what is left of our sun" : "collapsing";
        return clock.Paused ? "held still" : (clock.Stage == DyingSun.CollapseStage - 1 ? "collapses in " : "next stage in ") + TradeRules.Duration(DyingSun.UntilNext(clock.Age));
    }
}
