# VulkanCheck

VulkanCheck tells whether a Windows PC can run **[DXVK](https://github.com/doitsujin/dxvk) 3.2**, the graphics fix that runs Battlefield 1942's Direct3D on Vulkan, and if it can't, whether it can run the older **DXVK 2.7.1** instead. The Battlefield 1942 installers run it to choose between DXVK 3.2, DXVK 2.7.1 and [dgVoodoo2](https://github.com/dege-diosg/dgVoodoo2), and BF1942 Options runs it for **Check my graphics card**.

DXVK needs more than "Vulkan is installed": when the graphics driver lacks one of the features a DXVK version needs, DXVK finds no usable graphics card and the game shows a black screen. VulkanCheck asks the Vulkan driver the same questions DXVK does, before DXVK is installed.

## What it checks

VulkanCheck loads the Windows Vulkan loader (`vulkan-1.dll`) and looks at every graphics card it reports. A card counts for a DXVK version when it isn't a CPU renderer such as SwiftShader or llvmpipe (DXVK skips only those) and has everything that version needs. One card that has it all is enough.

These are the adapter checks of each DXVK version (`checkDeviceCompatibility()` and the required features in `src/dxvk/dxvk_device_info.cpp`). Both versions need:

| Needed | Why |
|---|---|
| Vulkan 1.3 or higher | Both versions ask for Vulkan 1.3. DXVK 3.x needs many features that came with Vulkan 1.4, but checks them one by one |
| A queue family with graphics and compute | Required by DXVK |
| At least 256 bytes of push constants (`maxPushConstantsSize`) | Required by DXVK. DXVK 3.2 skips this check only when it uses the descriptor heap, which Battlefield 1942's `dxvk.conf` turns off |
| The extensions and features below | Required by DXVK. Extensions count only by these exact names: DXVK uses `VK_EXT_robustness2`, not `VK_KHR_robustness2` |

| | DXVK 3.2 | DXVK 2.7.1 |
|---|---|---|
| Extensions | `VK_EXT_depth_clip_enable`, `VK_EXT_robustness2`, `VK_KHR_load_store_op_none`, `VK_KHR_maintenance5`, `VK_KHR_maintenance6`, `VK_KHR_swapchain` | `VK_EXT_robustness2`, `VK_KHR_maintenance5`, `VK_KHR_pipeline_library`, `VK_KHR_swapchain` |
| Extension features | `depthClipEnable`, `robustBufferAccess2`, `nullDescriptor`, `maintenance5`, `maintenance6` | `robustBufferAccess2`, `nullDescriptor`, `maintenance5` |
| Vulkan 1.0 features | `depthBiasClamp`, `depthClamp`, `dualSrcBlend`, `fillModeNonSolid`, `fragmentStoresAndAtomics`, `fullDrawIndexUint32`, `geometryShader`, `imageCubeArray`, `independentBlend`, `multiDrawIndirect`, `multiViewport`, `occlusionQueryPrecise`, `robustBufferAccess`, `sampleRateShading`, `samplerAnisotropy`, `shaderClipDistance`, `shaderCullDistance`, `shaderImageGatherExtended`, `shaderInt16`, `shaderInt64`, `shaderSampledImageArrayDynamicIndexing`, `textureCompressionBC` | The same, except `fragmentStoresAndAtomics`, `samplerAnisotropy` and `shaderInt16` |
| Vulkan 1.1 features | `shaderDrawParameters`, `storageBuffer16BitAccess` | `shaderDrawParameters` |
| Vulkan 1.2 features | `bufferDeviceAddress`, `descriptorBindingPartiallyBound`, `descriptorBindingSampledImageUpdateAfterBind`, `descriptorBindingUpdateUnusedWhilePending`, `descriptorIndexing`, `hostQueryReset`, `runtimeDescriptorArray`, `samplerMirrorClampToEdge`, `scalarBlockLayout`, `shaderInt8`, `storageBuffer8BitAccess`, `timelineSemaphore`, `uniformBufferStandardLayout`, `vulkanMemoryModel` | The same, except `scalarBlockLayout`, `shaderInt8` and `storageBuffer8BitAccess` |
| Vulkan 1.3 features | `computeFullSubgroups`, `dynamicRendering`, `inlineUniformBlock`, `maintenance4`, `shaderDemoteToHelperInvocation`, `shaderZeroInitializeWorkgroupMemory`, `subgroupSizeControl`, `synchronization2` | The same, except `computeFullSubgroups`, `inlineUniformBlock` and `subgroupSizeControl` |

AMD Polaris (Radeon RX 400/500) and Vega cards are the known DXVK 2.7.1-only case: their Windows drivers from December 2023 on have `VK_KHR_maintenance5` but never got `VK_KHR_maintenance6`, so they run DXVK 2.7.1 but not 3.2. With an older driver they have no `VK_KHR_maintenance5` and run neither until the driver is updated.

VulkanCheck is **32-bit on purpose**: Battlefield 1942 is a 32-bit game, so DXVK uses the 32-bit Vulkan loader (`C:\Windows\SysWOW64\vulkan-1.dll`), and a 32-bit program sees exactly what the game will.

## Using it

Run `VulkanCheck.exe` in a command prompt. It needs no .NET or anything else installed and changes nothing on the PC. Its one argument, `--dxvk2`, is for a program that can install DXVK 2.7.1 as well: with it, a PC that can only run DXVK 2.7.1 gets an exit code of its own (10).

```
> VulkanCheck.exe --dxvk2
GPU: AMD Radeon RX 9070 XT | Vulkan 1.4 | DXVK 3.2: supported | DXVK 2.7.1: supported
GPU: Intel(R) UHD Graphics 630 | Vulkan 1.3 | DXVK 3.2: not supported | DXVK 2.7.1: not supported
  Missing for DXVK 3.2: VK_KHR_load_store_op_none, VK_KHR_maintenance5, VK_KHR_maintenance6
  Missing for DXVK 2.7.1: VK_KHR_pipeline_library, VK_KHR_maintenance5
```

It prints one line per graphics card, and for a GPU that lacks something a `Missing for` line per DXVK version that lists all of it, by the names DXVK uses (the features of a missing extension aren't listed again). When there is no Vulkan at all it says so instead: `Vulkan runtime (vulkan-1.dll) is not installed.`, `No usable Vulkan driver`, `No Vulkan GPU found.` or `Vulkan runtime is too old.`

| Exit code | Meaning |
|---|---|
| `0` | At least one graphics card can run DXVK 3.2 |
| `1` | None can (or there is no Vulkan): use dgVoodoo2. Without `--dxvk2` also when a card can only run DXVK 2.7.1, so a program that knows nothing of 2.7.1 picks dgVoodoo2 for it |
| `2` | The check itself failed unexpectedly. The message after `Vulkan check failed:` says why |
| `10` | Only with `--dxvk2`: no graphics card can run DXVK 3.2, but one can run DXVK 2.7.1. Not `3`: Windows ends a crashing program (`abort()`, for example in a faulty driver or Vulkan layer) with exit code 3, which must not be read as an answer |

An installer should treat any other result, or VulkanCheck not running at all (for example blocked by an antivirus), as "unknown" and let the player choose.

## Download

Each [release](https://github.com/AnomalousNicole/VulkanCheck/releases) has `VulkanCheck.exe`, with its SHA-256 in the release notes (GitHub shows it next to the file too). Its version is in the file's **Properties > Details** in File Explorer.

The [BF1942-Installer](https://github.com/AnomalousNicole/BF1942-Installer) build downloads the latest release on every build and checks its SHA-256 against GitHub's.

## Building

You need:
- the [.NET 11 SDK](https://dotnet.microsoft.com/download)
- Visual Studio 2026 or its Build Tools, with **Desktop development with C++** (Native AOT links with it)

Open `VulkanCheck.sln` in Visual Studio, or run:

```powershell
.\build.ps1
```

It publishes `publish\VulkanCheck.exe`: one 32-bit native exe (Native AOT), about 700 KB, that needs no .NET runtime.

### Releasing a new version

1. Raise `<Version>`, `<FileVersion>` and `<InformationalVersion>` in `VulkanCheck\VulkanCheck.csproj`, with **every** change. BF1942 Options replaces an older `VulkanCheck.exe` in a game folder only when the version is higher, so a changed exe with the same version would never reach players who already have one.
2. Commit and push.
3. Run `.\build.ps1 -Release`. It needs the [GitHub CLI](https://cli.github.com/) (`gh`), signed in. It stops when there are changes that aren't committed or pushed, or when the version isn't higher than the latest release's.

## Versions

| Version | Date | Changes |
|---|---|---|
| 1.4 | 30 November 2026 | Checks DXVK 3.2's requirements, and with `--dxvk2` whether DXVK 2.7.1 can run instead (exit code 10). Only CPU renderers are skipped now, as DXVK does (1.3 also skipped devices of type "other") |
| 1.3 | 30 November 2026 | Readable error messages again when the check fails unexpectedly (exit code 2) |
| 1.2 | 30 November 2026 | Its own repository. .NET 11 with Native AOT (no .NET needed). The version shows in the file's properties |
| 1.1 | 4 October 2026 | Checks everything DXVK 2.7.1 needs (`maintenance5`, `pipeline_library`, `swapchain`, `robustBufferAccess`, push constants) |
| 1.0 | 14 September 2026 | First version, in the Battlefield 1942 installers (.NET Framework 4, no version in the file) |

## License

[MIT](LICENSE)
