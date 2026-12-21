using UnityEngine;

/// <summary>
/// The seven Graphics switches for how voxel bodies look. Each is a global shader float (0 or 1) that AsteroidOre.shader reads; a missing global reads as 0,
/// so Apply runs before the first scene loads (all on) and again whenever a switch changes (GameSettings connections). The values live in these statics, so it
/// doesn't matter whether GameSettings loads the saved ones before or after the boot apply.
/// ChunkCavity should read <see cref="Cavity"/> (and <see cref="CavityChanged"/>) to skip writing the per-vertex crevice data when it is off.
/// </summary>
public static class BodyLook
{
    static bool bumps = true, macro = true, cavity = true, spaceLight = true, glints = true, iceSheen = true, freshCuts = true;

    public static bool Bumps { get => bumps; set { bumps = value; Apply(); } }
    public static bool Macro { get => macro; set { macro = value; Apply(); } }
    public static bool Cavity { get => cavity; set { bool was = cavity; cavity = value; Apply(); if (was != value) CavityChanged?.Invoke(value); } }
    public static bool SpaceLight { get => spaceLight; set { spaceLight = value; Apply(); } }
    public static bool Glints { get => glints; set { glints = value; Apply(); } }
    public static bool IceSheen { get => iceSheen; set { iceSheen = value; Apply(); } }
    /// <summary>Cut rock shows clean, bright matter; untouched rock is weathered (the mesh's freshness value, UV channel 5 .y).</summary>
    public static bool FreshCuts { get => freshCuts; set { freshCuts = value; Apply(); } }

    /// <summary>Raised when Crevice shading is switched (new value).</summary>
    public static event System.Action<bool> CavityChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        bumps = macro = cavity = spaceLight = glints = iceSheen = freshCuts = true;
        CavityChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot() => Apply();

    public static void Apply()
    {
        Shader.SetGlobalFloat("_BodyBumps", bumps ? 1f : 0f);
        Shader.SetGlobalFloat("_BodyMacro", macro ? 1f : 0f);
        Shader.SetGlobalFloat("_BodyCavity", cavity ? 1f : 0f);
        Shader.SetGlobalFloat("_BodySpaceLight", spaceLight ? 1f : 0f);
        Shader.SetGlobalFloat("_BodyGlints", glints ? 1f : 0f);
        Shader.SetGlobalFloat("_BodyIceSheen", iceSheen ? 1f : 0f);
        Shader.SetGlobalFloat("_BodyFreshCuts", freshCuts ? 1f : 0f);
    }
}
