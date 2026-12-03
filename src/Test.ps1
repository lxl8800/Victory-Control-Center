param([switch]$WithVictory,[switch]$Online,[string]$ReportDirectory="",[string]$LayerPath="")
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path ([IO.Path]::GetTempPath()) ('VCC-test-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$names=@('VCC_TEST_STATE','VICTORY_HOME','VICTORY_CONFIG','VICTORY_CACHE_DIR','VICTORY_DATA_DIR','VICTORY_STREAMLINE_DIR','VICTORY_FIDELITYFX_DIR')
$names+=@($names | Where-Object {$_ -like 'VICTORY_*'} | ForEach-Object {$_ -replace '^VICTORY_','DARNER_'})
$old=@{}
try{
    foreach($n in $names){$old[$n]=[Environment]::GetEnvironmentVariable($n,'Process');[Environment]::SetEnvironmentVariable($n,$null,'Process')}
    $env:VICTORY_HOME=Join-Path $work 'isolated-home'
    $env:DARNER_HOME=$env:VICTORY_HOME
    $env:VCC_TEST_STATE=Join-Path $work 'isolated-vcc'
    [void][IO.Directory]::CreateDirectory($env:VCC_TEST_STATE)
    $exe=Join-Path $work 'GTA6Launcher.exe'
    & (Join-Path $PSScriptRoot 'Build.ps1') -OutputPath $exe -TestBuild
    $tests=@('--source-test')
    if($WithVictory){
        if(!$LayerPath){
            $LayerPath=Join-Path $root 'darner.exe'
            if(!(Test-Path -LiteralPath $LayerPath -PathType Leaf)){$LayerPath=Join-Path $root 'victory.exe'}
        }
        if(!(Test-Path -LiteralPath $LayerPath -PathType Leaf)){throw 'WithVictory requires a trusted darner.exe or victory.exe.'}
        $layerName=Split-Path -Leaf $LayerPath
        if($layerName -notin @('darner.exe','victory.exe')){throw 'LayerPath must identify a darner.exe or victory.exe file.'}
        $isolatedLayer=Join-Path $work $layerName
        Copy-Item -LiteralPath $LayerPath -Destination $isolatedLayer
        $verified=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'VictoryNvidiaLauncher\release-verification.txt'
        if(Test-Path -LiteralPath $verified -PathType Leaf){
            $hash=(Get-FileHash -LiteralPath $isolatedLayer -Algorithm SHA256).Hash
            $entry=Get-Content -LiteralPath $verified | Where-Object {$_ -match ('^[A-Za-z0-9][A-Za-z0-9._-]{0,100}\t'+$hash+'(?:\tdarner)?$')} | Select-Object -First 1
            if($entry){Set-Content -LiteralPath (Join-Path $env:VCC_TEST_STATE 'release-verification.txt') -Value $entry -Encoding ASCII}
        }
        $tests+=@('--check','--capability-test','--diagnostic-test','--cache-test','--hardware-test','--update-test','--runtime-test','--ui-test')
    }
    if($Online -and !$WithVictory){throw "Online requires WithVictory."}
    if($Online){$tests+=@("--release-list-test","--update-test-online")}
    foreach($arg in $tests){
        $p=Start-Process -FilePath $exe -ArgumentList $arg -PassThru
        if(!$p.WaitForExit($(if($arg -eq "--update-test-online"){90000}else{45000}))){Stop-Process -Id $p.Id -ErrorAction SilentlyContinue;throw "Timeout $arg"}
        Write-Host "$arg EXIT=$($p.ExitCode)"
        if($p.ExitCode -ne 0 -or $arg -in @('--ui-test','--release-list-test','--update-test-online')){
            $report=Join-Path $work ($arg.Substring(2)+'.txt')
            if(Test-Path -LiteralPath $report){Get-Content -LiteralPath $report -Encoding UTF8}
        }
        if($p.ExitCode -ne 0){
            if($p.ExitCode -eq 5 -and $arg -ne '--ui-test'){
                $diagnostic=Join-Path $work 'ui-test.txt'
                if(Test-Path -LiteralPath $diagnostic){Get-Content -LiteralPath $diagnostic -Encoding UTF8}
            }
            throw "Test failed: $arg"
        }
    }
    if($ReportDirectory){[void][IO.Directory]::CreateDirectory($ReportDirectory);Get-ChildItem -LiteralPath $work -File | Where-Object {$_.Name -like "*-test.txt" -or $_.Name -like "*-preview.png" -or $_.Name -like "page-*.png"} | Copy-Item -Destination $ReportDirectory}
    Write-Host 'ALL REQUESTED TESTS PASSED'
}finally{
    foreach($n in $names){[Environment]::SetEnvironmentVariable($n,$old[$n],'Process')}
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}
}
