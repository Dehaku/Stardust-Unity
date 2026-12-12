using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Keeps a body held by a ship (welded in a cargo bay or clamped, BodyWeld) out of contact with that ship only, and in contact with everything else.
/// A held body is kinematic and parented to its ship, so it must not touch the ship that carries it (its jaws and walls would push it), but every other
/// ship, rock and station must still hit it. Ships and rocks are all on the Default layer, so the body can't just leave out the ship's layer (that left
/// out everything: a clamped rock could be flown straight through). Instead, while a ship holds a body, its part colliders, and those of every ship
/// docked to it, move to a layer of their own (Held 1 to Held 8, one per holding group), and the held body leaves out only that layer. When the group
/// holds nothing they go back to Default. Run every physics step, first (DefaultExecutionOrder); a weld or a release syncs at once.
/// With more than eight holding groups at once, groups share a layer (and could pass through each other's held bodies); a warning says so once.
/// </summary>
[DefaultExecutionOrder(-150)]
public sealed class HeldLayers : MonoBehaviour
{
    const int PoolSize = 8;
    const float RescanSeconds = 0.5f; // parts built (or docked) while holding get the layer within this

    static HeldLayers runner;
    static int[] pool;
    static bool warned;
    static readonly Dictionary<Ship, int> layerOfRoot = new Dictionary<Ship, int>();
    static readonly Dictionary<Ship, int> applied = new Dictionary<Ship, int>(); // the layer each ship's colliders are on now (absent: Default)
    static readonly HashSet<Ship> holdingRoots = new HashSet<Ship>();
    static readonly List<Ship> scratchShips = new List<Ship>();
    static readonly List<Collider> scratchColliders = new List<Collider>();
    static float nextRescan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        runner = null; pool = null; warned = false;
        layerOfRoot.Clear(); applied.Clear(); holdingRoots.Clear(); nextRescan = 0f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (runner != null) return;
        var go = new GameObject("Held layers");
        DontDestroyOnLoad(go);
        runner = go.AddComponent<HeldLayers>();
    }

    /// <summary>The Held layers (Held 1 ... Held 8, Project Settings, Tags and Layers); empty if the project has none.</summary>
    static int[] Pool()
    {
        if (pool != null) return pool;
        var found = new List<int>();
        for (int i = 1; i <= PoolSize; i++) { int l = LayerMask.NameToLayer("Held " + i); if (l >= 0) found.Add(l); }
        pool = found.ToArray();
        if (pool.Length == 0) Debug.LogWarning("[Stardust] No 'Held' physics layers: held bodies keep away from every ship's layer.");
        return pool;
    }

    void FixedUpdate() => Sync(false);

    /// <summary>A weld was made, moved to another ship or let go: everything is put right before the next physics step.</summary>
    public static void Changed() => Sync(true);

    /// <summary>The ship a ship is docked into (the root of its group carries the others as children), or the ship itself.</summary>
    public static Ship RootOf(Ship ship)
    {
        if (ship == null) return null;
        Ship root = ship;
        Transform t = ship.transform.parent;
        while (t != null)
        {
            Ship s = t.GetComponentInParent<Ship>();
            if (s == null) break;
            root = s;
            t = s.transform.parent;
        }
        return root;
    }

    static void Sync(bool force)
    {
        int[] layers = Pool();
        bool rescan = force || Time.time >= nextRescan;
        if (rescan) nextRescan = Time.time + RescanSeconds;

        // Which groups hold something.
        holdingRoots.Clear();
        IReadOnlyList<BodyWeld> welds = BodyWeld.Live;
        for (int i = 0; i < welds.Count; i++)
        {
            Ship holder = welds[i].Holder;
            if (holder != null) holdingRoots.Add(RootOf(holder));
        }

        // A layer for each holding group (kept while it holds), freed when it stops.
        scratchShips.Clear();
        foreach (Ship root in layerOfRoot.Keys) if (root == null || !holdingRoots.Contains(root)) scratchShips.Add(root);
        foreach (Ship root in scratchShips) layerOfRoot.Remove(root);
        if (layers.Length > 0)
            foreach (Ship root in holdingRoots)
            {
                if (layerOfRoot.ContainsKey(root)) continue;
                int chosen = -1;
                foreach (int l in layers) if (!layerOfRoot.ContainsValue(l)) { chosen = l; break; }
                if (chosen < 0)
                {
                    chosen = layers[layerOfRoot.Count % layers.Length];
                    if (!warned) { warned = true; Debug.LogWarning("[Stardust] More than " + layers.Length + " ship groups hold bodies: some share a Held layer."); }
                }
                layerOfRoot[root] = chosen;
            }

        // Each ship's colliders on its group's layer (or back on Default). A change is applied at once; while holding, the colliders are checked again
        // every RescanSeconds for parts built or docked since.
        IReadOnlyList<Ship> ships = Ship.All;
        for (int i = 0; i < ships.Count; i++)
        {
            Ship s = ships[i];
            if (s == null) continue;
            Ship root = RootOf(s);
            int want = root != null && layerOfRoot.TryGetValue(root, out int l) ? l : 0;
            int now = applied.TryGetValue(s, out int a) ? a : 0;
            if (want == now && (want == 0 || !rescan)) continue;
            Relayer(s, want, layers);
            if (want == 0) applied.Remove(s); else applied[s] = want;
        }
        scratchShips.Clear();
        foreach (Ship s in applied.Keys) if (s == null) scratchShips.Add(s);
        foreach (Ship s in scratchShips) applied.Remove(s);

        // Each held body leaves out its holder group's layer (or the Default layer when there are no Held layers).
        for (int i = 0; i < welds.Count; i++)
        {
            BodyWeld w = welds[i];
            Ship holder = w.Holder;
            Ship root = RootOf(holder);
            int layer = root != null && layerOfRoot.TryGetValue(root, out int l) ? l : (holder != null ? holder.gameObject.layer : 0);
            w.SetExcluded(layer);
        }
    }

    /// <summary>Puts a ship's own solid colliders (its parts, and the stand-ins of ships docked to it) on a layer. Held bodies, chips and other ships' colliders are left alone, and so are colliders on layers other than Default and the Held ones.</summary>
    static void Relayer(Ship ship, int layer, int[] layers)
    {
        scratchColliders.Clear();
        ship.GetComponentsInChildren(true, scratchColliders);
        foreach (Collider c in scratchColliders)
        {
            if (c == null || c.isTrigger) continue;
            GameObject go = c.gameObject;
            int current = go.layer;
            if (current == layer) continue;
            if (current != 0 && System.Array.IndexOf(layers, current) < 0) continue; // a layer of its own (chips, effects): not ours to change
            Rigidbody owner = c.attachedRigidbody;
            if (owner != null ? owner.TryGetComponent(out AsteroidBody _) : c.GetComponentInParent<AsteroidBody>() != null) continue; // a held body
            if (c.GetComponentInParent<Ship>() != ship) continue;                    // a ship docked to this one: done as that ship
            go.layer = layer;
        }
        scratchColliders.Clear();
    }
}
