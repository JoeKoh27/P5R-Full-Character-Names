param(
    [Parameter(Mandatory = $true)][string]$ReloadedRoot,
    [Parameter(Mandatory = $true)][string]$CompilerPackage,
    [Parameter(Mandatory = $true)][string]$ReferencePackage
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $CompilerPackage 'tasks\netcore\bincore\csc.dll'
$framework = Join-Path $ReferencePackage 'ref\net9.0'
$hook = Join-Path $ReloadedRoot 'Mods\crifs.v2.hook\x64'
$interfaces = @(
    (Join-Path $ReloadedRoot 'Loader\X64\Reloaded.Mod.Interfaces.dll')
    (Join-Path $hook 'CriFs.V2.Hook.Interfaces.dll')
    (Join-Path $hook 'CriFsV2Lib.Definitions.dll')
)
$references = @(Get-ChildItem -LiteralPath $framework -File -Filter '*.dll' | Sort-Object Name | ForEach-Object { $_.FullName })
if (!$references.Count) { throw "Missing .NET 9 reference assemblies in $framework" }
$references += $interfaces
foreach ($path in @($compiler) + $references) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
}
$mod = Join-Path $PSScriptRoot 'build\p5r.joe.fullnames'
New-Item -Path $mod -ItemType Directory -Force | Out-Null
$arguments = @('-nologo', '-nostdlib+', '-target:library', '-optimize+', '-checked+')
foreach ($path in $references) { $arguments += "-reference:$path" }
$arguments += "-out:$mod\FullNames.Dynamic.dll"
foreach ($file in 'SpeakerPatcher.cs', 'Mod.cs', 'GameBaseline.cs') {
    $arguments += Join-Path $PSScriptRoot "Source\$file"
}
& dotnet $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw "Compiler failed with exit code $LASTEXITCODE" }
foreach ($file in 'ModConfig.json', 'name_map.json', 'context_map.json', 'baseline_paths.json') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $mod -Force
}
Write-Host "Built $mod"
