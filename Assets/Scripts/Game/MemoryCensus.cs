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
/// Static fields of every other runtime assembly (Unity's, TextMesh Pro, the Input System, store packs) are walked after the game's, under
/// the same "Type.field" names, so memory held by an engine or package cache shows up too (not .NET's own: see Walk).
/// It starts with a full, timed garbage collection, so "managed in use" is what survives one.
///
/// Run it with F4 while the F3 readout is up (web build and editor), from the menu Stardust/Memory Census in Play, or from a script:
/// `MemoryCensus.Run()`. It also runs by itself, F3 or not, the first time the managed memory still in use just after a garbage
/// collection passes 1.5 GB, and again at 2.5 GB: on the web the game runs out at 4 GB, often before anyone presses F4.
/// It logs "[Stardust] Census: ..." with the biggest owners. It freezes the game while it walks (a second or several in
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
    static string oddSize;

    /// <summary>Walks and logs the census; returns the same text. Top: how many owners to list.</summary>
    public static string Run(int top = 15, float seconds = 30f) => Run(top, seconds, collect: true, before: -1, gcNote: null);

    /// <summary>The census with the collection already done (or not wanted): before is what was in use before it, gcNote how it went.</summary>
    static string Run(int top, float seconds, bool collect, long before, string gcNote)
    {
        // Nothing of the walk may outlive it: a static still holding the visited set makes the whole object graph reachable from statics,
        // and Unity's unused-asset sweep (on leaving Play, on scene loads) recurses through it and can crash the editor (it did, 2026-12-21).
        try { return Walk(top, seconds, collect, before, gcNote); }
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

    static string Walk(int top, float seconds, bool collect, long before, string gcNote)
    {
        var watch = Stopwatch.StartNew();
        // A full collection first, timed: what is left after it is really held, and how long it takes says how much the collector has to mark
        // (its time grows with what is alive, not with garbage). Garbage the walk below can't see would show as a big "left" with a small total.
        // On the web GC.Collect only asks for one (it runs at the end of the frame): F4 there asks, and the census runs the frame after (Key).
        if (collect)
        {
            before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int count = GC.CollectionCount(0);
            var gcWatch = Stopwatch.StartNew();
            GC.Collect();
            gcNote = GC.CollectionCount(0) != count ? "a full collection took " + gcWatch.ElapsedMilliseconds + " ms" : "no collection ran (it would only run at the end of the frame)";
        }
        long used = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        visited = new HashSet<object>(new ByReference());
        stack = new Stack<object>(4096);
        walked = 0;
        cut = false;
        oddSize = null;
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

        // Then the statics of everything else that runs in a player: Unity's own assemblies and packages. System and mscorlib are left out.
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (cut || ours.Contains(assembly) || IsEditorOnly(assembly) || IsSystem(assembly)) continue;
            foreach (Type type in TypesOf(assembly))
            {
                if (type.ContainsGenericParameters) continue;
                FieldInfo[] fields;
                try { fields = type.GetFields(Statics); } catch { continue; }
                foreach (FieldInfo field in fields)
                {
                    if (field.IsLiteral || field.FieldType.IsPointer || !HoldsReferences(field.FieldType)) continue;
                    object value;
                    try { value = field.GetValue(null); } catch { continue; }
                    WalkInto(Owner(owners, type.Name + "." + field.Name), value, field.FieldType);
                }
                if (Over(watch, seconds)) break;
            }
        }

        // Not .NET's own statics (mscorlib, System): reading them by reflection crashed the threaded web build outright ("index out of
        // bounds" in wasm, 2026-12-21; thread-static and runtime fields), which no try/catch can stop.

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
            .Append(gcNote ?? "no collection first").Append(before >= 0 ? " and went from " + MB(before) + " to " + MB(used) : "").Append("; ")
            .Append(walked).Append(" objects walked in ").Append(watch.ElapsedMilliseconds).Append(" ms")
            .Append(cut ? " (STOPPED EARLY: time or object limit, totals are low)" : "")
            .Append("; ").Append(dead).Append(" references to destroyed Unity objects");
        int skipped = 0;
        foreach (KeyValuePair<string, Tally> entry in owners) skipped += entry.Value.Skipped;
        if (skipped > 0) text.Append("; ").Append(skipped).Append(" objects skipped (unreadable" + (oddSize != null ? ", or an odd size such as " + oddSize : "") + ")");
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
                long bytes = 4 * Ptr + array.LongLength * SlotSize(element);
                // A negative or absurd size (seen once in the editor: the total came out at -3,920 MB) is left out and named instead.
                if (bytes < 0 || bytes > 1L << 34) { tally.Skipped++; oddSize = oddSize ?? element.FullName + "[" + array.LongLength + "]"; }
                else tally.Bytes += bytes;
                if (!HoldsReferences(element)) return;
                if (element.IsValueType) { foreach (object boxed in array) if (boxed != null) PushFields(boxed, boxed.GetType()); }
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
            // By the value's own type: a Nullable<T> field comes back as a boxed T, and reading that as a Nullable ran past its end on the web.
            if (field.FieldType.IsValueType) PushFields(value, value.GetType());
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

    static bool IsSystem(Assembly assembly)
    {
        string name = assembly.GetName().Name;
        return name == "mscorlib" || name == "netstandard" || name.StartsWith("System", StringComparison.Ordinal)
               || name.StartsWith("Mono.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal);
    }

    static Type[] TypesOf(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { return Array.FindAll(e.Types, t => t != null); }
    }

    static string MB(long bytes) => (bytes / 1048576.0).ToString("0.0") + " MB";

    // ------------------------------------------------------------------ F4 while the F3 readout is up

    // ...and by itself when the memory still in use just after a garbage collection (what is really held) passes these, once each.
    static readonly long[] AutoAt = { 1536L << 20, 2560L << 20 };

    sealed class Key : MonoBehaviour
    {
        int collections = -1, nextAuto;
        // An F4 census waiting for the collection it asked for (the web runs it at the end of the frame): what was in use, the count then.
        long askedFrom = -1;
        int askedCount, askedFrames;

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && DebugReadout.Visible && keyboard.f4Key.wasPressedThisFrame && askedFrom < 0)
            {
                HitchLog.Tag("memory census");
                askedFrom = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                askedCount = GC.CollectionCount(0);
                askedFrames = 0;
                var gcWatch = Stopwatch.StartNew();
                GC.Collect();
                if (GC.CollectionCount(0) != askedCount) Census("a full collection took " + gcWatch.ElapsedMilliseconds + " ms"); // the editor and desktop collect at once
                return;
            }
            if (askedFrom >= 0)
            {
                if (GC.CollectionCount(0) == askedCount && ++askedFrames < 10) return;
                // The frame the collection ran in is the one just shown: its time is mostly the collection.
                Census(GC.CollectionCount(0) == askedCount ? "no collection ran within 10 frames" : "a full collection ran (that frame took " + Mathf.RoundToInt(Time.unscaledDeltaTime * 1000f) + " ms)");
                return;
            }

            int now = GC.CollectionCount(0);
            if (now == collections) return;
            bool first = collections < 0;
            collections = now;
            if (first || nextAuto >= AutoAt.Length) return;
            long held = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            if (held < AutoAt[nextAuto]) return;
            while (nextAuto < AutoAt.Length && held >= AutoAt[nextAuto]) nextAuto++;
            Debug.LogWarning($"[Stardust] Memory is high: {held >> 20} MB still in use after a garbage collection. Taking a census.");
            HitchLog.Tag("memory census");
            Run(15, 30f, collect: false, before: -1, gcNote: "just after a collection");
        }

        void Census(string gcNote)
        {
            long before = askedFrom;
            askedFrom = -1;
            collections = GC.CollectionCount(0);
            Run(15, 30f, collect: false, before, gcNote);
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
