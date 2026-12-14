param(
    [bool]$SelfContained = $false,
    [string]$IsccPath,
    [string]$DotnetPath
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\MarkLite\MarkLite.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected Major.Minor.Patch in MarkLite.csproj.' }

function Find-Program([string]$explicit, [string]$program, [string[]]$locations) {
    if ($explicit) { return (Get-Item -LiteralPath $explicit -ErrorAction Stop).FullName }
    $command = Get-Command $program -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    foreach ($path in $locations) { if (Test-Path -LiteralPath $path -PathType Leaf) { return $path } }
    throw "Cannot find $program. Install it or specify its path."
}

$dotnet = Find-Program $DotnetPath 'dotnet.exe' @(
    "$env:ProgramFiles\dotnet\dotnet.exe",
    "$env:TEMP\MarkLite-sdk-8.0.428\dotnet.exe"
)
$iscc = Find-Program $IsccPath 'ISCC.exe' @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:TEMP\MarkLite-Inno6\ISCC.exe"
)
$release = Join-Path $root 'release'
if (Test-Path -LiteralPath $release) {
    $folder = Get-Item -LiteralPath $release -Force
    if (!$folder.PSIsContainer -or $folder.FullName -ne $release -or
        ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unsafe release directory.' }
    $children = Get-ChildItem -LiteralPath $release -Force
    foreach ($item in $children) {
        if ($item.Name -notin 'app','setup' -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected release entry: $($item.Name)"
        }
    }
    foreach ($item in $children) { Remove-Item -LiteralPath $item.FullName -Force -Recurse }
}
$app = Join-Path $release 'app'
$setup = Join-Path $release 'setup'
New-Item -ItemType Directory -Path $app,$setup -Force | Out-Null
& (Join-Path $PSScriptRoot 'fetch-deps.ps1')

$flag = $SelfContained.ToString().ToLowerInvariant()
$publish = @('publish',$project,'-c','Release','-r','win-x64','--self-contained',$flag,
    '-o',$app,"-p:PublishSingleFile=$flag","-p:IncludeAllContentForSelfExtract=$flag",
    '-p:DebugType=None','-p:DebugSymbols=false','-p:PublishTrimmed=false')
& $dotnet @publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }
if (!(Test-Path -LiteralPath (Join-Path $app 'MDLite.exe'))) { throw 'Missing MDLite.exe.' }
if ($SelfContained -and @(Get-ChildItem $app -File -Force -Recurse).Count -ne 1) {
    throw 'Single-file publish produced extra files.'
}
if (!$SelfContained) {
    foreach ($asset in 'Web\editor.html','vditor\dist\index.min.js','WebView2Loader.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $app $asset))) { throw "Missing $asset" }
    }
}
& $iscc /Qp "/DAppVersion=$version" "/DSelfContained=$flag" (Join-Path $root 'installer\setup.iss')
if ($LASTEXITCODE -ne 0) { throw 'ISCC failed.' }
Get-Item -LiteralPath (Join-Path $setup "MDLite-Setup-v$version.exe") | Select-Object FullName,Length
