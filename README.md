# VulkanCheck

VulkanCheck tells whether a Windows PC can run **[DXVK](https://github.com/doitsujin/dxvk) 2.7.1**, the graphics fix that runs Battlefield 1942's Direct3D on Vulkan. The Battlefield 1942 installers run it to choose between DXVK and [dgVoodoo2](https://github.com/dege-diosg/dgVoodoo2), and BF1942 Options runs it for **Check my graphics card**.

DXVK needs more than "Vulkan is installed": when the graphics driver lacks one of the features DXVK 2.7.1 needs, DXVK finds no usable graphics card and the game shows a black screen. VulkanCheck asks the Vulkan driver the same questions DXVK does, before DXVK is installed.

## What it checks

VulkanCheck loads the Windows Vulkan loader (`vulkan-1.dll`) and looks at every graphics card it reports. A card counts when it is a real GPU (integrated, discrete or virtual, not a CPU renderer such as SwiftShader or llvmpipe) and has all of these:

| Needed | Why |
|---|---|
| Vulkan 1.3 or higher | DXVK 2.x needs Vulkan 1.3 |
| `VK_EXT_robustness2` or `VK_KHR_robustness2` | Required by DXVK |
| `VK_KHR_maintenance5` (core in Vulkan 1.4) | DXVK 2.7 skips a card without it. AMD Polaris (Radeon RX 400/500) drivers report Vulkan 1.3 but don't have it |
| `VK_KHR_pipeline_library` and `VK_KHR_swapchain` | Required by DXVK |
| `robustBufferAccess` | Required core feature |
| At least 256 bytes of push constants (`maxPushConstantsSize`) | Required by DXVK |

These match the adapter checks in DXVK 2.7.1 (`dxvk_device_info.cpp`). One card that has them all is enough.

VulkanCheck is **32-bit on purpose**: Battlefield 1942 is a 32-bit game, so DXVK uses the 32-bit Vulkan loader (`C:\Windows\SysWOW64\vulkan-1.dll`), and a 32-bit program sees exactly what the game will.

## Using it

Run `VulkanCheck.exe` in a command prompt. It needs no .NET or anything else installed, changes nothing on the PC and takes no arguments.

```
> VulkanCheck.exe
GPU: AMD Radeon RX 9070 XT | Vulkan 1.4 | robustness2: yes | maintenance5: yes | DXVK 2.7.1: supported
GPU: Intel(R) UHD Graphics 630 | Vulkan 1.3 | robustness2: yes | maintenance5: no | DXVK 2.7.1: not supported
  Missing: VK_KHR_pipeline_library
```

It prints one line per graphics card, and a `Missing:` line for a GPU that lacks one of the features in the table. When there is no Vulkan at all it says so instead: `Vulkan runtime (vulkan-1.dll) is not installed.`, `No usable Vulkan driver`, `No Vulkan GPU found.` or `Vulkan runtime is too old.`

| Exit code | Meaning |
|---|---|
| `0` | At least one graphics card can run DXVK 2.7.1 |
| `1` | None can (or there is no Vulkan): use dgVoodoo2 |
| `2` | The check itself failed unexpectedly. The message after `Vulkan check failed:` says why |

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
| 1.3 | 30 November 2026 | Readable error messages again when the check fails unexpectedly (exit code 2) |
| 1.2 | 30 November 2026 | Its own repository. .NET 11 with Native AOT (no .NET needed). The version shows in the file's properties |
| 1.1 | 4 October 2026 | Checks everything DXVK 2.7.1 needs (`maintenance5`, `pipeline_library`, `swapchain`, `robustBufferAccess`, push constants) |
| 1.0 | 14 September 2026 | First version, in the Battlefield 1942 installers (.NET Framework 4, no version in the file) |

## License

[MIT](LICENSE)
