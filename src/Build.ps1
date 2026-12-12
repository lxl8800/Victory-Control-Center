param([string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'GTA6Launcher.exe'),[switch]$TestBuild,[string]$Repository='')
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$root=$PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $framework 'WPF'
$work=Join-Path ([IO.Path]::GetTempPath()) ('VictoryBuild-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    $icon=Join-Path $root 'VCC.ico'
    if(!(Test-Path -LiteralPath $icon -PathType Leaf)){throw 'Missing src/VCC.ico'}
    $gzip=Join-Path $work 'Launcher.xaml.gz'
    $in=[IO.File]::OpenRead((Join-Path $root 'Launcher.xaml'))
    $out=[IO.File]::Create($gzip)
    $zip=New-Object IO.Compression.GZipStream($out,[IO.Compression.CompressionLevel]::Optimal)
    try{$in.CopyTo($zip)}finally{$zip.Dispose();$in.Dispose();$out.Dispose()}
    Write-Host ("XAML: {0} -> {1} bytes" -f (Get-Item (Join-Path $root 'Launcher.xaml')).Length,(Get-Item $gzip).Length)
    if(!$Repository -and $env:GITHUB_REPOSITORY){$Repository=$env:GITHUB_REPOSITORY}
    if(!$Repository -and (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $root) '.git')) -and (Get-Command git -ErrorAction SilentlyContinue)){
        $Repository=(& git -C (Split-Path -Parent $root) config --get remote.origin.url 2>$null | Select-Object -First 1)
    }
    if(!$Repository){$Repository="lxl8800/Victory-Control-Center"}
    if($Repository){
        $Repository=$Repository.Trim().TrimEnd('/') -replace '^https://github\.com/','' -replace '^git@github\.com:','' -replace '\.git$',''
        if($Repository -notmatch '\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z' -or $Repository -ieq 'trustno1-coder/VIctory-NVIDIA'){throw 'Invalid VCC repository'}
    }
    $buildInfo=Join-Path $work 'VccBuild.cs'
    [IO.File]::WriteAllText($buildInfo,('static class VccBuild { internal const string Repository="'+$Repository+'"; }'),(New-Object Text.UTF8Encoding($false)))
    $src=@(Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | ForEach-Object {$_.FullName})
    $defines=@();if($TestBuild){$defines+=@("/define:VCC_PAGE_TESTS")}
    & (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:x64 /optimize+ /debug- /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xaml.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/resource:$gzip,Launcher.xaml.gz" "/resource:$root\ScrollBar.xaml,ScrollBar.xaml" "/resource:$root\MiamiBanner.jpg,MiamiBanner.jpg" "/win32icon:$icon" "/out:$OutputPath" @defines @src $buildInfo
    if($LASTEXITCODE -ne 0){throw 'Compiler failed'}
    Write-Host ("BUILD: {0} bytes" -f (Get-Item -LiteralPath $OutputPath).Length)
}finally{
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}
}
