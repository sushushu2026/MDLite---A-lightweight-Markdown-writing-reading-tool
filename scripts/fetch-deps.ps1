$ErrorActionPreference = 'Stop'
$deps = Join-Path $PSScriptRoot '..\deps'
$target = Join-Path $deps 'vditor'
$version = '3.10.9'
$sha512 = '70913FA4CBFF920DDD5BD4C8A007B6541338088D49B93123B03F1886F7AA6199BC878A637174A662DBBFD1056A1FAFCA03605E517BD98A5AF2397970868D9066'

function Test-VditorPackage($folder) {
    foreach ($file in 'package.json','dist\index.min.js','dist\index.css','dist\js\lute\lute.min.js') {
        if (!(Test-Path -LiteralPath (Join-Path $folder $file) -PathType Leaf)) { return $false }
    }
    return (Get-Content (Join-Path $folder 'package.json') -Raw -Encoding UTF8 | ConvertFrom-Json).version -eq $version
}

if (Test-VditorPackage $target) {
    Write-Host "Vditor $version already present."
    return
}
if ((Test-Path $target) -and (Get-ChildItem $target -Force)) {
    throw "Unexpected contents in $target. Check the existing package."
}

New-Item -ItemType Directory -Force -Path $deps | Out-Null
$stage = Join-Path $deps ([guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $stage | Out-Null
try {
    $archive = Join-Path $stage 'vditor.tgz'
    curl.exe -fsSL --retry 3 "https://registry.npmjs.org/vditor/-/vditor-$version.tgz" -o $archive
    if ($LASTEXITCODE -ne 0) { throw 'Download failed.' }
    if ((Get-FileHash $archive -Algorithm SHA512).Hash -ne $sha512) { throw 'SHA512 mismatch.' }
    tar.exe -xf $archive -C $stage
    $package = Join-Path $stage 'package'
    if ($LASTEXITCODE -ne 0 -or !(Test-VditorPackage $package)) { throw 'Invalid Vditor package.' }
    if (Test-Path $target) { [IO.Directory]::Delete($target) }
    Move-Item -LiteralPath $package -Destination $target
    Write-Host "Vditor $version installed."
}
finally {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
