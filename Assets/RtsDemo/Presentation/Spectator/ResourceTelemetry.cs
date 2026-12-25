using System;
using System.Diagnostics;
using UnityEngine.Profiling;
using Formats = UnityEngine.Experimental.Rendering.GraphicsFormatUtility;

namespace RtsDemo.Presentation
{
    // 只在内存专项的两次初始化后读取。各类原生对象分别累计，不与进程总量相加。
    [Serializable]
    public struct AssetMemory
    {
        public int Count, Measured, Estimated, Errors;
        public long NativeBytes, EstimatedPayloadBytes;

        public static AssetMemory Read<T>() where T : UnityEngine.Object
        {
            var result = new AssetMemory();
            foreach (var item in UnityEngine.Resources.FindObjectsOfTypeAll<T>())
            {
                if (!item) continue;
                result.Count++;
                try
                {
                    long bytes = Profiler.GetRuntimeMemorySizeLong(item);
                    if (bytes > 0)
                    {
                        result.Measured++;
                        result.NativeBytes += bytes;
                    }
                    // 正式包可能无 Profiler。仅估算单份逻辑数据，不推断驻留量或 CPU 副本。
                    long payload = 0;
                    if (item is UnityEngine.Mesh mesh)
                    {
                        for (int i = 0; i < mesh.vertexBufferCount; i++)
                            payload += (long)mesh.vertexCount * mesh.GetVertexBufferStride(i);
                        int stride = mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2 : 4;
                        for (int i = 0; i < mesh.subMeshCount; i++)
                            payload += (long)mesh.GetIndexCount(i) * stride;
                    }
                    else if (item is UnityEngine.Texture texture &&
                             (texture is UnityEngine.Texture2D || texture is UnityEngine.RenderTexture) &&
                             texture.graphicsFormat != UnityEngine.Experimental.Rendering.GraphicsFormat.None &&
                             texture.dimension == UnityEngine.Rendering.TextureDimension.Tex2D &&
                             texture.mipmapCount > 0 && !Formats.IsDepthFormat(texture.graphicsFormat) &&
                             !Formats.IsStencilFormat(texture.graphicsFormat) &&
                             (!(texture is UnityEngine.RenderTexture rt) || rt.IsCreated()) &&
                             texture.width > 0 && texture.height > 0)
                        payload += Formats.ComputeMipChainSize(texture.width, texture.height, texture.graphicsFormat, texture.mipmapCount);
                    if (payload > 0)
                    {
                        result.Estimated++;
                        result.EstimatedPayloadBytes += payload;
                    }
                }
                catch (Exception e) when (e is ArgumentException or UnityEngine.UnityException or InvalidOperationException)
                {
                    result.Errors++;
                }
            }
            return result;
        }
    }

    [Serializable]
    public struct MemoryCheckpoint
    {
        public string Name;
        public uint Tick;
        public int MobileUnits;
        public MemorySample Memory;
        public long WorkingSetBytes, GraphicsDriverEstimateBytes;
        public AssetMemory Meshes, Textures2D, RenderTargets, Materials, Shaders, AudioClips;

        public static MemoryCheckpoint Read(string name, uint tick, int mobile = -1)
        {
            long workingSet = -1;
            try
            {
                using var process = Process.GetCurrentProcess();
                workingSet = process.WorkingSet64;
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (NotSupportedException) { }
            long graphics = Profiler.GetAllocatedMemoryForGraphicsDriver();
            var sample = new MemoryCheckpoint { Name = name, Tick = tick, MobileUnits = mobile,
                Memory = MemorySample.Read(), WorkingSetBytes = workingSet > 0 ? workingSet : -1,
                GraphicsDriverEstimateBytes = graphics > 0 ? graphics : -1 };
            if (name == "Initialized" || name == "Rematch")
            {
                sample.Meshes = AssetMemory.Read<UnityEngine.Mesh>();
                sample.Textures2D = AssetMemory.Read<UnityEngine.Texture2D>();
                sample.RenderTargets = AssetMemory.Read<UnityEngine.RenderTexture>();
                sample.Materials = AssetMemory.Read<UnityEngine.Material>();
                sample.Shaders = AssetMemory.Read<UnityEngine.Shader>();
                sample.AudioClips = AssetMemory.Read<UnityEngine.AudioClip>();
                UnityEngine.Debug.Log("Memory assets " + UnityEngine.JsonUtility.ToJson(sample));
            }
            return sample;
        }
    }

    [Serializable]
    public struct MemorySample
    {
        public long ManagedHeapBytes, UnityAllocatedBytes, UnityReservedBytes;

        public static MemorySample Read()
        {
            long used = Profiler.GetTotalAllocatedMemoryLong();
            long reserved = Profiler.GetTotalReservedMemoryLong();
            return new MemorySample
            {
                ManagedHeapBytes = GC.GetTotalMemory(false),
                UnityAllocatedBytes = used > 0 ? used : -1,
                UnityReservedBytes = reserved > 0 ? reserved : -1
            };
        }

        public void Include(MemorySample sample)
        {
            ManagedHeapBytes = Math.Max(ManagedHeapBytes, sample.ManagedHeapBytes);
            UnityAllocatedBytes = Math.Max(UnityAllocatedBytes, sample.UnityAllocatedBytes);
            UnityReservedBytes = Math.Max(UnityReservedBytes, sample.UnityReservedBytes);
        }

        public const string Scope = "Global managed heap and Unity native allocator snapshots, -1 if profiler counter unavailable. No forced collection or per-world attribution.";
    }

    [Serializable]
    public sealed class BatchResources
    {
        public string Scope = MemorySample.Scope + " Peak sampled at initialization, every 128 ticks and finish. Wall time includes pauses and disposal, excludes ledger writes.";
        public MemorySample BeforeLaunch, Initialized, Peak, End, AfterRelease;
        public double WallSeconds, TicksPerSecond;
        public long LaunchMainThreadBytes;
        public RtsDemo.Simulation.FlowFieldMetrics Flow;
        public double FlowHitRate;
        readonly long start = Stopwatch.GetTimestamp();
        readonly long allocationStart = GC.GetAllocatedBytesForCurrentThread();

        internal BatchResources() => BeforeLaunch = MemorySample.Read();

        internal void Ready()
        {
            LaunchMainThreadBytes = RtsDemo.Simulation.ManagedAllocationCounter.Available
                ? GC.GetAllocatedBytesForCurrentThread() - allocationStart : -1;
            Peak = Initialized = MemorySample.Read();
        }

        internal void Released(uint ticks)
        {
            AfterRelease = MemorySample.Read();
            WallSeconds = (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
            TicksPerSecond = ticks / WallSeconds;
        }
    }
}
