[CmdletBinding()]
param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [string]$LogDir = (Join-Path ([System.IO.Path]::GetTempPath()) "GA-ReliefLab-Logs"),
    [UInt64]$Seed = 987654321,
    [ValidateSet("CurrentParent","BalancedMultiscale","RiftedMultiscale","ArcBelts","IslandChains","EllipticalMultiscale")][string]$Model = "IslandChains",
    [switch]$Coastal
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Scene = "res://Scenes/SuefFaultVisualLab.tscn"
$Csproj = Join-Path $Project "GlobalArena.Godot.csproj"

if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    throw "Godot .NET 4.7.2 not found at $Godot. Supply -Godot with its executable path."
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw "dotnet SDK is not available in PATH."
}
foreach ($Required in @($Csproj, (Join-Path $Project "Scenes\SuefFaultVisualLab.tscn"))) {
    if (-not (Test-Path -LiteralPath $Required -PathType Leaf)) { throw "Required file missing: $Required" }
}
$LogDir = (New-Item -ItemType Directory -Path $LogDir -Force).FullName
$Log = Join-Path $LogDir ("relief-" + [DateTime]::Now.ToString("yyyyMMdd-HHmmss") + "-" + $PID + ".log")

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

    Write-Host "Building isolated relief lab..."
    dotnet build $Csproj -c Debug
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }

    Write-Host "Importing resources with Godot .NET..."
    $Import = Start-Process -FilePath $Godot -ArgumentList @(
        "--headless","--editor","--path",('"' + $Project + '"'),
        "--import","--quit","--rendering-method","gl_compatibility","--audio-driver","Dummy"
    ) -WorkingDirectory $Project -Wait -PassThru
    if ($Import.ExitCode -ne 0) { throw "Godot import failed ($($Import.ExitCode))." }

    $env:GA_SUEF_FAULT_SEED = $Seed.ToString([System.Globalization.CultureInfo]::InvariantCulture)
    $env:GA_SUEF_FAULT_MODEL = $Model
    if ($Coastal) { $env:GA_SUEF_FAULT_COASTAL = "1" }
    Write-Host "Opening isolated physical fault laboratory..."
    $Process = Start-Process -FilePath $Godot -ArgumentList @(
        "--path",('"' + $Project + '"'),"--rendering-method","gl_compatibility",
        "--audio-driver","Dummy","--log-file",('"' + $Log + '"'),$Scene
    ) -WorkingDirectory $Project -PassThru
    Write-Host "Godot process: $($Process.Id)"
    Write-Host "Log: $Log"
    Write-Host "Toggle Regional faults to compare the exact same patch; adjust rotation, angle and zoom."
    Write-Host "Close the window before removing this worktree. No automatic turns or saves."
}
finally {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    foreach ($Entry in $Previous) {
        Set-Item -LiteralPath ("Env:" + $Entry.Name) -Value $Entry.Value
    }
}
