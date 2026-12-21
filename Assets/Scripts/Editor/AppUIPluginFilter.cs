using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Leaves App UI's native plugins (its web .a and .jslib files) out of player builds while App UI itself is editor-only. App UI comes in only
/// as a dependency of com.unity.ai.inference, and APP_UI_EDITOR_ONLY (set in Player Settings) already keeps its C# out of the player, but its
/// native library has no such condition and was linked anyway. With web multithreading on, that library (libAppUITextMateLib.a, built
/// without atomics) stops the link: "wasm-ld: --shared-memory is disallowed by parseRawGrammar.cpp.o". The package folder can't be edited
/// (Unity restores it), so the filter lives here. If App UI is ever used in the game (APP_UI_EDITOR_ONLY removed), its plugins go back in.
/// </summary>
[InitializeOnLoad]
sealed class AppUIPluginFilter : IPreprocessBuildWithReport
{
    const string PackagePath = "Packages/com.unity.dt.app-ui/";
    const string EditorOnlyDefine = "APP_UI_EDITOR_ONLY";

    static AppUIPluginFilter() => Apply();

    public int callbackOrder => -1000;

    // Again just before each build, in case importers were recreated since the editor loaded.
    public void OnPreprocessBuild(BuildReport report) => Apply();

    static void Apply()
    {
        foreach (PluginImporter importer in PluginImporter.GetAllImporters())
            if (importer != null && importer.assetPath.StartsWith(PackagePath, StringComparison.Ordinal))
                importer.SetIncludeInBuildDelegate(Include);
    }

    /// <summary>Whether an App UI plugin goes in the build: only when App UI isn't editor-only for the target being built.</summary>
    static bool Include(string path)
    {
        BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
        string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group));
        return Array.IndexOf(defines.Split(';'), EditorOnlyDefine) < 0;
    }
}
