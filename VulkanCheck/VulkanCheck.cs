// VulkanCheck - decides whether the PC can run DXVK 3.2, and (with --dxvk2) whether it can run DXVK 2.7.1 instead.
// Built as a 32-bit exe on purpose: BF1942 is 32-bit, so the 32-bit Vulkan loader
// (SysWOW64\vulkan-1.dll) is the one DXVK will actually use.
//
// The checks mirror DXVK's own adapter check, DxvkDeviceCapabilities::checkDeviceCompatibility() and the
// required (true) entries of getFeatureList() in src/dxvk/dxvk_device_info.cpp, of each version:
//   * the device reports Vulkan 1.3 or higher (DxvkVulkanApiVersion is VK_API_VERSION_1_3 in both 2.7.1 and 3.2)
//   * a queue family with both graphics and compute
//   * the required extensions, advertised by exactly these names (DXVK uses VK_EXT_robustness2, not the KHR alias)
//   * the required feature bits, read with vkGetPhysicalDeviceFeatures2 (an extension's feature struct is only
//     chained, and its features only count, when the extension is advertised - as DXVK's chainFeature does)
//   * at least 256 bytes of push constants (limits.maxPushConstantsSize). 3.2 skips this check only when it uses
//     the descriptor heap, which BF1942's dxvk.conf turns off (dxvk.enableDescriptorHeap = False)
// A CPU renderer (SwiftShader, llvmpipe) never counts.
//
// Exit code 0 = DXVK 3.2 supported, 1 = not supported (use dgVoodoo2), 2 = unexpected error.
// With --dxvk2: also 10 = DXVK 3.2 not supported, but DXVK 2.7.1 is. Without it a PC that can only run 2.7.1
// gives 1, so a program that doesn't know about 2.7.1 picks dgVoodoo2 for it. 10, not 3: a process that ends in
// abort() (a crashing driver or Vulkan layer) exits with 3 on Windows, and that must count as a failed check.
// Human readable details are printed to stdout for the installer to show / log.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

static class VulkanCheck
{
    [StructLayout(LayoutKind.Sequential)]
    struct VkApplicationInfo
    {
        public int sType;
        public IntPtr pNext;
        public IntPtr pApplicationName;
        public uint applicationVersion;
        public IntPtr pEngineName;
        public uint engineVersion;
        public uint apiVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct VkInstanceCreateInfo
    {
        public int sType;
        public IntPtr pNext;
        public uint flags;
        public IntPtr pApplicationInfo;
        public uint enabledLayerCount;
        public IntPtr ppEnabledLayerNames;
        public uint enabledExtensionCount;
        public IntPtr ppEnabledExtensionNames;
    }

    const int VK_STRUCTURE_TYPE_APPLICATION_INFO = 0;
    const int VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO = 1;
    const int VK_SUCCESS = 0;
    const uint VK_API_VERSION_1_3 = (1u << 22) | (3u << 12);
    const uint VK_QUEUE_GRAPHICS_BIT = 1, VK_QUEUE_COMPUTE_BIT = 2;
    const int VK_PHYSICAL_DEVICE_TYPE_CPU = 4;

