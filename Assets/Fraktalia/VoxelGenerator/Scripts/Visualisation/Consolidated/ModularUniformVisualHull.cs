using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Jobs;
using Unity.Collections;
using System;
using Unity.Burst;
using Fraktalia.Core.FraktaliaAttributes;
using Fraktalia.Utility;
using Fraktalia.Core.Math;
using Fraktalia.Core.Collections;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditor.PackageManager;
#endif

namespace Fraktalia.VoxelGen.Visualisation
{
	public class NativeMeshData
    {
		public NativeArray<Vector3> positionOffset;

		public FNativeList<Vector3> verticeArray_original;
		public FNativeList<Vector3> normalArray_original;
		public FNativeList<int> triangleArray_original;

		public FNativeList<Vector3> verticeArray;	
		public FNativeList<Vector3> normalArray;

		public FNativeList<Vector2> uvArray;
		public FNativeList<Vector4> tangentsArray;
		public FNativeList<Color> colorArray;
		public FNativeList<Vector4> uv2Array;
		public FNativeList<Vector4> uv3Array;
		public FNativeList<Vector4> uv4Array;
		public FNativeList<Vector4> uv5Array;
		public FNativeList<Vector4> uv6Array;
		public FNativeList<Vector4> uv7Array;
		public FNativeList<Vector4> uv8Array;

		public void PrepareOriginalData()
        {
			verticeArray_original.Clear();		
			normalArray_original.Clear();
			triangleArray_original.Clear();
			uvArray.Clear();
		}

		public void PrepareMeshData()
		{
			verticeArray.Clear();
			verticeArray.AddRange(verticeArray_original);
			normalArray.Clear();
			normalArray.AddRange(normalArray_original);
		}

		public void Initialize()
        {
			verticeArray_original = new FNativeList<Vector3>(0, Allocator.Persistent);
			normalArray_original = new FNativeList<Vector3>(0, Allocator.Persistent);
			triangleArray_original = new FNativeList<int>(0, Allocator.Persistent);
			verticeArray = new FNativeList<Vector3>(0, Allocator.Persistent);
			normalArray = new FNativeList<Vector3>(0, Allocator.Persistent);			
			uvArray = new FNativeList<Vector2>(0, Allocator.Persistent);
			uv2Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv3Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv4Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv5Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv6Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv7Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			uv8Array = new FNativeList<Vector4>(0, Allocator.Persistent);
			tangentsArray = new FNativeList<Vector4>(0, Allocator.Persistent);
			colorArray = new FNativeList<Color>(0, Allocator.Persistent);
			positionOffset = new NativeArray<Vector3>(1, Allocator.Persistent);
		}

		public void ClearAdditionalData()
        {
			uv2Array.Clear();
			uv3Array.Clear();
			uv4Array.Clear();
			uv5Array.Clear();
			uv6Array.Clear();
			uv7Array.Clear();
			uv8Array.Clear();
			tangentsArray.Clear();		
			colorArray.Clear();
		}

		public void CleanUp()
		{
			if (uvArray.IsCreated) uvArray.Dispose();
			if (uv2Array.IsCreated) uv2Array.Dispose();
			if (uv3Array.IsCreated) uv3Array.Dispose();
			if (uv4Array.IsCreated) uv4Array.Dispose();
			if (uv5Array.IsCreated) uv5Array.Dispose();
			if (uv6Array.IsCreated) uv6Array.Dispose();
			if (uv7Array.IsCreated) uv7Array.Dispose();
			if (uv8Array.IsCreated) uv8Array.Dispose();
			if (tangentsArray.IsCreated) tangentsArray.Dispose();	
			if (colorArray.IsCreated) colorArray.Dispose();
			if (positionOffset.IsCreated) positionOffset.Dispose();
			if (verticeArray.IsCreated) verticeArray.Dispose();
			if (verticeArray_original.IsCreated) verticeArray_original.Dispose();
			if (normalArray.IsCreated) normalArray.Dispose();
			if (normalArray_original.IsCreated) normalArray_original.Dispose();
			if (triangleArray_original.IsCreated) triangleArray_original.Dispose();
		}
	}

	public enum SurfaceAlgorithm
	{
		None = 0,
		MarchingCubesGPU = 1,
		MarchingCubesCPU = 2,
		Block = 3,
		Crystal = 4,
        Mesh = 5,	
		DualContouringCPU = 6,
		Transvoxel = 7,
        Cubic_CPU = 8,
		Unused = 9
    }

	public class ModularUniformVisualHull : BasicNativeVisualHull
	{
		public event Action<int, VoxelPiece> OnVoxelPieceUpdated;

        [HideInInspector]
		public bool DebugMode;

        public enum WorkType
        {
			Nothing = 0,
			PostProcessesOnly = 1,
			RequiresNonGeometryData = 2,
			GenerateGeometry = 3	
        }

		public class WorkInformation
        {
			public WorkType CurrentWorktype;
			public WorkType LastWorktype;
			public int works;
        } 

		public struct FractionalChecksum
        {
			public float geometryChecksum;
			public float nongeometryChecksum;
			public float postprocessChecksum;

			internal WorkType CalculateRequiredWorktype(ref FractionalChecksum fractionalChecksum)
            {
				if (!geometryChecksum.Equals(fractionalChecksum.geometryChecksum)) return WorkType.GenerateGeometry;
				if (!nongeometryChecksum.Equals(fractionalChecksum.nongeometryChecksum))
				{
					return WorkType.RequiresNonGeometryData;
				}
				if (!postprocessChecksum.Equals(fractionalChecksum.postprocessChecksum)) return WorkType.PostProcessesOnly;			
				return WorkType.Nothing;
            }
        }

		[BeginInfo("ModularUniformVisualHull")]
		[InfoTitle("Modular Hull Generator", "This is the fastest hull generator currently possible while providing the highest amount of flexibility", "ModularUniformVisualHull")]
		[InfoSection1("How to use:", "First you have to select the surface algorithm: MarchingCubes, Block(Minecraft), Crystal. \n" +
			"Second you can apply a variety of post process modules to give the result properies like multi material, UV coordinates and vertex colors.\n" +
			"Also you can add detail generators in order to add stuff like foliage. \n\n" +
			"Check Modular_Samples scenes to see all kind of variations possible! More modules are added in the future. \n\n" +
			"Overall this is the most complex hull generator so far but it is easier to extend with new features as it combines every feature in the asset to one component.", "ModularUniformVisualHull")]
		[InfoTextKey("Modular hull generator:", "ModularUniformVisualHull")]

		[PropertyKey("Resolution Settings", false)]
		[Range(2, 128)] [Tooltip("Resolution of individual Cells")]
		public int width = 8;
		[Range(1, 16)] [Tooltip("Amount of GameObjects used for generation")]
		public int Cell_Subdivision = 8;
		[Range(1, 512)]
        [Tooltip("Maximum CPU Cores which can be dedicated. Affects generation speed.")][SerializeField]
		private int NumCores = 4;

		private int currentNumCores;
		public int CurrentNumCores
        {
            get
            {
				return currentNumCores;
            }
        }

		[Range(0, 1000)] 
		public int frameBudgetPerCell = 0;

		[Range(0, 10)]
		public int SurfaceDimension;

		[PropertyKey("LOD Settings", false)][ReadonlyText()]
		public int CurrentLOD;
		[Tooltip("When true, no collision is applied when chunks are far away from a chunk loading entity.")]
		public bool NoDistanceCollision;
		[Tooltip("Chunk is marked as far away if the LODDistance of the Voxel Generator is greater than this value.")]
		public int FarDistance;

		[PropertyKey("Appearance Settings", false)]
		public Material VoxelMaterial;

		[Header("Surface Algorithm")]
		public SurfaceAlgorithm MeshSurfaceAlgorithm;

		[PropertyModule] public List<SurfaceModifierContainer> PostProcessModules = new List<SurfaceModifierContainer>();

		[PropertyModule] public List<ModularHullDetail> DetailGenerator = new List<ModularHullDetail>();
		protected float cellSize;
		protected float voxelSize;
		private bool isInitialized = false;
		private Queue<int> WorkerQueue;


		[NonSerialized] 
		public WorkInformation[] WorkInformations;
		
	
		private Material usedmaterial;
		private int PostProcesses = 0;
		private bool isWorking;

