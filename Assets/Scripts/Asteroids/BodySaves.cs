using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Fraktalia.VoxelGen;
using Fraktalia.VoxelGen.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Saves the scene's bodies (their voxels and their first count) and loads them when play starts, instead of
/// generating them from noise and counting them again. Put it on its own GameObject ("Body Saves").
///
/// In the editor the bodies are already generated, so saving just reads them: a second after anything in the scene
/// changes (and after scripts reload), every body whose save is missing or out of date is saved once it has finished
/// generating (Auto Save), and "Stardust > Save Bodies Now" saves them all. It can't be done as play starts: Voxelica
/// frees the editor's voxels then, before other scripts get to read them.
/// A save is out of date when anything its voxels are generated from has changed: the body's shape and palette,
/// each chunk's size and grid place, and the world generator and its passes (compared as a fingerprint of their
/// serialized settings). A body without an up-to-date save generates as before, with a console line saying why.
///
/// Saves are files in StreamingAssets/Body Saves/(scene)/(body).bytes, one per body (so builds carry them). Each
/// holds the fingerprint, the count, and every chunk's layers, each one run-length packed (version 2; version 1 saves,
/// a deflated list of octree entries, still load). Packing is a Burst job and needs no compression, so saving a body
/// takes a few milliseconds instead of a few hundred. Loading unpacks each layer into an octree (a block whose voxels
/// all hold one value is one entry, at the depth that covers it) and hands those entries to Voxelica as one batch per
/// layer (the same path its world generator uses), so a body loads in one tree update.
/// </summary>
[DefaultExecutionOrder(-1000)] // Awake before the bodies' and Voxelica's Starts
public class BodySaves : MonoBehaviour
{
    const int Version = 2; // 1: deflated octree entries (still read)
    const string Folder = "Body Saves";
    static readonly byte[] Magic = { (byte)'S', (byte)'D', (byte)'B', (byte)'S' };
    // A body with finer voxels in places (LocalDetail) has them after its last chunk, behind this mark. A version of the game that doesn't know about them
    // stops reading before it, and gets the body at its usual voxels.
    const int FineMark = 0x324E4946; // "FIN2": each split voxel as the tree has it
    const int FirstFineMark = 0x454E4946; // "FINE": every fine voxel, at most 4 a side (still read)
    // The last eight bytes of a file whose fingerprint is Checked: this mark and the Crc32 of everything before it. Older versions of the game don't look that far.
    const uint CrcMark = 0x31435243; // "CRC1"
    /// <summary>The fingerprint of a body saved in a game (they have no settings to compare): its file ends in a checksum.</summary>
    public const string Checked = "crc1";

