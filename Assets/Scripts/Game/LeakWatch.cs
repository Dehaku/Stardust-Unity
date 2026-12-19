using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

/// <summary>
/// Finds what grows over a long session, for the web build's memory line (WebShell). Every list, dictionary, set or queue held by a static
/// field of the game's own types, or by a field of a live game component (or of a plain object one of those holds, one level down), is
/// counted by name ("Type.field", summed over every component of that type). Line names those that grew most since the last call and the
/// biggest overall, so a leak shows up as the same name growing minute after minute. Costs a few milliseconds a call: call it rarely, and only
/// while the F3 readout is up (DebugReadout.Visible), as WebShell does.
/// </summary>
public static class LeakWatch
{
    const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    const BindingFlags Instances = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static List<(string name, FieldInfo field)> staticFields;
    static readonly Dictionary<Type, (string name, FieldInfo field, bool nested)[]> fieldsOf = new Dictionary<Type, (string, FieldInfo, bool)[]>();
    static readonly Dictionary<Type, PropertyInfo> countOf = new Dictionary<Type, PropertyInfo>();
    static readonly HashSet<Assembly> ours = new HashSet<Assembly>();
    static Dictionary<string, int> last = new Dictionary<string, int>();
    static Dictionary<string, int> now = new Dictionary<string, int>();
    static readonly List<KeyValuePair<string, int>> sorted = new List<KeyValuePair<string, int>>();

    /// <summary>
    /// "grew A +n (total), B +n (total); biggest C n, D n; materials n, textures n". The first call has nothing to compare with, so it lists
    /// only the biggest.
    /// </summary>
    public static string Line(int grewCount = 6, int biggestCount = 4)
    {
        if (staticFields == null) FindStatics();
        (last, now) = (now, last);
        now.Clear();
        foreach ((string name, FieldInfo field) in staticFields)
        {
            object value;
            try { value = field.GetValue(null); } catch { continue; }
            Add(name, Count(value));
        }
        foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (behaviour != null && ours.Contains(behaviour.GetType().Assembly)) CountFields(behaviour, 1);

        var text = new StringBuilder(256);
        if (last.Count > 0)
        {
            sorted.Clear();
            foreach (KeyValuePair<string, int> entry in now)
            {
                last.TryGetValue(entry.Key, out int before);
                if (entry.Value > before) sorted.Add(new KeyValuePair<string, int>(entry.Key, entry.Value - before));
            }
            sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            text.Append("grew ");
            if (sorted.Count == 0) text.Append("nothing");
            for (int i = 0; i < Mathf.Min(grewCount, sorted.Count); i++)
                text.Append(i > 0 ? ", " : "").Append(sorted[i].Key).Append(" +").Append(sorted[i].Value).Append(" (").Append(now[sorted[i].Key]).Append(')');
            text.Append("; ");
        }
        sorted.Clear();
        sorted.AddRange(now);
        sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
        text.Append("biggest ");
        for (int i = 0; i < Mathf.Min(biggestCount, sorted.Count); i++)
            text.Append(i > 0 ? ", " : "").Append(sorted[i].Key).Append(' ').Append(sorted[i].Value);
        text.Append("; materials ").Append(Resources.FindObjectsOfTypeAll<Material>().Length)
            .Append(", textures ").Append(Resources.FindObjectsOfTypeAll<Texture>().Length)
            .Append(", game objects ").Append(Resources.FindObjectsOfTypeAll<GameObject>().Length);
        return text.ToString();
    }

    static void Add(string name, int count)
    {
        if (count <= 0) return;
        now.TryGetValue(name, out int sum);
        now[name] = sum + count;
    }

    /// <summary>Counts Owner's collection fields; Depth 1 also counts those of the plain objects (not Unity objects) its fields hold.</summary>
    static void CountFields(object owner, int depth)
    {
        foreach ((string name, FieldInfo field, bool nested) in FieldsOf(owner.GetType()))
        {
            object value;
            try { value = field.GetValue(owner); } catch { continue; }
            if (value == null) continue;
            if (!nested) Add(name, Count(value));
            else if (depth > 0) CountFields(value, depth - 1);
        }
    }

    static (string name, FieldInfo field, bool nested)[] FieldsOf(Type type)
    {
        if (fieldsOf.TryGetValue(type, out var fields)) return fields;
        var list = new List<(string, FieldInfo, bool)>();
        for (Type t = type; t != null && ours.Contains(t.Assembly); t = t.BaseType)
            foreach (FieldInfo field in t.GetFields(Instances | BindingFlags.DeclaredOnly))
            {
                Type f = field.FieldType;
                if (IsCollection(f)) list.Add((t.Name + "." + field.Name, field, false));
                else if (f.IsClass && !typeof(UnityEngine.Object).IsAssignableFrom(f) && ours.Contains(f.Assembly) && !f.IsArray)
                    list.Add((t.Name + "." + field.Name, field, true));
            }
        // A nested object's fields are named after its own type, so the same store reads the same wherever it is held.
        return fieldsOf[type] = list.ToArray();
    }

    static void FindStatics()
    {
        ours.Add(typeof(LeakWatch).Assembly);
        ours.Add(typeof(GalacticPosition).Assembly);
        staticFields = new List<(string, FieldInfo)>();
        foreach (Assembly assembly in ours)
        {
            Type[] types;
            try { types = assembly.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types; }
            foreach (Type type in types)
            {
                if (type == null || type.ContainsGenericParameters || type == typeof(LeakWatch)) continue;
                foreach (FieldInfo field in type.GetFields(Statics))
                    if (!field.IsLiteral && IsCollection(field.FieldType)) staticFields.Add((type.Name + "." + field.Name, field));
            }
        }
    }

    static bool IsCollection(Type type)
    {
        if (type.IsArray || type == typeof(string)) return false;
        if (typeof(ICollection).IsAssignableFrom(type)) return true;
        foreach (Type face in type.GetInterfaces())
            if (face.IsGenericType && face.GetGenericTypeDefinition() == typeof(ICollection<>)) return true;
        return false;
    }

    static int Count(object value)
    {
        if (value == null) return 0;
        if (value is ICollection collection) return collection.Count;
        Type type = value.GetType();
        if (!countOf.TryGetValue(type, out PropertyInfo count)) countOf[type] = count = type.GetProperty("Count", BindingFlags.Instance | BindingFlags.Public);
        try { return count != null ? (int)count.GetValue(value) : 0; } catch { return 0; }
    }
}
