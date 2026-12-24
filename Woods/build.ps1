# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
# Compiles the mod DLL with the Roslyn csc bundled in the .NET SDK, referencing the
# game's Managed assemblies directly (no Unity editor, no NuGet, works offline).
# NOTE: keep this file ASCII-only; Windows PowerShell 5.1 reads BOM-less files as ANSI.

$ErrorActionPreference = 'Stop'

$GameManaged = 'D:\Program Files (x86)\Steam\steamapps\common\Cultist Simulator\cultistsimulator_Data\Managed'
$Dotnet      = (Get-Command dotnet).Source
$SdkCsc      = Get-ChildItem 'C:\Program Files\dotnet\sdk' -Directory |
                 Sort-Object Name -Descending |
                 ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.dll' } |
                 Where-Object { Test-Path $_ } |
                 Select-Object -First 1

if (-not $SdkCsc) { throw 'Roslyn csc.dll not found (needs a .NET SDK install)' }
if (-not (Test-Path $GameManaged)) { throw "Game Managed folder not found: $GameManaged" }

$Root    = $PSScriptRoot
$OutDir  = Join-Path $Root 'dll'
$Harmony = Join-Path $Root 'lib\0Harmony.dll'

# IMPORTANT: the DLL file name must equal the mod display name with every
# non-alphanumeric character removed (same rule the game uses to find the entry
# class). If the DLL is named differently the game never even tries to load it.
$Synopsis = [System.IO.File]::ReadAllText((Join-Path $Root 'synopsis.json'), [System.Text.Encoding]::UTF8)
if ($Synopsis -notmatch '"name"\s*:\s*"([^"]+)"') { throw 'synopsis.json has no name field' }
$ModName = $Matches[1]
$DllName = -join ($ModName.ToCharArray() | Where-Object { [char]::IsLetterOrDigit($_) })
if ([string]::IsNullOrEmpty($DllName)) { throw "cannot derive DLL name from mod name '$ModName'" }

$OutDll = Join-Path $OutDir "$DllName.dll"
Write-Host "mod name : $ModName"
Write-Host "dll name : $DllName.dll"

if (-not (Test-Path $Harmony)) {
    throw 'Missing lib\0Harmony.dll (copy it from an installed DLL mod, e.g. TheRoostMachine)'
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$References = @(
    (Join-Path $GameManaged 'mscorlib.dll')
    (Join-Path $GameManaged 'System.dll')
    (Join-Path $GameManaged 'System.Core.dll')
    (Join-Path $GameManaged 'netstandard.dll')
    (Join-Path $GameManaged 'UnityEngine.dll')
    (Join-Path $GameManaged 'UnityEngine.CoreModule.dll')
    (Join-Path $GameManaged 'UnityEngine.UIModule.dll')
    (Join-Path $GameManaged 'UnityEngine.IMGUIModule.dll')
    (Join-Path $GameManaged 'UnityEngine.UI.dll')
    (Join-Path $GameManaged 'UnityEngine.ImageConversionModule.dll')
    (Join-Path $GameManaged 'UnityEngine.TextRenderingModule.dll')
    (Join-Path $GameManaged 'UnityEngine.AudioModule.dll')
    (Join-Path $GameManaged 'UnityEngine.UnityWebRequestModule.dll')
    (Join-Path $GameManaged 'UnityEngine.UnityWebRequestAudioModule.dll')
    (Join-Path $GameManaged 'Unity.TextMeshPro.dll')
    (Join-Path $GameManaged 'Unity.InputSystem.dll')
    (Join-Path $GameManaged 'Unity.InputSystem.ForUI.dll')
    (Join-Path $GameManaged 'Newtonsoft.Json.dll')
    (Join-Path $GameManaged 'SecretHistories.Main.dll')
    $Harmony
)

$Sources = Get-ChildItem (Join-Path $Root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }

$CscArgs = @(
    $SdkCsc, '-nologo', '-noconfig', '-nostdlib+', '-target:library', '-langversion:7.3',
    '-optimize+', "-out:$OutDll"
) + ($References | ForEach-Object { "-r:$_" }) + $Sources

Write-Host 'building...'
& $Dotnet @CscArgs
if ($LASTEXITCODE -ne 0) { throw "build failed, exit=$LASTEXITCODE" }

$Info = Get-Item $OutDll
Write-Host ("ok: {0} ({1:N0} bytes)" -f $Info.FullName, $Info.Length)

# The game only loads <mod>\dll\*.dll, so Harmony has to sit next to the mod DLL.
Copy-Item $Harmony (Join-Path $OutDir '0Harmony.dll') -Force
Write-Host 'copied 0Harmony.dll into dll folder'
