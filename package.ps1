<#
  Builds the Thunderstore package: Minimap-<version>.zip with manifest.json, icon.png, README.md,
  CHANGELOG.md, LICENSE and Minimap.dll at the top level (r2modman puts the DLL in BepInEx/plugins/<package>/).
  The packaged README.md leaves out the standard-readme badge; the licence badge stays. The repo's README.md is unchanged.

  Build the DLL first (pwsh ./build.ps1 ...), then:
    pwsh ./package.ps1
#>
param([string]$OutDir = (Join-Path $PSScriptRoot "dist"))
$ErrorActionPreference = 'Stop'

$manifest = Get-Content (Join-Path $PSScriptRoot "thunderstore/manifest.json") -Raw | ConvertFrom-Json
$plugin = Get-Content (Join-Path $PSScriptRoot "src/Integration/Plugin.cs") -Raw
if ($plugin -notmatch 'Version = "([^"]+)"') { throw "Plugin.Version not found." }
if ($Matches[1] -ne $manifest.version_number) { throw "Plugin.Version $($Matches[1]) and manifest version $($manifest.version_number) differ." }
$changelog = Get-Content (Join-Path $PSScriptRoot "CHANGELOG.md") -Raw
if ($changelog -notmatch "## \[$([regex]::Escape($manifest.version_number))\]") { throw "CHANGELOG.md has no entry for $($manifest.version_number)." }

$dll = Join-Path $PSScriptRoot "bin/Minimap.dll"
if (-not (Test-Path $dll)) { throw "Build the DLL first: $dll is missing." }
# Read from the assembly's metadata: build.ps1's DLL has no Win32 version resource. AssemblyVersion is
# Plugin.Version + ".0" (src/Integration/AssemblyInfo.cs).
$dllVersion = [Reflection.AssemblyName]::GetAssemblyName($dll).Version
if ($dllVersion -ne [version]"$($manifest.version_number).0") { throw "bin/Minimap.dll is version $dllVersion, not $($manifest.version_number).0: rebuild it first." }

$stage = Join-Path ([IO.Path]::GetTempPath()) ("minimap-package-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $stage | Out-Null
try {
    Copy-Item (Join-Path $PSScriptRoot "thunderstore/manifest.json"), (Join-Path $PSScriptRoot "thunderstore/icon.png"),
              (Join-Path $PSScriptRoot "CHANGELOG.md"), (Join-Path $PSScriptRoot "LICENSE"), $dll -Destination $stage
    $tsReadme = (Get-Content (Join-Path $PSScriptRoot "README.md") -Raw) -replace '(?m)^\[!\[standard-readme compliant\][^\r\n]*\r?\n', ''
    [IO.File]::WriteAllText((Join-Path $stage "README.md"), $tsReadme, [Text.UTF8Encoding]::new($false))
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $zip = Join-Path $OutDir "Minimap-$($manifest.version_number).zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip
    Write-Host "Packaged $zip"
} finally {
    Remove-Item -Recurse -Force $stage
}
