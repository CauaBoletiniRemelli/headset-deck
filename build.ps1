# Gera os arquivos de distribuição em artifacts\:
#   HeadsetDeck-<versão>-portable.exe   executável único, não precisa instalar
#   HeadsetDeck-<versão>-Setup.exe      instalador (precisa do Inno Setup 6)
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
if (-not $iscc) { Write-Warning 'Inno Setup 6 não encontrado: instalador não gerado.'; return }
& $iscc /Q "/DAppVersion=$version" installer\HeadsetDeck.iss
if ($LASTEXITCODE) { throw 'Inno Setup falhou' }

Get-ChildItem artifacts -File | ForEach-Object {
    '{0,-40} {1,6:N1} MB  SHA256 {2}' -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName).Hash
}
