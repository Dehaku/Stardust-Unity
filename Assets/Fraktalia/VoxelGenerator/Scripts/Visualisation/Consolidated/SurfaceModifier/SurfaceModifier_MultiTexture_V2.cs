using System.Collections;
using UnityEngine;
using Unity.Collections;
using System;
using Fraktalia.Core.FraktaliaAttributes;
using Unity.Jobs;
using Fraktalia.Core.Collections;
using Unity.Burst;

namespace Fraktalia.VoxelGen.Visualisation
{
    [System.Serializable]
    public unsafe class SurfaceModifier_MultiTexture_V2 : SurfaceModifier
    {
        [PropertyKey("Layer Dimensions", false)]
        [Range(-1, 32)]
        [Header("UV3 (TEXCOORD2) XYZW")]
        public int Layer1Dimension = 1;

        [Range(-1, 32)]
        public int Layer2Dimension = 2;

        [Range(-1, 32)]
        public int Layer3Dimension = 3;

        [Range(-1, 32)]
        public int Layer4Dimension = 4;

        [Header("UV4 (TEXCOORD3) XYZW")]
        [Range(-1, 32)]
        public int Layer5Dimension = 5;

        [Range(-1, 32)]
        public int Layer6Dimension = 6;

        [Range(-1, 32)]
        public int Layer7Dimension = 7;

        [Range(-1, 32)]
        public int Layer8Dimension = 8;

        [Header("UV5 (TEXCOORD4) XYZW")]
        [Range(-1, 32)]
        public int Layer9Dimension = 9;

        [Range(-1, 32)]
        public int Layer10Dimension = 10;

        [Range(-1, 32)]
        public int Layer11Dimension = 11;

        [Range(-1, 32)]
        public int Layer12Dimension = 12;

        // Stardust edit: the body's freshness dimension (BodyFresh): 0 = weathered crust, 255 = freshly cut. Written to UV channel 5 (the cell's
        // uv6Array) .y as 0..1. -1 = off (the array is left alone). The crevice pass (ChunkCavity) fills .x afterwards and keeps .y.
        [Range(-1, 32)]
        public int FreshnessDimension = -1;

        [Tooltip("When enabled, preserve existing UV channel entries and overwrite them by vertex index instead of clearing the arrays.")]
        public bool DontClear = false;

        /// <summary>Stardust edit: voxels this wide (metres) or wider get their layers blended (the ones LocalDetail may split).</summary>
        const float WideVoxel = 0.79f;

        [NonSerialized]
        public JobHandle[] handles;

        [NonSerialized]
        public HullGenerationResult_MultiTexture_V2Job[] jobs;

        protected override void initializeModule()
        {
            handles = new JobHandle[HullGenerator.CurrentNumCores];
            jobs = new HullGenerationResult_MultiTexture_V2Job[HullGenerator.CurrentNumCores];
        }

