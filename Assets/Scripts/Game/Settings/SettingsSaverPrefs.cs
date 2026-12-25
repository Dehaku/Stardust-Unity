using Kamgam.SettingsGenerator;

/// <summary>KAMGAM's saver for the settings menu's values, through Prefs instead of PlayerPrefs.</summary>
public sealed class SettingsSaverPrefs : SettingsSaverBase
{
    public override void LoadInto(string key, Settings settings)
    {
        string json = Prefs.GetString(key, null);
        if (!string.IsNullOrEmpty(json)) SettingsSerializer.FromJson(json, settings);
    }

    public override void Save(string key, Settings settings)
    {
        string json = SettingsSerializer.ToJson(settings);
        if (string.IsNullOrEmpty(json)) return;
        Prefs.SetString(key, json);
        Prefs.Save();
    }

    public override void Delete(string key)
    {
        Prefs.DeleteKey(key);
        Prefs.Save();
    }
}