        [PropertyModule][SerializeField] private Module_MarchingCubes_CPU moduleMarchingCubes_CPU;
        [PropertyModule][SerializeField] private Module_MarchingCubes_GPU moduleMarchingCubes_GPU;
		[PropertyModule][SerializeField] private Module_Cubic moduleCubic;
		[PropertyModule] [SerializeField] private Module_Crystal moduleCrystal;
		[PropertyModule] [SerializeField] private Module_MeshOnly moduleMeshOnly;
        [PropertyModule][SerializeField] private Module_DualContouring_CPU moduleDualContouring_CPU;
        [PropertyModule][SerializeField] private Module_Transvoxel moduleTransVoxel_CPU;
        [PropertyModule][SerializeField] private Module_Cubic_CPU moduleCubic_CPU;
        [PropertyModule][SerializeField] private Module_Cubic_CPU moduleOcclusion_CPU;

        [SerializeField][HideInInspector]
		private HullGenerationModule currentSurfaceModule;

		[NonSerialized]
		public List<NativeMeshData> nativeMeshData = new List<NativeMeshData>();

        [NonSerialized]
        public NativeArray<float>[] UniformGrid;

		private int BorderedWidth;
		NativeCreateUniformGrid_V3[] calculators;
		[HideInInspector] public List<int> LODSize;
		private JobHandle voxeltogpuhandle;
		// Stardust edit: patches. Where a tool digs, LocalDetail splits single voxels of this hull into much finer ones (Covered). Those are left out of the
		// cells and meshed as patches: extra cells after the usual ones (index CellCount and up), each a block of PatchWidth fine voxels a side with a
		// mesh and collider of its own, so a small dig meshes one small block. They are drawn at LOD 0 only; further away the cells have no holes.
		public const int PatchWidth = 16;
		public struct Patch
		{
			public Vector3Int Inner; // its corner, in the tree's inner coordinates
			public int InnerSize;    // its width in them; 0: not in use
		}
		/// <summary>A bit for every voxel (x + y * CoveredWidth + z * CoveredWidth²) that is split and drawn by patches. Null: none. It outlives CleanUp (the voxels do too).</summary>
		[NonSerialized] public ulong[] Covered;
		[NonSerialized] public int CoveredWidth;
		/// <summary>How many times the covered voxels are halved.</summary>
		[NonSerialized] public int CoveredLevels;
		[NonSerialized] public List<Patch> Patches = new List<Patch>();
		/// <summary>Cells to mesh again at the next region change, whatever its place (voxels in them were just covered).</summary>
		[NonSerialized] public HashSet<int> StaleCells = new HashSet<int>();
		/// <summary>Whether a voxel of this chunk, or (out of its range) of a neighbour, is covered.</summary>
		public static System.Func<VoxelGenerator, int, int, int, bool> CoveredAt;
		/// <summary>Adds the patches a changed region (local space) needs that the hull doesn't have yet.</summary>
		public static System.Action<ModularUniformVisualHull, Vector3, Vector3> FindPatches;

		public int CellCount => Cell_Subdivision * Cell_Subdivision * Cell_Subdivision;
		public bool IsPatch(int cellIndex) => cellIndex >= CellCount;
		public int DetailOf(int cellIndex) => IsPatch(cellIndex) ? CoveredLevels : 0;
		bool PatchShown(int cellIndex) => CurrentLOD <= 0 && Patches[cellIndex - CellCount].InnerSize > 0;
		/// <summary>Voxels along one side of this cell at the LOD it is meshed at now.</summary>
		public int CellWidth(int cellIndex) => IsPatch(cellIndex) ? (PatchShown(cellIndex) ? PatchWidth : 2) : LODSize[Mathf.Clamp(CurrentLOD, 0, LODSize.Count - 1)];
		/// <summary>The cell's width in the tree's inner coordinates, and its corner.</summary>
		public int CellInnerSize(int cellIndex) => IsPatch(cellIndex) ? Mathf.Max(PatchWidth, Patches[cellIndex - CellCount].InnerSize) : NativeVoxelTree.INNERWIDTH / Cell_Subdivision;
		public Vector3Int CellInner(int cellIndex) => IsPatch(cellIndex) ? Patches[cellIndex - CellCount].Inner : new Vector3Int(
			NativeVoxelTree.CalculateInnerOffset(cellIndex % Cell_Subdivision, Cell_Subdivision),
			NativeVoxelTree.CalculateInnerOffset(cellIndex / Cell_Subdivision % Cell_Subdivision, Cell_Subdivision),
			NativeVoxelTree.CalculateInnerOffset(cellIndex / Cell_Subdivision / Cell_Subdivision, Cell_Subdivision));
		/// <summary>The cell's width and corner in the chunk's local space.</summary>
		public float CellSizeOf(int cellIndex) => IsPatch(cellIndex) ? CellInnerSize(cellIndex) * (engine.RootSize / NativeVoxelTree.INNERWIDTH) : engine.RootSize / Cell_Subdivision;
		public Vector3 CellStart(int cellIndex)
		{
			if (IsPatch(cellIndex)) return (Vector3)Patches[cellIndex - CellCount].Inner * (engine.RootSize / NativeVoxelTree.INNERWIDTH);
			float size = engine.RootSize / Cell_Subdivision;
			return new Vector3(cellIndex % Cell_Subdivision * size, cellIndex / Cell_Subdivision % Cell_Subdivision * size, cellIndex / Cell_Subdivision / Cell_Subdivision * size);
		}
		bool CoveredVoxel(int x, int y, int z)
		{
			if (Covered == null || (uint)x >= (uint)CoveredWidth || (uint)y >= (uint)CoveredWidth || (uint)z >= (uint)CoveredWidth) return false;
			int i = (z * CoveredWidth + y) * CoveredWidth + x;
			return (Covered[i >> 6] & (1UL << (i & 63))) != 0;
		}

		/// <summary>Adds a patch (or takes one not in use). It is meshed with the next region that reaches it.</summary>
		public void AddPatch(Vector3Int inner, int innerSize)
		{
			var patch = new Patch { Inner = inner, InnerSize = innerSize };
			int index = Patches.FindIndex(p => p.InnerSize == 0);
			if (index >= 0) Patches[index] = patch;
			else { index = Patches.Count; Patches.Add(patch); }
			if (!isInitialized) return; // Initialize makes its mesh
			int cell = CellCount + index;
			if (cell < nativeMeshData.Count) { nativeMeshData[cell].positionOffset[0] = CellStart(cell); return; }
			System.Array.Resize(ref WorkInformations, cell + 1);
			WorkInformations[cell] = new WorkInformation();
			VoxelMeshes.Add(CreateVoxelPiece("__VOXELPIECE", VoxelMaterial));
			var data = new NativeMeshData();
			data.Initialize();
			data.positionOffset[0] = CellStart(cell);
			nativeMeshData.Add(data);
		}

		/// <summary>Takes every patch out of use (their voxels are being split finer still); their meshes empty at the next rebuild.</summary>
		public void ResetPatches()
		{
			for (int i = 0; i < Patches.Count; i++)
			{
				Patches[i] = default;
				if (isInitialized) QueuePatch(CellCount + i, WorkType.GenerateGeometry);
			}
		}

		void QueuePatch(int cell, WorkType work)
		{
			if (WorkInformations[cell].CurrentWorktype < work)
			{
				WorkInformations[cell].CurrentWorktype = WorkInformations[cell].LastWorktype = work;
				if (!WorkerQueue.Contains(cell)) WorkerQueue.Enqueue(cell);
			}
			WorkInformations[cell].works = 0; // a second pass comes out the same
		}

		/// <summary>Queues the patches a region reaches. True when the cells needn't be meshed: every voxel of theirs it reaches is covered.</summary>
		bool QueuePatches(VoxelRegion region, WorkType work)
		{
			if (Covered == null || CoveredWidth == 0) return false;
			FindPatches?.Invoke(this, region.RegionMin, region.RegionMax);
			float voxel = engine.RootSize / CoveredWidth, fine = voxel / (1 << CoveredLevels);
			Vector3 min = region.RegionMin - Vector3.one * fine, max = region.RegionMax + Vector3.one * fine;
			for (int i = 0; i < Patches.Count; i++)
			{
				if (Patches[i].InnerSize == 0) continue;
				Vector3 lo = CellStart(CellCount + i), hi = lo + Vector3.one * CellSizeOf(CellCount + i);
				if (hi.x < min.x || hi.y < min.y || hi.z < min.z || lo.x > max.x || lo.y > max.y || lo.z > max.z) continue;
				QueuePatch(CellCount + i, work);
			}
			Vector3Int from = Vector3Int.Max(Vector3Int.zero, Vector3Int.FloorToInt(min / voxel)), to = Vector3Int.Min(Vector3Int.one * (CoveredWidth - 1), Vector3Int.FloorToInt(max / voxel));
			for (int z = from.z; z <= to.z; z++)
				for (int y = from.y; y <= to.y; y++)
					for (int x = from.x; x <= to.x; x++)
						if (!CoveredVoxel(x, y, z)) return false;
			return true;
		}

