using System.Runtime.InteropServices;

namespace Vorcyc.Mathematics.Extensions.Vulkan.Interop;

internal static partial class VulkanNative
{
    internal const uint Api12 = (1u << 22) | (2u << 12);
    internal const uint StructureApplicationInfo = 0;
    internal const uint StructureInstanceCreateInfo = 1;
    internal const uint StructureDeviceQueueCreateInfo = 2;
    internal const uint StructureDeviceCreateInfo = 3;
    internal const uint StructureSubmitInfo = 4;
    internal const uint StructureMemoryAllocateInfo = 5;
    internal const uint StructureMappedMemoryRange = 6;
    internal const uint StructureFenceCreateInfo = 8;
    internal const uint StructureBufferCreateInfo = 12;
    internal const uint StructureShaderModuleCreateInfo = 16;
    internal const uint StructurePipelineShaderStageCreateInfo = 18;
    internal const uint StructureComputePipelineCreateInfo = 29;
    internal const uint StructurePipelineLayoutCreateInfo = 30;
    internal const uint StructureDescriptorSetLayoutCreateInfo = 32;
    internal const uint StructureDescriptorPoolCreateInfo = 33;
    internal const uint StructureDescriptorSetAllocateInfo = 34;
    internal const uint StructureWriteDescriptorSet = 35;
    internal const uint StructureCommandPoolCreateInfo = 39;
    internal const uint StructureCommandBufferAllocateInfo = 40;
    internal const uint StructureCommandBufferBeginInfo = 42;
    internal const uint StructureMemoryBarrier = 46;

