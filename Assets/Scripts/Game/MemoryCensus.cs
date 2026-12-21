using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

/// <summary>
/// Weighs the managed memory the game holds, by owner: walks everything reachable from every static field of the game's own types (Stardust,
/// Stardust.Core, Voxelica) and from every field of every live component and ScriptableObject (third-party runtime ones too, such as text), and adds up the bytes of each object and
/// array it reaches (estimated: headers, fields, array slots, strings). An object reachable from two owners counts under the first one walked.
/// It stops at Unity objects (a mesh's vertices are native memory, not managed), but counts references to destroyed ones: a destroyed object
/// still sitting in a list keeps its managed wrapper and everything it references alive, the usual leak.
///
/// Run it with F4 while the F3 readout is up (web build and editor), from the menu Stardust/Memory Census in Play, or from a script:
/// `MemoryCensus.Run()`. It logs "[Stardust] Census: ..." with the biggest owners. It freezes the game while it walks (a second or several in
/// a big session) and needs memory of its own for the walk, so run it on demand only. See PERFORMANCE.md.
/// </summary>
public static class MemoryCensus
{
    const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    const BindingFlags Instances = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    const int MaxObjects = 4_000_000;

    sealed class Tally { public long Bytes; public int Objects, Dead, Owners, Skipped; }

    sealed class ByReference : IEqualityComparer<object>
    {
        public new bool Equals(object a, object b) => ReferenceEquals(a, b);
        public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
    }

    static readonly Dictionary<Type, FieldInfo[]> refFields = new Dictionary<Type, FieldInfo[]>();
    static readonly Dictionary<Type, long> sizes = new Dictionary<Type, long>();
    static readonly Dictionary<Type, bool> holdsRefs = new Dictionary<Type, bool>();
    static readonly int Ptr = IntPtr.Size;

    static HashSet<object> visited;
    static Stack<object> stack;
    static int walked;
    static bool cut;

    /// <summary>Walks and logs the census; returns the same text. Top: how many owners to list.</summary>
    public static string Run(int top = 15, float seconds = 30f)
    {
        // Nothing of the walk may outlive it: a static still holding the visited set makes the whole object graph reachable from statics,
        // and Unity's unused-asset sweep (on leaving Play, on scene loads) recurses through it and can crash the editor (it did, 2026-12-21).
        try { return Walk(top, seconds); }
        catch (Exception e)
        {
            string failed = "[Stardust] Census failed: " + e.GetType().Name + ": " + e.Message;
            Debug.LogWarning(failed);
            return failed;
        }
        finally
        {
            visited = null;
            stack = null;
            refFields.Clear();
            sizes.Clear();
            holdsRefs.Clear();
        }
    }

