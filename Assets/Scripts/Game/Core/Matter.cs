/// <summary>
/// Every kind of matter a body's voxels can hold. The index is also the texture's slice in the
/// matter texture array, so append new kinds at the end. Regolith, Basalt, Water ice and Ammonia
/// are natural materials (MATERIALS.md); the rest are elements.
///
/// Lives in Stardust.Core (no Unity references) so the game's economy and storage logic can use it and be
/// unit tested. Moved here from AsteroidOres.cs; nothing else about it changed.
/// </summary>
public enum Matter
{
    Regolith = 0, Iron, Gold, Nickel, Copper, Titanium, Platinum, Silicon, Carbon, Magnesium, Aluminum, Uranium,
    Basalt, WaterIce, Ammonia,
}
