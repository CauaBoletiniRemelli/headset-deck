# Gera os arquivos de distribuição em artifacts\:
#   HeadsetDeck-<versão>-portable.exe   executável único, não precisa instalar
#   HeadsetDeck-<versão>-Setup.exe      instalador (precisa do Inno Setup 6)
#   SHA256SUMS.txt                      hashes para conferir os downloads
#
#   -RequireInstaller   falha se o Inno Setup não estiver instalado (usado no GitHub Actions)
param([switch]$RequireInstaller)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
Remove-Item artifacts -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish src/HeadsetConfig.App -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o artifacts/publish
if ($LASTEXITCODE) { throw 'dotnet publish falhou' }
Copy-Item artifacts/publish/HeadsetDeck.exe "artifacts/HeadsetDeck-$version-portable.exe"

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
          "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
          "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc /Q "/DAppVersion=$version" installer\HeadsetDeck.iss
    if ($LASTEXITCODE) { throw 'Inno Setup falhou' }
} elseif ($RequireInstaller) {
    throw 'Inno Setup 6 não encontrado.'
} else {
    Write-Warning 'Inno Setup 6 não encontrado: instalador não gerado.'
}

$files = Get-ChildItem artifacts -File -Filter *.exe
$files | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName).Hash.ToLower(), $_.Name } |
    Set-Content artifacts/SHA256SUMS.txt -Encoding ascii
$files | ForEach-Object { '{0,-40} {1,6:N1} MB' -f $_.Name, ($_.Length / 1MB) }
Get-Content artifacts/SHA256SUMS.txt
