using UnityEditor;

/// <summary>Menu Stardust/Memory Census: runs MemoryCensus in Play and logs the biggest owners of managed memory (see PERFORMANCE.md).</summary>
static class MemoryCensusMenu
{
    [MenuItem("Stardust/Memory Census")]
    static void Run() => MemoryCensus.Run();

    [MenuItem("Stardust/Memory Census", true)]
    static bool CanRun() => EditorApplication.isPlaying;
}
