using UnityEngine;

/// <summary>The HUD's line about a solar flare: how long until it arrives or passes, and whether the flown ship is safe from it. In the warning's place, before a grinder's.</summary>
public partial class GameHud
{
    int flareStamp = int.MinValue;
    string flareLine;
    ShipFlare flownFlare;

    string FlareWarning()
    {
        SunClock clock = SunRunner.Known ? SunRunner.Clock : null;
        if (clock == null || ship == null || !(clock.Warning || clock.Striking) || !SunRunner.FlareMatters(WorldOrigin.ToGalactic(ship.transform.position))) { flareStamp = int.MinValue; return null; }
        if (flownFlare == null || flownFlare.gameObject != ship.gameObject) flownFlare = ship.GetComponent<ShipFlare>();
        bool striking = clock.Striking, harmless = clock.FlareStrength < FlareRules.HarmlessBelow;
        int seconds = Mathf.CeilToInt((float)(striking ? clock.FlareIn + FlareRules.Seconds : clock.FlareIn));
        int open = flownFlare != null ? Mathf.RoundToInt(flownFlare.Open * 20f) : 20, shield = flownFlare != null ? Mathf.RoundToInt(flownFlare.Shielded * 20f) : 0;
        bool ready = flownFlare != null && flownFlare.HasShield;
        int stamp = seconds + (striking ? 1000 : 0) + open * 10000 + shield * 1000000 + (ready ? 100000000 : 0);
        if (stamp == flareStamp) return flareLine;
        flareStamp = stamp;
        string safe = harmless ? (open <= 1 ? "Harmless. The sun is hidden from here" : "Harmless. Look at the sun to watch it")
            : shield >= 20 ? "Shield up: safe"
            : open <= 1 ? "Sheltered: safe here"
            : shield > 0 ? "Shield up over " + shield * 5 + "% of the ship"
            : open <= 14 ? "Partly sheltered: " + (20 - open) * 5 + "% of the sun is covered"
            : ready && !striking ? "Your Shield generator will come up by itself"
            : striking ? "Exposed: parts are heating and the batteries draining" : "Get behind a planet, a moon or a big rock";
        flareLine = "<size=55%>" + (clock.FlareStrength >= FlareRules.BlastStrength ? (striking ? "THE SUN'S LAST BLAST  ·  " + seconds + " s left" : "THE SUN'S LAST BLAST IN " + seconds + " s") : striking ? "SOLAR FLARE  ·  " + seconds + " s left" : "SOLAR FLARE IN " + seconds + " s  ·  " + FlareRules.Word(clock.FlareStrength)) + "\n<size=42%>" + safe + "</size></size>";
        return flareLine;
    }
}
