param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [switch]$CompareHydrology,
    [switch]$CompareThermalRunoff,
    [switch]$CompareThermalCalibration,
    [switch]$IntegratedSpillNavigation,
    [switch]$RiverCartography,
    [switch]$LegacyHydrology
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    throw "Godot .NET 4.7.2 not found. Supply -Godot with the executable path."
}
# Isolate this manual launch from old previews and smoke flags in the same
# shell. Restore the caller's environment after the child process inherits it.
$Previous = @(Get-ChildItem Env: | Where-Object { $_.Name -like "GA_NEXT_*" } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Value = $_.Value } })
try {
    Get-ChildItem Env: | Where-Object { $_.Name -like "GA_NEXT_*" } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    @(
        "FINE_FIRST_INTERACTIVE_PREVIEW",
        "INTERACTIVE_ECONOMY_PREVIEW",
        "QA_LOCAL_SITE_MARKERS",
        "CONSTRUCTION_PREVIEW",
        "PERSISTENT_ORDERS",
        "CROP_PREVIEW",
        "LOCAL_ECONOMY_PREVIEW",
        "R235_PRODUCTIVE_PREVIEW",
        "R233E_AUTONOMOUS_AI",
        "R238_MATURITY_PREVIEW",
        "R238_BALANCED_PREVIEW",
        "R239_AUTOMATIC_BIRTHS"
    ) | ForEach-Object { Set-Item -LiteralPath ("Env:GA_NEXT_" + $_) -Value "1" }
    # Compatibility alias: -RiverCartography now selects the default normal view.
    if ($RiverCartography) { }
    elseif ($IntegratedSpillNavigation) { $env:GA_NEXT_R243V_INTEGRATED_HYDROLOGY = "1" }
    elseif ($CompareThermalCalibration) { $env:GA_NEXT_R243Q_THERMAL_COMPARE = "1" }
    elseif ($CompareThermalRunoff) { $env:GA_NEXT_R243P_THERMAL_COMPARE = "1" }
    elseif ($CompareHydrology) { $env:GA_NEXT_R243O_COMPARE_HYDROLOGY = "1" }
    elseif ($LegacyHydrology) { $env:GA_NEXT_R243L_INTEGRATED_HYDROLOGY = "1" }
    dotnet build $Project -c Debug -p:Optimize=false
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
    & $Godot --headless --editor --path $Project --import --rendering-method gl_compatibility
    if ($LASTEXITCODE -ne 0) { throw "Godot import failed ($LASTEXITCODE)." }
    # This historical QA launcher must not follow the SUEF application default.
    Start-Process -FilePath $Godot -ArgumentList @("--path", ('"' + $Project + '"'), "res://Scenes/Main.tscn", "--rendering-method", "gl_compatibility") -WorkingDirectory $Project
}
finally {
    Get-ChildItem Env: | Where-Object { $_.Name -like "GA_NEXT_*" } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    foreach ($Entry in $Previous) {
        Set-Item -LiteralPath ("Env:" + $Entry.Name) -Value $Entry.Value
    }
}
