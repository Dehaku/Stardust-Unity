using UnityEngine;

/// <summary>
/// Sizes a cargo bay's look to a tier. The bay is six slabs a cell thick round an empty inside, so a bigger bay can't just be scaled up
/// (its walls would thicken into the inside): this puts every piece of the tier 1 look (made by Stardust/Build Game Scene, with these names)
/// where it belongs in a box of any size. At 9 x 9 x 9 it gives the layout the builder made.
/// </summary>
public static class CargoBayShape
{
    /// <summary>Moves and scales the bay look's pieces for a box of this size (the root keeps scale 1; the box's middle is the root's origin).</summary>
    public static void Fit(Transform root, Int3 size)
    {
        float w = size.X, h = size.Y, d = size.Z;
        float iw = w - 2f, ih = h - 2f;

        Put(root, "Wall back", new Vector3(0f, 0f, -(d - 1f) / 2f), new Vector3(w, h, 1f));
        Put(root, "Wall left", new Vector3(-(w - 1f) / 2f, 0f, 0.5f), new Vector3(1f, h, d - 1f));
        Put(root, "Wall right", new Vector3((w - 1f) / 2f, 0f, 0.5f), new Vector3(1f, h, d - 1f));
        Put(root, "Wall top", new Vector3(0f, (h - 1f) / 2f, 0.5f), new Vector3(iw, 1f, d - 1f));
        Put(root, "Wall bottom", new Vector3(0f, -(h - 1f) / 2f, 0.5f), new Vector3(iw, 1f, d - 1f));
        Put(root, "Back lining", new Vector3(0f, 0f, -(d - 1f) / 2f + 0.51f), new Vector3(iw, ih, 0.02f));

        float face = d / 2f + 0.02f;
        Put(root, "Frame top", new Vector3(0f, ih / 2f + 0.1f, face), new Vector3(iw + 0.4f, 0.2f, 0.04f));
        Put(root, "Frame bottom", new Vector3(0f, -ih / 2f - 0.1f, face), new Vector3(iw + 0.4f, 0.2f, 0.04f));
        Put(root, "Frame left", new Vector3(-iw / 2f - 0.1f, 0f, face), new Vector3(0.2f, ih, 0.04f));
        Put(root, "Frame right", new Vector3(iw / 2f + 0.1f, 0f, face), new Vector3(0.2f, ih, 0.04f));

        float doorZ = (d - 1f) / 2f;
        foreach (float side in new[] { -1f, 1f })
        {
            Transform pivot = root.Find(side < 0f ? "Door left" : "Door right");
            if (pivot == null) continue;
            pivot.localPosition = new Vector3(side * iw / 2f, 0f, doorZ);
            Put(pivot, "Panel", new Vector3(-side * iw / 4f, 0f, 0f), new Vector3(iw / 2f, ih, 1f));
            Put(pivot, "Inset", new Vector3(-side * iw / 4f, 0f, 0.505f), new Vector3(iw / 2f - 0.6f, ih - 0.6f, 0.02f));
            Put(pivot, "Seam", new Vector3(-side * (iw / 2f - 0.1f), 0f, 0.51f), new Vector3(0.2f, ih, 0.02f));
        }
        Transform collision = root.Find("Door collision");
        if (collision != null)
        {
            collision.localPosition = new Vector3(0f, 0f, doorZ);
            BoxCollider box = collision.GetComponent<BoxCollider>();
            if (box != null) box.size = new Vector3(iw, ih, 1f);
        }
        Transform shell = root.Find("Heat glow");
        if (shell != null) shell.localScale = new Vector3(w, h, d) + Vector3.one * 0.04f;
        if (root.TryGetComponent(out CargoBayMeshes meshes)) meshes.Fit(size); // the new look, after the door pivots are in place
    }

    static void Put(Transform parent, string name, Vector3 position, Vector3 scale)
    {
        Transform t = parent.Find(name);
        if (t == null) return;
        t.localPosition = position;
        t.localScale = scale;
    }
}
