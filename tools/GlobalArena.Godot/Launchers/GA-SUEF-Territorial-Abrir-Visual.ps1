param(
    [string]$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
)
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Scene = "res://Scenes/SuefTerritorialPreview.tscn"
if (-not (Test-Path -LiteralPath $Godot -PathType Leaf)) {
    throw "Godot .NET 4.7.2 not found. Supply -Godot with the executable path."
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
$Csproj = Join-Path $Project "GlobalArena.Godot.csproj"
if (-not (Test-Path -LiteralPath (Join-Path $Project "Scenes\SuefTerritorialPreview.tscn") -PathType Leaf)) {
    throw "Territorial preview scene is missing; use the VIS-01 branch."
}
# Isolate the child process from old smoke and laboratory flags.
function Is-GAFlag($Name) {
    return ($Name -like "GA_SUEF_*" -or $Name -like "GA_NEXT_*" -or $Name -like "GA_FOUNDATION_GODOT_*")
}
$Previous = @(Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Value = $_.Value } })
try {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    dotnet build $Csproj -c Debug
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
    $Import = Start-Process -FilePath $Godot -ArgumentList @("--headless","--editor","--path",('"' + $Project + '"'),"--import","--quit","--rendering-method","gl_compatibility") -WorkingDirectory $Project -Wait -PassThru
    if ($Import.ExitCode -ne 0) { throw "Godot import failed ($($Import.ExitCode))." }
    Start-Process -FilePath $Godot -ArgumentList @("--path",('"' + $Project + '"'),"--rendering-method","gl_compatibility",$Scene) -WorkingDirectory $Project
    Write-Host "Territorial preview opened. No automatic turns or save/load."
}
finally {
    Get-ChildItem Env: | Where-Object { Is-GAFlag $_.Name } |
        ForEach-Object { Remove-Item -LiteralPath ("Env:" + $_.Name) }
    foreach ($Entry in $Previous) {
        Set-Item -LiteralPath ("Env:" + $Entry.Name) -Value $Entry.Value
    }
}