    // sType values of the feature structs (vulkan_core.h)
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2 = 1000059000;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES = 49;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES = 51;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES = 53;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ROBUSTNESS_2_FEATURES_EXT = 1000286000;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_5_FEATURES = 1000470000;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_6_FEATURES = 1000545000;
    const int VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLIP_ENABLE_FEATURES_EXT = 1000102000;

    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int vkCreateInstance(ref VkInstanceCreateInfo info, IntPtr allocator, out IntPtr instance);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern void vkDestroyInstance(IntPtr instance, IntPtr allocator);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int vkEnumeratePhysicalDevices(IntPtr instance, ref uint count, IntPtr[] devices);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern void vkGetPhysicalDeviceProperties(IntPtr device, byte[] properties);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern void vkGetPhysicalDeviceFeatures(IntPtr device, byte[] features);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern void vkGetPhysicalDeviceFeatures2(IntPtr device, IntPtr features);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern void vkGetPhysicalDeviceQueueFamilyProperties(IntPtr device, ref uint count, byte[] properties);
    [DllImport("vulkan-1.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int vkEnumerateDeviceExtensionProperties(IntPtr device, IntPtr layerName, ref uint count, byte[] properties);

    // ---- The feature structs: sType, pNext, then VkBool32 fields (4 bytes each) in the order of vulkan_core.h ----

    // Where the first VkBool32 of a feature struct is: after sType and pNext (8 bytes on 32-bit, 16 on 64-bit)
    static readonly int Header = IntPtr.Size == 8 ? 16 : 8;

    // VkPhysicalDeviceFeatures: 55 VkBool32, in VkPhysicalDeviceFeatures2 after sType and pNext
    static readonly string[] CoreFields = {
        "robustBufferAccess", "fullDrawIndexUint32", "imageCubeArray", "independentBlend", "geometryShader",
        "tessellationShader", "sampleRateShading", "dualSrcBlend", "logicOp", "multiDrawIndirect",
        "drawIndirectFirstInstance", "depthClamp", "depthBiasClamp", "fillModeNonSolid", "depthBounds", "wideLines",
        "largePoints", "alphaToOne", "multiViewport", "samplerAnisotropy", "textureCompressionETC2",
        "textureCompressionASTC_LDR", "textureCompressionBC", "occlusionQueryPrecise", "pipelineStatisticsQuery",
        "vertexPipelineStoresAndAtomics", "fragmentStoresAndAtomics", "shaderTessellationAndGeometryPointSize",
        "shaderImageGatherExtended", "shaderStorageImageExtendedFormats", "shaderStorageImageMultisample",
        "shaderStorageImageReadWithoutFormat", "shaderStorageImageWriteWithoutFormat",
        "shaderUniformBufferArrayDynamicIndexing", "shaderSampledImageArrayDynamicIndexing",
        "shaderStorageBufferArrayDynamicIndexing", "shaderStorageImageArrayDynamicIndexing", "shaderClipDistance",
        "shaderCullDistance", "shaderFloat64", "shaderInt64", "shaderInt16", "shaderResourceResidency",
        "shaderResourceMinLod", "sparseBinding", "sparseResidencyBuffer", "sparseResidencyImage2D",
        "sparseResidencyImage3D", "sparseResidency2Samples", "sparseResidency4Samples", "sparseResidency8Samples",
        "sparseResidency16Samples", "sparseResidencyAliased", "variableMultisampleRate", "inheritedQueries" };

    static readonly string[] Vk11Fields = {
        "storageBuffer16BitAccess", "uniformAndStorageBuffer16BitAccess", "storagePushConstant16",
        "storageInputOutput16", "multiview", "multiviewGeometryShader", "multiviewTessellationShader",
        "variablePointersStorageBuffer", "variablePointers", "protectedMemory", "samplerYcbcrConversion",
        "shaderDrawParameters" };

    static readonly string[] Vk12Fields = {
        "samplerMirrorClampToEdge", "drawIndirectCount", "storageBuffer8BitAccess", "uniformAndStorageBuffer8BitAccess",
        "storagePushConstant8", "shaderBufferInt64Atomics", "shaderSharedInt64Atomics", "shaderFloat16", "shaderInt8",
        "descriptorIndexing", "shaderInputAttachmentArrayDynamicIndexing",
        "shaderUniformTexelBufferArrayDynamicIndexing", "shaderStorageTexelBufferArrayDynamicIndexing",
        "shaderUniformBufferArrayNonUniformIndexing", "shaderSampledImageArrayNonUniformIndexing",
        "shaderStorageBufferArrayNonUniformIndexing", "shaderStorageImageArrayNonUniformIndexing",
        "shaderInputAttachmentArrayNonUniformIndexing", "shaderUniformTexelBufferArrayNonUniformIndexing",
        "shaderStorageTexelBufferArrayNonUniformIndexing", "descriptorBindingUniformBufferUpdateAfterBind",
        "descriptorBindingSampledImageUpdateAfterBind", "descriptorBindingStorageImageUpdateAfterBind",
        "descriptorBindingStorageBufferUpdateAfterBind", "descriptorBindingUniformTexelBufferUpdateAfterBind",
        "descriptorBindingStorageTexelBufferUpdateAfterBind", "descriptorBindingUpdateUnusedWhilePending",
        "descriptorBindingPartiallyBound", "descriptorBindingVariableDescriptorCount", "runtimeDescriptorArray",
        "samplerFilterMinmax", "scalarBlockLayout", "imagelessFramebuffer", "uniformBufferStandardLayout",
        "shaderSubgroupExtendedTypes", "separateDepthStencilLayouts", "hostQueryReset", "timelineSemaphore",
        "bufferDeviceAddress", "bufferDeviceAddressCaptureReplay", "bufferDeviceAddressMultiDevice",
        "vulkanMemoryModel", "vulkanMemoryModelDeviceScope", "vulkanMemoryModelAvailabilityVisibilityChains",
        "shaderOutputViewportIndex", "shaderOutputLayer", "subgroupBroadcastDynamicId" };

    static readonly string[] Vk13Fields = {
        "robustImageAccess", "inlineUniformBlock", "descriptorBindingInlineUniformBlockUpdateAfterBind",
        "pipelineCreationCacheControl", "privateData", "shaderDemoteToHelperInvocation", "shaderTerminateInvocation",
        "subgroupSizeControl", "computeFullSubgroups", "synchronization2", "textureCompressionASTC_HDR",
        "shaderZeroInitializeWorkgroupMemory", "dynamicRendering", "shaderIntegerDotProduct", "maintenance4" };

    // A feature struct: its sType, its VkBool32 fields, and the extension that has to be advertised for it (null: core)
    sealed class FeatureStruct
    {
        public readonly string Extension;
        public readonly int SType;
        public readonly string[] Fields;
        public FeatureStruct(int sType, string extension, params string[] fields)
        {
            SType = sType; Extension = extension; Fields = fields;
        }
        public int Size => Header + 4 * Fields.Length;
        public int Offset(string field)
        {
            int i = Array.IndexOf(Fields, field);
            if (i < 0) throw new InvalidOperationException("Unknown feature " + field);
            return Header + 4 * i;
        }
    }

    static readonly FeatureStruct Vk11 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES, null, Vk11Fields);
    static readonly FeatureStruct Vk12 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES, null, Vk12Fields);
    static readonly FeatureStruct Vk13 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES, null, Vk13Fields);
    static readonly FeatureStruct Robustness2 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ROBUSTNESS_2_FEATURES_EXT,
        "VK_EXT_robustness2", "robustBufferAccess2", "robustImageAccess2", "nullDescriptor");
    static readonly FeatureStruct Maintenance5 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_5_FEATURES,
        "VK_KHR_maintenance5", "maintenance5");
    static readonly FeatureStruct Maintenance6 = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_6_FEATURES,
        "VK_KHR_maintenance6", "maintenance6");
    static readonly FeatureStruct DepthClipEnable = new(VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLIP_ENABLE_FEATURES_EXT,
        "VK_EXT_depth_clip_enable", "depthClipEnable");
    static readonly FeatureStruct[] Chained = { Vk11, Vk12, Vk13, Robustness2, Maintenance5, Maintenance6, DepthClipEnable };

    // ---- What each DXVK version requires: the entries with require = true in its getFeatureList() ----

    sealed class Requirements
    {
        public string Name;
        public string[] Extensions;                                   // extensions without a feature (ENABLE_EXT)
        public string[] Core;                                         // VkPhysicalDeviceFeatures
        public (FeatureStruct Struct, string Field)[] Features;       // Vulkan 1.1 - 1.3 and extension features
    }

    static readonly Requirements Dxvk32 = new()
    {
        Name = "DXVK 3.2",
        Extensions = new[] { "VK_KHR_load_store_op_none", "VK_KHR_swapchain" },
        Core = new[] {
            "depthBiasClamp", "depthClamp", "dualSrcBlend", "fillModeNonSolid", "fragmentStoresAndAtomics",
            "fullDrawIndexUint32", "geometryShader", "imageCubeArray", "independentBlend", "multiDrawIndirect",
            "multiViewport", "occlusionQueryPrecise", "robustBufferAccess", "sampleRateShading", "samplerAnisotropy",
            "shaderClipDistance", "shaderCullDistance", "shaderImageGatherExtended", "shaderInt16", "shaderInt64",
            "shaderSampledImageArrayDynamicIndexing", "textureCompressionBC" },
        Features = new[] {
            (Vk11, "shaderDrawParameters"), (Vk11, "storageBuffer16BitAccess"),
            (Vk12, "bufferDeviceAddress"), (Vk12, "descriptorIndexing"), (Vk12, "storageBuffer8BitAccess"),
            (Vk12, "descriptorBindingSampledImageUpdateAfterBind"), (Vk12, "descriptorBindingUpdateUnusedWhilePending"),
            (Vk12, "descriptorBindingPartiallyBound"), (Vk12, "hostQueryReset"), (Vk12, "runtimeDescriptorArray"),
            (Vk12, "samplerMirrorClampToEdge"), (Vk12, "scalarBlockLayout"), (Vk12, "shaderInt8"),
            (Vk12, "timelineSemaphore"), (Vk12, "uniformBufferStandardLayout"), (Vk12, "vulkanMemoryModel"),
            (Vk13, "inlineUniformBlock"), (Vk13, "computeFullSubgroups"), (Vk13, "dynamicRendering"),
            (Vk13, "maintenance4"), (Vk13, "shaderDemoteToHelperInvocation"), (Vk13, "shaderZeroInitializeWorkgroupMemory"),
            (Vk13, "subgroupSizeControl"), (Vk13, "synchronization2"),
            (DepthClipEnable, "depthClipEnable"),
            (Robustness2, "robustBufferAccess2"), (Robustness2, "nullDescriptor"),
            (Maintenance5, "maintenance5"), (Maintenance6, "maintenance6") },
    };

    static readonly Requirements Dxvk271 = new()
    {
        Name = "DXVK 2.7.1",
        Extensions = new[] { "VK_KHR_pipeline_library", "VK_KHR_swapchain" },
        Core = new[] {
            "depthBiasClamp", "depthClamp", "dualSrcBlend", "fillModeNonSolid", "fullDrawIndexUint32", "geometryShader",
            "imageCubeArray", "independentBlend", "multiDrawIndirect", "multiViewport", "occlusionQueryPrecise",
            "robustBufferAccess", "sampleRateShading", "shaderClipDistance", "shaderCullDistance",
            "shaderImageGatherExtended", "shaderInt64", "shaderSampledImageArrayDynamicIndexing", "textureCompressionBC" },
        Features = new[] {
            (Vk11, "shaderDrawParameters"),
            (Vk12, "bufferDeviceAddress"), (Vk12, "descriptorIndexing"),
            (Vk12, "descriptorBindingSampledImageUpdateAfterBind"), (Vk12, "descriptorBindingUpdateUnusedWhilePending"),
            (Vk12, "descriptorBindingPartiallyBound"), (Vk12, "hostQueryReset"), (Vk12, "runtimeDescriptorArray"),
            (Vk12, "samplerMirrorClampToEdge"), (Vk12, "timelineSemaphore"), (Vk12, "uniformBufferStandardLayout"),
            (Vk12, "vulkanMemoryModel"),
            (Vk13, "dynamicRendering"), (Vk13, "maintenance4"), (Vk13, "shaderDemoteToHelperInvocation"),
            (Vk13, "shaderZeroInitializeWorkgroupMemory"), (Vk13, "synchronization2"),
            (Robustness2, "robustBufferAccess2"), (Robustness2, "nullDescriptor"),
            (Maintenance5, "maintenance5") },
    };

    const uint MaxTotalPushDataSize = 256;

    // ---- One graphics card, as DXVK sees it ----

    sealed class Device
    {
        public string Name;
        public uint Major, Minor, PushConstants;
        public bool IsCpu, HasVulkan13, HasGraphicsQueue;
        public HashSet<string> Extensions = new(StringComparer.Ordinal);
        public byte[] Core = new byte[55 * 4];
        public Dictionary<FeatureStruct, byte[]> Features = new();   // the structs that were read

        bool CoreFeature(string field)
        {
            int i = Array.IndexOf(CoreFields, field);
            if (i < 0) throw new InvalidOperationException("Unknown feature " + field);
            return BitConverter.ToUInt32(Core, 4 * i) != 0;
        }

        // Everything the version needs that this card lacks, by DXVK's names. The features of an extension the card
        // doesn't have aren't listed: the extension is.
        public List<string> Missing(Requirements r)
        {
            var missing = new List<string>();
            if (!HasVulkan13) missing.Add("Vulkan 1.3");
            if (!HasGraphicsQueue) missing.Add("graphics queue");
            foreach (string e in r.Extensions)
                if (!Extensions.Contains(e)) missing.Add(e);
            foreach (var (s, _) in r.Features)
                if (s.Extension != null && !Extensions.Contains(s.Extension) && !missing.Contains(s.Extension))
                    missing.Add(s.Extension);
            foreach (string c in r.Core)
                if (!CoreFeature(c)) missing.Add(c);
            foreach (var (s, field) in r.Features)
            {
                if (s.Extension != null && !Extensions.Contains(s.Extension)) continue;
                // Below Vulkan 1.3 these aren't read (DXVK doesn't either); "Vulkan 1.3" is listed instead
                if (!Features.TryGetValue(s, out byte[] data)) continue;
                if (BitConverter.ToUInt32(data, s.Offset(field)) == 0) missing.Add(field);
            }
            if (PushConstants < MaxTotalPushDataSize)
                missing.Add(MaxTotalPushDataSize + " bytes of push constants (has " + PushConstants + ")");
            return missing;
        }
    }

    static string CString(byte[] buf, int offset, int max)
    {
        int end = offset;
        while (end < offset + max && buf[end] != 0) end++;
        return Encoding.UTF8.GetString(buf, offset, end - offset);
    }

    static Device ReadDevice(IntPtr handle)
    {
        var d = new Device();
        var props = new byte[8192]; // VkPhysicalDeviceProperties is ~830 bytes; oversized on purpose
        vkGetPhysicalDeviceProperties(handle, props);
        uint api = BitConverter.ToUInt32(props, 0);
        d.IsCpu = BitConverter.ToInt32(props, 16) == VK_PHYSICAL_DEVICE_TYPE_CPU;
        d.Name = CString(props, 20, 256);
        // limits start at offset 296 (after pipelineCacheUUID, 8-byte aligned); maxPushConstantsSize is its 9th uint32
        d.PushConstants = BitConverter.ToUInt32(props, 296 + 8 * 4);
        d.Major = (api >> 22) & 0x7F;
        d.Minor = (api >> 12) & 0x3FF;
        d.HasVulkan13 = api >= VK_API_VERSION_1_3;   // DXVK compares the raw apiVersion the same way

        uint extCount = 0;
        vkEnumerateDeviceExtensionProperties(handle, IntPtr.Zero, ref extCount, null);
        var exts = new byte[Math.Max(extCount, 1) * 260]; // VkExtensionProperties = char[256] + uint32
        vkEnumerateDeviceExtensionProperties(handle, IntPtr.Zero, ref extCount, exts);
        for (int e = 0; e < extCount; e++) d.Extensions.Add(CString(exts, e * 260, 256));

        // VkQueueFamilyProperties: queueFlags, queueCount, timestampValidBits, minImageTransferGranularity (3 x uint32)
        uint queueCount = 0;
        vkGetPhysicalDeviceQueueFamilyProperties(handle, ref queueCount, null);
        var queues = new byte[Math.Max(queueCount, 1) * 24];
        vkGetPhysicalDeviceQueueFamilyProperties(handle, ref queueCount, queues);
        const uint graphicsCompute = VK_QUEUE_GRAPHICS_BIT | VK_QUEUE_COMPUTE_BIT;
        for (int q = 0; q < queueCount; q++)
            if ((BitConverter.ToUInt32(queues, q * 24) & graphicsCompute) == graphicsCompute && BitConverter.ToUInt32(queues, q * 24 + 4) > 0)
                d.HasGraphicsQueue = true;

        // DXVK reads nothing more from a device below Vulkan 1.3. Its Vulkan 1.0 features can still be listed.
        if (!d.HasVulkan13)
        {
            vkGetPhysicalDeviceFeatures(handle, d.Core);
            return d;
        }

        // VkPhysicalDeviceFeatures2, with the Vulkan 1.1 - 1.3 structs and those of the advertised extensions
        var chain = new List<FeatureStruct>();
        foreach (FeatureStruct s in Chained)
            if (s.Extension == null || d.Extensions.Contains(s.Extension)) chain.Add(s);
        var memory = new List<IntPtr>();
        try
        {
            IntPtr features2 = Alloc(Header + CoreFields.Length * 4, memory);
            Marshal.WriteInt32(features2, 0, VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2);
            IntPtr previous = features2;
            var pointers = new IntPtr[chain.Count];
            for (int i = 0; i < chain.Count; i++)
            {
                pointers[i] = Alloc(chain[i].Size, memory);
                Marshal.WriteInt32(pointers[i], 0, chain[i].SType);
                Marshal.WriteIntPtr(previous, IntPtr.Size, pointers[i]);   // pNext: right after sType, pointer-aligned
                previous = pointers[i];
            }
            vkGetPhysicalDeviceFeatures2(handle, features2);
            Marshal.Copy(IntPtr.Add(features2, Header), d.Core, 0, d.Core.Length);
            for (int i = 0; i < chain.Count; i++)
            {
                var data = new byte[chain[i].Size];
                Marshal.Copy(pointers[i], data, 0, data.Length);
                d.Features[chain[i]] = data;
            }
        }
        finally
        {
            foreach (IntPtr p in memory) Marshal.FreeHGlobal(p);
        }
        return d;
    }

    // Zeroed memory for a struct (the caller writes sType and pNext)
    static IntPtr Alloc(int size, List<IntPtr> memory)
    {
        IntPtr p = Marshal.AllocHGlobal(size);
        memory.Add(p);
        for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
        return p;
    }

    // "DXVK 3.2 no, DXVK 2.7.1 yes" (with --dxvk2)
    const int ExitDxvk2Only = 10;

    static int Main(string[] args)
    {
        bool dxvk2 = Array.Exists(args, a => string.Equals(a, "--dxvk2", StringComparison.OrdinalIgnoreCase));
        try
        {
            // Vulkan 1.3, as DXVK asks for: a loader that only knows Vulkan 1.0 refuses it
            IntPtr appName = Marshal.StringToHGlobalAnsi("VulkanCheck");
            IntPtr appInfo = Marshal.AllocHGlobal(Marshal.SizeOf<VkApplicationInfo>());
            int res;
            IntPtr instance;
            try
            {
                Marshal.StructureToPtr(new VkApplicationInfo
                {
                    sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
                    pApplicationName = appName,
                    apiVersion = VK_API_VERSION_1_3,
                }, appInfo, false);
                var info = new VkInstanceCreateInfo { sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO, pApplicationInfo = appInfo };
                res = vkCreateInstance(ref info, IntPtr.Zero, out instance);
            }
            finally
            {
                Marshal.FreeHGlobal(appInfo);
                Marshal.FreeHGlobal(appName);
            }
            if (res != VK_SUCCESS)
            {
                Console.WriteLine("No usable Vulkan driver (vkCreateInstance returned " + res + ").");
                return 1;
            }

            bool supported32 = false, supported271 = false;
            try
            {
                uint count = 0;
                vkEnumeratePhysicalDevices(instance, ref count, null);
                if (count == 0)
                {
                    Console.WriteLine("No Vulkan GPU found.");
                    return 1;
                }
                var devices = new IntPtr[count];
                vkEnumeratePhysicalDevices(instance, ref count, devices);

                for (int i = 0; i < count; i++)
                {
                    Device d = ReadDevice(devices[i]);
                    List<string> missing32 = d.Missing(Dxvk32), missing271 = d.Missing(Dxvk271);
                    bool ok32 = !d.IsCpu && missing32.Count == 0, ok271 = !d.IsCpu && missing271.Count == 0;
                    Console.WriteLine(string.Format("GPU: {0} | Vulkan {1}.{2} | {3}: {4} | {5}: {6}{7}",
                        d.Name, d.Major, d.Minor, Dxvk32.Name, ok32 ? "supported" : "not supported",
                        Dxvk271.Name, ok271 ? "supported" : "not supported", d.IsCpu ? " (CPU renderer, doesn't count)" : ""));
                    if (!d.IsCpu)
                    {
                        if (missing32.Count > 0) Console.WriteLine("  Missing for " + Dxvk32.Name + ": " + string.Join(", ", missing32));
                        if (missing271.Count > 0) Console.WriteLine("  Missing for " + Dxvk271.Name + ": " + string.Join(", ", missing271));
                    }
                    supported32 |= ok32;
                    supported271 |= ok271;
                }
            }
            finally
            {
                vkDestroyInstance(instance, IntPtr.Zero);
            }
            if (supported32) return 0;
            return dxvk2 && supported271 ? ExitDxvk2Only : 1;
        }
        catch (DllNotFoundException)
        {
            Console.WriteLine("Vulkan runtime (vulkan-1.dll) is not installed.");
            return 1;
        }
        catch (EntryPointNotFoundException)
        {
            Console.WriteLine("Vulkan runtime is too old.");
            return 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Vulkan check failed: " + ex.Message);
            return 2;
        }
    }
}
