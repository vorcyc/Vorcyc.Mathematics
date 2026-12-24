using System.Runtime.InteropServices;
using System.Text;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;

namespace Vorcyc.Mathematics.Extensions.Vulkan.Internal;

internal sealed class GpuBuffer
{
    internal IntPtr Buffer;
    internal IntPtr Memory;
    internal int Length;
    internal int Width;
}

/// <summary>
/// One Vulkan device, one compute queue, and serialized command submission.
/// </summary>
internal static class Session
{
    const int BindingCount = 8;
    const ulong SubmitTimeout = 60_000_000_000;

    static readonly object Gate = new();
    static readonly int[] TileOptions = [4096, 2048, 1024, 512];
    static readonly Dictionary<string, IntPtr> Pipelines = new(StringComparer.Ordinal);
    static readonly Dictionary<string, IntPtr> Modules = new(StringComparer.Ordinal);
    static readonly Dictionary<(int Width, int N), (GpuBuffer Real, GpuBuffer Imag)> Rotations = new();
    static readonly Dictionary<(int Width, int N), GpuBuffer> Coefficients = new();

    [ThreadStatic] static int _depth;

    static int _state;
    static int _ordinal = -1;
    static string? _reason;
    static bool _broken;
    static VulkanDeviceInfo? _info;
    static int _eligible;

    static IntPtr _instance;
    static IntPtr _device;
    static IntPtr _queue;
    static IntPtr _pool;
    static IntPtr _command;
    static IntPtr _fence;
    static IntPtr _setLayout;
    static IntPtr _poolDescriptors;
    static IntPtr _set;
    static IntPtr _layout;
    static GpuBuffer? _dummy;
    static IntPtr _stagingBuffer;
    static IntPtr _stagingMemory;
    static ulong _stagingBytes;
    static bool _stagingCoherent;
    static bool _recording;
    static uint _lastStage;
    static uint _lastAccess;

    static int _typeCount;
    static uint[] _typeFlags = [];
    static int _maxGroups = 1024;
    static int _tile = 512;
    static int _doubleTile;
    static bool _fp64;
    static bool _supportsDouble;

    struct Workspace
    {
        public GpuBuffer? Real;
        public GpuBuffer? Imag;
        public GpuBuffer? SwapReal;
        public GpuBuffer? SwapImag;
        public int Length;
        public GpuBuffer? Partial;
        public GpuBuffer? PartialOther;
    }

    static Workspace _work32;
    static Workspace _work64;

    internal readonly ref struct Lease
    {
        public static Lease Open()
        {
            Monitor.Enter(Gate);
            try
            {
                _depth++;
                if (_depth == 1)
                    Ensure();
                return new Lease();
            }
            catch
            {
                _depth = Math.Max(0, _depth - 1);
                Monitor.Exit(Gate);
                throw;
            }
        }

        public void Dispose()
        {
            _depth = Math.Max(0, _depth - 1);
            Monitor.Exit(Gate);
        }
    }

    internal static bool TryAvailable(out string? reason)
    {
        lock (Gate)
        {
            if (_state == 0)
                ProbeQuiet();
            reason = _state > 0 ? null : _reason;
            return _state > 0;
        }
    }

    internal static string? UnavailableReason
        => TryAvailable(out string? reason) ? null : reason;

    internal static VulkanDeviceInfo? Info
        => TryAvailable(out _) ? _info : null;

    internal static int EligibleCount
    {
        get
        {
            TryAvailable(out _);
            return _eligible;
        }
    }

    internal static int Tile => _tile;

    internal static int DoubleTile => _doubleTile;

    internal static bool SupportsDouble => _supportsDouble;

    internal static int MaxGroups => _maxGroups;

    internal static string Named(int width, string shader)
        => width == 8 ? shader + "_f64" : shader;

    internal static void Split(double value, out uint lo, out uint hi)
    {
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
        lo = (uint)bits;
        hi = (uint)(bits >> 32);
    }

    internal static void UseDevice(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        lock (Gate)
        {
            if (_state != 0)
                throw new InvalidOperationException("Vulkan device selection is fixed after the first probe.");
            _ordinal = index;
        }
    }

