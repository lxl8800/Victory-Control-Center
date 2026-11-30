param([Parameter(Mandatory=$true)][string]$OutputDirectory,[string]$Repository='')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path ([IO.Path]::GetTempPath()) ('VCC-release-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try{
    $exe=Join-Path $work 'GTA6Launcher.exe'
    & (Join-Path $PSScriptRoot 'Build.ps1') -OutputPath $exe -Repository $Repository
    $p=Start-Process -FilePath $exe -ArgumentList '--source-test' -PassThru
    if(!$p.WaitForExit(30000)){Stop-Process -Id $p.Id;throw 'Source test timed out'}
    if($p.ExitCode -ne 0){throw "Source test failed $($p.ExitCode)"}
    $version=(Get-Item -LiteralPath $exe).VersionInfo.FileVersion
    $out=Join-Path $OutputDirectory 'GTA6Launcher.exe'
    $archive=Join-Path $OutputDirectory ("Victory-Control-Center-v"+$version+"-win-x64.zip")
    foreach($path in @($out,$archive,$out+'.sha256',$archive+'.sha256')){
        if(Test-Path -LiteralPath $path){throw "Release output already exists: $path"}
    }
    $portable=Join-Path $work 'portable'
    [void][IO.Directory]::CreateDirectory($portable)
    Copy-Item -LiteralPath $exe,(Join-Path $root 'README.md'),(Join-Path $root '使用说明.txt') -Destination $portable
    $license=Join-Path $root 'LICENSE'
    if(Test-Path -LiteralPath $license -PathType Leaf){Copy-Item -LiteralPath $license -Destination $portable}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=Join-Path $work 'portable.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($portable,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    Copy-Item -LiteralPath $exe -Destination $out
    Copy-Item -LiteralPath $zip -Destination $archive
    foreach($path in @($out,$archive)){
        $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $hash | Set-Content -LiteralPath ($path+'.sha256') -Encoding ASCII
        Write-Host ("SHA-256 of "+[IO.Path]::GetFileName($path)+": "+$hash)
    }
    Write-Host "TAG: v$version"
    Write-Host "RELEASE: $out"
    Write-Host "PORTABLE ZIP: $archive"
    Write-Host 'Ready to run: extract the ZIP or download the standalone EXE. No game, third-party binaries, or local settings included.'
}finally{if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}}
