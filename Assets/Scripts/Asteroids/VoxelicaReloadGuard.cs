#if UNITY_EDITOR
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.Modify.Procedural;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Frees Voxelica's native memory before every script reload in the editor.
///
/// Voxelica frees it when Play mode changes, when a scene opens or closes, and from its edit-mode update when
/// it notices Unity compiling. A reload it doesn't notice (a forced or synchronous recompile, e.g. one started
/// from a script or the command line) skips all of that: the voxel trees, hull buffers and pooled tree memory of
/// every generator stay allocated with nothing pointing at them. With a chunked planet that's gigabytes per
/// reload, and the editor eventually runs out of memory and crashes.
/// </summary>
[InitializeOnLoad]
static class VoxelicaReloadGuard
{
    static VoxelicaReloadGuard()
    {
        AssemblyReloadEvents.beforeAssemblyReload -= FreeAll;
        AssemblyReloadEvents.beforeAssemblyReload += FreeAll;
    }

    /// <summary>The same cleanup Voxelica does when Play mode changes.</summary>
    public static void FreeAll()
    {
        foreach (VoxelGenerator generator in Object.FindObjectsByType<VoxelGenerator>(FindObjectsInactive.Include))
            if (generator != null) generator.CleanUp();
        foreach (ProceduralVoxelModifier modifier in Object.FindObjectsByType<ProceduralVoxelModifier>(FindObjectsInactive.Include))
            if (modifier != null) modifier.CleanUp();
        VoxelGenerator.CleanUpStatics();
    }
}
#endif
