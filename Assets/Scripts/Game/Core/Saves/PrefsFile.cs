using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

/// <summary>What settings.json holds: each value is its kind and itself ("i:5", "f:0.25", "s:text").</summary>
[Serializable]
public sealed class PrefsData
{
    public int version = 1;
    public string[] keys = new string[0];
    public string[] values = new string[0];
}

/// <summary>The settings as a file in the save folder, for the web build (see Prefs): Unity's PlayerPrefs are lost there whenever the page's address changes.</summary>
public sealed class PrefsFile
{
    public const string FileName = "settings.json";

    readonly string path;
    readonly ISaveJson json;
    readonly Dictionary<string, string> values = new Dictionary<string, string>();

    /// <summary>Something changed since the last Save.</summary>
    public bool Dirty { get; private set; }

    /// <summary>Reads the file, or the one before it when it is damaged. Without either it is empty.</summary>
    public PrefsFile(string path, ISaveJson json)
    {
        this.path = path;
        this.json = json;
        foreach (string p in new[] { path, path + ".bak" })
            if (Read(p)) return;
    }

    bool Read(string from)
    {
        try
        {
            if (!File.Exists(from)) return false;
            PrefsData d = json.Parse<PrefsData>(File.ReadAllText(from));
            if (d?.keys == null || d.values == null || d.keys.Length != d.values.Length) return false;
            for (int i = 0; i < d.keys.Length; i++) if (d.keys[i] != null) values[d.keys[i]] = d.values[i] ?? "s:";
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Writes the file when something changed. Throws when it can't, and the next Save tries again.</summary>
    public void Save()
    {
        if (!Dirty) return;
        string[] keys = values.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        SafeFile.WriteText(path, json.Write(new PrefsData { keys = keys, values = keys.Select(k => values[k]).ToArray() }));
        Dirty = false;
    }

    public bool Has(string key) => values.ContainsKey(key);

    public bool TryGet(string key, out string value) => TryGet(key, "s:", out value);

    public bool TryGet(string key, out int value)
    {
        value = 0;
        return TryGet(key, "i:", out string s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    public bool TryGet(string key, out float value)
    {
        value = 0f;
        return TryGet(key, "f:", out string s) && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    bool TryGet(string key, string kind, out string value)
    {
        bool found = values.TryGetValue(key, out string s) && s.StartsWith(kind, StringComparison.Ordinal);
        value = found ? s.Substring(kind.Length) : null;
        return found;
    }

    public void Set(string key, string value) => Put(key, "s:" + value);
    public void Set(string key, int value) => Put(key, "i:" + value.ToString(CultureInfo.InvariantCulture));
    public void Set(string key, float value) => Put(key, "f:" + value.ToString("R", CultureInfo.InvariantCulture));
    public void Delete(string key) { if (values.Remove(key)) Dirty = true; }

    void Put(string key, string value)
    {
        if (values.TryGetValue(key, out string old) && old == value) return;
        values[key] = value;
        Dirty = true;
    }
}