        public override IEnumerator beginCalculationasync(float cellSize, float voxelSize)
        {
            for (int coreindex = 0; coreindex < HullGenerator.activeCores; coreindex++)
            {
                int cellIndex = HullGenerator.activeCells[coreindex];
                if (HullGenerator.WorkInformations[cellIndex].CurrentWorktype != ModularUniformVisualHull.WorkType.RequiresNonGeometryData) continue;

                if (HullGenerator.DebugMode)
                    Debug.Log("Modify Geometry");

                NativeMeshData data = HullGenerator.nativeMeshData[cellIndex];

                // Stardust edit: finish this core's previous job instead of skipping the cell while it runs
                // (a skipped cell could keep stale or cleared material shares).
                handles[coreindex].Complete();

                // Stardust edit: a clean job, so a layer switched off (-1, e.g. a smaller palette) can't keep an old tree.
                jobs[coreindex] = default;

                jobs[coreindex].verticeArray = data.verticeArray;
                jobs[coreindex].uv3Array = data.uv3Array;
                jobs[coreindex].uv4Array = data.uv4Array;
                jobs[coreindex].uv5Array = data.uv5Array;
                jobs[coreindex].DontClear = DontClear;
                // Stardust edit: a patch of fine voxels has many vertices in one of the layers' wide voxels: blend the layers between voxels there. On every
                // body with wide voxels the cells do the same, or the ore would change along a patch's edge.
                float wide = cellSize / HullGenerator.width;
                jobs[coreindex].Blend = HullGenerator.DetailOf(cellIndex) > 0 || wide * HullGenerator.transform.lossyScale.x >= WideVoxel ? wide : 0f;

                // Stardust edit: freshness.
                jobs[coreindex].texturedata_fresh = default;
                jobs[coreindex].uv6Array = data.uv6Array;
                bool hasFresh = FreshnessDimension > 0 && FreshnessDimension < HullGenerator.engine.Data.Length;
                if (hasFresh) jobs[coreindex].texturedata_fresh = HullGenerator.engine.Data[FreshnessDimension];

                if (Layer1Dimension != -1 && Layer1Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer1 = HullGenerator.engine.Data[Layer1Dimension];

                if (Layer2Dimension != -1 && Layer2Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer2 = HullGenerator.engine.Data[Layer2Dimension];

                if (Layer3Dimension != -1 && Layer3Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer3 = HullGenerator.engine.Data[Layer3Dimension];

                if (Layer4Dimension != -1 && Layer4Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer4 = HullGenerator.engine.Data[Layer4Dimension];

                if (Layer5Dimension != -1 && Layer5Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer5 = HullGenerator.engine.Data[Layer5Dimension];

                if (Layer6Dimension != -1 && Layer6Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer6 = HullGenerator.engine.Data[Layer6Dimension];

                if (Layer7Dimension != -1 && Layer7Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer7 = HullGenerator.engine.Data[Layer7Dimension];

                if (Layer8Dimension != -1 && Layer8Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer8 = HullGenerator.engine.Data[Layer8Dimension];

                if (Layer9Dimension != -1 && Layer9Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer9 = HullGenerator.engine.Data[Layer9Dimension];

                if (Layer10Dimension != -1 && Layer10Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer10 = HullGenerator.engine.Data[Layer10Dimension];

                if (Layer11Dimension != -1 && Layer11Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer11 = HullGenerator.engine.Data[Layer11Dimension];

                if (Layer12Dimension != -1 && Layer12Dimension < HullGenerator.engine.Data.Length)
                    jobs[coreindex].texturedata_layer12 = HullGenerator.engine.Data[Layer12Dimension];

                // Stardust edit: size the UV lists here so the job can fill them in parallel, one vertex per index
                // (it was one single-threaded job per cell). Clear Memory zeroes only the new entries, which is what
                // the original did for vertices past the old length; Don't Clear keeps the existing ones as before.
                int count = data.verticeArray.Length;
                if (!DontClear)
                {
                    data.uv3Array.Clear();
                    data.uv4Array.Clear();
                    data.uv5Array.Clear();
                    if (hasFresh) data.uv6Array.Clear();
                }
                if (hasFresh && data.uv6Array.Length < count) data.uv6Array.Resize(count, NativeArrayOptions.ClearMemory);
                if (data.uv3Array.Length < count) data.uv3Array.Resize(count, NativeArrayOptions.ClearMemory);
                if (data.uv4Array.Length < count) data.uv4Array.Resize(count, NativeArrayOptions.ClearMemory);
                if (data.uv5Array.Length < count) data.uv5Array.Resize(count, NativeArrayOptions.ClearMemory);

                handles[coreindex] = jobs[coreindex].Schedule(count, 128);
            }

            // Stardust edit: wait like the Normals module does, yielding while the hull's frame budget allows,
            // instead of blocking the main thread straight away (Complete() right after Schedule()).
            for (int i = 0; i < HullGenerator.activeCores; i++)
            {
                while (!handles[i].IsCompleted)
                {
                    if (HullGenerator.synchronitylevel <= 0) break;
                    if (StardustBudget.WaitFor(handles[i])) break; // Stardust edit
                    yield return Fraktalia.VoxelGen.StardustYield.Wait;
                }
                handles[i].Complete();
            }

            yield return null;
        }

        // Stardust edit: IJobParallelFor over vertices (was IJob looping over all of them).
        [BurstCompile]
        public struct HullGenerationResult_MultiTexture_V2Job : IJobParallelFor
        {
            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer1;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer2;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer3;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer4;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer5;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer6;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer7;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer8;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer9;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer10;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer11;

            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_layer12;

            [ReadOnly]
            public FNativeList<Vector3> verticeArray;

            [NativeDisableParallelForRestriction]
            public FNativeList<Vector4> uv3Array;

            [NativeDisableParallelForRestriction]
            public FNativeList<Vector4> uv4Array;

            [NativeDisableParallelForRestriction]
            public FNativeList<Vector4> uv5Array;

            // Stardust edit: freshness tree (not created = off) and the cell's UV channel 5 list.
            [NativeDisableParallelForRestriction]
            public NativeVoxelTree texturedata_fresh;

            [NativeDisableParallelForRestriction]
            public FNativeList<Vector4> uv6Array;

            public bool DontClear;

            // Stardust edit: the width of the layers' voxels to blend between, or 0 to take the voxel each vertex is in. On asteroids the triangles
            // are about a voxel wide and blend the layers themselves; in a patch of fine voxels the wide ones would show as hard-edged squares.
            public float Blend;

            float Layer(ref NativeVoxelTree tree, Vector3 v)
            {
                if (Blend <= 0f) return tree._PeekVoxelId(v.x, v.y, v.z, 10, 0);
                float x = Mathf.Floor(v.x / Blend), y = Mathf.Floor(v.y / Blend), z = Mathf.Floor(v.z / Blend);
                float u = v.x / Blend - x, t = v.y / Blend - y, w = v.z / Blend - z, sum = 0f;
                for (int c = 0; c < 8; c++)
                {
                    int a = c & 1, b = (c >> 1) & 1, d = c >> 2;
                    float weight = (a != 0 ? u : 1f - u) * (b != 0 ? t : 1f - t) * (d != 0 ? w : 1f - w);
                    if (weight > 0f) sum += weight * tree._PeekVoxelId((x + a + 0.5f) * Blend, (y + b + 0.5f) * Blend, (z + d + 0.5f) * Blend, 10, 0);
                }
                return sum;
            }

            public void Execute(int i)
            {
                // Stardust edit: the lists are already sized (and cleared unless Don't Clear) before scheduling,
                // so each index reads its existing entry (zero for new vertices) and writes it back.
                {
                    Vector3 vertex = verticeArray[i];

                    Vector4 uvDataLayer3 = uv3Array[i];
                    Vector4 uvDataLayer4 = uv4Array[i];
                    Vector4 uvDataLayer5 = uv5Array[i];

                    if (texturedata_layer1.IsCreated)
                        uvDataLayer3.x = Layer(ref texturedata_layer1, vertex);

                    if (texturedata_layer2.IsCreated)
                        uvDataLayer3.y = Layer(ref texturedata_layer2, vertex);

                    if (texturedata_layer3.IsCreated)
                        uvDataLayer3.z = Layer(ref texturedata_layer3, vertex);

                    if (texturedata_layer4.IsCreated)
                        uvDataLayer3.w = Layer(ref texturedata_layer4, vertex);
             
                    if (texturedata_layer5.IsCreated)
                        uvDataLayer4.x = Layer(ref texturedata_layer5, vertex);

                    if (texturedata_layer6.IsCreated)
                        uvDataLayer4.y = Layer(ref texturedata_layer6, vertex);

                    if (texturedata_layer7.IsCreated)
                        uvDataLayer4.z = Layer(ref texturedata_layer7, vertex);

                    if (texturedata_layer8.IsCreated)
                        uvDataLayer4.w = Layer(ref texturedata_layer8, vertex);

                    if (texturedata_layer9.IsCreated)
                        uvDataLayer5.x = Layer(ref texturedata_layer9, vertex);

                    if (texturedata_layer10.IsCreated)
                        uvDataLayer5.y = Layer(ref texturedata_layer10, vertex);

                    if (texturedata_layer11.IsCreated)
                        uvDataLayer5.z = Layer(ref texturedata_layer11, vertex);

                    if (texturedata_layer12.IsCreated)
                        uvDataLayer5.w = Layer(ref texturedata_layer12, vertex);

                    
                    
                    

                    if (texturedata_fresh.IsCreated)
                    {
                        Vector4 uvDataFresh = uv6Array[i];
                        uvDataFresh.y = texturedata_fresh._PeekVoxelId(vertex.x, vertex.y, vertex.z, 10, 0) * (1f / 255f);
                        uv6Array[i] = uvDataFresh;
                    }

                    uv3Array[i] = uvDataLayer3;
                    uv4Array[i] = uvDataLayer4;
                    uv5Array[i] = uvDataLayer5;
                }
            }
        }

        internal override ModularUniformVisualHull.WorkType EvaluateWorkType(int dimension)
        {
            if (dimension == Layer1Dimension || dimension == Layer2Dimension || dimension == Layer3Dimension || dimension == Layer4Dimension ||
                dimension == Layer5Dimension || dimension == Layer6Dimension || dimension == Layer7Dimension || dimension == Layer8Dimension ||
                dimension == Layer9Dimension || dimension == Layer10Dimension || dimension == Layer11Dimension || dimension == Layer12Dimension ||
                (FreshnessDimension > 0 && dimension == FreshnessDimension))
                return ModularUniformVisualHull.WorkType.RequiresNonGeometryData;

            return ModularUniformVisualHull.WorkType.Nothing;
        }

        internal override void GetFractionalGeoChecksum(ref ModularUniformVisualHull.FractionalChecksum fractional, SurfaceModifierContainer container)
        {
            float sum = Layer1Dimension + Layer2Dimension + Layer3Dimension + Layer4Dimension +
                        Layer5Dimension + Layer6Dimension + Layer7Dimension + Layer8Dimension +
                        Layer9Dimension + Layer10Dimension + Layer11Dimension + Layer12Dimension;

            fractional.nongeometryChecksum += sum + FreshnessDimension * 31 + (container.Disabled ? 0 : 1) + (DontClear ? 1 : 0);
        }
    }
}