    static string Walk(int top, float seconds)
    {
        var watch = Stopwatch.StartNew();
        long used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        visited = new HashSet<object>(new ByReference());
        stack = new Stack<object>(4096);
        walked = 0;
        cut = false;
        var owners = new Dictionary<string, Tally>();
        var ours = OurAssemblies();

        // Statics first: caches and registries live there, and they are what a leak usually hangs from.
        foreach (Assembly assembly in ours)
            foreach (Type type in TypesOf(assembly))
            {
                if (type.ContainsGenericParameters || type == typeof(MemoryCensus)) continue;
                foreach (FieldInfo field in type.GetFields(Statics))
                {
                    if (field.IsLiteral || field.FieldType.IsPointer || !HoldsReferences(field.FieldType)) continue;
                    object value;
                    try { value = field.GetValue(null); } catch { continue; }
                    WalkInto(Owner(owners, type.Name + "." + field.Name), value, field.FieldType);
                    if (Over(watch, seconds)) break;
                }
            }

        // Then every field of every live component and ScriptableObject, summed by "Type.field": ours, and third-party runtime ones too (text,
        // UI), which hold managed arrays of their own. Editor-only assemblies are left out.
        var objects = new List<UnityEngine.Object>();
        objects.AddRange(Resources.FindObjectsOfTypeAll<MonoBehaviour>());
        objects.AddRange(Resources.FindObjectsOfTypeAll<ScriptableObject>());
        foreach (UnityEngine.Object o in objects)
        {
            if (o == null || cut) continue;
            Type own = o.GetType();
            if (IsEditorOnly(own.Assembly)) continue;
            for (Type t = own; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(Behaviour)
                 && t != typeof(Component) && t != typeof(UnityEngine.Object); t = t.BaseType)
                foreach (FieldInfo field in t.GetFields(Instances))
                {
                    if (field.FieldType.IsPointer || !HoldsReferences(field.FieldType)) continue;
                    object value;
                    try { value = field.GetValue(o); } catch { continue; }
                    Tally tally = Owner(owners, t.Name + "." + field.Name);
                    tally.Owners++;
                    WalkInto(tally, value, field.FieldType);
                }
            if (Over(watch, seconds)) break;
        }

        long total = 0;
        int dead = 0;
        var list = new List<KeyValuePair<string, Tally>>();
        foreach (KeyValuePair<string, Tally> entry in owners)
        {
            total += entry.Value.Bytes;
            dead += entry.Value.Dead;
            if (entry.Value.Bytes > 0 || entry.Value.Dead > 0) list.Add(entry);
        }
        list.Sort((a, b) => b.Value.Bytes.CompareTo(a.Value.Bytes));

        var text = new StringBuilder(1024);
        text.Append("[Stardust] Census: ").Append(MB(total)).Append(" reachable from game fields, of ").Append(MB(used))
            .Append(" managed in use (the rest is garbage not yet collected, engine and editor objects, or shared with Unity); ")
            .Append(walked).Append(" objects walked in ").Append(watch.ElapsedMilliseconds).Append(" ms")
            .Append(cut ? " (STOPPED EARLY: time or object limit, totals are low)" : "")
            .Append("; ").Append(dead).Append(" references to destroyed Unity objects");
        int skipped = 0;
        foreach (KeyValuePair<string, Tally> entry in owners) skipped += entry.Value.Skipped;
        if (skipped > 0) text.Append("; ").Append(skipped).Append(" objects skipped (unreadable)");
        for (int i = 0; i < Math.Min(top, list.Count); i++)
        {
            Tally t = list[i].Value;
            text.Append("\n  ").Append(MB(t.Bytes)).Append("  ").Append(list[i].Key).Append("  (").Append(t.Objects).Append(" objects");
            if (t.Owners > 1) text.Append(", over ").Append(t.Owners).Append(" components");
            if (t.Dead > 0) text.Append(", ").Append(t.Dead).Append(" DESTROYED Unity objects held");
            text.Append(')');
        }
        // Destroyed objects held anywhere, even by small owners: each one is a leak.
        list.Sort((a, b) => b.Value.Dead.CompareTo(a.Value.Dead));
        if (list.Count > 0 && list[0].Value.Dead > 0)
        {
            text.Append("\n  Holding destroyed Unity objects:");
            for (int i = 0; i < Math.Min(8, list.Count) && list[i].Value.Dead > 0; i++)
                text.Append(' ').Append(list[i].Key).Append(' ').Append(list[i].Value.Dead).Append(i < 7 ? "," : "");
        }
        string result = text.ToString();
        Debug.Log(result);
        return result;
    }

    static bool Over(Stopwatch watch, float seconds)
    {
        if (walked > MaxObjects || watch.Elapsed.TotalSeconds > seconds) cut = true;
        return cut;
    }

    static Tally Owner(Dictionary<string, Tally> owners, string name)
    {
        if (!owners.TryGetValue(name, out Tally tally)) owners[name] = tally = new Tally();
        return tally;
    }

    /// <summary>A field's value: a struct is walked through its own fields (it lives inside its owner), anything else as an object.</summary>
    static void WalkInto(Tally tally, object value, Type declared)
    {
        if (value == null) return;
        if (declared.IsValueType) PushFields(value, declared);
        else Push(value);
        Drain(tally);
    }

    static void Push(object o) { if (o != null) stack.Push(o); }

    static void Drain(Tally tally)
    {
        while (stack.Count > 0)
        {
            object o = stack.Pop();
            try { Weigh(o, tally); }
            catch { tally.Skipped++; } // an object reflection can't read (an unloaded script type, say): skip it
            if (cut) { stack.Clear(); return; }
        }
    }

    static void Weigh(object o, Tally tally)
    {
        {
            if (o is UnityEngine.Object unity)
            {
                // Stop at live Unity objects (each component is walked as its own owner). A destroyed one still referenced is a leak: count
                // it once, and weigh what its C# fields keep alive. An id of 0 is the editor's stand-in for an unassigned serialized field.
                if (unity == null && !unity.GetEntityId().Equals(default(EntityId)) && visited.Add(o))
                {
                    tally.Dead++;
                    if (o is MonoBehaviour || o is ScriptableObject) PushFields(o, o.GetType());
                }
                return;
            }
            if (!visited.Add(o)) return;
            if (++walked > MaxObjects) { cut = true; return; }
            tally.Objects++;
            Type type = o.GetType();
            if (o is string s) { tally.Bytes += 2 * Ptr + 4 + 2L * s.Length; return; }
            if (o is Array array)
            {
                Type element = type.GetElementType();
                tally.Bytes += 4 * Ptr + array.LongLength * SlotSize(element);
                if (!HoldsReferences(element)) return;
                if (element.IsValueType) { foreach (object boxed in array) PushFields(boxed, element); }
                else foreach (object item in array) Push(item);
                return;
            }
            if (o is Delegate del)
            {
                tally.Bytes += 8 * Ptr;
                foreach (Delegate d in del.GetInvocationList()) Push(d.Target);
                return;
            }
            if (o is MemberInfo || o is Assembly || o is Module) return; // shared type metadata, not the game's data
            tally.Bytes += 2 * Ptr + InstanceSize(type);
            PushFields(o, type);
        }
    }

