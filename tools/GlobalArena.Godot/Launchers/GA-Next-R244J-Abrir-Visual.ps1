param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [switch]$BoundedTrade,
    [switch]$RiverConstructionWidth,
    [switch]$ContinuousRiverResistance,
    [ValidateSet("Off", "Linear", "Autonomy", "Integrated", "IntegratedReduced")]
    [string]$LogisticsMode = "Off"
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
        "R239_AUTOMATIC_BIRTHS",
        "R244_MIXED_TRADE"
    ) | ForEach-Object { Set-Item -LiteralPath ("Env:GA_NEXT_" + $_) -Value "1" }
    if ($BoundedTrade) { $env:GA_NEXT_BOUNDED_TRADE_PREVIEW = "1" }
    if ($RiverConstructionWidth -or $ContinuousRiverResistance -or $LogisticsMode -ne "Off") { $env:GA_NEXT_R245A_RIVER_CONSTRUCTION_WIDTH = "1" }
    if ($ContinuousRiverResistance -or $LogisticsMode -ne "Off") { $env:GA_NEXT_R245C_CONTINUOUS_RIVER_RESISTANCE = "1" }
    if ($LogisticsMode -ne "Off") {
        $env:GA_NEXT_R246_LOGISTICS_QA = $LogisticsMode.ToLowerInvariant()
        $env:GA_NEXT_R232_TURN_PROFILE = "1"
        Write-Host "Experimental logistics mode: $LogisticsMode (growth unchanged)"
    }
    dotnet build $Project -c Debug -p:Optimize=false
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
    # Windows GUI executables must be awaited explicitly; launching the game
    # before editor import completes can leave resources unavailable in a fresh worktree.
    $Import = Start-Process -FilePath $Godot -ArgumentList @("--headless", "--editor", "--path", ('"' + $Project + '"'), "--import", "--rendering-method", "gl_compatibility") -WorkingDirectory $Project -Wait -PassThru
    if ($Import.ExitCode -ne 0) { throw "Godot import failed ($($Import.ExitCode))." }
    $EntityArt = Join-Path $Project "Assets\Art\Entities"
    $RequiredArt = @("worker.png", "land.svg", "water.svg", "ice.svg", "city.svg", "connection-land.svg", "connection-coastal.svg", "connection-sea.svg", "connection-blocked.svg")
    foreach ($Name in $RequiredArt) {
        $Source = Join-Path $EntityArt $Name
        $Manifest = $Source + ".import"
        if (-not (Test-Path -LiteralPath $Source -PathType Leaf) -or -not (Test-Path -LiteralPath $Manifest -PathType Leaf)) {
            throw "Required entity art missing or not imported: $Name ($Manifest)"
        }
        $Remap = @(Select-String -LiteralPath $Manifest -Pattern '^path(?:\.[^=]+)?="res://([^"]+)"$')
        if ($Remap.Count -eq 0) { throw "No imported resource mapping: $Manifest" }
        $Found = $false
        foreach ($Entry in $Remap) {
            $Imported = Join-Path $Project $Entry.Matches[0].Groups[1].Value
            if (Test-Path -LiteralPath $Imported -PathType Leaf) { $Found = $true; break }
        }
        if (-not $Found) { throw "Imported resource missing on disk: $Name" }
    }
    Write-Host "GA_NEXT_R244L_ENTITY_IMPORT_READY required=9"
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