		// What the mesher needs besides the samples goes behind them in the core's grid: a flag for every cube to leave out (SkipAt, -1: none), and for a
		// patch which of the voxels round it are covered.
		[NonSerialized] public int[] SkipAt;

		public const float PatchSurface = 128f;

		/// <summary>The density a fine voxel would have at an inner coordinate among voxels that aren't split (Across fine ones to a wide one's side): see WideVoxel.</summary>
		public static float Unsplit(in NativeVoxelTree tree, int x, int y, int z, int wide, int across)
		{
			int mask = wide - 1, x0 = x & ~mask, y0 = y & ~mask, z0 = z & ~mask;
			if (x == x0 && y == y0 && z == z0) return tree._PeekVoxelId_InnerCoordinate(x0, y0, z0, 16);
			int faces = (x == x0 ? 1 : 0) | (y == y0 ? 2 : 0) | (z == z0 ? 4 : 0);
			return new WideVoxel(tree, x0, y0, z0, wide, faces).Value(new Vector3(x - x0, y - y0, z - z0) / wide, across, faces);
		}

		/// <summary>
		/// The surface marching cubes draws through one wide voxel (its triangles, in the voxel's own units, 0 to 1), and how far a point is from it. Fine
		/// voxels are filled from that, so the ground stays exactly where it was drawn when a voxel is split, and meets the wide voxels beside it without
		/// a step. (A blend of the eight corners is a curved surface that is metres off those triangles in a 15 m voxel.)
		///
		/// A point on one of the voxel's lower faces belongs to the voxels past them too, and the ground may be nearer there: where it crosses a face at a
		/// slant, the voxel's own part alone put the points on that face too deep, a dip of up to a fine voxel along it. Faces says which (1 x, 2 y, 4 z).
		/// </summary>
		public unsafe struct WideVoxel
		{
			/// <summary>How deep under the surface rock is solid, in fine voxels (as on an asteroid).</summary>
			public const float Band = 2f;

			fixed float corner[8 * 45]; // for the voxel, and for the ones past each set of its lower faces, up to five triangles
			fixed int count[8];
			bool rock;

			public WideVoxel(in NativeVoxelTree tree, int x, int y, int z, int wide, int faces)
			{
				rock = false;
				float* density = stackalloc float[27]; // the lattice round it, from one voxel before to one after
				for (int i = 0; i < 27; i++)
				{
					int dx = i % 3 - 1, dy = i / 3 % 3 - 1, dz = i / 9 - 1;
					bool needed = (dx >= 0 || (faces & 1) != 0) && (dy >= 0 || (faces & 2) != 0) && (dz >= 0 || (faces & 4) != 0);
					density[i] = needed ? tree._PeekVoxelId_InnerCoordinate(x + dx * wide, y + dy * wide, z + dz * wide, 16) : 0f;
				}
				float* value = stackalloc float[8];
				for (int past = 0; past < 8; past++)
				{
					count[past] = 0;
					if ((past & faces) != past) continue;
					int at = (1 - (past & 1)) + (1 - ((past >> 1) & 1)) * 3 + (1 - (past >> 2)) * 9;
					value[0] = density[at]; value[1] = density[at + 1]; value[2] = density[at + 4]; value[3] = density[at + 3]; // in the tables' order
					value[4] = density[at + 9]; value[5] = density[at + 10]; value[6] = density[at + 13]; value[7] = density[at + 12];
					if (past == 0) rock = value[0] > PatchSurface;
					int index = 0;
					for (int i = 0; i < 8; i++) if (value[i] <= PatchSurface) index |= 1 << i;
					if (index == 0 || index == 255) continue;
					var shift = new Vector3(-(past & 1), -((past >> 1) & 1), -(past >> 2));
					for (int t = 0; t < 15; t += 3)
					{
						int row = 16 * index + t;
						if (MarchingCubes_Data.ReadOnlyTriangleConnectionTable[row] == -1) break;
						Vector3 a = OnEdge(value, MarchingCubes_Data.ReadOnlyTriangleConnectionTable[row]), b = OnEdge(value, MarchingCubes_Data.ReadOnlyTriangleConnectionTable[row + 1]);
						Vector3 c = OnEdge(value, MarchingCubes_Data.ReadOnlyTriangleConnectionTable[row + 2]);
						if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f) continue;
						int to = past * 15 + count[past] * 3;
						Set(to, a + shift); Set(to + 1, b + shift); Set(to + 2, c + shift);
						count[past]++;
					}
				}
			}

			static Vector3 OnEdge(float* value, int edge)
			{
				int from = MarchingCubes_Data.ReadOnlyEdgeConnection[edge * 2], to = MarchingCubes_Data.ReadOnlyEdgeConnection[edge * 2 + 1];
				float along = (PatchSurface - value[from]) / (value[to] - value[from]);
				return new Vector3(MarchingCubes_Data.ReadOnlyVertexOffset[from * 3] + along * MarchingCubes_Data.ReadOnlyEdgeDirection[edge * 3],
					MarchingCubes_Data.ReadOnlyVertexOffset[from * 3 + 1] + along * MarchingCubes_Data.ReadOnlyEdgeDirection[edge * 3 + 1],
					MarchingCubes_Data.ReadOnlyVertexOffset[from * 3 + 2] + along * MarchingCubes_Data.ReadOnlyEdgeDirection[edge * 3 + 2]);
			}

			void Set(int i, Vector3 v) { corner[i * 3] = v.x; corner[i * 3 + 1] = v.y; corner[i * 3 + 2] = v.z; }
			Vector3 Get(int i) => new Vector3(corner[i * 3], corner[i * 3 + 1], corner[i * 3 + 2]);

			/// <summary>How deep in rock a point is, in wide voxels: negative outside it. With no surface in the voxel (or past the faces given), plus or minus 10.</summary>
			public float Depth(Vector3 p, int faces)
			{
				float own = Nearest(p, 0, out float sign), best = own;
				if (count[0] == 0) sign = rock ? 1f : -1f;
				for (int past = 1; past < 8; past++) if ((past & faces) == past) best = Mathf.Min(best, Nearest(p, past, out _));
				return best * sign;
			}

			float Nearest(Vector3 p, int past, out float sign)
			{
				float best = 10f, bestFacing = 0f;
				sign = 1f;
				for (int t = 0; t < count[past]; t++)
				{
					int at = past * 15 + t * 3;
					Vector3 a = Get(at), b = Get(at + 1), c = Get(at + 2), away = p - Nearest(p, a, b, c), normal = Vector3.Cross(b - a, c - a).normalized;
					float distance = away.magnitude, side = Vector3.Dot(away, normal), facing = distance > 1e-6f ? Mathf.Abs(side) / distance : 1f;
					// Nearest to an edge two triangles share, the one facing the point more tells which side it is on.
					if (distance > best + 1e-5f || (distance > best - 1e-5f && facing <= bestFacing)) continue;
					best = distance; bestFacing = facing;
					sign = side > 0f ? -1f : 1f; // the triangles face the empty side
				}
				return best;
			}

			/// <summary>The density of the fine voxel whose lower corner is at a point.</summary>
			public float Value(Vector3 p, int across, int faces) => Mathf.Clamp(Mathf.Round(PatchSurface + Depth(p, faces) * across * (PatchSurface / Band)), 0f, 255f);

			static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
			{
				Vector3 ab = b - a, ac = c - a, ap = p - a;
				float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
				if (d1 <= 0f && d2 <= 0f) return a;
				Vector3 bp = p - b;
				float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
				if (d3 >= 0f && d4 <= d3) return b;
				float vc = d1 * d4 - d3 * d2;
				if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
				Vector3 cp = p - c;
				float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
				if (d6 >= 0f && d5 <= d6) return c;
				float vb = d5 * d2 - d1 * d6;
				if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
				float va = d3 * d6 - d5 * d4;
				if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
				float whole = 1f / (va + vb + vc);
				return a + ab * (vb * whole) + ac * (vc * whole);
			}
		}

