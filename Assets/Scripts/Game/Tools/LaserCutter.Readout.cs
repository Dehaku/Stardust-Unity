/// <summary>What the tools bar shows of the Laser cutter: which of its uses the key has stepped to.</summary>
public partial class LaserCutter
{
    /// <summary>The use picked, in a few letters, once there is more than the ship's own beam; else null.</summary>
    public string ModeTag => !PlanetLaser.Built ? null : !IsBeacon ? "SHIP" : mode == Mode.Dice ? "DICE" : "PLANET";
}
