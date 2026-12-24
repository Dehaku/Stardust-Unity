using Fraktalia.Core.Collections;
using NativeCopyFast;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fraktalia.VoxelGen.Visualisation
{
	[ExecuteInEditMode]
	public class VoxelPiece : MonoBehaviour
	{
		public Mesh voxelMesh;
		public MeshFilter meshfilter;
		public MeshCollider meshcollider;
		public MeshRenderer meshrenderer;

		[NonSerialized]
		public List<int> triangles = new List<int>();
		[NonSerialized]
		public List<Vector3> normals = new List<Vector3>();

        [NonSerialized]
        public GraphicsBuffer _vertexBuffer;
        [NonSerialized]
        public GraphicsBuffer _indexBuffer;
        [NonSerialized]
        public ComputeBuffer _counterBuffer;
		public bool isGPU = false;
		public bool supressClear = false;
		/// <summary>Stardust edit: how much finer than the rest of its hull this cell was meshed (ModularUniformVisualHull.CellDetail).</summary>
		[NonSerialized] public int Detail;

		//last time this chunk was modified. Can be used by anything which reads the mesh and needs to update. 
		double _timeOfLastChange;
		public double timeOfLastChange => _timeOfLastChange;

		public void Clear()
		{
			if (isGPU) return;
			if(supressClear)
			{
				supressClear = false;
				return;
			}
			if(voxelMesh != null)
			voxelMesh.Clear();
		}
		public void SetVertices(FNativeList<Vector3> verticeArray)
		{			
			voxelMesh.SetVertices(verticeArray.AsArray());
			_timeOfLastChange = Time.realtimeSinceStartupAsDouble;
		}

		public void SetVertices(NativeArray<Vector3> verticeArray)
		{
			voxelMesh.SetVertices(verticeArray);
			_timeOfLastChange = Time.realtimeSinceStartupAsDouble;
		}


		public void SetTriangles(FNativeList<int> triangleArray)
		{
			triangles.Clear();
			NativeUtility.NativeListToList(triangleArray, triangles);
			voxelMesh.SetTriangles(triangles, 0);
		}

		public void SetTriangles(NativeArray<int> triangleArray)
		{
			triangles.Clear();
			NativeUtility.NativeListToList(triangleArray, triangles);
			voxelMesh.SetTriangles(triangles, 0);
		}

		public void SetNormals(FNativeList<Vector3> normalArray)
		{					
			voxelMesh.SetNormals(normalArray.AsArray());
		}

		public void SetNormals(NativeArray<Vector3> normalArray)
		{
			voxelMesh.SetNormals(normalArray);
		}

		public void SetTangents(FNativeList<Vector4> tangentsArray)
		{			
			voxelMesh.SetTangents(tangentsArray.AsArray());
		}

		public void SetUVs(int channel, FNativeList<Vector2> uvArray)
		{	
			voxelMesh.SetUVs(channel, uvArray.AsArray());
		}

		public void SetUVs(int channel, FNativeList<Vector4> uvArray)
		{
			voxelMesh.SetUVs(channel, uvArray.AsArray());
		}

		public void SetColors(FNativeList<Color> colorArray)
		{		
			voxelMesh.SetColors(colorArray.AsArray());
		}

		public void SetColors(FNativeList<Color32> colorArray)
		{		
			voxelMesh.SetColors(colorArray.AsArray());
		}

		// Stardust edit: lets the game take over collider building (Stardust's ColliderBaker bakes colliders in jobs
		// and cuts them into small convex pieces). Return true when handled. Null = Voxelica's own behaviour.
		public static System.Func<VoxelPiece, bool, bool> ColliderOverride;
		// Stardust edit: told when a piece goes, so whoever took over its colliders can free what it made.
		public static System.Action<VoxelPiece> PieceDestroyed;

		public void EnableCollision(bool enable)
		{
			if (ColliderOverride != null && ColliderOverride(this, enable)) return; // Stardust edit
			// Stardust edit: PhysX can't build a convex hull from slivers (under 4 triangles, or flat) and logs an error for each one.
			// Flat pieces at any angle happen where a straight cut runs through a hull cell; the neighbouring cells still collide.
			bool convexSliver = meshcollider.convex &&
				(voxelMesh.vertexCount < 12 || Mathf.Min(voxelMesh.bounds.extents.x, Mathf.Min(voxelMesh.bounds.extents.y, voxelMesh.bounds.extents.z)) < 0.01f || IsFlat(voxelMesh));
			if (enable && !convexSliver && voxelMesh.bounds.extents.sqrMagnitude > 0.01 && voxelMesh.vertexCount > 0)
			{
				meshcollider.sharedMesh = voxelMesh;						
			}
			else
			{
				meshcollider.sharedMesh = null;
			}	
		}

		static readonly System.Collections.Generic.List<Vector3> flatTestVertices = new System.Collections.Generic.List<Vector3>();

		// Stardust edit: true when every vertex lies within a centimetre of one plane, whatever its angle.
		static bool IsFlat(Mesh mesh)
		{
			mesh.GetVertices(flatTestVertices);
			int count = flatTestVertices.Count;
			if (count < 4) return true;
			Vector3 a = flatTestVertices[0], b = a, c = a;
			float best = 0f;
			for (int i = 1; i < count; i++) { float d = (flatTestVertices[i] - a).sqrMagnitude; if (d > best) { best = d; b = flatTestVertices[i]; } }
			Vector3 ab = b - a;
			best = 0f;
			for (int i = 1; i < count; i++) { float d = Vector3.Cross(ab, flatTestVertices[i] - a).sqrMagnitude; if (d > best) { best = d; c = flatTestVertices[i]; } }
			Vector3 normal = Vector3.Cross(ab, c - a);
			if (normal.sqrMagnitude < 1e-10f) return true; // all on a line
			normal.Normalize();
			for (int i = 0; i < count; i++) if (Mathf.Abs(Vector3.Dot(flatTestVertices[i] - a, normal)) > 0.01f) return false;
			return true;
		}

		private void OnDestroy()
		{
			PieceDestroyed?.Invoke(this); // Stardust edit

			DestroyImmediate(voxelMesh);
		}

		public Mesh.MeshDataArray AllocateMeshData()
		{
			return Mesh.AllocateWritableMeshData(1);
		}

		public void ApplyMeshDataArray(Mesh.MeshDataArray data)
		{
			Mesh.ApplyAndDisposeWritableMeshData(data, voxelMesh);
		}

		public void AllocateMesh(int vertexCount)
		{
			isGPU = true;
			voxelMesh = new Mesh();

#if UNITY_2021_2_OR_NEWER
            // We want GraphicsBuffer access as Raw (ByteAddress) buffers.
            voxelMesh.indexBufferTarget |= GraphicsBuffer.Target.Raw;
			voxelMesh.vertexBufferTarget |= GraphicsBuffer.Target.Raw;

			// Vertex position: float32 x 3
			var vp = new VertexAttributeDescriptor
			  (VertexAttribute.Position, VertexAttributeFormat.Float32, 3);

			// Vertex normal: float32 x 3
			var vn = new VertexAttributeDescriptor
			  (VertexAttribute.Normal, VertexAttributeFormat.Float32, 3);

			// Vertex/index buffer formats
			voxelMesh.SetVertexBufferParams(vertexCount, vp, vn);
			voxelMesh.SetIndexBufferParams(vertexCount, IndexFormat.UInt32);

			// Submesh initialization
			voxelMesh.SetSubMesh(0, new SubMeshDescriptor(0, vertexCount),
							 MeshUpdateFlags.DontRecalculateBounds);

			meshfilter.sharedMesh = voxelMesh;
			// GraphicsBuffer references
			_vertexBuffer = voxelMesh.GetVertexBuffer(0);
			_indexBuffer = voxelMesh.GetIndexBuffer();
			_counterBuffer = new ComputeBuffer(1, 4, ComputeBufferType.Counter);
#else
			throw new NotSupportedException("You are using a version below 2021.0 which does not support this functionality. Asset downward compatibility is possible but only up to a degree.");
#endif


		}

		public void ClearBuffers()
		{
			if (isGPU)
			{
				isGPU = false;
				if(_vertexBuffer != null)
				_vertexBuffer.Release();

				if (_indexBuffer != null)
					_indexBuffer.Release();

				if (_counterBuffer != null)
					_counterBuffer.Release();
			}
		}

	}
}
