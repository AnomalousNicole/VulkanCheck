<#
.SYNOPSIS
    Builds VulkanCheck.exe (Native AOT, 32-bit) to publish\, and with -Release publishes it as a GitHub release.

.DESCRIPTION
    Needs the .NET 11 SDK and Visual Studio (or its Build Tools) with "Desktop development with C++", which
    Native AOT links with.

    -Release creates the GitHub release v<Version> (the <Version> in VulkanCheck\VulkanCheck.csproj) with
    VulkanCheck.exe attached, using the GitHub CLI (gh). It stops when:
      * the working tree has changes that aren't committed, or the commit isn't pushed
      * the version isn't higher than the latest release's: raise <Version> with every change, because the
        BF1942 installers and BF1942 Options only replace an older VulkanCheck.exe by its version.

.EXAMPLE
    .\build.ps1
    .\build.ps1 -Release
#>
[CmdletBinding()]
param([switch]$Release)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$Project = Join-Path $Root 'VulkanCheck\VulkanCheck.csproj'
$Out = Join-Path $Root 'publish'
$Exe = Join-Path $Out 'VulkanCheck.exe'
$Repo = 'AnomalousNicole/VulkanCheck'

function Stop-Build([string]$Text) { Write-Host "`nERROR: $Text" -ForegroundColor Red; exit 1 }

[xml]$proj = Get-Content -LiteralPath $Project -Raw
$version = [string]$proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$fileVersion = [string]$proj.Project.PropertyGroup.FileVersion | Where-Object { $_ } | Select-Object -First 1
$v = $null
if (-not [version]::TryParse($version, [ref]$v) -or $fileVersion -ne "$($v.Major).$($v.Minor).$([Math]::Max($v.Build, 0)).0") {
    Stop-Build "VulkanCheck.csproj needs a <Version> like 1.2.0 and a matching <FileVersion> like 1.2.0.0 (it has '$version' and '$fileVersion')."
}
$tag = "v$($v.Major).$($v.Minor)$(if ($v.Build -gt 0) { ".$($v.Build)" })"

if ($Release) {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { Stop-Build 'The GitHub CLI (gh) is needed for -Release.' }
    if (git -C $Root status --porcelain) { Stop-Build 'Commit your changes first: -Release builds the commit that is pushed.' }
    git -C $Root fetch --quiet origin
    if ((git -C $Root rev-parse HEAD) -ne (git -C $Root rev-parse '@{u}')) { Stop-Build 'Push your commits first.' }
    $latest = gh release view --repo $Repo --json tagName -q .tagName 2>$null
    if ($LASTEXITCODE -eq 0 -and $latest) {
        $lv = [version]($latest.TrimStart('v') + $(if ($latest.Split('.').Count -lt 3) { '.0' }))
        if ($v -le $lv) {
            Stop-Build "VulkanCheck $version isn't higher than the latest release, $latest.`n       Raise <Version> and <FileVersion> in VulkanCheck\VulkanCheck.csproj, so BF1942 Options replaces older copies."
        }
    }
}

Write-Host "==> Publishing VulkanCheck $tag (Native AOT, win-x86)"
Remove-Item -LiteralPath $Out, (Join-Path $Root 'VulkanCheck\bin'), (Join-Path $Root 'VulkanCheck\obj') -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish $Project -c Release -o $Out --nologo
if ($LASTEXITCODE -ne 0) { Stop-Build 'dotnet publish failed.' }

$bytes = [IO.File]::ReadAllBytes($Exe)
$pe = [BitConverter]::ToInt32($bytes, 0x3C)
if ([BitConverter]::ToUInt16($bytes, $pe + 4) -ne 0x14C) { Stop-Build 'VulkanCheck.exe is not a 32-bit (x86) program.' }
if ((Get-Item -LiteralPath $Exe).VersionInfo.FileVersion -ne $fileVersion) { Stop-Build "VulkanCheck.exe's file version isn't $fileVersion." }
$hash = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash
Write-Host "    publish\VulkanCheck.exe $fileVersion, $([Math]::Round($bytes.Length / 1KB)) KB, SHA-256 $hash"

if ($Release) {
    $notes = @"
VulkanCheck $tag - tells whether this PC can run DXVK 3.2, and with --dxvk2 whether it can run DXVK 2.7.1 instead. 32-bit, needs no .NET installed.

Exit code 0 = DXVK 3.2 supported, 1 = not supported (use dgVoodoo2), 2 = the check failed.
With --dxvk2 also 10 = DXVK 3.2 not supported, but DXVK 2.7.1 is. Without --dxvk2 such a PC gives 1.
Treat any other exit code as a failed check.

SHA-256 of VulkanCheck.exe: ``$hash``
"@
    gh release create $tag $Exe --repo $Repo --title "VulkanCheck $tag" --notes $notes --target (git -C $Root rev-parse HEAD)
    if ($LASTEXITCODE -ne 0) { Stop-Build 'gh release create failed.' }
    Write-Host "    Released $tag on https://github.com/$Repo/releases"
}