		/// <summary>A patch's samples: the tree's own where the voxel is covered, else what Unsplit gives.</summary>
		[Unity.Burst.BurstCompile]
		struct PatchGridJob : IJobParallelFor
		{
			[NativeDisableParallelForRestriction] public NativeVoxelTree Data;
			[Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeArray<float> Grid;
			public Vector3Int Offset, FlagFrom;
			public int Step, Width, Wide, WideShift, FlagsAt, FlagWidth, Across;

			public void Execute(int index)
			{
				Vector3Int at = MathUtilities.Convert1DTo3D(index, Width, Width, Width);
				int x = Offset.x + (at.x - 1) * Step, y = Offset.y + (at.y - 1) * Step, z = Offset.z + (at.z - 1) * Step;
				int fx = (x >> WideShift) - FlagFrom.x, fy = (y >> WideShift) - FlagFrom.y, fz = (z >> WideShift) - FlagFrom.z;
				bool covered = Grid[FlagsAt + (fz * FlagWidth + fy) * FlagWidth + fx] != 0f;
				Grid[index] = covered ? Data._PeekVoxelId_InnerCoordinate(x, y, z, 16) : Unsplit(Data, x, y, z, Wide, Across);
			}
		}
		[HideInInspector]
		public int activeCores = 0;
		[HideInInspector]
		public int[] activeCells;
		[HideInInspector]
		public int synchronitylevel;

        [NonSerialized]
        public FractionalChecksum fractionalChecksum;

		public bool IsOccluder { get; set; }

		protected override void Initialize()
		{
			#region DefineSuface
			CleanUp();
			if (currentSurfaceModule != null) currentSurfaceModule.CleanUp();
			switch (MeshSurfaceAlgorithm)
            {
                case SurfaceAlgorithm.None:
					currentSurfaceModule = new HullGenerationModule();
					break;
                case SurfaceAlgorithm.MarchingCubesGPU:
					currentSurfaceModule = moduleMarchingCubes_GPU;
					break;
                case SurfaceAlgorithm.Block:
					currentSurfaceModule = moduleCubic;
                    break;
                case SurfaceAlgorithm.Crystal:
					currentSurfaceModule = moduleCrystal;
					break;
				case SurfaceAlgorithm.Mesh:
					currentSurfaceModule = moduleMeshOnly;
					break;
                case SurfaceAlgorithm.MarchingCubesCPU:
                    currentSurfaceModule = moduleMarchingCubes_CPU;
                    break;
                case SurfaceAlgorithm.DualContouringCPU:
                    currentSurfaceModule = moduleDualContouring_CPU;
                    break;
                case SurfaceAlgorithm.Transvoxel:
                    currentSurfaceModule = moduleTransVoxel_CPU;
                    break;
				case SurfaceAlgorithm.Cubic_CPU:
					currentSurfaceModule = moduleCubic_CPU;
					break;
                case SurfaceAlgorithm.Unused:
                    currentSurfaceModule = moduleOcclusion_CPU;
                    break;
                default:
                    break;
            }
            #endregion

            #region General Parameters      
            NumCores = Mathf.Clamp(NumCores, 1, currentSurfaceModule.MaxAllowedCores);
			currentNumCores = NumCores;
			if (Cell_Subdivision == 1)
            {
				currentNumCores = 1;
            }
			
			width = Mathf.ClosestPowerOfTwo(width);
			Cell_Subdivision = Mathf.ClosestPowerOfTwo(Cell_Subdivision);
			if (width < 2) width = 2;	
			BorderedWidth = width + 3;

			LODSize = new List<int>();
			int lodsize = width;
			while (lodsize >= 2)
			{
				LODSize.Add(lodsize);
				lodsize = lodsize / 2;
			}
			CurrentLOD = Mathf.Clamp(CurrentLOD, 0, LODSize.Count - 1);
			#endregion

			isInitialized = true;		
			int piececount = CellCount + Patches.Count; // Stardust edit: the patches come after the cells
			SkipAt = new int[currentNumCores];
			WorkInformations = new WorkInformation[piececount];
            for (int i = 0; i < WorkInformations.Length; i++)
            {
				WorkInformations[i] = new WorkInformation();
			}


			CreateVoxelPieces(piececount, VoxelMaterial);
			
			PostProcesses = 0;
	
			currentSurfaceModule.Initialize(this);

			activeCells = new int[CurrentNumCores];
			UniformGrid = new NativeArray<float>[CurrentNumCores];
			calculators = new NativeCreateUniformGrid_V3[CurrentNumCores];
			for (int i = 0; i < CurrentNumCores; i++)
            {
				UniformGrid[i] = ContainerStaticLibrary.GetArray_float(BorderedWidth * BorderedWidth * BorderedWidth, i);

				calculators[i] = new NativeCreateUniformGrid_V3();
				calculators[i].Width = width;
				if (SurfaceDimension < engine.Data.Length)
				{
					calculators[i].data = engine.Data[SurfaceDimension];
				}
				else
				{
					calculators[i].data = engine.Data[0];
				}
				calculators[i].UniformGridResult = UniformGrid[i];
			}

			nativeMeshData.Clear();
			cellSize = engine.RootSize / Cell_Subdivision;
			voxelSize = cellSize / width;
			for (int index = 0; index < piececount; index++)
            {
				NativeMeshData data = new NativeMeshData();				
				data.Initialize();
				data.positionOffset[0] = CellStart(index); // Stardust edit
				nativeMeshData.Add(data);
			}

			ModularHullDetail.RemoveDuplicates(DetailGenerator);
			for (int i = 0; i < DetailGenerator.Count; i++)
			{
				if (DetailGenerator[i] && DetailGenerator[i].enabled)
				{			
					DetailGenerator[i].InitVisualHull(this);
				}
			}
		}

		public override void Rebuild()
		{
			if (Covered != null && !engine.VoxelTreeDirty && !engine.IsUpdatingVoxelTree) FindPatches?.Invoke(this, Vector3.zero, Vector3.one * engine.RootSize); // Stardust edit
			for (int index = 0; index < WorkInformations.Length; index++) // Stardust edit: the patches too
			{
				WorkerQueue.Enqueue(index);
				WorkInformations[index].CurrentWorktype = WorkType.GenerateGeometry;	
			}
		}

		public void FractionalRebuild(WorkType workType)
        {
			if (workType == WorkType.Nothing) return;

			for (int index = 0; index < WorkInformations.Length; index++) // Stardust edit: the patches too
			{
				if (WorkInformations[index].CurrentWorktype == WorkType.Nothing)
				{				
					WorkerQueue.Enqueue(index);
				}

				if((int)WorkInformations[index].CurrentWorktype < (int)workType)
                {
					WorkInformations[index].CurrentWorktype = workType;
					WorkInformations[index].LastWorktype = workType;
				}
				
				WorkInformations[index].works = 1;
			}

			engine.HullsDirty = true;
		
			PostProcesses = 1;
		}


		protected override void cleanup()
		{
			if (engine && engine.IsInitialized)
			{
				int count = 0;
				while (isWorking)
				{
					engine.UpdateVoxelTreeRoutine.MoveNext();
					count++;
					if (count > 10000) break;
				}		
			}
			ClearVoxelPieces();
			WorkerQueue = new Queue<int>();

			for (int i = 0; i < DetailGenerator.Count; i++)
			{
				if (DetailGenerator[i])
					DetailGenerator[i].CleanUp();
			}

			for (int i = 0; i < PostProcessModules.Count; i++)
			{
				if (PostProcessModules[i] != null)
					PostProcessModules[i].CleanUp();
			}
			PostProcesses = 0;
			cleanUpCalculation();
			isInitialized = false;

			for (int i = 0; i < nativeMeshData.Count; i++)
			{
				nativeMeshData[i].CleanUp();
			}
			nativeMeshData.Clear();

			if (currentSurfaceModule != null) currentSurfaceModule.CleanUp();

			
			isWorking = false;
		}

		private void OnDisable() { cleanup(); }

