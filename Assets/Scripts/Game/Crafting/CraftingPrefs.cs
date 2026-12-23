using System;
using UnityEngine;

/// <summary>What the Operations window remembers between sessions (PlayerPrefs, like MapPrefs): the tab shown last and the cargo list's sort. Kept by name, so tabs can be added or moved.</summary>
public static class CraftingPrefs
{
    const string Tab = "Stardust.Operations.Tab", Sort = "Stardust.Operations.CargoSort";

    public static T LoadTab<T>(T fallback) where T : struct, Enum => Load(Tab, fallback);
    public static void SaveTab<T>(T tab) where T : struct, Enum => Save(Tab, tab.ToString());

    public static T LoadSort<T>(T fallback) where T : struct, Enum => Load(Sort, fallback);
    public static void SaveSort<T>(T sort) where T : struct, Enum => Save(Sort, sort.ToString());

    static T Load<T>(string key, T fallback) where T : struct, Enum =>
        Enum.TryParse(PlayerPrefs.GetString(key, ""), out T value) && Enum.IsDefined(typeof(T), value) ? value : fallback;

    static void Save(string key, string value)
    {
        if (PlayerPrefs.GetString(key, "") == value) return;
        PlayerPrefs.SetString(key, value);
        PlayerPrefs.Save();
    }
}
