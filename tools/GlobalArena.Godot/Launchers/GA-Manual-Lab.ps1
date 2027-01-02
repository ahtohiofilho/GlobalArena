[CmdletBinding()]
param([string]$Repo=(Get-Location).Path,[string]$WorkerConfig,[switch]$SelfTest)
$ErrorActionPreference='Stop'
$script:Launcher=$PSCommandPath
$models=@('CurrentParent','BalancedMultiscale','RiftedMultiscale','ArcBelts','IslandChains','EllipticalMultiscale','GeologicalHistory')
$reliefModes=@('Relevo A - Original','Relevo B - Microrrelevo','Relevo C - Escarpas 2x','Relevo D - Penhascos 3x','Relevo E - Altitudes comprimidas')
$referenceModes=@('Economia REF G96/G12','Economia REF G48/G12')
$workerModes=@('Economia G96/G12','Economia G48/G12')+$referenceModes
function Is-ReferenceMode([string]$Mode){return ($referenceModes -contains $Mode)}
function Is-WorkerContextMode([string]$Mode){return ($workerModes -contains $Mode)}
function Is-ProvincialMode([string]$Mode){return ($Mode -eq 'Provincial G96/G12' -or (Is-WorkerContextMode $Mode))}
function Is-G96Mode([string]$Mode){return ($Mode -in @('Civil G96/G12','Energia G96/G12','Provincial G96/G12','Economia G96/G12','Economia REF G96/G12'))}
function Relief-Profile([string]$Mode){
    $i=[Array]::IndexOf($reliefModes,$Mode)
    if($i -lt 0){return ''}
    return @('A','B','C','D','E')[$i]
}
function Git-Checked([string]$Root,[string[]]$Arguments){
    $output=& git -C $Root @Arguments
    if($LASTEXITCODE -ne 0){throw "Git failed: $($Arguments -join ' ')"}
    return $output
}
function Root-Path([string]$Path){
    $root=Git-Checked (Resolve-Path -LiteralPath $Path).Path @('rev-parse','--show-toplevel')
    return (Resolve-Path -LiteralPath $root).Path
}
function Seed-Text([string]$Value){
    [UInt64]$n=0
    if(-not [UInt64]::TryParse($Value,[System.Globalization.NumberStyles]::None,[System.Globalization.CultureInfo]::InvariantCulture,[ref]$n)){throw 'Seed invalida (UInt64).'}
    return $n.ToString([System.Globalization.CultureInfo]::InvariantCulture)
}
# Only untracked metadata with a matching versioned source is generated.
function Get-GeneratedMetadata([string]$Checkout){
    $generated=@()
    $blocked=@()
    foreach($line in @(Git-Checked $Checkout @('status','--porcelain','--untracked-files=all'))){
        if($line -cmatch '^\?\? (tools/GlobalArena\.Godot/[A-Za-z0-9_./-]+\.(?:cs\.uid|gdshader\.uid|svg\.import|png\.import|jpg\.import|jpeg\.import))$'){
            $relative=$Matches[1]
            $source=$relative -replace '\.(uid|import)$',''
            $tracked=@(Git-Checked $Checkout @('ls-files','--',$source))
            if($tracked.Count -eq 1 -and $tracked[0] -ceq $source -and
                (Test-Path -LiteralPath (Join-Path $Checkout $source) -PathType Leaf) -and
                (Test-Path -LiteralPath (Join-Path $Checkout $relative) -PathType Leaf)){
                $generated+=$relative
                continue
            }
        }
        $blocked+=$line
    }
    if($blocked.Count -gt 0){throw "Alteracoes locais preservadas em $Checkout. Arquivos: $($blocked -join '; ')"}
    return $generated
}
function Backup-GeneratedMetadata([string]$Checkout,[string[]]$Files){
    if($Files.Count -eq 0){return}
    $backup=$Checkout+'.metadata-'+[Guid]::NewGuid().ToString('N')
    foreach($relative in $Files){
        $destination=Join-Path $backup $relative
        $null=New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force
        Move-Item -LiteralPath (Join-Path $Checkout $relative) -Destination $destination
    }
    Write-Host "Metadados Godot preservados ($($Files.Count)): $backup"
}
function Sync-World([string]$Root,[string]$Branch,[string]$Checkout){
    $generated=@()
    if(-not $Branch){throw 'Escolha uma branch remota.'}
    $null=Git-Checked $Root @('check-ref-format',"refs/heads/$Branch")
    if(Test-Path -LiteralPath $Checkout){
        if((Root-Path $Checkout) -ne (Resolve-Path -LiteralPath $Checkout).Path){throw 'Pasta de teste invalida.'}
        if((Git-Checked $Checkout @('rev-parse','--path-format=absolute','--git-common-dir')) -ne (Git-Checked $Root @('rev-parse','--path-format=absolute','--git-common-dir'))){throw 'Outro repositorio.'}
        if((Git-Checked $Checkout @('rev-parse','--abbrev-ref','HEAD')) -ne 'HEAD'){throw 'Worktree de teste nao esta detached.'}
        $generated=@(Get-GeneratedMetadata $Checkout)
    }
    $ref='refs/ga-manual-lab/selected'
    Write-Host "Consultando origin/$Branch..."
    $null=Git-Checked $Root @('fetch','--no-tags','--no-write-fetch-head','origin',('+refs/heads/'+$Branch+':'+$ref))
    $sha=[string](Git-Checked $Root @('rev-parse','--verify',($ref+'^{commit}')))
    if($sha -notmatch '^[0-9a-f]{40}$'){throw 'Commit invalido.'}
    if(Test-Path -LiteralPath $Checkout){
        if((Git-Checked $Checkout @('rev-parse','HEAD')) -ne $sha){
            Backup-GeneratedMetadata $Checkout $generated
            $null=Git-Checked $Checkout @('switch','--detach',$sha)
        }elseif($generated.Count -gt 0){
            Write-Host "Mesmo commit: mantendo $($generated.Count) metadados gerados pelo Godot."
        }
    }else{$null=Git-Checked $Root @('worktree','add','--detach',$Checkout,$sha)}
    if((Git-Checked $Checkout @('rev-parse','HEAD')) -ne $sha){throw 'Checkout incorreto.'}
    Write-Host "SINCRONIZADO: origin/$Branch @ $sha"
    Write-Host "Worktree: $Checkout"
    return $sha
}
function Q([string]$Path){if($Path.Contains('"') -or $Path.EndsWith('\')){throw 'Caminho invalido.'};return '"'+$Path+'"'}
# Keep Godot's Debug assembly layout. Force rebuild when opting into
# or out of optimization; MSBuild incremental inputs alone do not prove
# a change of compiler properties invalidated every project reference.
function Build-Arguments([string]$Project,[bool]$Optimized){
    return @('build',$Project,'-c','Debug','--no-incremental',('-p:Optimize='+$Optimized.ToString().ToLowerInvariant()))
}
function Wait-ExitCode([System.Diagnostics.Process]$Process){
    $null=$Process.Handle
    $Process.WaitForExit()
    $code=$Process.ExitCode
    if($null -eq $code){throw 'Processo terminou sem codigo de saida verificavel.'}
    return [int]$code
}
function Open-World($c,[string]$checkout,[string]$sha){
    $seed=Seed-Text ([string]$c.Seed)
    $project=Join-Path $checkout 'tools/GlobalArena.Godot'
    $csproj=Join-Path $project 'GlobalArena.Godot.csproj'
    $profile=Relief-Profile $c.Mode
    $scene=if($profile){'SuefRecomposedCivilian'}else{switch($c.Mode){'Civil G96/G12'{'SuefRecomposedCivilian'} 'Civil G48/G12'{'SuefRecomposedCivilian'} 'Provincial G96/G12'{'SuefRecomposedCivilian'} 'Economia G96/G12'{'SuefRecomposedCivilian'} 'Economia G48/G12'{'SuefRecomposedCivilian'} 'Economia REF G96/G12'{'SuefRecomposedCivilian'} 'Economia REF G48/G12'{'SuefRecomposedCivilian'} 'Energia G96/G12'{'SuefRecomposedCivilian'} 'Militar nativo G48'{'SuefMilitaryPreview'} default{throw 'Modo invalido.'}}}
    if(-not (Test-Path -LiteralPath (Join-Path $project "Scenes/$scene.tscn")) -or -not (Test-Path -LiteralPath $csproj)){throw "Cena ausente nesta branch: $scene"}
    $godot=(Resolve-Path -LiteralPath $c.Godot).Path
    if(-not (Test-Path -LiteralPath $godot -PathType Leaf)){throw 'Godot invalido.'}
    Get-ChildItem Env: | Where-Object {$_.Name -like 'GA_SUEF_*' -or $_.Name -like 'GA_NEXT_*' -or $_.Name -like 'GA_FOUNDATION_GODOT_*'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
    $optimized=[bool]$c.OptimizedBuild
    $buildStamp=Join-Path $project '.godot/ga-manual-build-mode.txt'
    $modeKey="$sha|Optimize=$optimized"
    $sameMode=(Test-Path -LiteralPath $buildStamp -PathType Leaf) -and
        ((Get-Content -LiteralPath $buildStamp -Raw).Trim() -ceq $modeKey)
    # Always ask MSBuild to verify its own inputs. Rebuild only when
    # the exact commit/build mode stamp differs or is missing.
    $buildArgs=@(Build-Arguments $csproj $optimized)
    if($sameMode){$buildArgs=@($buildArgs | Where-Object {$_ -cne '--no-incremental'})}
    if(Test-Path -LiteralPath $buildStamp){Remove-Item -LiteralPath $buildStamp}
    Write-Host "Build $sha | Optimize=$optimized | incremental=$sameMode"
    $clock=[Diagnostics.Stopwatch]::StartNew()
    & dotnet @buildArgs
    $buildCode=$LASTEXITCODE
    Write-Host "GA_MANUAL_BUILD ms=$($clock.ElapsedMilliseconds) exit=$buildCode optimized=$optimized"
    if($buildCode -ne 0){throw "Build falhou: $buildCode"}
    Write-Host 'Importando recursos...'
    $clock.Restart()
    $p=Start-Process -FilePath $godot -ArgumentList @('--headless','--editor','--path',(Q $project),'--import','--quit','--rendering-method','gl_compatibility','--audio-driver','Dummy') -WorkingDirectory $project -PassThru
    try{$importCode=Wait-ExitCode $p}finally{$p.Dispose()}
    Write-Host "GA_MANUAL_IMPORT ms=$($clock.ElapsedMilliseconds) exit=$importCode"
    if($importCode -ne 0){throw "Importacao falhou: $importCode"}
    $null=New-Item -ItemType Directory -Path (Split-Path -Parent $buildStamp) -Force
    Set-Content -LiteralPath $buildStamp -Value $modeKey -Encoding ASCII
    $env:GA_SUEF_MILITARY_SEED=$seed
    if($scene -eq 'SuefRecomposedCivilian'){
        if($models -notcontains [string]$c.Model){throw 'Modelo invalido.'}
        $env:GA_SUEF_MORPHOLOGY_MODEL=if($profile){'GeologicalHistory'}else{[string]$c.Model}
        $sceneSource=Join-Path $project 'Scripts/SuefLab.RecomposedCivilian.cs'
        $supports=Test-Path -LiteralPath $sceneSource
        if($supports){$supports=(Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_MANUAL_CIVS')}
        if(-not $supports -and ($c.Civs -ne 7 -or $c.FounderStyle -ne 'Legacy' -or $c.FounderReview)){
            throw 'Branch antiga: selecione 7 civs, Legacy e desmarque a inspecao de fundadores.'
        }
        if(Is-ProvincialMode $c.Mode){
            if(-not $supports -or -not (Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_PROVINCE_CIVILIAN')){throw 'Branch sem host provincial jogavel.'}
            if($c.FounderReview){throw 'Modo provincial nao suporta revelacao global de fundadores.'}
            $env:GA_SUEF_PROVINCE_CIVILIAN='1'
            if((Is-G96Mode $c.Mode) -and $c.Model -eq 'GeologicalHistory'){$env:GA_SUEF_RELIEF_PROFILE='E'}
            if(Is-WorkerContextMode $c.Mode){
                if(-not (Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_WORKER_CONTEXT')){throw 'Branch sem economia contextual do trabalhador.'}
                $env:GA_SUEF_WORKER_CONTEXT='1'
                # Only branches with the explicit new recipe opt in.
                if((Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_CONTINUOUS_TERRITORIAL')){
                    $env:GA_SUEF_CONTINUOUS_TERRITORIAL='1'
                    Write-Host 'TERRITORIO D1: pressao continua e desenvolvimento local experimental.'
                    if((Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_HUMAN_CONDITION_INERTIA')){
                        $env:GA_SUEF_HUMAN_CONDITION_INERTIA='1'
                        Write-Host 'H10: condicao humana oficial, convergencia de 1/10 por turno.'
                    }
                }
                if(Is-ReferenceMode $c.Mode){
                    if(-not (Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_ECON_REFERENCE')){throw 'Branch sem perfil ECON-REFERENCE.'}
                    $env:GA_SUEF_ECON_REFERENCE='1'
                    Write-Host 'ECON REF experimental: demanda normalizada, raiz quadrada, L1 sem insumos materiais comercializados.'
                }
                Write-Host "ECONOMIA CONTEXTUAL: clique direito no trabalhador selecionado ou I; E publica, X cancela."
            }
        }
        if($supports){
            $env:GA_SUEF_MANUAL_CIVS=[string]$c.Civs
            if($c.FounderStyle -ne 'Legacy'){$env:GA_SUEF_FOUNDER_STYLE=[string]$c.FounderStyle}
            if($c.FounderReview){$env:GA_SUEF_MANUAL_FOUNDER_REVIEW='1'}
        }
        if($profile){
            if(-not $supports -or -not (Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_RELIEF_PROFILE')){throw 'Branch sem comparacao WORLDGEN-21D.'}
            if($profile -eq 'E' -and -not (Get-Content -LiteralPath $sceneSource -Raw).Contains('compressHighRelief')){throw 'Branch sem WORLDGEN-22C.'}
            $env:GA_SUEF_RELIEF_PROFILE=$profile
            $env:GA_SUEF_MANUAL_FOUNDER_REVIEW='1'
            Write-Host "WORLDGEN-21D: perfil $profile | GeologicalHistory | G96/G12 | inspecao global"
        }
        $env:GA_SUEF_NAMING_G12='1'
        if($profile -or (Is-G96Mode $c.Mode)){$env:GA_SUEF_NAMING_G96='1'}
        if($c.Mode -eq 'Energia G96/G12'){
            if(-not (Test-Path -LiteralPath $sceneSource) -or -not (Get-Content -LiteralPath $sceneSource -Raw).Contains('GA_SUEF_RECOMPOSED_ENERGY')){
                throw 'Branch sem previa energetica recomposta.'
            }
            $env:GA_SUEF_RECOMPOSED_ENERGY='1'
        }
        $env:GA_SUEF_CALIBRATED_SHORELINE='1';$env:GA_SUEF_CONSERVED_LAKES='1'
    }else{
        $env:GA_SUEF_CONTINUOUS_GEOGRAPHY='1';$env:GA_SUEF_DIFFERENTIATED_CARGO='1';$env:GA_SUEF_GEOGRAPHY_COMPARISON='DenseMicroReliefSparseRivers'
    }
    if($scene -eq 'SuefRecomposedCivilian'){$env:GA_SUEF_STARTUP_BENCH='1'}
    Write-Host "ABRINDO: $($c.Mode) | seed=$seed | commit=$sha | Optimize=$optimized"
    Write-Host "Log Godot: $($c.GameLog)"
    $p=Start-Process -FilePath $godot -ArgumentList @('--path',(Q $project),'--rendering-method','gl_compatibility','--audio-driver','Dummy','--log-file',(Q $c.GameLog),"res://Scenes/$scene.tscn") -WorkingDirectory $project -PassThru
    try{
        $null=$p.Handle
        Write-Host "Jogo iniciado (PID $($p.Id)). Feche-o para trocar a branch ou seed."
        $gameCode=Wait-ExitCode $p
        Write-Host "GA_MANUAL_GAME_EXIT code=$gameCode"
        if($gameCode -ne 0){throw "Godot encerrou: $gameCode"}
    }finally{$p.Dispose()}
}
if($WorkerConfig){
    try{
        $c=Get-Content -LiteralPath $WorkerConfig -Raw | ConvertFrom-Json
        $root=Root-Path $c.Repo
        $h=[System.Security.Cryptography.SHA256]::Create()
        try{$id=[BitConverter]::ToString($h.ComputeHash([Text.Encoding]::UTF8.GetBytes($root.ToUpperInvariant()))).Replace('-','').Substring(0,12)}finally{$h.Dispose()}
        $checkout=Join-Path (Split-Path -Parent $root) ".ga-manual-$id"
        $lock=[IO.File]::Open("$checkout.lock",[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
        try{$sha=Sync-World $root $c.Branch $checkout;if($c.OpenGame){Open-World $c $checkout $sha}}finally{$lock.Dispose()}
        exit 0
    }catch{Write-Error $_ -ErrorAction Continue;exit 1}
}
if($SelfTest){
    foreach($optimized in @($false,$true)){
        $argsForBuild=@(Build-Arguments 'project.csproj' $optimized)
        if($argsForBuild.Count -ne 6 -or $argsForBuild[3] -cne 'Debug' -or
            $argsForBuild[4] -cne '--no-incremental' -or
            $argsForBuild[5] -cne ('-p:Optimize='+$optimized.ToString().ToLowerInvariant())){
            throw 'Optimization build arguments changed.'
        }
    }
    $shell=(Get-Process -Id $PID).Path
    foreach($expected in @(0,7)){
        $child=Start-Process -FilePath $shell -ArgumentList @('-NoProfile','-Command',('exit '+$expected)) -PassThru
        try{if((Wait-ExitCode $child) -ne $expected){throw 'Process exit code was lost.'}}finally{$child.Dispose()}
    }
    Write-Host 'GA_MANUAL_STARTUP_SELFTEST_PASS optimize=true exit=true'
    foreach($i in 0..4){if((Relief-Profile $reliefModes[$i]) -cne @('A','B','C','D','E')[$i]){throw 'Relief profile mapping mismatch.'}}
    if(Relief-Profile 'Civil G96/G12'){throw 'Unexpected default relief profile.'}
    foreach($mode in $workerModes){
        if(-not (Is-WorkerContextMode $mode) -or -not (Is-ProvincialMode $mode) -or (Relief-Profile $mode)){throw 'Worker context mapping mismatch.'}
    }
    if(-not (Is-G96Mode 'Economia G96/G12') -or (Is-G96Mode 'Economia G48/G12') -or
        (Is-WorkerContextMode 'Provincial G96/G12') -or (Is-ProvincialMode 'Civil G96/G12')){
        throw 'Worker context isolation or resolution mismatch.'
    }
    if(-not (Is-ReferenceMode 'Economia REF G96/G12') -or -not (Is-G96Mode 'Economia REF G96/G12') -or
        (Is-G96Mode 'Economia REF G48/G12') -or (Is-ReferenceMode 'Economia G96/G12')){
        throw 'Reference economy mode isolation mismatch.'
    }
    Write-Host 'GA_MANUAL_REFERENCE_SELFTEST_PASS isolated=true resolutions=2'
    $tmp=Join-Path ([IO.Path]::GetTempPath()) ('ga-manual-'+[Guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $tmp
    try{
        $remote=Join-Path $tmp 'remote';$local=Join-Path $tmp 'local';$test=Join-Path $tmp 'test'
        $null=New-Item -ItemType Directory -Path $remote
        $null=Git-Checked $remote @('init','-b','main')
        $null=Git-Checked $remote @('config','user.name','GA Test')
        $null=Git-Checked $remote @('config','user.email','ga@example.invalid')
        Set-Content -LiteralPath (Join-Path $remote 'world.txt') -Value 'one'
        $asset='tools/GlobalArena.Godot/Scripts/Example.cs'
        $source=Join-Path $remote $asset
        $null=New-Item -ItemType Directory -Path (Split-Path -Parent $source) -Force
        Set-Content -LiteralPath $source -Value 'class Example {}'
        $null=Git-Checked $remote @('add','world.txt',$asset);$null=Git-Checked $remote @('commit','-m','one')
        $null=Git-Checked $tmp @('clone',$remote,$local)
        $original=Git-Checked $local @('rev-parse','HEAD')
        if((Sync-World $local 'main' $test) -ne $original){throw 'Initial sync mismatch.'}
        $metadata=Join-Path $test ($asset+'.uid')
        Set-Content -LiteralPath $metadata -Value 'uid://test'
        if((Sync-World $local 'main' $test) -ne $original -or -not (Test-Path -LiteralPath $metadata)){throw 'Same commit lost generated metadata.'}
        $unknown=Join-Path $test 'tools/GlobalArena.Godot/Scripts/Unknown.cs.uid'
        Set-Content -LiteralPath $unknown -Value 'unknown'
        $blocked=$false;try{$null=Sync-World $local 'main' $test}catch{$blocked=$_.Exception.Message -like '*Alteracoes locais*'}
        if(-not $blocked -or -not (Test-Path -LiteralPath $unknown)){throw 'Unknown metadata was not protected.'}
        Remove-Item -LiteralPath $unknown
        Set-Content -LiteralPath (Join-Path $remote 'world.txt') -Value 'two'
        $null=Git-Checked $remote @('commit','-am','two')
        if((Sync-World $local 'main' $test) -ne (Git-Checked $remote @('rev-parse','HEAD')) -or (Git-Checked $local @('rev-parse','HEAD')) -ne $original){throw 'Update or primary preservation failed.'}
        if(Test-Path -LiteralPath $metadata){throw 'Old metadata was not moved before branch switch.'}
        $backups=@(Get-ChildItem -LiteralPath $tmp -Directory | Where-Object {$_.Name -like 'test.metadata-*'})
        if($backups.Count -ne 1 -or (Get-Content -LiteralPath (Join-Path $backups[0].FullName ($asset+'.uid'))) -ne 'uid://test'){throw 'Generated metadata backup missing.'}
        Set-Content -LiteralPath (Join-Path $test 'world.txt') -Value 'local edit'
        $blocked=$false;try{$null=Sync-World $local 'main' $test}catch{$blocked=$_.Exception.Message -like '*Alteracoes locais*'}
        if(-not $blocked -or (Get-Content -LiteralPath (Join-Path $test 'world.txt')) -ne 'local edit'){throw 'Dirty worktree not protected.'}
        if((Seed-Text '18446744073709551615') -ne '18446744073709551615'){throw 'Seed precision lost.'}
        $blocked=$false;try{$null=Seed-Text '18446744073709551616'}catch{$blocked=$true}
        if(-not $blocked){throw 'Invalid seed accepted.'}
        Write-Host 'GA_MANUAL_LAB_SELFTEST_PASS sync=true dirty=true primary=true seed=true metadata=true'
    }finally{Remove-Item -LiteralPath $tmp -Recurse -Force}
    return
}
if($env:OS -ne 'Windows_NT'){throw 'A interface requer Windows.'}
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()
$form=New-Object System.Windows.Forms.Form
$form.Text='Global Arena | Laboratorio manual'
$form.Size=New-Object System.Drawing.Size(880,760)
$form.MinimumSize=$form.Size
$form.StartPosition='CenterScreen'
function Label-At([string]$Text,[int]$Y){$x=New-Object System.Windows.Forms.Label;$x.Text=$Text;$x.SetBounds(16,($Y+4),136,24);$form.Controls.Add($x)}
function Text-At([string]$Value,[int]$Y,[int]$Width=580){$x=New-Object System.Windows.Forms.TextBox;$x.Text=$Value;$x.SetBounds(155,$Y,$Width,26);$form.Controls.Add($x);return $x}
function Choice-At([string[]]$Values,[int]$Y,[bool]$Editable=$false){
    $x=New-Object System.Windows.Forms.ComboBox;$x.DropDownStyle=if($Editable){'DropDown'}else{'DropDownList'}
    $x.SetBounds(155,$Y,580,26);foreach($v in $Values){$null=$x.Items.Add($v)};$x.SelectedIndex=0;$form.Controls.Add($x);return $x
}
function Button-At([string]$Text,[int]$X,[int]$Y,[int]$Width){$b=New-Object System.Windows.Forms.Button;$b.Text=$Text;$b.SetBounds($X,$Y,$Width,30);$form.Controls.Add($b);return $b}
Label-At 'Repositorio Git' 16
$repoBox=Text-At $Repo 16
$pickRepo=Button-At 'Pasta...' 742 13 100
Label-At 'Branch (origin)' 56
$branchBox=Choice-At @('rec/suef-worldgen21d-visual-review','rec/suef-manual-lab02-founders','rec/suef-names07-closeout','rec/suef-mil-ui01-context-map') 56 $true
$refresh=Button-At 'Atualizar' 742 53 100
Label-At 'Seed' 96
$seedBox=Text-At '104729' 96 300
$random=Button-At 'Aleatoria' 465 93 120
Label-At 'Ambiente' 136
$modeBox=Choice-At (@('Civil G96/G12','Civil G48/G12','Energia G96/G12','Militar nativo G48','Provincial G96/G12')+$workerModes+$reliefModes) 136
Label-At 'Morfologia civil' 176
$modelBox=Choice-At $models 176
Label-At 'Civilizacoes' 216
$civBox=New-Object System.Windows.Forms.NumericUpDown
$civBox.Minimum=2;$civBox.Maximum=24;$civBox.Value=7;$civBox.SetBounds(155,216,100,26);$form.Controls.Add($civBox)
Label-At 'Fundadores' 256
$styleBox=Choice-At @('Seeded','Continental','Dispersed','Mixed','Maritime','Legacy') 256
$founderBox=New-Object System.Windows.Forms.CheckBox
$founderBox.Text='Abrir no mapa estrategico com fundadores';$founderBox.Checked=$true
$founderBox.SetBounds(155,296,580,26);$form.Controls.Add($founderBox)
$optimizedBox=New-Object System.Windows.Forms.CheckBox
$optimizedBox.Text='Compilacao otimizada (experimental)'
$optimizedBox.SetBounds(530,378,310,26);$form.Controls.Add($optimizedBox)
Label-At 'Godot .NET' 336
$godotBox=Text-At 'C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' 336
$pickGodot=Button-At 'Arquivo...' 742 333 100
$sync=Button-At 'Sincronizar' 155 376 145
$open=Button-At 'Sincronizar e abrir' 312 376 210
$state=New-Object System.Windows.Forms.Label;$state.Text='Pronto. Nenhum teste automatico.';$state.SetBounds(16,416,826,24);$form.Controls.Add($state)
$log=New-Object System.Windows.Forms.TextBox;$log.Multiline=$true;$log.ReadOnly=$true;$log.ScrollBars='Both';$log.WordWrap=$false;$log.SetBounds(16,446,826,252);$log.Anchor='Top, Bottom, Left, Right';$form.Controls.Add($log)
$settings=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GlobalArena/ManualLab/last-settings.json'
if(Test-Path -LiteralPath $settings){
    try{
        $last=Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
        $repoBox.Text=$last.Repo;$branchBox.Text=$last.Branch;$seedBox.Text=$last.Seed
        $modeBox.SelectedItem=$last.Mode;$modelBox.SelectedItem=$last.Model;$godotBox.Text=$last.Godot
        if($last.Civs -ge 2 -and $last.Civs -le 24){$civBox.Value=$last.Civs}
        if($styleBox.Items.Contains($last.FounderStyle)){$styleBox.SelectedItem=$last.FounderStyle}
        $founderBox.Checked=[bool]$last.FounderReview
        $optimizedBox.Checked=[bool]$last.OptimizedBuild
    }catch{$state.Text='Configuracao anterior invalida; revise os campos.'}
}
$script:job=$null;$script:outPath='';$script:errPath=''
$inputs=@($repoBox,$pickRepo,$branchBox,$refresh,$seedBox,$random,$modeBox,$modelBox,$civBox,$styleBox,$founderBox,$optimizedBox,$godotBox,$pickGodot,$sync,$open)
function Civil-Options {
    $enabled=$modeBox.Text -ne 'Militar nativo G48'
    foreach($x in @($modelBox,$civBox,$styleBox,$founderBox)){$x.Enabled=$enabled}
    if(Is-ProvincialMode $modeBox.Text){$founderBox.Checked=$false;$founderBox.Enabled=$false}
    if(Relief-Profile $modeBox.Text){$modelBox.SelectedItem='GeologicalHistory';$modelBox.Enabled=$false;$founderBox.Checked=$true;$founderBox.Enabled=$false}
}
function Busy([bool]$v){foreach($x in $inputs){$x.Enabled=-not $v};if(-not $v){Civil-Options}}
function Report-Error($e){$state.Text='Erro. Consulte o registro.';$log.AppendText([Environment]::NewLine+[string]$e)}
$pickRepo.Add_Click({$d=New-Object System.Windows.Forms.FolderBrowserDialog;try{if($d.ShowDialog() -eq 'OK'){$repoBox.Text=$d.SelectedPath}}finally{$d.Dispose()}})
$pickGodot.Add_Click({$d=New-Object System.Windows.Forms.OpenFileDialog;$d.Filter='Godot (*.exe)|*.exe';try{if($d.ShowDialog() -eq 'OK'){$godotBox.Text=$d.FileName}}finally{$d.Dispose()}})
$random.Add_Click({$seedBox.Text=[string](Get-Random -Minimum 1 -Maximum 2147483647)})
$modeBox.Add_SelectedIndexChanged({Civil-Options})
Civil-Options
$refresh.Add_Click({
    try{
        $root=Root-Path $repoBox.Text;$selected=$branchBox.Text
        $heads=@(Git-Checked $root @('ls-remote','--heads','origin') | ForEach-Object {if($_ -match '^[0-9a-f]{40}\s+refs/heads/(.+)$'){$Matches[1]}} | Sort-Object)
        $branchBox.Items.Clear();foreach($v in $heads){$null=$branchBox.Items.Add($v)};$branchBox.Text=$selected;$state.Text="$($heads.Count) branches remotas."
    }catch{Report-Error $_}
})
function Start-Action([bool]$OpenGame){
    try{
        if($script:job -and -not $script:job.HasExited){throw 'Sessao em andamento.'}
        $root=Root-Path $repoBox.Text;$seed=Seed-Text $seedBox.Text
        $folder=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GlobalArena/ManualLab/Logs'
        $null=New-Item -ItemType Directory -Path $folder -Force
        $id=[DateTime]::Now.ToString('yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,8)
        $cfg=Join-Path $folder "$id.json";$script:outPath=Join-Path $folder "$id.log";$script:errPath=Join-Path $folder "$id.err.log"
        $params=@{Repo=$root;Branch=$branchBox.Text;Seed=$seed;Mode=$modeBox.Text;Model=$modelBox.Text;Godot=$godotBox.Text;OpenGame=$OpenGame;GameLog=(Join-Path $folder "$id.godot.log");Civs=[int]$civBox.Value;FounderStyle=$styleBox.Text;FounderReview=$founderBox.Checked;OptimizedBuild=$optimizedBox.Checked}
        $params | ConvertTo-Json | Set-Content -LiteralPath $cfg -Encoding UTF8
        $params | ConvertTo-Json | Set-Content -LiteralPath $settings -Encoding UTF8
        $shell=(Get-Process -Id $PID).Path
        $script:job=Start-Process -FilePath $shell -ArgumentList @('-NoProfile','-File',(Q $script:Launcher),'-WorkerConfig',(Q $cfg)) -WindowStyle Hidden -RedirectStandardOutput $script:outPath -RedirectStandardError $script:errPath -PassThru
        $null=$script:job.Handle
        Busy $true;$log.Text="Registro: $script:outPath";$state.Text='Operacao em curso; acompanhe o registro.';$timer.Start()
    }catch{Report-Error $_;Busy $false}
}
$sync.Add_Click({Start-Action $false});$open.Add_Click({Start-Action $true})
$timer=New-Object System.Windows.Forms.Timer;$timer.Interval=750
$timer.Add_Tick({
    try{
        $a=if(Test-Path -LiteralPath $script:outPath){Get-Content -LiteralPath $script:outPath -Raw}else{''}
        $b=if(Test-Path -LiteralPath $script:errPath){Get-Content -LiteralPath $script:errPath -Raw}else{''}
        $s="Registro: $script:outPath"+[Environment]::NewLine+$a+[Environment]::NewLine+$b
        if($log.Text -ne $s){$log.Text=$s;$log.SelectionStart=$log.TextLength;$log.ScrollToCaret()}
    }catch{}
    if($script:job.HasExited){
        $timer.Stop()
        # Re-read after exit, avoiding a race with the last redirected lines.
        try{
            $code=Wait-ExitCode $script:job
            $a=Get-Content -LiteralPath $script:outPath -Raw
            $b=Get-Content -LiteralPath $script:errPath -Raw
            $log.Text="Registro: $script:outPath"+[Environment]::NewLine+$a+[Environment]::NewLine+$b+[Environment]::NewLine+"GA_MANUAL_WORKER_EXIT code=$code"
            $log.SelectionStart=$log.TextLength;$log.ScrollToCaret()
            $state.Text=if($code -eq 0){'Concluido. Pronto para outra sessao.'}else{"Falhou (codigo $code). Consulte o registro."}
        }catch{Report-Error $_}
        Busy $false
    }
})
$form.Add_FormClosing({param($sender,$e) if($script:job -and -not $script:job.HasExited){$e.Cancel=$true;$state.Text='Feche o jogo ou aguarde a operacao atual.'}})
try{[void]$form.ShowDialog()}finally{$timer.Dispose();$form.Dispose()}