		protected virtual void cleanUpCalculation()
		{
			int old_Asynchronity = frameBudgetPerCell;
			if (engine && engine.IsInitialized)
			{
				int asynchronity = frameBudgetPerCell;
				frameBudgetPerCell = 0;
				for (int i = 0; i < old_Asynchronity; i++)
				{
					engine.UpdateVoxelTreeRoutine.MoveNext();
				}
				frameBudgetPerCell = old_Asynchronity;
			}
		}

		/// <summary>
		/// Check if public parameters has been changed. Changed parameters result in a different result. Therefore the generator must rebuild itself when the checksum is different.
		/// Otherwise the result would not match your settings.
		/// Further derived clases should also call the base function.
		/// </summary>
		/// <returns></returns>
		protected override float GetChecksum()
		{
			float details = 0;
			ModularHullDetail.RemoveDuplicates(DetailGenerator);
			for (int i = 0; i < DetailGenerator.Count; i++)
			{
				if (DetailGenerator[i])
					details += DetailGenerator[i].GetChecksum();
			}

			
			FractionalChecksum fractional = new FractionalChecksum();

			for (int i = 0; i < PostProcessModules.Count; i++)
			{
				var module = PostProcessModules[i];
				if (module.Modifier != null)
				{
					details += module.GetChecksum();
					module.Modifier.GetFractionalGeoChecksum(ref fractional, module);
				}
			}

            for (int i = 0; i < DetailGenerator.Count; i++)
            {
				if (DetailGenerator[i] != null)
				{			
					details += DetailGenerator[i].GetChecksum();
					DetailGenerator[i].GetFractionalGeoChecksum(ref fractional);
				}
			}

			WorkType rebuildtype;
			rebuildtype = fractional.CalculateRequiredWorktype(ref fractionalChecksum);
			fractionalChecksum = fractional;
			FractionalRebuild(rebuildtype);

			if(rebuildtype != WorkType.Nothing)
            {
				SurfaceModifierContainer.RemoveDuplicates(PostProcessModules);
			}		

			if(usedmaterial != VoxelMaterial)
            {
				UpdateMaterial();
            }

			if(NumCores != currentNumCores)
            {
				CleanUp();
            }


			return base.GetChecksum() + Cell_Subdivision * 1000 + width * 100 * 10 + details + NumCores + ((int)MeshSurfaceAlgorithm) + currentSurfaceModule.GetChecksum() + Shrink;	
		}

		/// <summary>Stardust edit: true while a batch of cells is being calculated (taken off the queue, not finished yet).
		/// Voxels changed meanwhile aren't in its result.</summary>
		public bool BatchInFlight => isWorking;

		public override bool IsWorking()
		{
			if (WorkerQueue != null)
			{
				if (WorkerQueue.Count > 0) return true;
			}

			return isWorking;
		}

		public override IEnumerator CalculateHullAsync()
		{
			if (!isInitialized) yield return null;
			if (!engine) yield return null;
			if (usedmaterial == null || usedmaterial != VoxelMaterial)
			{
				UpdateMaterial();
			}

			if (WorkerQueue == null)
			{
				yield return null;
			}
			if (WorkerQueue.Count > 0)
			{
				isWorking = true;
				cellSize = engine.RootSize / Cell_Subdivision;
				voxelSize = cellSize / width;
				synchronitylevel = frameBudgetPerCell;

				activeCores = 0;
				for (int cores = 0; cores < calculators.Length; cores++)
				{
					if (WorkerQueue.Count == 0) break;
					activeCores++;
					activeCells[cores] = WorkerQueue.Dequeue();
				}

				#region Calculate Geometry           
				IEnumerator function = CalculateUniformGrid();
				while (true)
				{
					using (GridMarker.Auto()) function.MoveNext(); // Stardust edit: profiler marker
					if (function.Current == null) break;
					if (synchronitylevel > 0)
					{
						synchronitylevel--;
						yield return Fraktalia.VoxelGen.StardustYield.Wait;
					}
				}

				function = currentSurfaceModule.beginCalculationasync(cellSize, voxelSize);
				while (true)
				{
					using (SurfaceMarker.Auto()) function.MoveNext(); // Stardust edit: profiler marker
					if (function.Current == null) break;
					if (synchronitylevel > 0)
					{
						synchronitylevel--;
						yield return Fraktalia.VoxelGen.StardustYield.Wait;
					}
				}

				for (int i = 0; i < activeCores; i++)
				{
					int cellIndex = activeCells[i];
					if (WorkInformations[cellIndex].CurrentWorktype == WorkType.GenerateGeometry)
					{
						WorkInformations[cellIndex].CurrentWorktype = WorkType.RequiresNonGeometryData;
					}
				}
				#endregion

				#region RequiresNonGeometryData             
				for (int i = 0; i < activeCores; i++)
				{
					int cellIndex = activeCells[i];
					nativeMeshData[cellIndex].PrepareMeshData();

					if (WorkInformations[cellIndex].CurrentWorktype == WorkType.RequiresNonGeometryData)
					{
						nativeMeshData[cellIndex].ClearAdditionalData();
					}
				}

				for (int i = 0; i < PostProcessModules.Count; i++)
				{				
					PostProcessModules[i].Initialize(this);
					
					SurfaceModifier modifier = PostProcessModules[i].Modifier;
					if (modifier == null || PostProcessModules[i].Disabled) continue;
					modifier.HullGenerator = this;
					function = modifier.beginCalculationasync(cellSize, voxelSize);
					while (true)
					{
						using (PostProcessMarker.Auto()) function.MoveNext(); // Stardust edit: profiler marker
						if (function.Current == null) break;
						if (synchronitylevel > 0)
						{
							synchronitylevel--;
							yield return Fraktalia.VoxelGen.StardustYield.Wait;
						}
					}
				}

				for (int i = 0; i < activeCores; i++)
				{
					int cellIndex = activeCells[i];
					if (WorkInformations[cellIndex].CurrentWorktype == WorkType.RequiresNonGeometryData)
					{
						WorkInformations[cellIndex].CurrentWorktype = WorkType.PostProcessesOnly;
					}
				}
                #endregion

                #region AfterSurfaceGeneration        
				for (int i = 0; i < DetailGenerator.Count; i++)
				{
					var detail = DetailGenerator[i];
					if (detail)
					{
						if (detail.IsSave())
						{

							detail.PrepareWorks();

							while (true)
							{
								if (detail.IsCompleted()) break;

								if (synchronitylevel > 0)
								{
									synchronitylevel--;
									yield return Fraktalia.VoxelGen.StardustYield.Wait;
								}
							}

							detail.CompleteWorks();

						}
					}
				}
                #endregion

                if (DebugMode)
                {
					string msg = "Required synchronity frames: " + (frameBudgetPerCell - synchronitylevel);				
					if (synchronitylevel < 0) msg += " Frame budget used up. This forces completion which causes performance spikes. Consider increasing frame budget to make it more asynchronous";
					Debug.Log(msg);
				}

				using (FinishMarker.Auto()) finishCalculation(); // Stardust edit: profiler marker
			}

			isWorking = false;
			yield return null;
		}