    static void PushFields(object owner, Type type)
    {
        foreach (FieldInfo field in RefFields(type))
        {
            object value;
            try { value = field.GetValue(owner); } catch { continue; }
            if (value == null) continue;
            if (field.FieldType.IsValueType) PushFields(value, field.FieldType);
            else Push(value);
        }
    }

    /// <summary>The instance fields (base types included) that can hold a reference, directly or inside a struct.</summary>
    static FieldInfo[] RefFields(Type type)
    {
        if (refFields.TryGetValue(type, out FieldInfo[] fields)) return fields;
        var list = new List<FieldInfo>();
        for (Type t = type; t != null && t != typeof(object) && t != typeof(ValueType) && t != typeof(UnityEngine.Object); t = t.BaseType)
            foreach (FieldInfo field in t.GetFields(Instances))
                if (!field.FieldType.IsPointer && HoldsReferences(field.FieldType)) list.Add(field);
        return refFields[type] = list.ToArray();
    }

    static bool HoldsReferences(Type type)
    {
        if (holdsRefs.TryGetValue(type, out bool holds)) return holds;
        holdsRefs[type] = false; // a struct can't contain itself; guards recursion
        if (type.IsPointer || type.IsPrimitive || type.IsEnum || type == typeof(IntPtr) || type == typeof(UIntPtr)) holds = false;
        else if (!type.IsValueType) holds = true;
        else
        {
            holds = false;
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (HoldsReferences(field.FieldType)) { holds = true; break; }
        }
        return holdsRefs[type] = holds;
    }

    /// <summary>Bytes a value of this type takes where it is stored: a reference for classes, the fields for structs.</summary>
    static long SlotSize(Type type)
    {
        if (!type.IsValueType) return Ptr;
        if (type.IsEnum) type = Enum.GetUnderlyingType(type);
        if (type.IsPrimitive)
        {
            if (type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte)) return 1;
            if (type == typeof(short) || type == typeof(ushort) || type == typeof(char)) return 2;
            if (type == typeof(int) || type == typeof(uint) || type == typeof(float)) return 4;
            if (type == typeof(IntPtr) || type == typeof(UIntPtr)) return Ptr;
            return 8;
        }
        if (type == typeof(decimal)) return 16;
        return InstanceSize(type);
    }

    /// <summary>The bytes of a type's own instance fields, base types included (no header, padding ignored).</summary>
    static long InstanceSize(Type type)
    {
        if (sizes.TryGetValue(type, out long size)) return size;
        sizes[type] = Ptr; // recursion guard
        size = 0;
        for (Type t = type; t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
            foreach (FieldInfo field in t.GetFields(Instances))
                size += field.FieldType.IsPointer ? Ptr : SlotSize(field.FieldType);
        return sizes[type] = Math.Max(size, 1);
    }

    static HashSet<Assembly> OurAssemblies()
    {
        var ours = new HashSet<Assembly> { typeof(MemoryCensus).Assembly, typeof(GalacticPosition).Assembly };
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            string name = assembly.GetName().Name;
            if (name.StartsWith("Fraktalia", StringComparison.Ordinal) || name.StartsWith("Stardust", StringComparison.Ordinal)) ours.Add(assembly);
        }
        return ours;
    }

    static bool IsEditorOnly(Assembly assembly)
    {
        string name = assembly.GetName().Name;
        return name.Contains("Editor"); // UnityEditor*, Assembly-CSharp-Editor, *.Editor, *Editor: none of them exist in a player
    }

    static Type[] TypesOf(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { return Array.FindAll(e.Types, t => t != null); }
    }

    static string MB(long bytes) => (bytes / 1048576.0).ToString("0.0") + " MB";

    // ------------------------------------------------------------------ F4 while the F3 readout is up

    sealed class Key : MonoBehaviour
    {
        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && DebugReadout.Visible && keyboard.f4Key.wasPressedThisFrame)
            {
                HitchLog.Tag("memory census");
                Run();
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("Memory census");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<Key>();
    }
}
