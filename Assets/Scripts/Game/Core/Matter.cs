/// <summary>
/// Every kind of matter a body's voxels can hold. The index is also the texture's slice in the
/// matter texture array, so append new kinds at the end. Regolith, Basalt, Water ice and Ammonia
/// are natural materials (MATERIALS.md); the rest are elements. The first MatterInfo.OreCount kinds are the ones bodies are made of;
/// after them come the elements and made materials that only machines and stations deal in (MATERIALS.md). See MatterInfo.
///
/// Lives in Stardust.Core (no Unity references) so the game's economy and storage logic can use it and be
/// unit tested. Moved here from AsteroidOres.cs; nothing else about it changed.
/// </summary>
public enum Matter
{
    Regolith = 0, Iron, Gold, Nickel, Copper, Titanium, Platinum, Silicon, Carbon, Magnesium, Aluminum, Uranium,
    Basalt, WaterIce, Ammonia,
    // More elements. Bodies hold all of them but the gases (AsteroidFamily.InBodies); the gases come from refining, electrolysis and gas giants, or are bought.
    Hydrogen, Helium, Lithium, Beryllium, Boron, Nitrogen, Oxygen, Fluorine, Neon, Phosphorus, Sulfur, Chlorine, Argon, Potassium,
    Calcium, Chromium, Manganese, Zinc, Tungsten, Lead, Neodymium,
    // Made materials (MATERIALS.md), step 1, 2 and 3.
    TitaniumAlloy, CarbonFiber, CeramicTile, Polymer, Glass, CopperWire, CircuitBoard, SuperconductorCoil, Propellant, Graphite,
    ExplosiveCharge, KineticAmmo, RegolithSlug, Steel, ArmorPlating, Bearing, Actuator, Aerogel, RadiatorPanel, BuilderDrone,
    // Rare materials (MATERIALS.md): made from elements, priced at ten times their recipe.
    Moovium, Gravitite,
    // Rare materials made from gases: Helium-3 (Fusion generator fuel) and Cryonite (Cryonite coolant pumps). Never in a body.
    Helium3, Cryonite,
    // Made only by warping (WarpRules.ConvertToGoo): untradeable, and the Ooze beam runs on it.
    OrganicGoo,
    // Rare materials: Neutronium (scooped at neutron stars, or made; a Fission generator burns it when the Uranium is gone) and Voidglass (Shield generators).
    Neutronium, Voidglass,
}