		private IEnumerator CalculateUniformGrid()
		{
			if (!voxeltogpuhandle.IsCompleted)
			{
				voxeltogpuhandle.Complete();
			}

            /* REQUIRED FOR TRANSVOXEL? Not sure
            VoxelGenerator[] neighbors = engine.Neighbours;
            int currentLOD = CurrentLOD;
            
            int LOD_Left = neighbors[12]?.CurrentLOD ?? currentLOD;
            int LOD_Right = neighbors[14]?.CurrentLOD ?? currentLOD;
            int LOD_Down = neighbors[10]?.CurrentLOD ?? currentLOD;
            int LOD_Up = neighbors[16]?.CurrentLOD ?? currentLOD;
            int LOD_Back = neighbors[4]?.CurrentLOD ?? currentLOD;
            int LOD_Front = neighbors[22]?.CurrentLOD ?? currentLOD;
			*/

            for (int cores = 0; cores < activeCores; cores++)
			{
				int cellIndex = activeCells[cores];
				if (WorkInformations[cellIndex].CurrentWorktype != WorkType.GenerateGeometry) continue;

				if (DebugMode)
					Debug.Log("Generate Geometry");

				// Stardust edit: each cell has its own width (patches); these were worked out once for the whole batch.
				bool patch = IsPatch(cellIndex);
				int lodwidth = CellWidth(cellIndex);
				BorderedWidth = lodwidth + 3;
				int LODLength = BorderedWidth * BorderedWidth * BorderedWidth;
				int innerVoxelSize = CellInnerSize(cellIndex) / lodwidth; // Stardust edit: in whole numbers (was ConvertLocalToInner, see the offset below)
				const int MostFlags = 12 * 12 * 12; // a patch reaches over at most 8 voxels a side, and one more all round
				int room = LODLength + lodwidth * lodwidth * lodwidth + MostFlags;
				if (UniformGrid[cores].Length < room)
				{
					UniformGrid[cores] = ContainerStaticLibrary.GetArray_float(room, cores);
					calculators[cores].UniformGridResult = UniformGrid[cores];
				}

				NativeMeshData data = nativeMeshData[cellIndex];
				Vector3 start = data.positionOffset[0];
				data.PrepareOriginalData();

				Vector3Int offset = new Vector3Int();
				// Stardust edit: in whole numbers (was ConvertLocalToInner of start, which rounds down). At some root sizes 3/4 of the width came
				// out as 49151.99, so the last cells were read one voxel off: a crack along their edge, 7 m wide on a planet.
				offset = CellInner(cellIndex);
				// Stardust edit: cubes left out, and the patches' own sampling.
				NativeArray<float> grid = UniformGrid[cores];
				SkipAt[cores] = -1;
				if (Covered != null && CurrentLOD <= 0) MarkSkipped(cores, patch, offset, innerVoxelSize, lodwidth, LODLength, grid);
				if (patch)
				{
					if (!PatchShown(cellIndex)) { for (int n = 0; n < LODLength; n++) grid[n] = 0f; continue; }
					int wide = NativeVoxelTree.INNERWIDTH / CoveredWidth, shift = MathUtilities.RightmostBitPosition(wide), flagsAt = LODLength + lodwidth * lodwidth * lodwidth;
					Vector3Int first = new Vector3Int((offset.x - innerVoxelSize) >> shift, (offset.y - innerVoxelSize) >> shift, (offset.z - innerVoxelSize) >> shift);
					int reach = (lodwidth + 1) * innerVoxelSize, flags = 1; // the most along any axis: it may lie against a voxel's edge along one and not another
					for (int axis = 0; axis < 3; axis++) flags = Mathf.Max(flags, ((offset[axis] + reach) >> shift) - first[axis] + 1);
					for (int z = 0; z < flags; z++)
						for (int y = 0; y < flags; y++)
							for (int x = 0; x < flags; x++)
							{
								int vx = first.x + x, vy = first.y + y, vz = first.z + z;
								bool inside = (uint)vx < (uint)CoveredWidth && (uint)vy < (uint)CoveredWidth && (uint)vz < (uint)CoveredWidth;
								grid[flagsAt + (z * flags + y) * flags + x] = (inside ? CoveredVoxel(vx, vy, vz) : CoveredAt != null && CoveredAt(engine, vx, vy, vz)) ? 1f : 0f;
							}
					voxeltogpuhandle = new PatchGridJob
					{
						Data = calculators[cores].data, Grid = grid, Offset = offset, FlagFrom = first, Step = innerVoxelSize, Width = BorderedWidth, Wide = wide, WideShift = shift,
						FlagsAt = flagsAt, FlagWidth = flags, Across = 1 << CoveredLevels,
					}.Schedule(LODLength, 512, voxeltogpuhandle);
					continue;
				}
				calculators[cores].positionoffset = offset;
				calculators[cores].Width = BorderedWidth;
				calculators[cores].Shrink = (int)Shrink;
				calculators[cores].voxelSizeBitPosition = MathUtilities.RightmostBitPosition(innerVoxelSize);
				calculators[cores].ShrinkMax = 0;

                /* REQUIRED FOR TRANSVOXEL? Not sure
                calculators[cores].CurrentLOD = CurrentLOD;
                calculators[cores].LOD_Left = LOD_Left ;
                calculators[cores].LOD_Right =LOD_Right;
                calculators[cores].LOD_Down = LOD_Down ;
                calculators[cores].LOD_Up =   LOD_Up  ;
                calculators[cores].LOD_Back = LOD_Back ;
				calculators[cores].LOD_Front = LOD_Front;
				*/

                if ((int)MeshSurfaceAlgorithm >= 3)
					calculators[cores].ShrinkMax = Shrink << MathUtilities.RightmostBitPosition(innerVoxelSize);

				voxeltogpuhandle = calculators[cores].Schedule(LODLength, LODLength / SystemInfo.processorCount, voxeltogpuhandle);
			}


			while (!StardustBudget.WaitFor(voxeltogpuhandle)) // Stardust edit (was: !voxeltogpuhandle.IsCompleted)
			{
				yield return Fraktalia.VoxelGen.StardustYield.Wait;
			}

			voxeltogpuhandle.Complete();
			yield return null;
		}

		// Stardust edit: flags the cubes of a cell whose voxel is covered (patches draw them), or of a patch whose voxel is not.
		void MarkSkipped(int core, bool patch, Vector3Int offset, int step, int cubes, int at, NativeArray<float> grid)
		{
			int wide = NativeVoxelTree.INNERWIDTH / CoveredWidth;
			if (patch && step * cubes <= wide) return; // within one voxel, and that is covered
			bool any = false;
			for (int z = 0, n = at; z < cubes; z++)
				for (int y = 0; y < cubes; y++)
					for (int x = 0; x < cubes; x++, n++)
					{
						bool skip = CoveredVoxel((offset.x + x * step) / wide, (offset.y + y * step) / wide, (offset.z + z * step) / wide) != patch;
						grid[n] = skip ? 1f : 0f;
						any |= skip;
					}
			if (any) SkipAt[core] = at;
		}

		// Stardust edit: called for each cell just before its mesh data is written to its piece, and just after.
		// Stardust adds skirts along chunk borders in the first (hiding cracks between chunks at different LODs)
		// and takes them out again in the second, so the hull's own data is left as it was.
		public static System.Action<ModularUniformVisualHull, int, NativeMeshData> BeforeCellApplied;
		public static System.Action<ModularUniformVisualHull, int, NativeMeshData> AfterCellApplied;
		// Stardust edit: profiler markers for the stages of a batch.
		static readonly Unity.Profiling.ProfilerMarker GridMarker = new Unity.Profiling.ProfilerMarker("Voxelica.Hull.Grid");
		static readonly Unity.Profiling.ProfilerMarker SurfaceMarker = new Unity.Profiling.ProfilerMarker("Voxelica.Hull.Surface");
		static readonly Unity.Profiling.ProfilerMarker PostProcessMarker = new Unity.Profiling.ProfilerMarker("Voxelica.Hull.PostProcess");

