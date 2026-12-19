using System.Reflection;
using TMPro;
using UnityEditor;

/// <summary>
/// Keeps dynamic TextMesh Pro font assets (such as "LiberationSans SDF - Fallback") from changing on disk after every Play.
/// While the game runs, TMP adds each character it has to draw from a dynamic font (symbols the main font lacks) to that font asset, and
/// the editor later saves those additions into the file, so git kept showing it as changed. When Play stops, this clears them again, the
/// same way TMP's own pre-build step does for fonts marked "Clear Dynamic Data On Build", and saves the font. The file then stays as
/// committed. The characters are added again as needed the next time the game runs.
/// </summary>
[InitializeOnLoad]
static class FontDynamicDataCleaner
{
    static FontDynamicDataCleaner()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) ClearAll();
        };
    }

    static void ClearAll()
    {
        MethodInfo clear = typeof(TMP_FontAsset).GetMethod("ClearCharacterAndGlyphTablesInternal", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.StartsWith("Assets/")) continue; // only the project's own fonts, never package ones
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font == null || !ClearOnBuild(font) || font.atlasTexture == null || font.atlasTexture.width == 0) continue;
            if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic && font.atlasPopulationMode != AtlasPopulationMode.DynamicOS) continue;
            if (font.characterTable.Count == 0) continue; // nothing was added
            if (clear != null) clear.Invoke(font, null);
            else font.ClearFontAssetData(true);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
        }
    }

    // TMP's "Clear Dynamic Data On Build" setting (its property isn't public in this version).
    static bool ClearOnBuild(TMP_FontAsset font) =>
        new SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild")?.boolValue ?? false;
}