    [Tooltip("Load bodies from their saves when play starts. Off: every body generates, as without this component.")]
    [SerializeField] bool loadInPlay = true;
    [Tooltip("Editor: save a body whose save is missing or out of date once it's generated (checked a second after anything in the scene changes, and after scripts reload).")]
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("saveBeforePlay")] bool autoSave = true;

    [Header("Readout")]
    [SerializeField, TextArea(3, 12)] string lastReport;

    class Pending { public AsteroidBody Body; public string Path; public long Bytes; public System.Threading.Tasks.Task<List<ChunkData>> Decoding; }
    readonly List<Pending> pending = new List<Pending>();
    long loadedBytes;
    float applyMs;
    readonly List<AsteroidBody> tracked = new List<AsteroidBody>();
    int loadedCount;
    float awakeAt;
    bool reported;
    static readonly Unity.Profiling.ProfilerMarker LoadMarker = new Unity.Profiling.ProfilerMarker("Stardust.BodySaves.Load");

    public bool LoadInPlay => loadInPlay;
    public bool AutoSave => autoSave;

    void Awake()
    {
        if (!Application.isPlaying) return;
        awakeAt = Time.realtimeSinceStartup;
        var report = new StringBuilder();
        foreach (var (body, path) in BodyFiles(gameObject.scene))
        {
            tracked.Add(body);
            if (!loadInPlay) continue;
            string problem = Check(body, path, out AsteroidBody.SavedCount count);
            if (problem != null)
            {
                report.Append(body.name).Append(" generates: ").Append(problem).Append('\n');
                Debug.LogWarning($"[Body Saves] {body.name} generates instead of loading: {problem}.", body);
                continue;
            }
            // Stop its chunks generating (WorldGenerator.Start, AsteroidBody.Start), and give it its count.
            foreach (WorldGenerator world in body.GetComponentsInChildren<WorldGenerator>(true)) world.GenerateOnStart = false;
            foreach (VoxelSaveSystem save in body.GetComponentsInChildren<VoxelSaveSystem>(true)) save.LoadOnStart = false;
            body.UseSavedCount(count);
            // Read and unpack the save on a worker thread; the chunks get it once it's ready (Update).
            pending.Add(new Pending { Body = body, Path = path, Bytes = new FileInfo(path).Length, Decoding = Background.Run(() => Decode(path)) });
        }
        lastReport = report.ToString();
    }

    void Start() => ApplyDecoded();

    /// <summary>Hands every save that's finished unpacking to its body's chunks.</summary>
    void ApplyDecoded()
    {
        if (pending.Count == 0) return;
        using var marker = LoadMarker.Auto();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            Pending p = pending[i];
            if (!p.Decoding.IsCompleted) continue;
            pending.RemoveAt(i);
            if (p.Body == null) continue;
            try
            {
                if (p.Decoding.IsFaulted) throw p.Decoding.Exception.GetBaseException();
                Apply(p.Body, p.Decoding.Result);
                loadedCount++;
                loadedBytes += p.Bytes;
            }
            catch (System.Exception e)
            {
                // Too late to generate it the usual way (its Starts have run); generate it now.
                Debug.LogError($"[Body Saves] Couldn't load {p.Body.name} ({e.Message}); generating it instead.", p.Body);
                foreach (WorldGenerator world in p.Body.GetComponentsInChildren<WorldGenerator>(true)) world.InitializeGeneratorAndApplyWorld();
                p.Body.MarkForRecount();
            }
        }
        applyMs += (float)clock.Elapsed.TotalMilliseconds;
        if (pending.Count == 0)
            lastReport += $"Loaded {loadedCount} bodies ({loadedBytes / 1048576f:0.0} MB of saves; {applyMs:0} ms on the main thread, by {Time.realtimeSinceStartup - awakeAt:0.0} s).\n";
    }

    readonly Dictionary<AsteroidBody, (float counted, float meshed)> readyAt = new Dictionary<AsteroidBody, (float, float)>();
    float firstFrameAt = -1f;

    void Update()
    {
        ApplyDecoded();
        if (reported || tracked.Count == 0) return;
        float now = Time.realtimeSinceStartup - awakeAt;
        if (firstFrameAt < 0f) firstFrameAt = now;
        // Report once every body of the scene is generated (or loaded), counted and meshed: how long play start took.
        bool all = true;
        foreach (AsteroidBody body in tracked)
        {
            if (body == null) continue;
            readyAt.TryGetValue(body, out var at);
            if (at.counted <= 0f && body.HasComposition) at.counted = now;
            if (at.meshed <= 0f)
            {
                bool meshed = true;
                foreach (VoxelGenerator g in body.Chunks)
                    if (g != null && (!g.IsInitialized || g.VoxelTreeDirty || g.HullsDirty || g.HullGeneratorsWorking || AsteroidBody.WorldPending(g))) { meshed = false; break; }
                if (meshed) at.meshed = now;
            }
            readyAt[body] = at;
            if (at.counted <= 0f || at.meshed <= 0f) all = false;
        }
        if (!all) return;
        reported = true;
        var line = new StringBuilder();
        line.Append($"Play start: {loadedCount} of {tracked.Count} bodies loaded from saves; first frame {firstFrameAt:0.0} s, all counted and meshed {now:0.0} s after the scene loaded");
#if UNITY_EDITOR
        double pressed = UnityEditor.SessionState.GetFloat(PressedPlayKey, 0f);
        if (pressed > 0) line.Append($", {UnityEditor.EditorApplication.timeSinceStartup - pressed:0.0} s after Play was pressed");
#endif
        line.Append(". Slowest:");
        var order = new List<KeyValuePair<AsteroidBody, (float counted, float meshed)>>(readyAt);
        order.RemoveAll(e => e.Key == null);
        order.Sort((a, b) => Mathf.Max(b.Value.counted, b.Value.meshed).CompareTo(Mathf.Max(a.Value.counted, a.Value.meshed)));
        for (int i = 0; i < Mathf.Min(3, order.Count); i++)
            line.Append($" {order[i].Key.name} (counted {order[i].Value.counted:0.0} s, meshed {order[i].Value.meshed:0.0} s);");
        lastReport += line.ToString();
        Debug.Log($"[Body Saves] {lastReport.Replace('\n', ' ').Trim()}");
    }

    // ------------------------------------------------------------------ files

    /// <summary>
    /// The scene's bodies, each with its save's path, in hierarchy order. A save is named after the body's place in
    /// the hierarchy (its parents' names and its own), so renaming or moving a body just makes a new save.
    /// </summary>
    public static List<(AsteroidBody body, string path)> BodyFiles(Scene scene)
    {
        var result = new List<(AsteroidBody, string)>();
        var used = new HashSet<string>();
        string folder = Path.Combine(Application.streamingAssetsPath, Folder, Sanitize(scene.name));
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (AsteroidBody body in root.GetComponentsInChildren<AsteroidBody>(true))
            {
                var path = new StringBuilder(body.name);
                for (Transform t = body.transform.parent; t != null; t = t.parent) path.Insert(0, t.name + " - ");
                string name = Sanitize(path.ToString());
                string unique = name;
                for (int i = 2; !used.Add(unique); i++) unique = $"{name} ({i})";
                result.Add((body, Path.Combine(folder, unique + ".bytes")));
            }
        return result;
    }

    static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (char c in name) sb.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' ? c : '_');
        return sb.ToString().Trim();
    }

    /// <summary>Why this body's save can't be loaded, or null if it can (with its count).</summary>
    static string Check(AsteroidBody body, string path, out AsteroidBody.SavedCount count)
    {
        count = null;
        if (!File.Exists(path)) return "no save";
        string fingerprint;
        int chunks;
        try
        {
            using var file = File.OpenRead(path);
            using var reader = new BinaryReader(file);
            if (!ReadHeader(reader, out fingerprint, out _, out count, out chunks, out _)) return "save from another version";
        }
        catch (System.Exception e) { return "its save is damaged (" + e.Message + ")"; }
        int bodyChunks = 0;
        foreach (Transform child in body.transform) if (child.TryGetComponent(out VoxelGenerator _)) bodyChunks++;
        if (chunks != bodyChunks) return $"save has {chunks} chunks, body has {bodyChunks}";
#if UNITY_EDITOR
        if (fingerprint != Fingerprint(body)) return "its settings changed since it was saved";
#endif
        return null;
    }

    static bool ReadHeader(BinaryReader reader, out string fingerprint, out string savedAt, out AsteroidBody.SavedCount count, out int chunks,
        out int version)
    {
        fingerprint = savedAt = null;
        count = null;
        chunks = 0;
        version = 0;
        byte[] magic = reader.ReadBytes(4);
        if (magic.Length != 4 || magic[0] != Magic[0] || magic[1] != Magic[1] || magic[2] != Magic[2] || magic[3] != Magic[3]) return false;
        version = reader.ReadInt32();
        if (version != 1 && version != Version) return false;
        fingerprint = reader.ReadString();
        savedAt = reader.ReadString();
        int slotCount = reader.ReadInt32();
        if (slotCount < 0 || slotCount > 256) throw new InvalidDataException("a count that can't be right");
        count = new AsteroidBody.SavedCount { slotMass = new float[slotCount] };
        for (int i = 0; i < count.slotMass.Length; i++) count.slotMass[i] = reader.ReadSingle();
        count.visibleMass = reader.ReadSingle();
        count.visibleVoxels = reader.ReadInt32();
        count.centreOfMass = ReadVector(reader);
        count.inertia = ReadVector(reader);
        count.inertiaRotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        chunks = reader.ReadInt32();
        // These go to the body's Rigidbody and its Mass: a damaged file must not hand it anything that isn't a number.
        float all = count.visibleMass + count.centreOfMass.sqrMagnitude + count.inertia.sqrMagnitude +
                    count.inertiaRotation.x + count.inertiaRotation.y + count.inertiaRotation.z + count.inertiaRotation.w;
        foreach (float mass in count.slotMass) all += mass;
        if (float.IsNaN(all) || float.IsInfinity(count.visibleMass)) throw new InvalidDataException("a Mass that isn't a number");
        return true;
    }

    static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    static void WriteVector(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }

    // ------------------------------------------------------------------ loading

    /// <summary>One chunk's save, unpacked: Voxelica's edit entries for each layer, root entry first.</summary>
    internal class ChunkData
    {
        public Vector3Int Hash;
        public float RootSize;
        public int Subdivision, Dimensions;
        public NativeVoxelModificationData_Inner[][] Layers;
        /// <summary>Which of the chunk's voxels are split (LocalDetail.SetState), and each layer's fine voxels as edit entries. Null: none.</summary>
        public int FineLevels;
        public ulong[] FineMask;
        public NativeVoxelModificationData_Inner[][] FineLayers;
        public int LeafDepth;
    }

    /// <summary>What loading a body made in a game gave: its chunks, and whether they came from the copy before (the file itself was damaged).</summary>
    internal sealed class Decoded
    {
        public List<ChunkData> Chunks;
        public string Damage;
    }

    /// <summary>Decode, and when the file is damaged the copy from the save before it instead. The damaged one is kept as .broken either way (worker thread).</summary>
    static Decoded DecodeOrBackup(string path)
    {
        try { return new Decoded { Chunks = Decode(path) }; }
        catch (System.Exception e)
        {
            SaveProfiles.Backup(path, "broken", System.DateTime.UtcNow);
            string backup = path + ".bak";
            if (!File.Exists(backup)) throw;
            List<ChunkData> chunks = Decode(backup);
            File.Copy(backup, path, true);
            return new Decoded { Chunks = chunks, Damage = e.Message };
        }
    }

    /// <summary>Throws when a file that carries a checksum doesn't fit it: cut short, or damaged on the disk.</summary>
    static void CheckCrc(FileStream file, string fingerprint)
    {
        if (fingerprint != Checked) return;
        long length = file.Length - 8;
        if (length <= 0) throw new InvalidDataException("the file is cut short");
        file.Position = 0;
        var buffer = new byte[1 << 16];
        uint crc = 0;
        for (long left = length; left > 0;)
        {
            int n = file.Read(buffer, 0, (int)System.Math.Min(left, buffer.Length));
            if (n <= 0) throw new EndOfStreamException();
            crc = Crc32.Add(crc, buffer, 0, n);
            left -= n;
        }
        var end = new byte[8];
        for (int got = 0; got < 8;)
        {
            int n = file.Read(end, got, 8 - got);
            if (n <= 0) throw new EndOfStreamException();
            got += n;
        }
        if (System.BitConverter.ToUInt32(end, 0) != CrcMark) throw new InvalidDataException("the file is cut short");
        if (System.BitConverter.ToUInt32(end, 4) != crc) throw new InvalidDataException("the file is damaged");
    }

    /// <summary>A number read from a file that sizes something: a damaged one (an older file has no checksum) must not ask for gigabytes.</summary>
    static int Within(int value, int least, int most, string what) =>
        value >= least && value <= most ? value : throw new InvalidDataException($"{what} that can't be right ({value})");

    /// <summary>Reads and unpacks a save (worker thread: no Unity objects).</summary>
    static List<ChunkData> Decode(string path)
    {
        var result = new List<ChunkData>();
        using var file = File.OpenRead(path);
        using var header = new BinaryReader(file, Encoding.UTF8, true);
        if (!ReadHeader(header, out string fingerprint, out _, out _, out int chunks, out int version)) throw new IOException("not a body save");
        long start = file.Position;
        CheckCrc(file, fingerprint);
        file.Position = start;
        Within(chunks, 0, 1 << 20, "a chunk count");
        int most = (int)System.Math.Min(int.MaxValue, file.Length); // no layer is bigger than its file
        Stream data = version == 1 ? new DeflateStream(file, CompressionMode.Decompress) : (Stream)file;
        using var reader = new BinaryReader(new BufferedStream(data, 1 << 16));
        for (int c = 0; c < chunks; c++)
        {
            var chunk = new ChunkData
            {
                Hash = new Vector3Int(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()),
                RootSize = reader.ReadSingle(),
                Subdivision = Within(reader.ReadInt32(), 2, 8, "a subdivision"),
                Dimensions = Within(reader.ReadInt32(), 0, 256, "a layer count"),
            };
            if (!(chunk.RootSize > 0f) || float.IsInfinity(chunk.RootSize)) throw new InvalidDataException("a chunk size that can't be right");
            int leafDepth = chunk.LeafDepth = Within(reader.ReadInt32(), 0, NativeVoxelTree.MaxDepth, "a depth");
            chunk.Layers = new NativeVoxelModificationData_Inner[chunk.Dimensions][];
            byte[] values = null;
            for (int d = 0; d < chunk.Dimensions; d++)
            {
                if (version == 1) { chunk.Layers[d] = ReadEntries(reader, chunk); continue; }
                int width = 1;
                for (int k = 0; k < leafDepth; k++) width = Within(width * chunk.Subdivision, 1, 512, "a chunk width");
                if (values != null && values.Length != width * width * width) values = null;
                values ??= new byte[width * width * width];
                byte baseline = reader.ReadByte();
                Unpack(reader.ReadBytes(Within(reader.ReadInt32(), 0, most, "a layer size")), values);
                chunk.Layers[d] = ToEntries(values, width, leafDepth, baseline, chunk);
            }
            result.Add(chunk);
        }
        if (version == Version) ReadFine(reader, result, most);
        return result;
    }

    /// <summary>Reads what follows the chunks: their fine voxels, if the save has any.</summary>
    static void ReadFine(BinaryReader reader, List<ChunkData> chunks, int most)
    {
        byte[] mark = reader.ReadBytes(4);
        int kind = mark.Length < 4 ? 0 : System.BitConverter.ToInt32(mark, 0);
        if (kind != FineMark && kind != FirstFineMark) return;
        int count = reader.ReadInt32();
        for (int c = 0; c < count; c++)
        {
            var hash = new Vector3Int(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            ChunkData chunk = chunks.Find(k => k.Hash == hash) ?? throw new IOException("fine voxels for a chunk the save doesn't have");
            chunk.FineLevels = Within(reader.ReadInt32(), 0, NativeVoxelTree.MaxDepth, "a detail level");
            if (kind == FirstFineMark) reader.ReadBytes(Within(reader.ReadInt32(), 0, most, "a cell list")); // which cells were meshed finer
            chunk.FineMask = new ulong[Within(reader.ReadInt32(), 0, most / 8, "a mask size")];
            for (int i = 0; i < chunk.FineMask.Length; i++) chunk.FineMask[i] = reader.ReadUInt64();
            int across = 1 << chunk.FineLevels, perVoxel = across * across * across, width = 1 << chunk.LeafDepth;
            chunk.FineLayers = new NativeVoxelModificationData_Inner[chunk.Dimensions][];
            for (int d = 0; d < chunk.Dimensions; d++)
            {
                int voxels = Within(reader.ReadInt32(), 0, most / 4, "a voxel count");
                if (kind == FineMark)
                {
                    var list = new List<NativeVoxelModificationData_Inner>();
                    for (int v = 0; v < voxels; v++)
                    {
                        int at = reader.ReadInt32();
                        ReadTree(reader, chunk, at % width, at / width % width, at / width / width, chunk.LeafDepth, list);
                    }
                    chunk.FineLayers[d] = list.ToArray();
                    continue;
                }
                var entries = chunk.FineLayers[d] = new NativeVoxelModificationData_Inner[voxels * perVoxel];
                for (int v = 0, e = 0; v < voxels; v++)
                {
                    int index = reader.ReadInt32();
                    byte[] values = reader.ReadBytes(perVoxel);
                    int x0 = index % width * across, y0 = index / width % width * across, z0 = index / width / width * across;
                    for (int i = 0; i < perVoxel; i++)
                        entries[e++] = Entry(x0 + i % across, y0 + i / across % across, z0 + i / across / across, (byte)(chunk.LeafDepth + chunk.FineLevels), values[i], chunk);
                }
            }
        }
    }

    /// <summary>A split voxel's tree: 1 and its eight children, or 0 and its value.</summary>
    static void ReadTree(BinaryReader reader, ChunkData chunk, int x, int y, int z, int depth, List<NativeVoxelModificationData_Inner> entries)
    {
        if (reader.ReadByte() == 0) { entries.Add(Entry(x, y, z, (byte)depth, reader.ReadByte(), chunk)); return; }
        if (depth >= NativeVoxelTree.MaxDepth) throw new IOException("a fine voxel split too far");
        for (int c = 0; c < 8; c++) ReadTree(reader, chunk, x * 2 + (c & 1), y * 2 + ((c >> 1) & 1), z * 2 + (c >> 2), depth + 1, entries);
    }

    /// <summary>A version 1 layer: its baseline and every block that differs from it, with its place and depth.</summary>
    static NativeVoxelModificationData_Inner[] ReadEntries(BinaryReader reader, ChunkData chunk)
    {
        byte baseline = reader.ReadByte();
        int count = reader.ReadInt32();
        var entries = new NativeVoxelModificationData_Inner[count + 1];
        entries[0] = RootEntry(baseline);
        for (int i = 1; i <= count; i++)
        {
            int x = reader.ReadUInt16(), y = reader.ReadUInt16(), z = reader.ReadUInt16();
            byte depth = reader.ReadByte();
            byte id = reader.ReadByte();
            entries[i] = Entry(x, y, z, depth, id, chunk);
        }
        return entries;
    }

    /// <summary>The whole tree set to the baseline: the first entry of every layer.</summary>
    static NativeVoxelModificationData_Inner RootEntry(byte baseline)
    {
        int half = NativeVoxelTree.INNERWIDTH / 2;
        return new NativeVoxelModificationData_Inner { X = half, Y = half, Z = half, Depth = 0, ID = baseline };
    }

    /// <summary>The entry for the block at (x, y, z), counted in blocks of its depth.</summary>
    static NativeVoxelModificationData_Inner Entry(int x, int y, int z, byte depth, byte id, ChunkData chunk)
    {
        int width = 1;
        for (int k = 0; k < depth; k++) width *= chunk.Subdivision; // VoxelGenerator.GetBlockWidth
        float block = chunk.RootSize / width;
        return new NativeVoxelModificationData_Inner
        {
            X = NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * block, chunk.RootSize),
            Y = NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * block, chunk.RootSize),
            Z = NativeVoxelTree.ConvertLocalToInner((z + 0.5f) * block, chunk.RootSize),
            Depth = depth, ID = id,
        };
    }

    /// <summary>Unpacks a layer written by PackLayersJob. Throws if it doesn't fill the chunk exactly.</summary>
    internal static void Unpack(byte[] packed, byte[] values)
    {
        int i = 0, o = 0;
        while (i < packed.Length)
        {
            int c = packed[i++];
            if (c >= 128)
            {
                int run = c - 125;
                byte value = packed[i++];
                for (int k = 0; k < run; k++) values[o++] = value;
            }
            else
            {
                int length = c + 1;
                System.Buffer.BlockCopy(packed, i, values, o, length);
                i += length;
                o += length;
            }
        }
        if (o != values.Length) throw new IOException("a saved layer doesn't fill its chunk");
    }

    /// <summary>A layer's voxels as edit entries: the baseline first, then each block that differs from it (merged into octree blocks
    /// when the tree is binary, Subdivision Power 2; otherwise one entry a voxel).</summary>
    static NativeVoxelModificationData_Inner[] ToEntries(byte[] values, int width, int leafDepth, byte baseline, ChunkData chunk)
    {
        var entries = new List<NativeVoxelModificationData_Inner> { RootEntry(baseline) };
        if (chunk.Subdivision == 2) Collapse(values, width, 0, 0, 0, width, 0, baseline, chunk, entries);
        else
            for (int z = 0; z < width; z++) for (int y = 0; y < width; y++) for (int x = 0; x < width; x++)
            {
                byte v = values[(z * width + y) * width + x];
                if (v != baseline) entries.Add(Entry(x, y, z, (byte)leafDepth, v, chunk));
            }
        return entries.ToArray();
    }

    /// <summary>Makes the body's chunks' trees and queues the saved voxels into them (one batch per layer).</summary>
    static void Apply(AsteroidBody body, List<ChunkData> saved)
    {
        var byHash = new Dictionary<Vector3Int, VoxelGenerator>();
        foreach (Transform child in body.transform)
            if (child.TryGetComponent(out VoxelGenerator g)) byHash[g.ChunkHash] = g;
        foreach (ChunkData chunk in saved)
            if (!byHash.ContainsKey(chunk.Hash)) throw new IOException($"the body has no chunk {chunk.Hash}");

        foreach (ChunkData chunk in saved)
        {
            VoxelGenerator g = byHash[chunk.Hash];
            // Make the chunk's (empty) trees, as VoxelSaveSystem.ApplyRawVoxelData does.
            if (!g.IsInitialized || g.SubdivisionPower != chunk.Subdivision || !Mathf.Approximately(g.RootSize, chunk.RootSize) || g.DimensionCount < chunk.Dimensions)
            {
                g.CleanUp();
                g.SubdivisionPower = chunk.Subdivision;
                g.RootSize = chunk.RootSize;
                g.DimensionCount = Mathf.Max(g.DimensionCount, chunk.Dimensions);
                g.GenerateBlock();
            }
            for (int d = 0; d < chunk.Dimensions && d < g.DimensionCount; d++)
            {
                var entries = new NativeArray<NativeVoxelModificationData_Inner>(chunk.Layers[d], Allocator.TempJob);
                g._SetVoxels_Inner(entries, d);
                entries.Dispose();
            }
            if (chunk.FineLayers != null && LocalDetail.SetState(g, chunk.FineLevels, chunk.FineMask))
                for (int d = 0; d < chunk.Dimensions && d < g.DimensionCount; d++)
                {
                    if (chunk.FineLayers[d].Length == 0) continue;
                    var entries = new NativeArray<NativeVoxelModificationData_Inner>(chunk.FineLayers[d], Allocator.TempJob);
                    g._SetVoxels_Inner(entries, d); // after the coarse ones, in the same queue
                    entries.Dispose();
                }
            g.SetAllRegionsDirty();
        }
    }

    // ------------------------------------------------------------------ loading a body made at runtime

    /// <summary>A save being loaded into a body made at runtime (the asteroid streamer's): Poll until it is done.</summary>
    public sealed class BodyLoad
    {
        internal AsteroidBody Body;
        internal System.Threading.Tasks.Task<Decoded> Decoding;
        public bool IsDone { get; private set; }
        /// <summary>Why the load failed (the body then generates from its seed instead), or null.</summary>
        public string Error { get; private set; }

        /// <summary>Gives the body its voxels once the save has been unpacked. True when finished.</summary>
        public bool Poll()
        {
            if (IsDone) return true;
            if (!Decoding.IsCompleted) return false;
            IsDone = true;
            if (Body == null) return true;
            try
            {
                if (Decoding.IsFaulted) throw Decoding.Exception.GetBaseException();
                List<ChunkData> saved = Decoding.Result.Chunks;
                // The save holds only the chunks the body still had (the rest were ground away or split off).
                var keep = new HashSet<Vector3Int>();
                foreach (ChunkData chunk in saved) keep.Add(chunk.Hash);
                foreach (VoxelGenerator g in new List<VoxelGenerator>(Body.Chunks))
                {
                    if (g == null || keep.Contains(g.ChunkHash)) continue;
                    BodyChunks.Forget(g);
                    g.gameObject.SetActive(false);
                    g.transform.SetParent(null, false);
                    Object.Destroy(g.gameObject);
                }
                Body.RefreshChunks();
                Apply(Body, saved);
                if (Decoding.Result.Damage == null) return true;
                Body.MarkForRecount(); // the Mass it was given is the damaged file's
                Profiles.Warn($"A dug asteroid's save was damaged ({Decoding.Result.Damage}), so it is as it was one save earlier. The damaged file is kept.");
            }
            catch (System.Exception e)
            {
                Error = e.Message;
                Profiles.Warn($"A dug asteroid's save couldn't be read ({e.Message}), so it is whole again. The damaged file is kept.");
                foreach (WorldGenerator world in Body.GetComponentsInChildren<WorldGenerator>(true)) world.InitializeGeneratorAndApplyWorld();
                Body.MarkForRecount();
            }
            return true;
        }
    }

    /// <summary>
    /// Starts loading a body's saved voxels into a body that has not woken up yet: its chunks will not generate, and it takes the saved
    /// count (Mass, centre of mass, inertia) instead of counting. The save is read on a worker thread; Poll the result every frame.
    /// Returns null when the file is missing or not a body save (the body then generates as usual).
    /// </summary>
    public static BodyLoad BeginLoad(AsteroidBody body, string path)
    {
        if (body == null) return null;
        AsteroidBody.SavedCount count;
        try
        {
            if (!File.Exists(path) && File.Exists(path + ".tmp")) File.Move(path + ".tmp", path); // the game ended between taking the old one away and putting this one in its place
            count = CountIn(path);
            if (count == null)
            {
                // Missing, or too damaged to say what it holds: the copy from the save before it.
                count = CountIn(path + ".bak");
                if (count == null) { SaveProfiles.Backup(path, "broken", System.DateTime.UtcNow); return null; }
                SaveProfiles.Backup(path, "broken", System.DateTime.UtcNow);
                File.Copy(path + ".bak", path, true);
                Profiles.Warn("A dug asteroid's save was damaged, so it is as it was one save earlier. The damaged file is kept.");
            }
        }
        catch (System.Exception) { return null; }
        foreach (WorldGenerator world in body.GetComponentsInChildren<WorldGenerator>(true)) world.GenerateOnStart = false;
        foreach (VoxelSaveSystem save in body.GetComponentsInChildren<VoxelSaveSystem>(true)) save.LoadOnStart = false;
        body.UseSavedCount(count);
        return new BodyLoad { Body = body, Decoding = Background.Run(() => DecodeOrBackup(path)) };
    }

    /// <summary>The Mass and balance a save's header gives, or null when there is no such file or its header can't be read.</summary>
    static AsteroidBody.SavedCount CountIn(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var file = File.OpenRead(path);
            using var reader = new BinaryReader(file);
            return ReadHeader(reader, out _, out _, out AsteroidBody.SavedCount count, out _, out _) ? count : null;
        }
        catch (System.Exception) { return null; }
    }

    // ------------------------------------------------------------------ saving

    /// <summary>Saves this body (it must be generated, with no edits waiting) all at once. Returns the save's size in bytes.</summary>
    public static long Save(AsteroidBody body, string path, string fingerprint)
    {
        var saver = new Saver(body, path, fingerprint);
        while (!saver.Step()) { }
        return saver.Size;
    }

    /// <summary>
    /// Saves a body a chunk at a time, so a big body doesn't stall a frame: call Step once a frame until it returns true (the file is
    /// written then). Step throws IOException when the body can't be saved right now: it isn't generated, an edit is waiting, or it was
    /// edited since the save began (its chunks would no longer agree). Start a new Saver later.
    /// </summary>
    public sealed class Saver
    {
        readonly AsteroidBody body;
        readonly string path, fingerprint;
        readonly List<VoxelGenerator> chunks = new List<VoxelGenerator>();
        readonly int editCount;
        readonly MemoryStream packed = new MemoryStream();
        readonly BinaryWriter writer;
        readonly MemoryStream finePacked = new MemoryStream(); // the chunks' fine voxels, written after all of them
        readonly BinaryWriter fineWriter;
        int next, fineChunks;

        /// <summary>The save's size in bytes, once written.</summary>
        public long Size { get; private set; }

        public Saver(AsteroidBody body, string path, string fingerprint)
        {
            this.body = body;
            this.path = path;
            this.fingerprint = fingerprint;
            editCount = body.EditCount;
            foreach (Transform child in body.transform)
                if (child.TryGetComponent(out VoxelGenerator g)) chunks.Add(g);
            writer = new BinaryWriter(packed);
            fineWriter = new BinaryWriter(finePacked);
        }

        /// <summary>Packs the next chunk, or once all are packed writes the file. True when the file is written.</summary>
        public bool Step()
        {
            if (body == null) throw new IOException("the body is gone");
            if (body.EditCount != editCount) throw new IOException($"{body.name} was edited while it was being saved");
            foreach (VoxelGenerator g in chunks)
                if (g == null || !g.IsInitialized || g.Data == null || g.VoxelTreeDirty || g.Locked || AsteroidBody.WorldPending(g))
                    throw new IOException($"{(g != null ? g.name : "a chunk")} isn't generated yet");
            if (next < chunks.Count)
            {
                if (WriteFine(fineWriter, chunks[next])) fineChunks++;
                WriteChunk(writer, chunks[next++]);
                return false;
            }

            AsteroidBody.SavedCount count = body.CountNow();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            if (fineChunks > 0)
            {
                writer.Write(FineMark);
                writer.Write(fineChunks);
                fineWriter.Flush();
                writer.Write(finePacked.GetBuffer(), 0, (int)finePacked.Length);
            }
            writer.Flush();
            using (var file = File.Create(temp, 1 << 16))
            {
                var top = new MemoryStream();
                using (var header = new BinaryWriter(top, Encoding.UTF8, true))
                {
                    header.Write(Magic);
                    header.Write(Version);
                    header.Write(fingerprint ?? "");
                    header.Write(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    header.Write(count.slotMass.Length);
                    foreach (float m in count.slotMass) header.Write(m);
                    header.Write(count.visibleMass);
                    header.Write(count.visibleVoxels);
                    WriteVector(header, count.centreOfMass);
                    WriteVector(header, count.inertia);
                    Quaternion q = count.inertiaRotation;
                    header.Write(q.x); header.Write(q.y); header.Write(q.z); header.Write(q.w);
                    header.Write(chunks.Count);
                }
                top.WriteTo(file);
                packed.WriteTo(file);
                if (fingerprint == Checked)
                {
                    uint crc = Crc32.Add(Crc32.Add(0, top.GetBuffer(), 0, (int)top.Length), packed.GetBuffer(), 0, (int)packed.Length);
                    file.Write(System.BitConverter.GetBytes(CrcMark), 0, 4);
                    file.Write(System.BitConverter.GetBytes(crc), 0, 4);
                }
            }
            Size = new FileInfo(temp).Length;
            SwapIn(temp, path, fingerprint == Checked);
            return true;
        }
    }

    /// <summary>
    /// Puts a finished file in another's place. In one step where the system can, so there is always a whole one (deleting first, a crash lost the body), and the one
    /// before it kept as .bak. Not on the web: its files can't be cut short, and all of them are held in memory.
    /// </summary>
    static void SwapIn(string temp, string path, bool keep)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (File.Exists(path)) File.Delete(path);
        File.Move(temp, path);
#else
        SafeFile.SwapIn(temp, path, keep ? path + ".bak" : null);
#endif
    }

    /// <summary>Writes which of a chunk's voxels are split, and the tree under each in every layer (LocalDetail). False, and nothing written, when it has none.</summary>
    static bool WriteFine(BinaryWriter writer, VoxelGenerator g)
    {
        if (!LocalDetail.TryGetState(g, out int levels, out ulong[] mask)) return false;
        writer.Write(g.ChunkHash.x); writer.Write(g.ChunkHash.y); writer.Write(g.ChunkHash.z);
        writer.Write(levels);
        writer.Write(mask.Length);
        foreach (ulong bits in mask) writer.Write(bits);
        int depth = AsteroidCutter.EditDepth(g);
        var bitsets = new NativeArray<ulong>(mask, Allocator.TempJob);
        for (int d = 0; d < g.DimensionCount; d++)
        {
            var indices = new NativeList<int>(1024, Allocator.TempJob);
            var values = new NativeList<byte>(65536, Allocator.TempJob);
            new ReadFineJob { Tree = g.Data[d], Mask = bitsets, Width = g.GetBlockWidth(depth), Depth = depth, Count = indices, Values = values }.Run();
            writer.Write(indices.Length);
            writer.Write(values.AsArray().AsReadOnlySpan());
            indices.Dispose(); values.Dispose();
        }
        bitsets.Dispose();
        return true;
    }

    /// <summary>Every voxel that is split in this layer's tree (a marked one whose fine voxels are all alike is one leaf, and is in the coarse layer): its index, then its tree (ReadTree).</summary>
    [BurstCompile]
    struct ReadFineJob : IJob
    {
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeVoxelTree Tree;
        [ReadOnly] public NativeArray<ulong> Mask;
        public int Width, Depth;
        public NativeList<int> Count;
        public NativeList<byte> Values;

        public void Execute()
        {
            int step = NativeVoxelTree.INNERWIDTH / Width;
            var stack = new NativeList<NativeVoxelNode>(128, Allocator.Temp);
            for (int i = 0; i < Width * Width * Width; i++)
            {
                if ((Mask[i >> 6] & (1UL << (i & 63))) == 0) continue;
                int x = i % Width * step, y = i / Width % Width * step, z = i / Width / Width * step;
                NativeVoxelNode top = LocalDetail.NodeAt(Tree, x, y, z, Depth);
                if (!top.HasChildren()) continue;
                Count.Add(i);
                for (int b = 0; b < 4; b++) Values.Add((byte)(i >> (b * 8)));
                stack.Add(top);
                while (stack.Length > 0)
                {
                    NativeVoxelNode node = stack[stack.Length - 1];
                    stack.RemoveAt(stack.Length - 1);
                    if (!node.HasChildren()) { Values.Add(0); Values.Add((byte)node._voxelID); continue; }
                    Values.Add(1);
                    for (int c = 7; c >= 0; c--) stack.Add(node.GetChildFast(c));
                }
            }
        }
    }

    static void WriteChunk(BinaryWriter writer, VoxelGenerator g)
    {
        int depth = AsteroidCutter.EditDepth(g);
        int width = g.GetBlockWidth(depth);
        int layers = g.DimensionCount, count = width * width * width;
        int room = count + count / 128 + 16; // the most a layer can pack to (all literals)
        writer.Write(g.ChunkHash.x); writer.Write(g.ChunkHash.y); writer.Write(g.ChunkHash.z);
        writer.Write(g.RootSize);
        writer.Write(g.SubdivisionPower);
        writer.Write(layers);
        writer.Write(depth);

        var values = new NativeArray<byte>(count * layers, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        var packed = new NativeArray<byte>(room * layers, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
        var lengths = new NativeArray<int>(layers, Allocator.TempJob);
        var baselines = new NativeArray<byte>(layers, Allocator.TempJob);
        try
        {
            JobHandle handle = default;
            for (int d = 0; d < layers; d++)
                handle = new ReadLayerJob { Tree = g.Data[d], Values = values.GetSubArray(d * count, count), Width = width, Depth = (byte)depth, RootSize = g.RootSize }
                    .Schedule(width, 1, handle);
            new PackLayersJob { Values = values, Count = count, Room = room, Packed = packed, Lengths = lengths, Baselines = baselines }
                .Schedule(layers, 1, handle).Complete();

            for (int d = 0; d < layers; d++)
            {
                writer.Write(baselines[d]);
                writer.Write(lengths[d]);
                writer.Write(packed.GetSubArray(d * room, lengths[d]).AsReadOnlySpan());
            }
        }
        finally { values.Dispose(); packed.Dispose(); lengths.Dispose(); baselines.Dispose(); }
    }

    /// <summary>Adds the block (size voxels a side, at voxel x0, y0, z0) as one entry if it's uniform, or its eight children.</summary>
    static void Collapse(byte[] values, int width, int x0, int y0, int z0, int size, int depth, byte baseline, ChunkData chunk,
        List<NativeVoxelModificationData_Inner> entries)
    {
        byte first = values[(z0 * width + y0) * width + x0];
        bool uniform = true;
        for (int z = z0; z < z0 + size && uniform; z++)
        for (int y = y0; y < y0 + size && uniform; y++)
        {
            int row = (z * width + y) * width;
            for (int x = x0; x < x0 + size; x++)
                if (values[row + x] != first) { uniform = false; break; }
        }
        if (uniform)
        {
            if (first != baseline) entries.Add(Entry(x0 / size, y0 / size, z0 / size, (byte)depth, first, chunk));
            return;
        }
        int h = size / 2;
        for (int c = 0; c < 8; c++)
            Collapse(values, width, x0 + ((c & 1) != 0 ? h : 0), y0 + ((c & 2) != 0 ? h : 0), z0 + ((c & 4) != 0 ? h : 0), h, depth + 1, baseline,
                chunk, entries);
    }

    /// <summary>
    /// Run-length packs each layer (Count bytes each, one after another in Values) into its own Room bytes of Packed, and finds each
    /// layer's commonest value. A control byte of 128-255 is a run: the next byte repeated (control - 125) times, 3 to 130. One of 0-127
    /// is (control + 1) bytes as they are. Unpack reverses it. One layer per index.
    /// </summary>
    [BurstCompile]
    internal struct PackLayersJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> Values;
        public int Count, Room;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<byte> Packed;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<int> Lengths;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<byte> Baselines;

        public void Execute(int layer)
        {
            NativeArray<byte> v = Values.GetSubArray(layer * Count, Count);
            var histogram = new NativeArray<int>(256, Allocator.Temp);
            for (int i = 0; i < Count; i++) histogram[v[i]]++;
            int baseline = 0;
            for (int i = 1; i < 256; i++) if (histogram[i] > histogram[baseline]) baseline = i;
            Baselines[layer] = (byte)baseline;

            int n = Count, i0 = 0, o = layer * Room;
            while (i0 < n)
            {
                byte value = v[i0];
                int run = 1;
                while (i0 + run < n && run < 130 && v[i0 + run] == value) run++;
                if (run >= 3)
                {
                    Packed[o++] = (byte)(125 + run);
                    Packed[o++] = value;
                    i0 += run;
                    continue;
                }
                int start = i0;
                i0 += run;
                while (i0 < n && i0 - start < 128 && !(i0 + 2 < n && v[i0] == v[i0 + 1] && v[i0] == v[i0 + 2])) i0++;
                Packed[o++] = (byte)(i0 - start - 1);
                for (int k = start; k < i0; k++) Packed[o++] = v[k];
            }
            Lengths[layer] = o - layer * Room;
        }
    }

    [BurstCompile]
    struct ReadLayerJob : IJobParallelFor
    {
        [NativeDisableParallelForRestriction] public NativeVoxelTree Tree;
        [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<byte> Values;
        public int Width;
        public byte Depth;
        public float RootSize;

        public void Execute(int z)
        {
            float voxel = RootSize / Width;
            int iz = NativeVoxelTree.ConvertLocalToInner((z + 0.5f) * voxel, RootSize);
            for (int y = 0; y < Width; y++)
            {
                int iy = NativeVoxelTree.ConvertLocalToInner((y + 0.5f) * voxel, RootSize);
                int row = (z * Width + y) * Width;
                for (int x = 0; x < Width; x++)
                {
                    int ix = NativeVoxelTree.ConvertLocalToInner((x + 0.5f) * voxel, RootSize);
                    Values[row + x] = (byte)Tree._PeekVoxelId_InnerCoordinate(ix, iy, iz, Depth);
                }
            }
        }
    }

    // ------------------------------------------------------------------ editor

    const string PressedPlayKey = "Stardust.BodySaves.PressedPlay";

#if UNITY_EDITOR
    /// <summary>
    /// A hash of everything a body's voxels are generated from: the body's shape, palette and scale, and each chunk's
    /// grid place, size, layer count and initial value, world generator and world passes (their serialized settings).
    /// </summary>
    public static string Fingerprint(AsteroidBody body) => Hash128.Compute(FingerprintText(body)).ToString();

    public static string FingerprintText(AsteroidBody body)
    {
        var sb = new StringBuilder();
        void Add(Object o)
        {
            if (o == null) return;
            sb.Append(o.GetType().Name).Append(':');
            // Object references are written as instance IDs, which change between sessions. World Generator's Works is
            // its queue length, which changes while it generates (in the editor, right after play stops, for one).
            string json = UnityEditor.EditorJsonUtility.ToJson(o);
            json = System.Text.RegularExpressions.Regex.Replace(json, "\"(instanceID|Works)\":-?\\d+", "");
            sb.Append(json).Append('\n');
        }
        sb.Append(body.transform.lossyScale.ToString("R")).Append('\n');
        Add(body.GetComponent<BodyShape>());
        Add(body.GetComponent<AsteroidPalette>());
        foreach (Transform child in body.transform)
        {
            if (!child.TryGetComponent(out VoxelGenerator g)) continue;
            sb.Append(g.ChunkHash).Append(' ').Append(g.RootSize.ToString("R")).Append(' ').Append(g.SubdivisionPower).Append(' ')
              .Append(g.DimensionCount).Append(' ').Append(g.InitialValue).Append(' ').Append(string.Join(",", g.AdditionalInitialValues ?? new int[0]))
              .Append(' ').Append(AsteroidCutter.EditDepth(g)).Append('\n');
            foreach (MonoBehaviour m in child.GetComponentsInChildren<MonoBehaviour>(true))
                if (m is WorldGenerator || m is WorldAlgorithm || m is WorldAlgorithmCluster) Add(m);
        }
        return sb.ToString();
    }

    /// <summary>Saves the scene's bodies: all of them, or only those whose save is missing or out of date. Returns a report.</summary>
    public static string SaveScene(Scene scene, bool onlyStale) => SaveScene(scene, onlyStale, out _, out _);

    public static string SaveScene(Scene scene, bool onlyStale, out int saved, out int failed)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var report = new StringBuilder();
        int skipped = 0;
        saved = failed = 0;
        long bytes = 0;
        foreach (var (body, path) in BodyFiles(scene))
        {
            if (onlyStale && Check(body, path, out _) == null) { skipped++; continue; }
            try
            {
                long size = Save(body, path, Fingerprint(body));
                bytes += size;
                saved++;
                report.Append($"  {body.name}: {size / 1024f:N0} KB\n");
            }
            catch (System.Exception e)
            {
                report.Append($"  {body.name}: not saved ({e.Message})\n");
                failed++;
            }
        }
        string summary = $"[Body Saves] Saved {saved} bodies ({bytes / 1048576f:0.00} MB) in {clock.ElapsedMilliseconds} ms" +
                         (skipped > 0 ? $"; {skipped} already up to date" : "") + ".\n";
        return summary + report;
    }

    [UnityEditor.MenuItem("Stardust/Save Bodies Now")]
    static void SaveBodiesNow()
    {
        if (Application.isPlaying) { Debug.LogWarning("[Body Saves] Save bodies outside play: in play they've been changed."); return; }
        Debug.Log(SaveScene(SceneManager.GetActiveScene(), false));
    }

    [ContextMenu("Save Bodies Now")]
    void SaveBodiesNowHere()
    {
        if (Application.isPlaying) { Debug.LogWarning("[Body Saves] Save bodies outside play: in play they've been changed."); return; }
        Debug.Log(SaveScene(gameObject.scene, false));
    }

    static bool checkPending;
    static int checkRetries;
    static double checkAfter;

    [UnityEditor.InitializeOnLoadMethod]
    static void WatchEditor()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
        UnityEditor.ObjectChangeEvents.changesPublished -= OnSceneChanged;
        UnityEditor.ObjectChangeEvents.changesPublished += OnSceneChanged;
        UnityEditor.EditorApplication.update -= AutoSaveStale;
        UnityEditor.EditorApplication.update += AutoSaveStale;
        RequestCheck(); // after a script reload too: the bodies regenerate, and a save may have gone stale meanwhile
    }

    static void RequestCheck()
    {
        checkPending = true;
        checkRetries = 0;
        checkAfter = UnityEditor.EditorApplication.timeSinceStartup + 1.0;
    }

    static void OnSceneChanged(ref UnityEditor.ObjectChangeEventStream stream)
    {
        if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) RequestCheck();
    }

    /// <summary>A second after the scene last changed, saves every body whose save is out of date; bodies still generating are tried again.</summary>
    static void AutoSaveStale()
    {
        if (!checkPending || EditorPause.Paused || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
        double now = UnityEditor.EditorApplication.timeSinceStartup;
        if (now < checkAfter) return;
        checkAfter = now + 1.0;
        bool retry = false;
        foreach (BodySaves saves in FindObjectsByType<BodySaves>())
        {
            if (!saves.loadInPlay || !saves.autoSave) continue;
            string report = SaveScene(saves.gameObject.scene, true, out int saved, out int failed);
            if (saved > 0) Debug.Log(report);
            if (failed > 0) retry = true;
        }
        checkPending = retry && ++checkRetries < 120; // give up on a body that hasn't generated in two minutes
    }

    static void OnPlayModeChanged(UnityEditor.PlayModeStateChange change)
    {
        if (change == UnityEditor.PlayModeStateChange.ExitingEditMode)
            UnityEditor.SessionState.SetFloat(PressedPlayKey, (float)UnityEditor.EditorApplication.timeSinceStartup);
        else if (change == UnityEditor.PlayModeStateChange.EnteredEditMode)
            RequestCheck();
    }
#endif
}