    internal const uint QueueCompute = 0x2;
    internal const uint BufferTransferSrc = 0x1;
    internal const uint BufferTransferDst = 0x2;
    internal const uint BufferStorage = 0x20;
    internal const uint MemoryDeviceLocal = 0x1;
    internal const uint MemoryHostVisible = 0x2;
    internal const uint MemoryHostCoherent = 0x4;
    internal const uint DescriptorStorage = 7;
    internal const uint StageCompute = 0x00000020;
    internal const uint PipelineCompute = 0x00000800;
    internal const uint PipelineTransfer = 0x00001000;
    internal const uint AccessShaderRead = 0x00000020;
    internal const uint AccessShaderWrite = 0x00000040;
    internal const uint AccessTransferRead = 0x00000800;
    internal const uint AccessTransferWrite = 0x00001000;
    internal const uint BindPointCompute = 1;
    internal const uint CommandPoolReset = 0x2;
    internal const uint CommandOneTime = 0x1;
    internal const int Timeout = 2;
    internal const int DeviceLost = -4;
    internal const int HostOutOfMemory = -1;
    internal const int DeviceOutOfMemory = -2;
    internal const ulong WholeSize = ulong.MaxValue;

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateInstance")]
    internal static partial int CreateInstance(in VkInstanceCreateInfo info, IntPtr allocator, out IntPtr instance);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyInstance")]
    internal static partial void DestroyInstance(IntPtr instance, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkEnumeratePhysicalDevices")]
    internal static partial int EnumeratePhysicalDevices(IntPtr instance, ref uint count, IntPtr devices);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetPhysicalDeviceProperties")]
    internal static partial void GetPhysicalDeviceProperties(IntPtr physical, IntPtr properties);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetPhysicalDeviceFeatures")]
    internal static partial void GetPhysicalDeviceFeatures(IntPtr physical, IntPtr features);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetPhysicalDeviceMemoryProperties")]
    internal static partial void GetPhysicalDeviceMemoryProperties(IntPtr physical, IntPtr properties);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetPhysicalDeviceQueueFamilyProperties")]
    internal static partial void GetPhysicalDeviceQueueFamilyProperties(IntPtr physical, ref uint count, IntPtr properties);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateDevice")]
    internal static partial int CreateDevice(IntPtr physical, in VkDeviceCreateInfo info, IntPtr allocator, out IntPtr device);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyDevice")]
    internal static partial void DestroyDevice(IntPtr device, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetDeviceQueue")]
    internal static partial void GetDeviceQueue(IntPtr device, uint family, uint index, out IntPtr queue);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateBuffer")]
    internal static partial int CreateBuffer(IntPtr device, in VkBufferCreateInfo info, IntPtr allocator, out IntPtr buffer);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyBuffer")]
    internal static partial void DestroyBuffer(IntPtr device, IntPtr buffer, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkGetBufferMemoryRequirements")]
    internal static partial void GetBufferMemoryRequirements(IntPtr device, IntPtr buffer, out VkMemoryRequirements requirements);

    [LibraryImport("vulkan-1", EntryPoint = "vkAllocateMemory")]
    internal static partial int AllocateMemory(IntPtr device, in VkMemoryAllocateInfo info, IntPtr allocator, out IntPtr memory);

    [LibraryImport("vulkan-1", EntryPoint = "vkFreeMemory")]
    internal static partial void FreeMemory(IntPtr device, IntPtr memory, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkBindBufferMemory")]
    internal static partial int BindBufferMemory(IntPtr device, IntPtr buffer, IntPtr memory, ulong offset);

    [LibraryImport("vulkan-1", EntryPoint = "vkMapMemory")]
    internal static partial int MapMemory(IntPtr device, IntPtr memory, ulong offset, ulong size, uint flags, out IntPtr data);

    [LibraryImport("vulkan-1", EntryPoint = "vkUnmapMemory")]
    internal static partial void UnmapMemory(IntPtr device, IntPtr memory);

    [LibraryImport("vulkan-1", EntryPoint = "vkFlushMappedMemoryRanges")]
    internal static partial int FlushMappedMemoryRanges(IntPtr device, uint count, in VkMappedMemoryRange range);

    [LibraryImport("vulkan-1", EntryPoint = "vkInvalidateMappedMemoryRanges")]
    internal static partial int InvalidateMappedMemoryRanges(IntPtr device, uint count, in VkMappedMemoryRange range);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateCommandPool")]
    internal static partial int CreateCommandPool(IntPtr device, in VkCommandPoolCreateInfo info, IntPtr allocator, out IntPtr pool);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyCommandPool")]
    internal static partial void DestroyCommandPool(IntPtr device, IntPtr pool, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkAllocateCommandBuffers")]
    internal static partial int AllocateCommandBuffers(IntPtr device, in VkCommandBufferAllocateInfo info, out IntPtr command);

    [LibraryImport("vulkan-1", EntryPoint = "vkBeginCommandBuffer")]
    internal static partial int BeginCommandBuffer(IntPtr command, in VkCommandBufferBeginInfo info);

    [LibraryImport("vulkan-1", EntryPoint = "vkEndCommandBuffer")]
    internal static partial int EndCommandBuffer(IntPtr command);

    [LibraryImport("vulkan-1", EntryPoint = "vkResetCommandBuffer")]
    internal static partial int ResetCommandBuffer(IntPtr command, uint flags);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdCopyBuffer")]
    internal static partial void CmdCopyBuffer(IntPtr command, IntPtr source, IntPtr destination, uint regionCount, in VkBufferCopy region);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdFillBuffer")]
    internal static partial void CmdFillBuffer(IntPtr command, IntPtr buffer, ulong offset, ulong size, uint data);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdPipelineBarrier")]
    internal static partial void CmdPipelineBarrier(
        IntPtr command, uint srcStage, uint dstStage, uint dependency,
        uint memoryBarrierCount, in VkMemoryBarrier barrier,
        uint bufferBarrierCount, IntPtr bufferBarriers,
        uint imageBarrierCount, IntPtr imageBarriers);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdBindPipeline")]
    internal static partial void CmdBindPipeline(IntPtr command, uint bindPoint, IntPtr pipeline);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdBindDescriptorSets")]
    internal static partial void CmdBindDescriptorSets(
        IntPtr command, uint bindPoint, IntPtr layout, uint firstSet,
        uint setCount, in IntPtr set, uint dynamicOffsetCount, IntPtr dynamicOffsets);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdPushConstants")]
    internal static partial void CmdPushConstants(IntPtr command, IntPtr layout, uint stage, uint offset, uint size, in PushConstants values);

    [LibraryImport("vulkan-1", EntryPoint = "vkCmdDispatch")]
    internal static partial void CmdDispatch(IntPtr command, uint x, uint y, uint z);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateFence")]
    internal static partial int CreateFence(IntPtr device, in VkFenceCreateInfo info, IntPtr allocator, out IntPtr fence);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyFence")]
    internal static partial void DestroyFence(IntPtr device, IntPtr fence, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkResetFences")]
    internal static partial int ResetFences(IntPtr device, uint count, in IntPtr fence);

    [LibraryImport("vulkan-1", EntryPoint = "vkQueueSubmit")]
    internal static partial int QueueSubmit(IntPtr queue, uint count, in VkSubmitInfo info, IntPtr fence);

    [LibraryImport("vulkan-1", EntryPoint = "vkWaitForFences")]
    internal static partial int WaitForFences(IntPtr device, uint count, in IntPtr fence, uint waitAll, ulong timeout);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateShaderModule")]
    internal static partial int CreateShaderModule(IntPtr device, in VkShaderModuleCreateInfo info, IntPtr allocator, out IntPtr module);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyShaderModule")]
    internal static partial void DestroyShaderModule(IntPtr device, IntPtr module, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreatePipelineLayout")]
    internal static partial int CreatePipelineLayout(IntPtr device, in VkPipelineLayoutCreateInfo info, IntPtr allocator, out IntPtr layout);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyPipelineLayout")]
    internal static partial void DestroyPipelineLayout(IntPtr device, IntPtr layout, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateComputePipelines")]
    internal static partial int CreateComputePipelines(IntPtr device, IntPtr cache, uint count, in VkComputePipelineCreateInfo info, IntPtr allocator, out IntPtr pipeline);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyPipeline")]
    internal static partial void DestroyPipeline(IntPtr device, IntPtr pipeline, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateDescriptorSetLayout")]
    internal static partial int CreateDescriptorSetLayout(IntPtr device, in VkDescriptorSetLayoutCreateInfo info, IntPtr allocator, out IntPtr layout);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyDescriptorSetLayout")]
    internal static partial void DestroyDescriptorSetLayout(IntPtr device, IntPtr layout, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkCreateDescriptorPool")]
    internal static partial int CreateDescriptorPool(IntPtr device, in VkDescriptorPoolCreateInfo info, IntPtr allocator, out IntPtr pool);

    [LibraryImport("vulkan-1", EntryPoint = "vkDestroyDescriptorPool")]
    internal static partial void DestroyDescriptorPool(IntPtr device, IntPtr pool, IntPtr allocator);

    [LibraryImport("vulkan-1", EntryPoint = "vkAllocateDescriptorSets")]
    internal static partial int AllocateDescriptorSets(IntPtr device, in VkDescriptorSetAllocateInfo info, out IntPtr set);

    [LibraryImport("vulkan-1", EntryPoint = "vkUpdateDescriptorSets")]
    internal static partial void UpdateDescriptorSets(IntPtr device, uint writeCount, IntPtr writes, uint copyCount, IntPtr copies);
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkApplicationInfo
{
    public uint sType;
    public IntPtr pNext;
    public IntPtr pApplicationName;
    public uint applicationVersion;
    public IntPtr pEngineName;
    public uint engineVersion;
    public uint apiVersion;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkInstanceCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public IntPtr pApplicationInfo;
    public uint enabledLayerCount;
    public IntPtr ppEnabledLayerNames;
    public uint enabledExtensionCount;
    public IntPtr ppEnabledExtensionNames;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDeviceQueueCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint queueFamilyIndex;
    public uint queueCount;
    public IntPtr pQueuePriorities;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDeviceCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint queueCreateInfoCount;
    public IntPtr pQueueCreateInfos;
    public uint enabledLayerCount;
    public IntPtr ppEnabledLayerNames;
    public uint enabledExtensionCount;
    public IntPtr ppEnabledExtensionNames;
    public IntPtr pEnabledFeatures;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkBufferCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public ulong size;
    public uint usage;
    public uint sharingMode;
    public uint queueFamilyIndexCount;
    public IntPtr pQueueFamilyIndices;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkMemoryRequirements
{
    public ulong size;
    public ulong alignment;
    public uint memoryTypeBits;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkMemoryAllocateInfo
{
    public uint sType;
    public IntPtr pNext;
    public ulong allocationSize;
    public uint memoryTypeIndex;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkMappedMemoryRange
{
    public uint sType;
    public IntPtr pNext;
    public IntPtr memory;
    public ulong offset;
    public ulong size;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkCommandPoolCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint queueFamilyIndex;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkCommandBufferAllocateInfo
{
    public uint sType;
    public IntPtr pNext;
    public IntPtr commandPool;
    public uint level;
    public uint commandBufferCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkCommandBufferBeginInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public IntPtr pInheritanceInfo;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkBufferCopy
{
    public ulong srcOffset;
    public ulong dstOffset;
    public ulong size;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkMemoryBarrier
{
    public uint sType;
    public IntPtr pNext;
    public uint srcAccessMask;
    public uint dstAccessMask;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkFenceCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkSubmitInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint waitSemaphoreCount;
    public IntPtr pWaitSemaphores;
    public IntPtr pWaitDstStageMask;
    public uint commandBufferCount;
    public IntPtr pCommandBuffers;
    public uint signalSemaphoreCount;
    public IntPtr pSignalSemaphores;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkShaderModuleCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public nuint codeSize;
    public IntPtr pCode;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkPipelineShaderStageCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint stage;
    public IntPtr module;
    public IntPtr pName;
    public IntPtr pSpecializationInfo;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkComputePipelineCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public VkPipelineShaderStageCreateInfo stage;
    public IntPtr layout;
    public IntPtr basePipelineHandle;
    public int basePipelineIndex;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkPushConstantRange
{
    public uint stageFlags;
    public uint offset;
    public uint size;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkPipelineLayoutCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint setLayoutCount;
    public IntPtr pSetLayouts;
    public uint pushConstantRangeCount;
    public IntPtr pPushConstantRanges;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorSetLayoutBinding
{
    public uint binding;
    public uint descriptorType;
    public uint descriptorCount;
    public uint stageFlags;
    public IntPtr pImmutableSamplers;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorSetLayoutCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint bindingCount;
    public IntPtr pBindings;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorPoolSize
{
    public uint type;
    public uint descriptorCount;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorPoolCreateInfo
{
    public uint sType;
    public IntPtr pNext;
    public uint flags;
    public uint maxSets;
    public uint poolSizeCount;
    public IntPtr pPoolSizes;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorSetAllocateInfo
{
    public uint sType;
    public IntPtr pNext;
    public IntPtr descriptorPool;
    public uint descriptorSetCount;
    public IntPtr pSetLayouts;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkDescriptorBufferInfo
{
    public IntPtr buffer;
    public ulong offset;
    public ulong range;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct VkWriteDescriptorSet
{
    public uint sType;
    public IntPtr pNext;
    public IntPtr dstSet;
    public uint dstBinding;
    public uint dstArrayElement;
    public uint descriptorCount;
    public uint descriptorType;
    public IntPtr pImageInfo;
    public IntPtr pBufferInfo;
    public IntPtr pTexelBufferView;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct PushConstants
{
    public uint A;
    public uint B;
    public uint C;
    public uint D;
    public uint E;
    public uint F;
    public uint G;
    public uint H;
}
