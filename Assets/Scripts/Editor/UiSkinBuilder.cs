using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes Assets/Resources/UiSkin.asset (UiSkin) from the Shift - Complete Sci-Fi UI kit in Assets/ThirdParty/Shift: its fonts, frames,
/// glows, icons and click sound. Run by Stardust/Build UI Skin and by Build Game Scene; a file the kit lacks is left empty (and logged).
/// </summary>
public static class UiSkinBuilder
{
    const string Kit = "Assets/ThirdParty/Shift/Shift - Complete Sci-Fi UI/";
    const string AssetPath = "Assets/Resources/UiSkin.asset";

    [MenuItem("Stardust/Build UI Skin")]
    public static UiSkin Build()
    {
        if (!Directory.Exists("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        UiSkin skin = AssetDatabase.LoadAssetAtPath<UiSkin>(AssetPath);
        bool made = skin == null;
        if (made) skin = ScriptableObject.CreateInstance<UiSkin>();

        skin.regular = Load<Font>("Fonts/Rajdhani-Regular.ttf");
        skin.medium = Load<Font>("Fonts/Rajdhani-Medium.ttf");
        skin.semiBold = Load<Font>("Fonts/Rajdhani-SemiBold.ttf");
        skin.bold = Load<Font>("Fonts/Rajdhani-Bold.ttf");

        skin.windowFill = Load<Sprite>("Textures/Border/Cut/Cut Frame Filled Big.png");
        skin.windowEdge = Load<Sprite>("Textures/Border/Cut/Cut Frame Glow - 2px.png");
        skin.boxFill = Load<Sprite>("Textures/Border/Cut/Cut Frame Filled.png");
        skin.boxEdge = Load<Sprite>("Textures/Border/Cut/Cut Frame - 2px.png");
        skin.pillFill = Load<Sprite>("Textures/Border/Rounded/Rounded Filled (300ppu).png");
        skin.pillEdge = Load<Sprite>("Textures/Border/Rounded/Rounded Outline - Stroke 5px.png");
        skin.circle = Load<Sprite>("Textures/Border/Circle/Circle Filled.png");

        skin.glow = Load<Sprite>("Textures/Glow & Shadow/Background Glow.png");
        skin.gradientTop = Load<Sprite>("Textures/Glow & Shadow/Gradient Top.png");
        skin.gradientBottom = Load<Sprite>("Textures/Glow & Shadow/Gradient Bottom.png");
        skin.shadow = Load<Sprite>("Textures/Glow & Shadow/Square Shadow.png");

        skin.iconClose = Load<Sprite>("Textures/Icon/Cancel.png");
        skin.iconSearch = Load<Sprite>("Textures/Icon/Search.png");
        skin.iconLeft = Load<Sprite>("Textures/Icon/Arrow Left.png");
        skin.iconRight = Load<Sprite>("Textures/Icon/Arrow Right.png");
        skin.iconAdd = Load<Sprite>("Textures/Icon/Add Glow.png");
        skin.iconLock = Load<Sprite>("Textures/Icon/Lock.png");
        skin.iconSettings = Load<Sprite>("Textures/Icon/Settings.png");

        skin.click = Load<AudioClip>("Audio/Click.ogg");
        skin.hover = Load<AudioClip>("Audio/Hover.ogg");

        if (made) AssetDatabase.CreateAsset(skin, AssetPath);
        EditorUtility.SetDirty(skin);
        AssetDatabase.SaveAssets();
        return skin;
    }

    static T Load<T>(string file) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(Kit + file);
        if (asset == null) Debug.LogWarning($"[Stardust] UI skin: '{Kit + file}' is missing or isn't a {typeof(T).Name}.");
        return asset;
    }
}