    internal static GpuBuffer Alloc(int length, int width = 4)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (width != 4 && width != 8)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (width == 8 && !_supportsDouble)
            throw new VulkanException("This device does not support shaderFloat64.");
        ulong bytes = (ulong)length * (ulong)width;
        IntPtr buffer = 0;
        try
        {
            var info = new VkBufferCreateInfo
            {
                sType = VulkanNative.StructureBufferCreateInfo,
                size = bytes,
                usage = VulkanNative.BufferTransferSrc | VulkanNative.BufferTransferDst | VulkanNative.BufferStorage
            };
            Check(VulkanNative.CreateBuffer(_device, in info, 0, out buffer), "vkCreateBuffer");
            VulkanNative.GetBufferMemoryRequirements(_device, buffer, out VkMemoryRequirements requirements);
            int type = FindType(requirements.memoryTypeBits, VulkanNative.MemoryDeviceLocal, avoidHost: true);
            if (type < 0)
                type = FindType(requirements.memoryTypeBits, VulkanNative.MemoryDeviceLocal, avoidHost: false);
            if (type < 0)
                type = FindType(requirements.memoryTypeBits, 0, avoidHost: false);
            if (type < 0)
                throw new VulkanException("No memory type for a storage buffer.");

            var allocate = new VkMemoryAllocateInfo
            {
                sType = VulkanNative.StructureMemoryAllocateInfo,
                allocationSize = requirements.size,
                memoryTypeIndex = (uint)type
            };
            Check(VulkanNative.AllocateMemory(_device, in allocate, 0, out IntPtr memory), "vkAllocateMemory");
            int bound = VulkanNative.BindBufferMemory(_device, buffer, memory, 0);
            if (bound != 0)
            {
                VulkanNative.FreeMemory(_device, memory, 0);
                Check(bound, "vkBindBufferMemory");
            }

            return new GpuBuffer { Buffer = buffer, Memory = memory, Length = length, Width = width };
        }
        catch
        {
            if (buffer != 0)
                VulkanNative.DestroyBuffer(_device, buffer, 0);
            throw;
        }
    }

    internal static void Free(GpuBuffer? buffer)
    {
        if (buffer is null || buffer.Buffer == 0)
            return;
        VulkanNative.DestroyBuffer(_device, buffer.Buffer, 0);
        VulkanNative.FreeMemory(_device, buffer.Memory, 0);
        buffer.Buffer = 0;
        buffer.Memory = 0;
    }

    internal static void Upload<T>(GpuBuffer buffer, ReadOnlySpan<T> host, int offset) where T : unmanaged
    {
        if (host.Length == 0)
            return;
        if (Marshal.SizeOf<T>() != buffer.Width)
            throw new ArgumentException("Host element width does not match the buffer.");
        ulong bytes = (ulong)host.Length * (ulong)buffer.Width;
        EnsureStaging(bytes);
        Check(VulkanNative.MapMemory(_device, _stagingMemory, 0, VulkanNative.WholeSize, 0, out IntPtr mapped), "vkMapMemory");
        try
        {
            unsafe
            {
                fixed (T* source = host)
                    Buffer.MemoryCopy(source, (void*)mapped, bytes, bytes);
            }

            if (!_stagingCoherent)
                FlushStaging();
        }
        finally
        {
            VulkanNative.UnmapMemory(_device, _stagingMemory);
        }

        Prepare(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferRead | VulkanNative.AccessTransferWrite);
        var region = new VkBufferCopy { srcOffset = 0, dstOffset = (ulong)offset * (ulong)buffer.Width, size = bytes };
        VulkanNative.CmdCopyBuffer(_command, _stagingBuffer, buffer.Buffer, 1, in region);
        Wrote(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferWrite);
        Submit();
    }

    internal static void Download<T>(GpuBuffer buffer, Span<T> host, int offset) where T : unmanaged
    {
        if (host.Length == 0)
            return;
        if (Marshal.SizeOf<T>() != buffer.Width)
            throw new ArgumentException("Host element width does not match the buffer.");
        ulong bytes = (ulong)host.Length * (ulong)buffer.Width;
        EnsureStaging(bytes);
        Prepare(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferRead | VulkanNative.AccessTransferWrite);
        var region = new VkBufferCopy { srcOffset = (ulong)offset * (ulong)buffer.Width, dstOffset = 0, size = bytes };
        VulkanNative.CmdCopyBuffer(_command, buffer.Buffer, _stagingBuffer, 1, in region);
        Wrote(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferWrite);
        Submit();

        Check(VulkanNative.MapMemory(_device, _stagingMemory, 0, VulkanNative.WholeSize, 0, out IntPtr mapped), "vkMapMemory");
        try
        {
            if (!_stagingCoherent)
            {
                var range = new VkMappedMemoryRange
                {
                    sType = VulkanNative.StructureMappedMemoryRange,
                    memory = _stagingMemory,
                    offset = 0,
                    size = VulkanNative.WholeSize
                };
                Check(VulkanNative.InvalidateMappedMemoryRanges(_device, 1, in range), "vkInvalidateMappedMemoryRanges");
            }

            unsafe
            {
                fixed (T* destination = host)
                    Buffer.MemoryCopy((void*)mapped, destination, bytes, bytes);
            }
        }
        finally
        {
            VulkanNative.UnmapMemory(_device, _stagingMemory);
        }
    }

    internal static void Clear(GpuBuffer buffer, int offset, int count)
    {
        if (count <= 0)
            return;
        Prepare(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferWrite);
        VulkanNative.CmdFillBuffer(_command, buffer.Buffer, (ulong)offset * (ulong)buffer.Width, (ulong)count * (ulong)buffer.Width, 0);
        Wrote(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferWrite);
        Submit();
    }

    internal static void Copy(GpuBuffer source, int sourceOffset, GpuBuffer destination, int destinationOffset, int count)
    {
        if (count <= 0)
            return;
        if (source.Width != destination.Width)
            throw new ArgumentException("Buffers must have the same element width.");
        Prepare(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferRead | VulkanNative.AccessTransferWrite);
        ulong width = (ulong)source.Width;
        var region = new VkBufferCopy
        {
            srcOffset = (ulong)sourceOffset * width,
            dstOffset = (ulong)destinationOffset * width,
            size = (ulong)count * width
        };
        VulkanNative.CmdCopyBuffer(_command, source.Buffer, destination.Buffer, 1, in region);
        Wrote(VulkanNative.PipelineTransfer, VulkanNative.AccessTransferWrite);
        Submit();
    }

    internal static void Scale(GpuBuffer source, GpuBuffer destination, double factor, int count)
    {
        if (count <= 0)
            return;
        PushConstants push;
        if (source.Width == 8)
        {
            Split(factor, out uint lo, out uint hi);
            push = new PushConstants { A = (uint)count, B = lo, C = hi };
        }
        else
            push = new PushConstants { A = (uint)count, B = BitConverter.SingleToUInt32Bits((float)factor) };
        Dispatch(Named(source.Width, "scale"), Groups(count), push, source, destination);
    }

    internal static void Dispatch(string shader, int groups, PushConstants push, params GpuBuffer[] buffers)
    {
        if (groups <= 0)
            return;
        Prepare(VulkanNative.PipelineCompute, VulkanNative.AccessShaderRead | VulkanNative.AccessShaderWrite);
        IntPtr pipeline = Pipeline(shader);
        VulkanNative.CmdBindPipeline(_command, VulkanNative.BindPointCompute, pipeline);
        Bind(push, buffers);
        VulkanNative.CmdDispatch(_command, (uint)groups, 1, 1);
        Wrote(VulkanNative.PipelineCompute, VulkanNative.AccessShaderWrite);
        Submit();
    }

    internal static int Groups(int count)
    {
        if (count <= 0)
            return 1;
        int need = (count + 127) / 128;
        if (need > count)
            need = count;
        if (need > _maxGroups)
            need = _maxGroups;
        return need < 1 ? 1 : need;
    }

    internal static double Reduce(GpuBuffer source, int count, bool maximum)
    {
        ref Workspace work = ref Work(source.Width);
        EnsurePartial(ref work, source.Width);
        GpuBuffer incoming = source;
        GpuBuffer outgoing = work.Partial!;
        bool useOther = false;
        while (true)
        {
            int groups = Groups(count);
            var push = new PushConstants { A = (uint)count, B = maximum ? 1u : 0u };
            Dispatch(Named(source.Width, "reduce"), groups, push, incoming, outgoing);
            if (groups == 1)
            {
                if (source.Width == 8)
                {
                    var wide = new double[1];
                    Download(outgoing, wide, 0);
                    return wide[0];
                }

                var value = new float[1];
                Download(outgoing, value, 0);
                return value[0];
            }

            incoming = outgoing;
            outgoing = useOther ? work.Partial! : work.PartialOther!;
            useOther = !useOther;
            count = groups;
        }
    }

    internal static void Rotation(int n, int width, out GpuBuffer real, out GpuBuffer imag)
    {
        var key = (width, n);
        if (!Rotations.TryGetValue(key, out var pair))
        {
            pair = (Alloc(n, width), Alloc(n, width));
            if (width == 8)
            {
                var realHost = new double[n];
                var imagHost = new double[n];
                for (int k = 0; k < n; k++)
                {
                    double angle = -2.0 * Math.PI * k / n;
                    realHost[k] = Math.Cos(angle);
                    imagHost[k] = Math.Sin(angle);
                }

                Upload(pair.Real, realHost, 0);
                Upload(pair.Imag, imagHost, 0);
            }
            else
            {
                var realHost = new float[n];
                var imagHost = new float[n];
                for (int k = 0; k < n; k++)
                {
                    double angle = -2.0 * Math.PI * k / n;
                    realHost[k] = (float)Math.Cos(angle);
                    imagHost[k] = (float)Math.Sin(angle);
                }

                Upload(pair.Real, realHost, 0);
                Upload(pair.Imag, imagHost, 0);
            }

            Rotations.Add(key, pair);
        }

        real = pair.Real;
        imag = pair.Imag;
    }

    internal static GpuBuffer RealCoefficients(int n, int width)
    {
        var key = (width, n);
        if (Coefficients.TryGetValue(key, out GpuBuffer? cached))
            return cached;

        int half = n / 2;
        GpuBuffer buffer = Alloc(half * 4, width);
        if (width == 8)
        {
            var host = new double[half * 4];
            FillCoefficients(host, half);
            Upload(buffer, host, 0);
        }
        else
        {
            var host = new float[half * 4];
            FillCoefficients(host, half);
            Upload(buffer, host, 0);
        }

        Coefficients.Add(key, buffer);
        return buffer;
    }

    static void FillCoefficients(Span<double> host, int half)
    {
        for (int i = 0; i < half; i++)
        {
            double s = Math.Sin(Math.PI * i / half);
            double c = Math.Cos(Math.PI * i / half);
            int o = i * 4;
            host[o] = 0.5 * (1.0 - s);
            host[o + 1] = -0.5 * c;
            host[o + 2] = 0.5 * (1.0 + s);
            host[o + 3] = 0.5 * c;
        }
    }

    static void FillCoefficients(Span<float> host, int half)
    {
        for (int i = 0; i < half; i++)
        {
            double s = Math.Sin(Math.PI * i / half);
            double c = Math.Cos(Math.PI * i / half);
            int o = i * 4;
            host[o] = (float)(0.5 * (1.0 - s));
            host[o + 1] = (float)(-0.5 * c);
            host[o + 2] = (float)(0.5 * (1.0 + s));
            host[o + 3] = (float)(0.5 * c);
        }
    }

    internal static void Scratch(int samples, int width, out GpuBuffer real, out GpuBuffer imag, out GpuBuffer swapReal, out GpuBuffer swapImag)
    {
        ref Workspace work = ref Work(width);
        if (work.Length < samples)
        {
            Free(work.Real);
            Free(work.Imag);
            Free(work.SwapReal);
            Free(work.SwapImag);
            work.Real = Alloc(samples, width);
            work.Imag = Alloc(samples, width);
            work.SwapReal = Alloc(samples, width);
            work.SwapImag = Alloc(samples, width);
            work.Length = samples;
        }

        real = work.Real!;
        imag = work.Imag!;
        swapReal = work.SwapReal!;
        swapImag = work.SwapImag!;
    }

    static ref Workspace Work(int width)
    {
        if (width == 8)
            return ref _work64;
        return ref _work32;
    }

    static void Ensure()
    {
        if (_broken || _state < 0)
            throw new VulkanException(_reason ?? "Vulkan is unavailable.");
        if (_state > 0)
            return;
        Probe();
    }

    static void ProbeQuiet()
    {
        try
        {
            Probe();
        }
        catch (Exception ex)
        {
            _reason = ex.Message;
            Volatile.Write(ref _state, -1);
        }
    }

    static void Probe()
    {
        if (Environment.GetEnvironmentVariable("VORCYC_VULKAN_DISABLE") == "1")
            throw new VulkanException("Vulkan is disabled by VORCYC_VULKAN_DISABLE.");
        if (!NativeLibrary.TryLoad("vulkan-1", out _))
            throw new VulkanException("vulkan-1.dll was not found.");

        var application = new VkApplicationInfo
        {
            sType = VulkanNative.StructureApplicationInfo,
            apiVersion = VulkanNative.Api12
        };
        unsafe
        {
            var create = new VkInstanceCreateInfo
            {
                sType = VulkanNative.StructureInstanceCreateInfo,
                pApplicationInfo = (IntPtr)(&application)
            };
            Check(VulkanNative.CreateInstance(in create, 0, out _instance), "vkCreateInstance");
        }

        try
        {
            uint count = 0;
            Check(VulkanNative.EnumeratePhysicalDevices(_instance, ref count, 0), "vkEnumeratePhysicalDevices");
            if (count == 0)
                throw new VulkanException("The Vulkan loader found no physical device.");
            var handles = new IntPtr[count];
            unsafe
            {
                fixed (IntPtr* pointer = handles)
                    Check(VulkanNative.EnumeratePhysicalDevices(_instance, ref count, (IntPtr)pointer), "vkEnumeratePhysicalDevices");
            }

            var eligible = new List<DeviceChoice>();
            for (int i = 0; i < handles.Length; i++)
            {
                if (TryReadDevice(handles[i], out DeviceChoice? choice) && choice is not null)
                    eligible.Add(choice);
            }

            _eligible = eligible.Count;
            if (eligible.Count == 0)
                throw new VulkanException("No Vulkan 1.2 compute device was found.");

            int index = _ordinal >= 0 ? _ordinal : Best(eligible);
            if ((uint)index >= (uint)eligible.Count)
                throw new VulkanException("Vulkan device index is out of range.");

            DeviceChoice chosen = eligible[index];
            _fp64 = QueryFloat64(chosen.Physical);
            try
            {
                CreateLogicalDevice(chosen, _fp64);
            }
            catch (VulkanException) when (_fp64)
            {
                if (_device != 0)
                {
                    VulkanNative.DestroyDevice(_device, 0);
                    _device = 0;
                }

                _fp64 = false;
                CreateLogicalDevice(chosen, false);
            }

            LoadMemoryTypes(chosen.Physical);
            CreateCommands(chosen.Family);
            CreateDescriptors();
            _dummy = Alloc(16);
            _tile = ChooseTile(chosen);
            _doubleTile = ChooseWideTile(chosen);
            _supportsDouble = _doubleTile > 0;
            _info = new VulkanDeviceInfo(
                chosen.Name,
                VendorName(chosen.Vendor),
                chosen.Vendor,
                chosen.Api,
                chosen.Driver,
                chosen.Type,
                chosen.LocalBytes,
                chosen.Shared,
                chosen.Invocations,
                _tile,
                _supportsDouble,
                _doubleTile);
            Volatile.Write(ref _state, 1);
        }
        catch
        {
            DestroyDevice();
            VulkanNative.DestroyInstance(_instance, 0);
            _instance = 0;
            throw;
        }
    }

    static bool TryReadDevice(IntPtr physical, out DeviceChoice? choice)
    {
        choice = null;
        var properties = new byte[4096];
        unsafe
        {
            fixed (byte* pointer = properties)
                VulkanNative.GetPhysicalDeviceProperties(physical, (IntPtr)pointer);
        }

        uint api = BitConverter.ToUInt32(properties, 0);
        if (!AtLeast12(api))
            return false;
        uint type = BitConverter.ToUInt32(properties, 16);
        if (type != 1 && type != 2)
            return false;
        if (!TryFamily(physical, out uint family))
            return false;

        // VkPhysicalDeviceLimits aligns to 8, so it starts at 296, not 292.
        uint shared = BitConverter.ToUInt32(properties, 512);
        uint groupCount = BitConverter.ToUInt32(properties, 516);
        uint invocations = BitConverter.ToUInt32(properties, 528);
        uint groupX = BitConverter.ToUInt32(properties, 532);
        int end = 0;
        while (end < 256 && properties[20 + end] != 0)
            end++;
        string name = Encoding.UTF8.GetString(properties, 20, end);
        ulong local = DeviceLocalBytes(physical);
        choice = new DeviceChoice
        {
            Physical = physical,
            Family = family,
            Type = (int)type,
            Name = name.Length == 0 ? "Vulkan device" : name,
            Api = api,
            Driver = BitConverter.ToUInt32(properties, 4),
            Vendor = BitConverter.ToUInt32(properties, 8),
            LocalBytes = local,
            Shared = shared,
            Invocations = invocations,
            GroupX = groupX,
            GroupCount = groupCount
        };
        return true;
    }

    static bool TryFamily(IntPtr physical, out uint family)
    {
        family = 0;
        uint count = 0;
        VulkanNative.GetPhysicalDeviceQueueFamilyProperties(physical, ref count, 0);
        if (count == 0)
            return false;
        var bytes = new byte[count * 24];
        unsafe
        {
            fixed (byte* pointer = bytes)
                VulkanNative.GetPhysicalDeviceQueueFamilyProperties(physical, ref count, (IntPtr)pointer);
        }

        for (uint i = 0; i < count; i++)
        {
            uint flags = BitConverter.ToUInt32(bytes, (int)i * 24);
            uint queues = BitConverter.ToUInt32(bytes, (int)i * 24 + 4);
            if (queues > 0 && (flags & VulkanNative.QueueCompute) != 0)
            {
                family = i;
                return true;
            }
        }

        return false;
    }

    static ulong DeviceLocalBytes(IntPtr physical)
    {
        var memory = new byte[1024];
        unsafe
        {
            fixed (byte* pointer = memory)
                VulkanNative.GetPhysicalDeviceMemoryProperties(physical, (IntPtr)pointer);
        }

        int heaps = BitConverter.ToInt32(memory, 260);
        if (heaps < 1 || heaps > 16)
            return 0;
        ulong local = 0;
        ulong largest = 0;
        for (int i = 0; i < heaps; i++)
        {
            ulong size = BitConverter.ToUInt64(memory, 264 + i * 16);
            uint flags = BitConverter.ToUInt32(memory, 264 + i * 16 + 8);
            if (size > largest)
                largest = size;
            if ((flags & VulkanNative.MemoryDeviceLocal) != 0)
                local += size;
        }

        return local == 0 ? largest : local;
    }

    static int Best(List<DeviceChoice> devices)
    {
        int best = 0;
        for (int i = 1; i < devices.Count; i++)
        {
            if (Score(devices[i]) > Score(devices[best]))
                best = i;
        }

        return best;
    }

    static ulong Score(DeviceChoice device)
        => (device.Type == 2 ? 1UL << 62 : 0UL) + device.LocalBytes;

    static bool QueryFloat64(IntPtr physical)
    {
        var features = new byte[256];
        unsafe
        {
            fixed (byte* pointer = features)
                VulkanNative.GetPhysicalDeviceFeatures(physical, (IntPtr)pointer);
        }

        return features.Length >= 160 && BitConverter.ToUInt32(features, 156) != 0;
    }

    static void CreateLogicalDevice(DeviceChoice chosen, bool float64)
    {
        float priority = 1f;
        var features = new byte[256];
        if (float64)
            features[156] = 1;
        unsafe
        {
            var queue = new VkDeviceQueueCreateInfo
            {
                sType = VulkanNative.StructureDeviceQueueCreateInfo,
                queueFamilyIndex = chosen.Family,
                queueCount = 1,
                pQueuePriorities = (IntPtr)(&priority)
            };
            fixed (byte* featurePointer = features)
            {
                var info = new VkDeviceCreateInfo
                {
                    sType = VulkanNative.StructureDeviceCreateInfo,
                    queueCreateInfoCount = 1,
                    pQueueCreateInfos = (IntPtr)(&queue),
                    pEnabledFeatures = float64 ? (IntPtr)featurePointer : 0
                };
                Check(VulkanNative.CreateDevice(chosen.Physical, in info, 0, out _device), "vkCreateDevice");
            }
        }

        VulkanNative.GetDeviceQueue(_device, chosen.Family, 0, out _queue);
        _maxGroups = chosen.GroupCount >= 128 && chosen.GroupCount <= 1_000_000_000
            ? (int)Math.Min(chosen.GroupCount, 4096)
            : 1024;
    }

    static void LoadMemoryTypes(IntPtr physical)
    {
        var memory = new byte[1024];
        unsafe
        {
            fixed (byte* pointer = memory)
                VulkanNative.GetPhysicalDeviceMemoryProperties(physical, (IntPtr)pointer);
        }

        _typeCount = BitConverter.ToInt32(memory, 0);
        if (_typeCount < 1 || _typeCount > 32)
            throw new VulkanException("Vulkan memory properties were not readable.");
        _typeFlags = new uint[_typeCount];
        for (int i = 0; i < _typeCount; i++)
            _typeFlags[i] = BitConverter.ToUInt32(memory, 4 + i * 8);
    }

    static void CreateCommands(uint family)
    {
        var pool = new VkCommandPoolCreateInfo
        {
            sType = VulkanNative.StructureCommandPoolCreateInfo,
            flags = VulkanNative.CommandPoolReset,
            queueFamilyIndex = family
        };
        Check(VulkanNative.CreateCommandPool(_device, in pool, 0, out _pool), "vkCreateCommandPool");
        var allocate = new VkCommandBufferAllocateInfo
        {
            sType = VulkanNative.StructureCommandBufferAllocateInfo,
            commandPool = _pool,
            commandBufferCount = 1
        };
        Check(VulkanNative.AllocateCommandBuffers(_device, in allocate, out _command), "vkAllocateCommandBuffers");
        var fence = new VkFenceCreateInfo { sType = VulkanNative.StructureFenceCreateInfo };
        Check(VulkanNative.CreateFence(_device, in fence, 0, out _fence), "vkCreateFence");
    }

    static void CreateDescriptors()
    {
        var bindings = new VkDescriptorSetLayoutBinding[BindingCount];
        for (int i = 0; i < BindingCount; i++)
        {
            bindings[i] = new VkDescriptorSetLayoutBinding
            {
                binding = (uint)i,
                descriptorType = VulkanNative.DescriptorStorage,
                descriptorCount = 1,
                stageFlags = VulkanNative.StageCompute
            };
        }

        unsafe
        {
            fixed (VkDescriptorSetLayoutBinding* pointer = bindings)
            {
                var layout = new VkDescriptorSetLayoutCreateInfo
                {
                    sType = VulkanNative.StructureDescriptorSetLayoutCreateInfo,
                    bindingCount = BindingCount,
                    pBindings = (IntPtr)pointer
                };
                Check(VulkanNative.CreateDescriptorSetLayout(_device, in layout, 0, out _setLayout), "vkCreateDescriptorSetLayout");
            }
        }

        var size = new VkDescriptorPoolSize { type = VulkanNative.DescriptorStorage, descriptorCount = BindingCount };
        unsafe
        {
            var pool = new VkDescriptorPoolCreateInfo
            {
                sType = VulkanNative.StructureDescriptorPoolCreateInfo,
                maxSets = 1,
                poolSizeCount = 1,
                pPoolSizes = (IntPtr)(&size)
            };
            Check(VulkanNative.CreateDescriptorPool(_device, in pool, 0, out _poolDescriptors), "vkCreateDescriptorPool");
            IntPtr setLayout = _setLayout;
            var allocate = new VkDescriptorSetAllocateInfo
            {
                sType = VulkanNative.StructureDescriptorSetAllocateInfo,
                descriptorPool = _poolDescriptors,
                descriptorSetCount = 1,
                pSetLayouts = (IntPtr)(&setLayout)
            };
            Check(VulkanNative.AllocateDescriptorSets(_device, in allocate, out _set), "vkAllocateDescriptorSets");
        }

        var range = new VkPushConstantRange { stageFlags = VulkanNative.StageCompute, offset = 0, size = 32 };
        unsafe
        {
            IntPtr setLayout = _setLayout;
            var info = new VkPipelineLayoutCreateInfo
            {
                sType = VulkanNative.StructurePipelineLayoutCreateInfo,
                setLayoutCount = 1,
                pSetLayouts = (IntPtr)(&setLayout),
                pushConstantRangeCount = 1,
                pPushConstantRanges = (IntPtr)(&range)
            };
            Check(VulkanNative.CreatePipelineLayout(_device, in info, 0, out _layout), "vkCreatePipelineLayout");
        }
    }

    static int ChooseTile(DeviceChoice chosen)
    {
        foreach (int tile in TileOptions)
        {
            uint local = (uint)(tile / 4);
            if (Sane(chosen.Shared, 1024, 1 << 22) && chosen.Shared < (uint)tile * 8u)
                continue;
            if (Sane(chosen.Invocations, 128, 4096) && chosen.Invocations < local)
                continue;
            if (Sane(chosen.GroupX, 128, 4096) && chosen.GroupX < local)
                continue;
            try
            {
                Pipeline("stockham" + tile.ToString());
                return tile;
            }
            catch (VulkanException)
            {
            }
        }

        throw new VulkanException("This device cannot create a compute FFT pipeline.");
    }

    static int ChooseWideTile(DeviceChoice chosen)
    {
        if (!_fp64)
            return 0;
        int[] tiles = [2048, 1024, 512, 256];
        foreach (int tile in tiles)
        {
            uint local = (uint)(tile / 4);
            if (Sane(chosen.Shared, 1024, 1 << 22) && chosen.Shared < (uint)tile * 16u)
                continue;
            if (Sane(chosen.Invocations, 128, 4096) && chosen.Invocations < local)
                continue;
            if (Sane(chosen.GroupX, 128, 4096) && chosen.GroupX < local)
                continue;
            try
            {
                Pipeline("stockham" + tile.ToString() + "_f64");
                return tile;
            }
            catch (VulkanException)
            {
            }
        }

        return 0;
    }

    static bool Sane(uint value, uint low, uint high) => value >= low && value <= high;

    static int FindType(uint bits, uint want, bool avoidHost)
    {
        for (int i = 0; i < _typeCount; i++)
        {
            if ((bits & (1u << i)) == 0)
                continue;
            uint flags = _typeFlags[i];
            if (want != 0 && (flags & want) != want)
                continue;
            if (avoidHost && (flags & VulkanNative.MemoryHostVisible) != 0)
                continue;
            return i;
        }

        return -1;
    }

    static void EnsureStaging(ulong bytes)
    {
        if (_stagingBytes >= bytes)
            return;
        if (_stagingBuffer != 0)
        {
            VulkanNative.DestroyBuffer(_device, _stagingBuffer, 0);
            VulkanNative.FreeMemory(_device, _stagingMemory, 0);
            _stagingBuffer = 0;
            _stagingMemory = 0;
            _stagingBytes = 0;
        }

        ulong size = Math.Max(bytes, 4096UL);
        var info = new VkBufferCreateInfo
        {
            sType = VulkanNative.StructureBufferCreateInfo,
            size = size,
            usage = VulkanNative.BufferTransferSrc | VulkanNative.BufferTransferDst
        };
        Check(VulkanNative.CreateBuffer(_device, in info, 0, out _stagingBuffer), "vkCreateBuffer");
        VulkanNative.GetBufferMemoryRequirements(_device, _stagingBuffer, out VkMemoryRequirements requirements);
        int type = FindType(requirements.memoryTypeBits, VulkanNative.MemoryHostVisible | VulkanNative.MemoryHostCoherent, avoidHost: false);
        if (type < 0)
            type = FindType(requirements.memoryTypeBits, VulkanNative.MemoryHostVisible, avoidHost: false);
        if (type < 0)
            throw new VulkanException("No host-visible memory for staging.");
        var allocate = new VkMemoryAllocateInfo
        {
            sType = VulkanNative.StructureMemoryAllocateInfo,
            allocationSize = requirements.size,
            memoryTypeIndex = (uint)type
        };
        int allocated = VulkanNative.AllocateMemory(_device, in allocate, 0, out _stagingMemory);
        if (allocated != 0)
        {
            VulkanNative.DestroyBuffer(_device, _stagingBuffer, 0);
            _stagingBuffer = 0;
            Check(allocated, "vkAllocateMemory");
        }

        int bound = VulkanNative.BindBufferMemory(_device, _stagingBuffer, _stagingMemory, 0);
        if (bound != 0)
        {
            VulkanNative.DestroyBuffer(_device, _stagingBuffer, 0);
            VulkanNative.FreeMemory(_device, _stagingMemory, 0);
            _stagingBuffer = 0;
            _stagingMemory = 0;
            Check(bound, "vkBindBufferMemory");
        }

        _stagingBytes = size;
        _stagingCoherent = (_typeFlags[type] & VulkanNative.MemoryHostCoherent) != 0;
    }

    static void FlushStaging()
    {
        var range = new VkMappedMemoryRange
        {
            sType = VulkanNative.StructureMappedMemoryRange,
            memory = _stagingMemory,
            offset = 0,
            size = VulkanNative.WholeSize
        };
        Check(VulkanNative.FlushMappedMemoryRanges(_device, 1, in range), "vkFlushMappedMemoryRanges");
    }

    static void EnsurePartial(ref Workspace work, int width)
    {
        if (work.Partial is not null && work.Partial.Length >= _maxGroups)
            return;
        Free(work.Partial);
        Free(work.PartialOther);
        work.Partial = Alloc(_maxGroups, width);
        work.PartialOther = Alloc(_maxGroups, width);
    }

    static void Begin()
    {
        if (_recording)
            return;
        Check(VulkanNative.ResetCommandBuffer(_command, 0), "vkResetCommandBuffer");
        var begin = new VkCommandBufferBeginInfo
        {
            sType = VulkanNative.StructureCommandBufferBeginInfo,
            flags = VulkanNative.CommandOneTime
        };
        Check(VulkanNative.BeginCommandBuffer(_command, in begin), "vkBeginCommandBuffer");
        _recording = true;
        _lastStage = 0;
    }

    static void Prepare(uint stage, uint access)
    {
        Begin();
        if (_lastStage == 0)
            return;
        var barrier = new VkMemoryBarrier
        {
            sType = VulkanNative.StructureMemoryBarrier,
            srcAccessMask = _lastAccess,
            dstAccessMask = access
        };
        VulkanNative.CmdPipelineBarrier(_command, _lastStage, stage, 0, 1, in barrier, 0, 0, 0, 0);
    }

    static void Wrote(uint stage, uint access)
    {
        _lastStage = stage;
        _lastAccess = access;
    }

    static void Submit()
    {
        if (!_recording)
            return;
        Check(VulkanNative.EndCommandBuffer(_command), "vkEndCommandBuffer");
        _recording = false;
        IntPtr command = _command;
        IntPtr fence = _fence;
        Check(VulkanNative.ResetFences(_device, 1, in fence), "vkResetFences");
        unsafe
        {
            var submit = new VkSubmitInfo
            {
                sType = VulkanNative.StructureSubmitInfo,
                commandBufferCount = 1,
                pCommandBuffers = (IntPtr)(&command)
            };
            Check(VulkanNative.QueueSubmit(_queue, 1, in submit, fence), "vkQueueSubmit");
        }

        int waited = VulkanNative.WaitForFences(_device, 1, in fence, 1, SubmitTimeout);
        if (waited == VulkanNative.Timeout)
        {
            _broken = true;
            _reason = "Vulkan command timed out.";
            Volatile.Write(ref _state, -1);
            throw new VulkanException(_reason);
        }

        Check(waited, "vkWaitForFences");
    }

    static void Bind(PushConstants push, GpuBuffer[] buffers)
    {
        var infos = new VkDescriptorBufferInfo[BindingCount];
        var writes = new VkWriteDescriptorSet[BindingCount];
        unsafe
        {
            fixed (VkDescriptorBufferInfo* infoPointer = infos)
            {
                for (int i = 0; i < BindingCount; i++)
                {
                    GpuBuffer source = i < buffers.Length && buffers[i] is not null ? buffers[i]! : _dummy!;
                    infos[i] = new VkDescriptorBufferInfo
                    {
                        buffer = source.Buffer,
                        offset = 0,
                        range = VulkanNative.WholeSize
                    };
                    writes[i] = new VkWriteDescriptorSet
                    {
                        sType = VulkanNative.StructureWriteDescriptorSet,
                        dstSet = _set,
                        dstBinding = (uint)i,
                        descriptorCount = 1,
                        descriptorType = VulkanNative.DescriptorStorage,
                        pBufferInfo = (IntPtr)(infoPointer + i)
                    };
                }

                fixed (VkWriteDescriptorSet* writePointer = writes)
                    VulkanNative.UpdateDescriptorSets(_device, BindingCount, (IntPtr)writePointer, 0, 0);
            }
        }

        IntPtr set = _set;
        VulkanNative.CmdBindDescriptorSets(_command, VulkanNative.BindPointCompute, _layout, 0, 1, in set, 0, 0);
        VulkanNative.CmdPushConstants(_command, _layout, VulkanNative.StageCompute, 0, 32, in push);
    }

    static IntPtr Pipeline(string name)
    {
        if (Pipelines.TryGetValue(name, out IntPtr existing))
            return existing;
        byte[] code = Load(name);
        IntPtr module = 0;
        unsafe
        {
            fixed (byte* pointer = code)
            {
                var info = new VkShaderModuleCreateInfo
                {
                    sType = VulkanNative.StructureShaderModuleCreateInfo,
                    codeSize = (nuint)code.Length,
                    pCode = (IntPtr)pointer
                };
                Check(VulkanNative.CreateShaderModule(_device, in info, 0, out module), "vkCreateShaderModule");
            }

            byte* entry = stackalloc byte[5];
            entry[0] = (byte)'m';
            entry[1] = (byte)'a';
            entry[2] = (byte)'i';
            entry[3] = (byte)'n';
            entry[4] = 0;
            var stage = new VkPipelineShaderStageCreateInfo
            {
                sType = VulkanNative.StructurePipelineShaderStageCreateInfo,
                stage = VulkanNative.StageCompute,
                module = module,
                pName = (IntPtr)entry
            };
            var pipelineInfo = new VkComputePipelineCreateInfo
            {
                sType = VulkanNative.StructureComputePipelineCreateInfo,
                stage = stage,
                layout = _layout,
                basePipelineIndex = -1
            };
            int created = VulkanNative.CreateComputePipelines(_device, 0, 1, in pipelineInfo, 0, out IntPtr pipeline);
            if (created != 0)
            {
                VulkanNative.DestroyShaderModule(_device, module, 0);
                throw new VulkanException("Pipeline " + name + " was rejected.", created);
            }

            Modules.Add(name, module);
            Pipelines.Add(name, pipeline);
            return pipeline;
        }
    }

    static byte[] Load(string name)
    {
        string resource = "Vorcyc.Mathematics.Extensions.Vulkan.Kernels." + name + ".spv";
        using Stream? stream = typeof(Session).Assembly.GetManifestResourceStream(resource);
        if (stream is null)
            throw new VulkanException("Missing embedded shader " + resource + ".");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    static void DestroyDevice()
    {
        if (_device == 0)
            return;
        if (_stagingBuffer != 0)
        {
            VulkanNative.DestroyBuffer(_device, _stagingBuffer, 0);
            VulkanNative.FreeMemory(_device, _stagingMemory, 0);
        }

        if (_fence != 0)
            VulkanNative.DestroyFence(_device, _fence, 0);
        if (_pool != 0)
            VulkanNative.DestroyCommandPool(_device, _pool, 0);
        if (_layout != 0)
            VulkanNative.DestroyPipelineLayout(_device, _layout, 0);
        if (_poolDescriptors != 0)
            VulkanNative.DestroyDescriptorPool(_device, _poolDescriptors, 0);
        if (_setLayout != 0)
            VulkanNative.DestroyDescriptorSetLayout(_device, _setLayout, 0);
        VulkanNative.DestroyDevice(_device, 0);
        _device = 0;
    }

    static void Check(int result, string action)
    {
        if (result == 0)
            return;
        bool memory = result == VulkanNative.DeviceOutOfMemory || result == VulkanNative.HostOutOfMemory;
        string message = memory
            ? action + " ran out of memory."
            : action + " failed (" + result.ToString() + ").";
        throw new VulkanException(message, result);
    }

    static bool AtLeast12(uint api)
    {
        uint major = api >> 22;
        uint minor = (api >> 12) & 0x3ff;
        return major > 1 || (major == 1 && minor >= 2);
    }

    static string VendorName(uint vendor) => vendor switch
    {
        0x1002 => "AMD",
        0x10DE => "NVIDIA",
        0x8086 => "Intel",
        0x1ED5 => "Moore Threads",
        _ => "0x" + vendor.ToString("X4")
    };

    sealed class DeviceChoice
    {
        public IntPtr Physical;
        public uint Family;
        public int Type;
        public string Name = "";
        public uint Api;
        public uint Driver;
        public uint Vendor;
        public ulong LocalBytes;
        public uint Shared;
        public uint Invocations;
        public uint GroupX;
        public uint GroupCount;
    }
}
