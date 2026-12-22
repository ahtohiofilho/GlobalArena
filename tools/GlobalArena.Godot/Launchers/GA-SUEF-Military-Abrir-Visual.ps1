[CmdletBinding()]
param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [string]$LogDir = (Join-Path ([System.IO.Path]::GetTempPath()) "GA-MilitaryPreview-Logs"),
    [switch]$ContinuousGeography,
    [switch]$DifferentiatedCargo,
    [UInt64]$Seed = 20261013,
    [ValidateSet("None","Current","HistoricalWithDetail","DiffuseDepressions","DenseMicroRelief","DenseMicroReliefTighterRivers","DenseMicroReliefMountains","DenseMicroReliefHighMountains","DenseMicroReliefMountainRidges","DenseMicroReliefVolcanic","DenseMicroReliefCalibrated","DenseMicroReliefEquilibrium","DenseMicroReliefMatured","DenseMicroReliefEffectiveMoisture","DenseMicroReliefConnectedOcean","DenseMicroReliefSparseRivers")][string]$GeographyComparison = "None",
    [ValidateSet("None","CurrentParent","BalancedMultiscale","RiftedMultiscale","ArcBelts","IslandChains","EllipticalMultiscale")][string]$MorphologyModel = "None",
    [ValidateRange(20,55)][int]$MorphologyLandPercent = 35,
    [switch]$VariedLand,
    [switch]$BroadRegionalMaturity,
    [switch]$FaultReview
)
$ErrorActionPreference = "Stop"
if ($MorphologyModel -ne "None") {
    if ($GeographyComparison -ne "None" -and $GeographyComparison -ne "DenseMicroReliefSparseRivers") {
        throw "Morphology review requires DenseMicroReliefSparseRivers."
    }
    $ContinuousGeography = $true
    $GeographyComparison = "DenseMicroReliefSparseRivers"
} elseif ($VariedLand -or $BroadRegionalMaturity -or $FaultReview -or $PSBoundParameters.ContainsKey("MorphologyLandPercent")) {
    throw "Select a morphology model before choosing its land datum or regional maturity."
}
$Project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Scene = "res://Scenes/SuefMilitaryPreview.tscn"
$Csproj = Join-Path $Project "GlobalArena.Godot.csproj"

if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    throw "Godot .NET 4.7.2 not found at $Godot. Supply -Godot with its executable path."
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "dotnet SDK is not available in PATH."
}
foreach ($Required in @($Csproj, (Join-Path $Project "Scenes\SuefMilitaryPreview.tscn"))) {
    if (-not (Test-Path -LiteralPath $Required -PathType Leaf)) { throw "Required file missing: $Required" }
}
$LogDir = (New-Item -ItemType Directory -Path $LogDir -Force).FullName
$Log = Join-Path $LogDir ("military-" + [DateTime]::Now.ToString("yyyyMMdd-HHmmss") + "-" + $PID + ".log")

# Never inherit unattended capture/smoke flags from an older QA shell.
# The child inherits the clean environment; the calling shell is restored.
function Is-GAFlag([string]$Name) {
    return ($Name -like "GA_SUEF_*" -or $Name -like "GA_NEXT_*" -or $Name -like "GA_FOUNDATION_GODOT_*")
}
$Previous = @(Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Value = $_.Value } })
try {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }

    Write-Host "Building isolated military preview..."
    $BuildClock = [System.Diagnostics.Stopwatch]::StartNew()
    dotnet build $Csproj -c Debug
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }

    $BuildClock.Stop()
    Write-Host "Importing resources with Godot .NET..."
    $ImportClock = [System.Diagnostics.Stopwatch]::StartNew()
    $Import = Start-Process -FilePath $Godot -ArgumentList @(
        "--headless","--editor","--path",('"' + $Project + '"'),
        "--import","--quit","--rendering-method","gl_compatibility","--audio-driver","Dummy"
    ) -WorkingDirectory $Project -Wait -PassThru
    if ($Import.ExitCode -ne 0) { throw "Godot import failed ($($Import.ExitCode))." }
    $ImportClock.Stop()
    Write-Host "GA_SUEF_LAUNCH build_ms=$($BuildClock.ElapsedMilliseconds) import_ms=$($ImportClock.ElapsedMilliseconds)"

    if ($ContinuousGeography -or $GeographyComparison -ne "None") { $env:GA_SUEF_CONTINUOUS_GEOGRAPHY = "1" }
    if ($GeographyComparison -ne "None") { $env:GA_SUEF_GEOGRAPHY_COMPARISON = $GeographyComparison }
    if ($DifferentiatedCargo) { $env:GA_SUEF_DIFFERENTIATED_CARGO = "1" }
    if ($MorphologyModel -ne "None") {
        if ($FaultReview) { $env:GA_SUEF_MORPHOLOGY_FAULTS = "1" }
        $env:GA_SUEF_MORPHOLOGY_MODEL = $MorphologyModel
        $env:GA_SUEF_MORPHOLOGY_LAND = if ($VariedLand) { "varied" } else { $MorphologyLandPercent.ToString([System.Globalization.CultureInfo]::InvariantCulture) }
        $env:GA_SUEF_MORPHOLOGY_MATURITY = if ($BroadRegionalMaturity) { "broad" } else { "off" }
        Write-Host "Read-only worldgen review: model=$MorphologyModel seed=$Seed datum=$env:GA_SUEF_MORPHOLOGY_LAND maturity=$env:GA_SUEF_MORPHOLOGY_MATURITY"
    }
    $env:GA_SUEF_MILITARY_SEED = $Seed.ToString([System.Globalization.CultureInfo]::InvariantCulture)
    Write-Host "Opening integrated military preview (seed=$Seed continuous=$($ContinuousGeography -or $GeographyComparison -ne 'None') comparison=$GeographyComparison)..."
    $Process = Start-Process -FilePath $Godot -ArgumentList @(
        "--path",('"' + $Project + '"'),"--rendering-method","gl_compatibility",
        "--audio-driver","Dummy","--log-file",('"' + $Log + '"'),$Scene
    ) -WorkingDirectory $Project -PassThru
    Write-Host "Godot process: $($Process.Id)"
    Write-Host "Log: $Log"
    Write-Host "V toggles relief, M changes scale, B toggles vegetation, H compares height, P compares palettes, F7 compares orthographic/aerial perspective, E publishes orders. F8 toggles full geography review. F9 starts/stops performance recording in this log. In F8 review, click a lake and press F10 for its hydrology report and experimental connected footprint; F11 compares the footprint with the original map."
    if ($MorphologyModel -eq "None") {
        Write-Host "Select your worker tile, advance until you have cash, then Military: Infantry / 0.5 / Queue factory funding + work."
        Write-Host "End Turn; continue unfinished factory if needed. Queue unit purchase, End Turn, arm movement and right-click known land."
    } else {
        if ($FaultReview) { Write-Host "F6 compares faults on/off; Q/R rotate; N resets north; click a tile then F10 reads its actual fault-aware water and banks. F11 donor expansion disabled. C compares original neighbor tint with sandy shores / exposed bedrock in tactical relief." }
        Write-Host "Full strategic review opens automatically. M: tactical / strategic. F8 cannot exit read-only review. Close the window before testing the next model."
    }
    Write-Host "Close the window before removing this worktree. In-memory session only; no automatic turns or saves."
}
finally {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    foreach ($Entry in $Previous) {
        Set-Item -LiteralPath ("Env:" + $Entry.Name) -Value $Entry.Value
    }
}
