param([Parameter(Mandatory=$true)][string]$OutputDirectory,[string]$Repository='', [switch]$IncludeSourceZip)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path ([IO.Path]::GetTempPath()) ('VCC-release-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try{
    $exe=Join-Path $work 'GTA6Launcher.exe'
    & (Join-Path $PSScriptRoot 'Build.ps1') -OutputPath $exe -Repository $Repository
    $p=Start-Process -FilePath $exe -ArgumentList '--source-test' -PassThru
    if(!$p.WaitForExit(30000)){Stop-Process -Id $p.Id;throw 'Source test timed out'}
    if($p.ExitCode -ne 0){throw "Source test failed $($p.ExitCode)"}
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $version=(Get-Item -LiteralPath $exe).VersionInfo.FileVersion
    $out=Join-Path $OutputDirectory 'GTA6Launcher.exe'
    $checksum=$out+'.sha256'
    if((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath $checksum)){throw "Release EXE or checksum already exists: $out"}
    $hash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    Copy-Item -LiteralPath $exe -Destination $out
    $hash | Set-Content -LiteralPath $checksum -Encoding ASCII
    Write-Host "TAG: v$version"
    Write-Host "RELEASE: $out"
    Write-Host "SHA-256 of GTA6Launcher.exe: $hash"
    if($IncludeSourceZip){
        foreach($n in @('README.md','AGENTS.md','CHANGELOG.md','使用说明.txt','.gitignore','.gitattributes')){Copy-Item -LiteralPath (Join-Path $root $n) -Destination $work}
        $license=Join-Path $root 'LICENSE';if(Test-Path -LiteralPath $license -PathType Leaf){Copy-Item -LiteralPath $license -Destination $work}
        $dest=Join-Path $work 'src';[void][IO.Directory]::CreateDirectory($dest)
        $allowed=@('Build.ps1','Test.ps1','Publish.ps1','VCC.ico','Launcher.xaml','MiamiBanner.jpg')
        Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object {$_.Extension -eq '.cs' -or $_.Name -in $allowed} | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $dest}
        $archive=Join-Path $OutputDirectory ("Victory-Control-Center-v"+$version+".zip")
        if(Test-Path -LiteralPath $archive){throw "Release archive already exists: $archive"}
        Compress-Archive -Path (Join-Path $work '*') -DestinationPath $archive
        (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash | Set-Content -LiteralPath ($archive+'.sha256') -Encoding ASCII
        Write-Host "OPTIONAL SOURCE ZIP: $archive"
    }
    Write-Host 'Upload the standalone EXE to the GitHub Release. No runtime components or local settings included.'
}finally{if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}}
