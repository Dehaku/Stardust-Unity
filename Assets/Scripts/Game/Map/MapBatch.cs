using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One vertex of the region map's meshes (sprites and lines share the layout): position in map space (km), colour, the sprite corner and its shape values.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MapVertex
{
    public Vector3 Position;
    public Color32 Colour;
    public Vector2 Corner;
    public Vector4 Shape;
}

/// <summary>
/// A growing mesh of sprites (quads: MapSprite shader) or lines (MapLine shader) for the region map, filled by code and uploaded once. Positions are map space
/// (km from the map centre), so nothing in it is a Unity world position; it is drawn with an explicit matrix every frame.
/// </summary>
public sealed class MapBatch
{
    public const float SpriteStar = 0f, SpriteRing = 1f, SpriteSquare = 2f, SpriteDiamond = 3f, SpriteDot = 4f;

    readonly bool sprites;
    readonly Mesh mesh;
    MapVertex[] vertices = new MapVertex[256];
    int[] indices = new int[0];
    int indexFilled;

    public int Count { get; private set; }
    /// <summary>The mesh holds something to draw (Upload ran with at least one vertex).</summary>
    public bool HasMesh { get; private set; }
    public Mesh Mesh => mesh;

    public MapBatch(string name, bool sprites)
    {
        this.sprites = sprites;
        mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
        mesh.MarkDynamic();
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
    }

    public void Clear() => Count = 0;

    void Grow(int extra)
    {
        if (Count + extra <= vertices.Length) return;
        int size = vertices.Length;
        while (size < Count + extra) size *= 2;
        System.Array.Resize(ref vertices, size);
    }

    /// <summary>The colour as the shader gets it (the project blends in linear space, so a picked colour is converted).</summary>
    public static Color32 Pack(Color c, float alpha)
    {
        if (QualitySettings.activeColorSpace == ColorSpace.Linear) c = c.linear;
        return new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha));
    }

    /// <summary>A sprite: halfPixels is half its size on screen, shape one of the Sprite constants, value its shape value (core or edge fraction), glow its glow amount.</summary>
    public void Sprite(Vector3 centre, float halfPixels, float shape, float value, float glow, Color32 colour)
    {
        Grow(4);
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f);
            vertices[Count++] = new MapVertex { Position = centre, Colour = colour, Corner = corner, Shape = new Vector4(halfPixels, shape, value, glow) };
        }
    }

    public void Line(Vector3 a, Vector3 b, Color32 colourA, Color32 colourB)
    {
        Grow(2);
        vertices[Count++] = new MapVertex { Position = a, Colour = colourA };
        vertices[Count++] = new MapVertex { Position = b, Colour = colourB };
    }

    public void Line(Vector3 a, Vector3 b, Color32 colour) => Line(a, b, colour, colour);

    /// <summary>Sends what was added to the mesh.</summary>
    public void Upload()
    {
        int indexCount = sprites ? Count / 4 * 6 : Count;
        if (Count == 0) { mesh.Clear(); HasMesh = false; return; }
        HasMesh = true;
        if (indices.Length < indexCount)
        {
            int size = Mathf.Max(indexCount, indices.Length * 2);
            if (sprites) size = size / 6 * 6 + 6;
            int old = indices.Length;
            System.Array.Resize(ref indices, size);
            if (sprites) for (int q = old / 6 * 6; q + 5 < size; q += 6) { int v = q / 6 * 4; indices[q] = v; indices[q + 1] = v + 2; indices[q + 2] = v + 1; indices[q + 3] = v + 1; indices[q + 4] = v + 2; indices[q + 5] = v + 3; }
            else for (int q = old; q < size; q++) indices[q] = q;
        }
        mesh.SetVertexBufferParams(Count,
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4));
        mesh.SetVertexBufferData(vertices, 0, 0, Count, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        mesh.SetIndexBufferParams(indexCount, IndexFormat.UInt32);
        mesh.SetIndexBufferData(indices, 0, 0, indexCount, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, sprites ? MeshTopology.Triangles : MeshTopology.Lines), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200000f);
    }

    public void Destroy() { if (mesh != null) Object.Destroy(mesh); }
}
