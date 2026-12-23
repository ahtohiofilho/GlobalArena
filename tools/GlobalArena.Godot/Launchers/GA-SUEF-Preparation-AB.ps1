[CmdletBinding()]
param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe",
    [ValidateRange(1,5)][int]$Samples = 3,
    [ValidateRange(60,1800)][int]$TimeoutSeconds = 600
)
$ErrorActionPreference = "Stop"
$Repo = (& git -C $PSScriptRoot rev-parse --show-toplevel)
if ($LASTEXITCODE -ne 0) { throw "Cannot resolve repository." }
$Repo = (Resolve-Path -LiteralPath $Repo).Path
$Godot = (Resolve-Path -LiteralPath $Godot).Path
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "dotnet SDK is required." }
$Revisions = [ordered]@{
    baseline = "f118972aae180d760a422a07d58ce96270073bfd"
    optimized = "6efc3ada27a37e5f6e5e81ae54008831d8329c5d"
}
$Root = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ("GA-SUEF-AB-" + [Guid]::NewGuid().ToString("N")))).FullName
$Logs = (New-Item -ItemType Directory -Path (Join-Path $Root "logs")).FullName
Write-Host "GA_AB_ROOT $Root"
$Version = (& $Godot --headless --version | Out-String).Trim()
# GUI executable may not write version to PowerShell's output stream on Windows.
if ($Version -and $Version -notmatch '4\.7\.2.*mono') { throw "Require Godot 4.7.2 Mono: $Version" }
& dotnet --info | Out-File (Join-Path $Logs "dotnet-info.txt")
$Trees = @{}
function Is-GAFlag([string]$Name) {
    return ($Name -like "GA_SUEF_*" -or $Name -like "GA_NEXT_*" -or $Name -like "GA_FOUNDATION_GODOT_*")
}
function Clear-GAFlags {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
}
$Previous = @(Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Value = $_.Value } })
function Quote-Arg([string]$Value) { return ('"' + $Value + '"') }
function Run-Godot([string]$Project,[string[]]$Arguments,[string]$Log,[string]$Marker) {
    $AllArgs = @("--path",(Quote-Arg $Project),"--rendering-method","gl_compatibility",
        "--audio-driver","Dummy","--log-file",(Quote-Arg $Log)) + $Arguments
    $Clock = [Diagnostics.Stopwatch]::StartNew()
    $Process = Start-Process -FilePath $Godot -ArgumentList $AllArgs -WorkingDirectory $Project -PassThru
    $ObservedMs = $null
    $Completed = $false
    try {
        while ($true) {
            $Completed = $Process.WaitForExit(200)
            if ($Marker -and $null -eq $ObservedMs -and (Test-Path -LiteralPath $Log)) {
                $SoFar = Get-Content -LiteralPath $Log -Raw -ErrorAction SilentlyContinue
                if ($SoFar -match $Marker) { $ObservedMs = $Clock.ElapsedMilliseconds }
            }
            if ($Completed) { break }
            if ($Clock.Elapsed.TotalSeconds -gt $TimeoutSeconds) { throw "Godot timeout: $Log" }
        }
        $Clock.Stop()
        if ($Process.ExitCode -ne 0) { throw "Godot exit $($Process.ExitCode): $Log" }
        if (-not (Test-Path -LiteralPath $Log)) { throw "Missing Godot log: $Log" }
        $Body = Get-Content -LiteralPath $Log -Raw
        if ($Body -match 'GA_SUEF_LAB_FAIL|SCRIPT ERROR|SHADER ERROR|Unhandled Exception') { throw "Godot smoke error: $Log" }
        if ($Marker -and $null -eq $ObservedMs) { throw "Missing readiness marker: $Log" }
        return [pscustomobject]@{ Body=$Body; WallMs=$Clock.ElapsedMilliseconds; ObservedMs=$ObservedMs }
    } finally {
        if (-not $Completed -and -not $Process.HasExited) { $Process.Kill(); $Process.WaitForExit() }
        $Process.Dispose()
    }
}
function Read-KernelDigests([string]$Path) {
    $Body = Get-Content -LiteralPath $Path -Raw
    $Map = @{}
    foreach ($Match in [regex]::Matches($Body,'GA_PREPARATION_DIGEST mode=(default|calibrated) donor=([a-f0-9]+) world=([a-f0-9]+) genesis=([A-Fa-f0-9]+) parity=true')) {
        $Key = $Match.Groups[1].Value
        $Value = $Match.Groups[2].Value + "/" + $Match.Groups[3].Value + "/" + $Match.Groups[4].Value
        if ($Map.ContainsKey($Key) -and $Map[$Key] -ne $Value) { throw "Conflicting digest in $Path" }
        $Map[$Key] = $Value
    }
    if ($Map.Count -ne 2) { throw "Missing kernel digests: $Path" }
    return $Map
}
$Rows = New-Object 'System.Collections.Generic.List[object]'
try {
    Clear-GAFlags
    foreach ($Name in $Revisions.Keys) {
        $Sha = $Revisions[$Name]
        & git -C $Repo cat-file -e "$Sha^{commit}"
        if ($LASTEXITCODE -ne 0) { throw "Fetch required revision $Sha." }
        $Tree = Join-Path $Root $Name
        & git -C $Repo worktree add --detach $Tree $Sha
        if ($LASTEXITCODE -ne 0) { throw "Worktree creation failed: $Name" }
        $Actual = (& git -C $Tree rev-parse HEAD).Trim()
        if ($LASTEXITCODE -ne 0 -or $Actual -ne $Sha) { throw "Unexpected checkout: $Name" }
        $Trees[$Name] = $Tree
        $Project = Join-Path $Tree "tools/GlobalArena.Godot"
        $TestProject = Join-Path $Tree "GlobalArena.Tests/GlobalArena.Tests.csproj"
        & dotnet build $TestProject -c Release
        if ($LASTEXITCODE -ne 0) { throw "Release test build failed: $Name" }
        & dotnet build (Join-Path $Project "GlobalArena.Godot.csproj") -c Debug
        if ($LASTEXITCODE -ne 0) { throw "Godot build failed: $Name" }
        $ImportLog = Join-Path $Logs "$Name-import.log"
        $Import = Run-Godot $Project @("--headless","--editor","--import","--quit") $ImportLog ""
        Write-Host "GA_AB_IMPORT revision=$Name elapsed_ms=$($Import.WallMs)"
    }
    # Warmed preparation inside each fresh test process, same G48 fixture.
    $Digests = @{}
    foreach ($Name in $Revisions.Keys) {
        $KernelLog = Join-Path $Logs "$Name-kernel.log"
        & dotnet test (Join-Path $Trees[$Name] "GlobalArena.Tests/GlobalArena.Tests.csproj") -c Release --no-build --filter "FullyQualifiedName~SuefPlanetPreparationPerformanceTests.RepeatedPlanetPreparationSeparatesGeographyAndConsumerCosts" --logger "console;verbosity=detailed" | Tee-Object -FilePath $KernelLog
        if ($LASTEXITCODE -ne 0) { throw "Kernel benchmark failed: $Name" }
        $Digests[$Name] = Read-KernelDigests $KernelLog
        if (-not (Select-String -LiteralPath $KernelLog -Pattern 'GA_PREPARATION_TOTAL mode=calibrated' -Quiet)) { throw "Missing preparation telemetry: $Name" }
    }
    foreach ($Mode in @("default","calibrated")) {
        if ($Digests["baseline"][$Mode] -ne $Digests["optimized"][$Mode]) { throw "Kernel A/B digest divergence: $Mode" }
    }
    # Alternating order, same actual graphical scenes and process settings.
    # Fresh process/JIT; resources imported before timing, no OS cache purge.
    foreach ($Scene in @("civilian","fault")) {
        for ($i=1; $i -le $Samples; $i++) {
            $Order = if ($i % 2 -eq 1) { @("baseline","optimized") } else { @("optimized","baseline") }
            foreach ($Name in $Order) {
                Clear-GAFlags
                $env:GA_FOUNDATION_GODOT_SMOKE = "0"
                $env:GA_SUEF_MILITARY_SEED = "104729"
                $env:GA_SUEF_MORPHOLOGY_MODEL = "CurrentParent"
                if ($Scene -eq "civilian") {
                    $env:GA_SUEF_RECOMPOSED_SMOKE = "1"
                    $ScenePath = "res://Scenes/SuefRecomposedCivilian.tscn"
                    $Marker = 'GA_SUEF_RECOMPOSED_READY seed=104729 model=CurrentParent revision=1 kernel_ms=(\d+) shell_ms=(\d+)'
                } else {
                    $env:GA_SUEF_MORPHOLOGY_VISUAL_SMOKE = "1"
                    $env:GA_SUEF_CONTINUOUS_GEOGRAPHY = "1"
                    $env:GA_SUEF_GEOGRAPHY_COMPARISON = "DenseMicroReliefSparseRivers"
                    $env:GA_SUEF_DIFFERENTIATED_CARGO = "1"
                    $env:GA_SUEF_MORPHOLOGY_LAND = "35"
                    $env:GA_SUEF_MORPHOLOGY_FAULTS = "1"
                    $env:GA_SUEF_RELIEF_PLAYER_CAPTURE_DIR = (New-Item -ItemType Directory -Path (Join-Path $Logs "capture-$Name-$i")).FullName
                    $ScenePath = "res://Scenes/SuefMilitaryPreview.tscn"
                    $Marker = 'GA_SUEF_FAULT_REVIEW_READY digest=([a-f0-9]+).*?prepare_ms=(\d+)'
                }
                $Log = Join-Path $Logs "$Scene-$Name-$i.log"
                $Run = Run-Godot (Join-Path $Trees[$Name] "tools/GlobalArena.Godot") @($ScenePath) $Log $Marker
                $Ready = [regex]::Match($Run.Body,$Marker)
                if (-not $Ready.Success) { throw "Invalid readiness marker: $Log" }
                if ($Scene -eq "civilian") {
                    if ($Run.Body -notmatch 'GA_SUEF_RECOMPOSED_PASS revision=3 scoped=true draft=true cancel=true conversion=true close=true scale=true' -or
                        $Run.Body -notmatch 'GA_SUEF_RECOMPOSED_BUILD_PASS draft=true cancel=true commissioned=true rendered=true') { throw "Civilian smoke incomplete: $Log" }
                    $KernelMs = [long]$Ready.Groups[1].Value
                    $ShellMs = [long]$Ready.Groups[2].Value
                    $FaultMs = $null
                } else {
                    if ($Ready.Groups[1].Value -ne ($Digests["baseline"]["default"].Split('/')[1])) { throw "Fault digest mismatch: $Log" }
                    if ($Run.Body -notmatch 'GA_SUEF_FAULT_REVIEW_PASS .* restored=true locked=true authority=true' -or
                        $Run.Body -notmatch 'GA_SUEF_SCOPED_RELIEF_PASS pair=true hidden_bank=false restored=true') { throw "Fault smoke incomplete: $Log" }
                    $Morphology = [regex]::Match($Run.Body,'GA_SUEF_MORPHOLOGY_READY .*?kernel_and_shell_ms=(\d+)')
                    if (-not $Morphology.Success) { throw "Missing morphology marker: $Log" }
                    $KernelMs = [long]$Morphology.Groups[1].Value
                    $ShellMs = $null
                    $FaultMs = [long]$Ready.Groups[2].Value
                }
                $Row = [pscustomobject]@{scene=$Scene; revision=$Name; sha=$Revisions[$Name]; sample=$i;
                    kernel_or_morphology_ms=$KernelMs; shell_ms=$ShellMs; fault_prepare_ms=$FaultMs;
                    marker_observed_ms=$Run.ObservedMs; smoke_wall_ms=$Run.WallMs; log=$Log}
                $Rows.Add($Row)
                $Rows | Export-Csv -LiteralPath (Join-Path $Logs "godot-ab.csv") -NoTypeInformation
                Write-Host ("GA_AB_ROW " + ($Row | ConvertTo-Json -Compress))
            }
        }
    }
    function Median($Values) {
        $Ordered = @($Values | Sort-Object)
        $Mid = [int][Math]::Floor($Ordered.Count/2)
        if ($Ordered.Count % 2) { return $Ordered[$Mid] }
        return ($Ordered[$Mid-1]+$Ordered[$Mid])/2.0
    }
    foreach ($Scene in @("civilian","fault")) {
        foreach ($Name in $Revisions.Keys) {
            $Group = @($Rows | Where-Object { $_.scene -eq $Scene -and $_.revision -eq $Name })
            Write-Host "GA_AB_TOTAL scene=$Scene revision=$Name samples=$($Group.Count) marker_median_ms=$(Median $Group.marker_observed_ms) kernel_or_morphology_median_ms=$(Median $Group.kernel_or_morphology_ms) smoke_median_ms=$(Median $Group.smoke_wall_ms)"
        }
    }
    Write-Host "GA_AB_PASS kernel_digest_parity=true csv=$(Join-Path $Logs 'godot-ab.csv')"
} finally {
    Clear-GAFlags
    foreach ($Entry in $Previous) { Set-Item -LiteralPath ("Env:" + $Entry.Name) -Value $Entry.Value }
    Write-Host "Logs and isolated worktrees retained: $Root"
}