		static readonly Unity.Profiling.ProfilerMarker FinishMarker = new Unity.Profiling.ProfilerMarker("Voxelica.HullFinish"); // Stardust edit
		private void finishCalculation()
		{
			// Stardust edit: a hull already cleaned up (switched off while another hull's OnDisable stepped the shared engine routine) has no
			// mesh data left to apply; skip it instead of indexing the cleared lists.
			if (!isInitialized || nativeMeshData.Count == 0 || VoxelMeshes == null || VoxelMeshes.Count == 0) { activeCores = 0; return; }
            for (int i = 0; i < activeCores; i++)
            {
				int cellIndex = activeCells[i];
				if (cellIndex >= nativeMeshData.Count || cellIndex >= VoxelMeshes.Count) continue; // Stardust edit: its pieces are being cleaned up
				NativeMeshData data = nativeMeshData[cellIndex];

				
				WorkInformations[cellIndex].CurrentWorktype = WorkType.Nothing;
				VoxelPiece piece = VoxelMeshes[cellIndex];
				piece.Detail = DetailOf(cellIndex); // Stardust edit
				BeforeCellApplied?.Invoke(this, cellIndex, data); // Stardust edit
				piece.Clear();
				if (data.verticeArray.Length != 0)
				{
					piece.SetVertices(data.verticeArray);
					piece.SetTriangles(data.triangleArray_original);
					piece.SetNormals(data.normalArray);

					//if (data.tangentsArray.Length == data.verticeArray.Length)
					piece.SetTangents(data.tangentsArray);

					if (data.uvArray.Length == 0 || data.uvArray.Length == data.verticeArray.Length)
						piece.SetUVs(0, data.uvArray);

					if (data.uv2Array.Length == 0 || data.uv2Array.Length == data.verticeArray.Length)
						piece.SetUVs(1, data.uv2Array);

					if (data.uv3Array.Length == 0 || data.uv3Array.Length == data.verticeArray.Length)
						piece.SetUVs(2, data.uv3Array);

					if (data.uv4Array.Length == 0 || data.uv4Array.Length == data.verticeArray.Length)
						piece.SetUVs(3, data.uv4Array);

					if (data.uv5Array.Length == 0 || data.uv5Array.Length == data.verticeArray.Length)
						piece.SetUVs(4, data.uv5Array);

					if (data.uv6Array.Length == 0 || data.uv6Array.Length == data.verticeArray.Length)
						piece.SetUVs(5, data.uv6Array);

					if (data.uv7Array.Length == 0 || data.uv7Array.Length == data.verticeArray.Length)
						piece.SetUVs(6, data.uv7Array);

					if (data.uv8Array.Length == 0 || data.uv8Array.Length == data.verticeArray.Length)
						piece.SetUVs(7, data.uv8Array);

					if (data.colorArray.Length == 0 || data.colorArray.Length == data.verticeArray.Length)
						piece.SetColors(data.colorArray);
				}

				if (!NoDistanceCollision || engine.CurrentLOD < FarDistance)
					piece.EnableCollision(!NoCollision);

                currentSurfaceModule.OnVoxelPieceUpdated(cellIndex, piece);
                OnVoxelPieceUpdated?.Invoke(cellIndex, piece);
				AfterCellApplied?.Invoke(this, cellIndex, data); // Stardust edit
            }	
		}

		public override void PostProcess()
        {
			if (PostProcesses > 0)
			{
				for (int x = 0; x < WorkInformations.Length; x++)
				{
					if (NoPostProcess)
					{
						WorkInformations[x].works = 0;
					}
					else if (WorkInformations[x].works > 0)
					{
						if (WorkInformations[x].LastWorktype == WorkType.GenerateGeometry)
						{
							WorkInformations[x].CurrentWorktype = WorkType.GenerateGeometry;
							WorkerQueue.Enqueue(x);
							WorkInformations[x].works--;
						}

						if (WorkInformations[x].LastWorktype == WorkType.RequiresNonGeometryData)
						{
							WorkInformations[x].CurrentWorktype = WorkType.RequiresNonGeometryData;
							WorkerQueue.Enqueue(x);
							WorkInformations[x].works--;
						}
					}
				}
				PostProcesses--;
				if (NoPostProcess)
				{
					PostProcesses = 0;
					NoPostProcess = false;
				}
				engine.HullsDirty = true;
			}
		}

		protected override void setRegionsDirty(VoxelRegion region)
		{
			WorkType requiredWorktype = DefineWorkType(region.DimensionModified);

			// Stardust edit: patches first, so they are drawn before the cells lose the voxels they cover.
			if (requiredWorktype != WorkType.Nothing)
			{
				bool patchesOnly = QueuePatches(region, requiredWorktype);
				foreach (int cell in StaleCells) QueuePatch(cell, WorkType.GenerateGeometry);
				StaleCells.Clear();
				if (patchesOnly) return;
			}

			int lenght = CellCount; // Stardust edit (was VoxelMeshes.Count, which has the patches too)
			if (lenght == 1)
			{
				if ((int)WorkInformations[0].CurrentWorktype < (int)requiredWorktype)
				{
					WorkInformations[0].CurrentWorktype = requiredWorktype;
					WorkInformations[0].LastWorktype = requiredWorktype;
					WorkerQueue.Enqueue(0);
				}
				int requiredprocesses = WorkInformations[0].works;
				requiredprocesses++;
				WorkInformations[0].works = Mathf.Min(2, requiredprocesses);
			} else
			{
				float cellSize = engine.RootSize / Cell_Subdivision;
				Vector3Int cellRanges_min = new Vector3Int(0, 0, 0);
				Vector3Int cellRanges_max = new Vector3Int(0, 0, 0);
				cellRanges_max.x = (int) ((region.RegionMax.x) / cellSize);
				cellRanges_max.y = (int) ((region.RegionMax.y) / cellSize);
				cellRanges_max.z = (int) ((region.RegionMax.z) / cellSize);
				cellRanges_min.x = (int) ((region.RegionMin.x) / cellSize);
				cellRanges_min.y = (int) ((region.RegionMin.y) / cellSize);
				cellRanges_min.z = (int) ((region.RegionMin.z) / cellSize);

				if (cellRanges_max.x < 0 || cellRanges_max.y < 0 || cellRanges_max.z < 0) return;
				if (cellRanges_min.x >= Cell_Subdivision || cellRanges_min.y >= Cell_Subdivision || cellRanges_min.z >= Cell_Subdivision) return;
				cellRanges_max.x = Mathf.Min(Cell_Subdivision, cellRanges_max.x);
				cellRanges_max.y = Mathf.Min(Cell_Subdivision, cellRanges_max.y);
				cellRanges_max.z = Mathf.Min(Cell_Subdivision, cellRanges_max.z);
				cellRanges_min.x = Mathf.Max(0, cellRanges_min.x);
				cellRanges_min.y = Mathf.Max(0, cellRanges_min.y);
				cellRanges_min.z = Mathf.Max(0, cellRanges_min.z);

				Vector3Int cellsize = cellRanges_max - cellRanges_min + Vector3Int.one;

				int cellcount = cellsize.x * cellsize.y * cellsize.z;
				
				int requiredprocesses = 1;
				if(cellcount > 1)
                {
					requiredprocesses = 2;
				}


				int count = 0;

				for (int x = cellRanges_min.x; x <= cellRanges_max.x; x++)
				{
					for (int y = cellRanges_min.y; y <= cellRanges_max.y; y++)
					{
						for (int z = cellRanges_min.z; z <= cellRanges_max.z; z++)
						{
							int ci = x;
							int cj = y;
							int ck = z;

							int index = ci + Cell_Subdivision * (cj + Cell_Subdivision * ck);

							if (index < CellCount) // Stardust edit
							{								
								if ((int)WorkInformations[index].CurrentWorktype < (int)requiredWorktype)
								{
									WorkInformations[index].CurrentWorktype = requiredWorktype;
									WorkInformations[index].LastWorktype = requiredWorktype;

									//Hotfix but inefficient (Contains = O(N))
									if(!WorkerQueue.Contains(index))
                                    {
										WorkerQueue.Enqueue(index);										
                                    }

								
								}
								WorkInformations[index].works = requiredprocesses;
								PostProcesses = 2;

							}

							count++;
						}
					}
				}			
			}
		}

		public override void UpdateLOD(int newLOD)
		{
			if (NoDistanceCollision && newLOD >= FarDistance)
			{
				for (int i = 0; i < VoxelMeshes.Count; i++)
				{
					VoxelMeshes[i].EnableCollision(false);
				}
			} else
			{
				for (int i = 0; i < VoxelMeshes.Count; i++)
				{
					VoxelMeshes[i].EnableCollision(!NoCollision);
				}
			}

			int lod = Mathf.Clamp(newLOD, 0, LODSize.Count - 1);

			if (CurrentLOD != lod)
			{
				CurrentLOD = lod;
				
				engine.Rebuild();
			}
		}

		public void UpdateMaterial()
        {
			if (VoxelMeshes != null)
			{
				for (int x = 0; x < VoxelMeshes.Count; x++)
				{
					if (VoxelMeshes[x])
						VoxelMeshes[x].meshrenderer.sharedMaterial = VoxelMaterial;
				}
			}
			usedmaterial = VoxelMaterial;
		}

		private WorkType DefineWorkType(int dimension)
        {
			WorkType requiredWorktype = WorkType.Nothing;
            for (int i = 0; i < DetailGenerator.Count; i++)
            {
				if(DetailGenerator[i] != null)
				requiredWorktype = (WorkType)Mathf.Max((int)requiredWorktype, (int)DetailGenerator[i].EvaluateWorkType(dimension));
			}

			for (int i = 0; i < PostProcessModules.Count; i++)
			{
				requiredWorktype = (WorkType)Mathf.Max((int)requiredWorktype, (int)PostProcessModules[i].Modifier.EvaluateWorkType(dimension));
			}

			if (dimension == SurfaceDimension || dimension == -1)
            {
				requiredWorktype = WorkType.GenerateGeometry;
			}

            requiredWorktype = (WorkType)Mathf.Max((int)requiredWorktype, (int)currentSurfaceModule.EvaluateWorkType(dimension));

			return requiredWorktype;	
		}


