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
        if(!$LayerPath){$LayerPath=Join-Path $root 'darner.exe';if(!(Test-Path -LiteralPath $LayerPath -PathType Leaf)){$LayerPath=Join-Path $root 'victory.exe'}}
        if(!(Test-Path -LiteralPath $LayerPath -PathType Leaf)){throw 'WithVictory requires a trusted darner.exe or victory.exe.'}
        Copy-Item -LiteralPath $LayerPath -Destination $work
        $tests+=@('--check','--capability-test','--diagnostic-test','--cache-test','--hardware-test','--update-test','--runtime-test','--ui-test')
    }
    if($Online -and !$WithVictory){throw "Online requires WithVictory."}
    if($Online){$tests+=@("--release-list-test","--update-test-online")}
    foreach($arg in $tests){
        $p=Start-Process -FilePath $exe -ArgumentList $arg -PassThru
        if(!$p.WaitForExit($(if($arg -eq "--update-test-online"){90000}else{45000}))){Stop-Process -Id $p.Id -ErrorAction SilentlyContinue;throw "Timeout $arg"}
        Write-Host "$arg EXIT=$($p.ExitCode)"
        if($arg -eq '--ui-test' -and (Test-Path (Join-Path $work 'ui-test.txt'))){Get-Content -LiteralPath (Join-Path $work 'ui-test.txt') -Encoding UTF8}
        if($p.ExitCode -ne 0){
            $log=Join-Path $work 'ui-test.txt';if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log}
            throw "Test failed: $arg"
        }
    }
    if($ReportDirectory){[void][IO.Directory]::CreateDirectory($ReportDirectory);Get-ChildItem -LiteralPath $work -File | Where-Object {$_.Name -like "*-test.txt" -or $_.Name -like "*-preview.png" -or $_.Name -like "page-*.png"} | Copy-Item -Destination $ReportDirectory}
    Write-Host 'ALL REQUESTED TESTS PASSED'
}finally{
    foreach($n in $names){[Environment]::SetEnvironmentVariable($n,$old[$n],'Process')}
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}
}