        public override void OnDuplicate()
        {
            base.OnDuplicate();
            for (int i = 0; i < DetailGenerator.Count; i++)
            {
				if(DetailGenerator[i])
				DetailGenerator[i].OnDuplicate();
            }
        }

        private void UpdateOcclusionVisibility()
        {
			if (Application.isPlaying == false) return;
			if (!engine.IsOcclusionActive) return;
			if (IsOccluder) return;
            VoxelicaVisibilityVolumes.VisibilityVolume volume = VoxelicaVisibilityVolumes.GetVolume(engine);

            if (volume == null) return;

            for (int cellIndex = 0; cellIndex < VoxelMeshes.Count; cellIndex++)
            {
                VoxelPiece piece = VoxelMeshes[cellIndex];

                if (piece == null || piece.meshrenderer == null)
                {
                    continue;
                }

                piece.meshrenderer.enabled = volume.IsVisible(cellIndex, Cell_Subdivision);
            }
        }

        private void LateUpdate()
        {
            UpdateOcclusionVisibility();
        }
    }





#if UNITY_EDITOR

	[CustomEditor(typeof(ModularUniformVisualHull))]
	[CanEditMultipleObjects]
	public class UniformGridVisualHull_SingleStep_Async_ConsolidatedEditor : Editor
	{
		private InfoTextKeyAttribute infotext;

		public override void OnInspectorGUI()
		{
			GUIStyle title = new GUIStyle();
			title.fontStyle = FontStyle.Bold;
			title.fontSize = 16;
			title.richText = true;
			title.alignment = TextAnchor.MiddleLeft;

			GUIStyle bold = new GUIStyle();
			bold.fontStyle = FontStyle.Bold;
			bold.fontSize = 12;
			bold.richText = true;

			ModularUniformVisualHull mytarget = target as ModularUniformVisualHull;

			if (infotext != null)
			{
				EditorGUILayout.BeginVertical();
				Rect position = EditorGUILayout.BeginHorizontal(GUILayout.Height(50));

				if (FraktaliaEditorStyles.InfoTitle(position, infotext.labeltext))
				{
					InfoContent tutorial = BeginInfoAttribute.InfoContentDictionary[infotext.Key];
					TutorialWindow.Init(tutorial);
				}

				EditorGUILayout.Space();

				EditorGUILayout.EndHorizontal();
				EditorGUILayout.EndVertical();
			}

			bool isfoldout = true;
			int verticalgroups = 0;
			SerializedProperty prop = serializedObject.GetIterator();
			if (prop.NextVisible(true))
			{
				do
				{
					if (prop.name == "m_Script") continue;

					if (infotext == null)
					{
						infotext = FraktaliaEditorUtility.GetAttribute<InfoTextKeyAttribute>(prop, true);
					}

					PropertyKeyAttribute fold = FraktaliaEditorUtility.GetAttribute<PropertyKeyAttribute>(prop, true);
					if (fold != null)
					{
						if (isfoldout)
						{
							if (verticalgroups > 0)
							{
								verticalgroups--;
								EditorGUILayout.EndVertical();
							}
							EditorGUI.indentLevel = 0;
						}

						verticalgroups++;
						EditorGUILayout.BeginVertical();
						EditorGUILayout.BeginHorizontal();
						isfoldout = EditorGUILayout.Foldout(fold.State, fold.Key, true);
						EditorGUILayout.EndHorizontal();
						fold.State = isfoldout;

						if (!isfoldout)
						{
							verticalgroups--;
							EditorGUILayout.EndVertical();
						}
						else
						{
							EditorGUI.indentLevel = 1;
						}
					}

					if (isfoldout)
					{
						PropertyModuleAttribute ismodule = FraktaliaEditorUtility.GetAttribute<PropertyModuleAttribute>(prop, true);
						if(ismodule == null)
                        {
							EditorGUILayout.PropertyField(prop, true);
						}
						
						if (prop.name.Equals("NumCores"))
						{
							EditorGUILayout.BeginHorizontal();
							EditorGUILayout.LabelField("Required GPU cores: " + mytarget.CurrentNumCores * 64, bold);
							EditorGUILayout.LabelField("Cell count: " + Mathf.Pow(mytarget.Cell_Subdivision, 3), bold);
							EditorGUILayout.EndHorizontal();

							if (mytarget.engine)
							{

								EditorGUILayout.BeginHorizontal();
								EditorGUILayout.LabelField("Recommended Depth for modifiers: " + VoxelicaRecommendations.GetIdealDepth(mytarget.engine.SubdivisionPower, mytarget.width, mytarget.Cell_Subdivision), bold);
								EditorGUILayout.EndHorizontal();
							}
						}
					}
				}
				while (prop.NextVisible(false));
			}
			
			if (verticalgroups > 0)
			{
				verticalgroups--;
				EditorGUILayout.EndVertical();
			}


			EditorGUI.indentLevel = 0;
			switch (mytarget.MeshSurfaceAlgorithm)
            {
                case SurfaceAlgorithm.None:
                    break;
                case SurfaceAlgorithm.MarchingCubesGPU:
					EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleMarchingCubes_GPU"), true);
					break;
                case SurfaceAlgorithm.Block:
					EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleCubic"), true);
					break;
                case SurfaceAlgorithm.Crystal:
					EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleCrystal"), true);

					break;
				case SurfaceAlgorithm.Mesh:
					EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleMeshOnly"), true);
					break;
                case SurfaceAlgorithm.MarchingCubesCPU:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleMarchingCubes_CPU"), true);
                    break;
                case SurfaceAlgorithm.DualContouringCPU:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleDualContouring_CPU"), true);
                    break;
                case SurfaceAlgorithm.Transvoxel:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleTransVoxel_CPU"), true);
                    break;
                case SurfaceAlgorithm.Cubic_CPU:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleCubic_CPU"), true);
                    break;
                case SurfaceAlgorithm.Unused:
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("moduleOcclusion_CPU"), true);
                    break;
                default:
                    break;
            }

           


			EditorGUILayout.PropertyField(serializedObject.FindProperty("PostProcessModules"), true);
			EditorGUILayout.PropertyField(serializedObject.FindProperty("DetailGenerator"), true);

            Tuple<List<Type>, string[]> algorithms = FraktaliaEditorUtility.GetDerivedTypesForScriptSelection(typeof(ModularHullDetail), "Add algorithm...");

			EditorGUILayout.BeginHorizontal();

			int selectalgorithm = EditorGUILayout.Popup(0, algorithms.Item2);

			VoxelGenerator generator = mytarget.GetComponentInParent<VoxelGenerator>();
			if (generator)
			{
				if (GUILayout.Button("Scan existing details"))
				{
					mytarget.engine = generator;
					mytarget.DetailGenerator = new List<ModularHullDetail>();
					mytarget.DetailGenerator.AddRange(mytarget.engine.GetComponentsInChildren<ModularHullDetail>());

				}
			}
			EditorGUILayout.EndHorizontal();

			if (selectalgorithm > 0)
			{
				GameObject NewPostProcess = new GameObject("NEW_" + algorithms.Item2[selectalgorithm]);
				NewPostProcess.AddComponent(algorithms.Item1[selectalgorithm]);
				NewPostProcess.transform.parent = mytarget.transform.parent;
				NewPostProcess.transform.localPosition = Vector3.zero;
				NewPostProcess.transform.localRotation = Quaternion.identity;
				mytarget.DetailGenerator.Add(NewPostProcess.GetComponent<ModularHullDetail>());
			}

			EditorGUILayout.Space();
			EditorGUILayout.PropertyField(serializedObject.FindProperty("DebugMode"), true);

			if (GUI.changed)
			{
				serializedObject.ApplyModifiedProperties();

				foreach (var item in targets)
				{
					var myTarget = item as ModularUniformVisualHull;
					for (int i = 0; i < myTarget.PostProcessModules.Count; i++)
					{
						myTarget.PostProcessModules[i].ConvertToDerivate();
					}
				}
				
				EditorUtility.SetDirty(target);
			}



		}


	}


#endif

}