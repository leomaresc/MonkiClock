# Prepara un release de GitHub: publica la app, compila el instalador, escribe el
# manifest.json (con su SHA-256) y deja listo el comando de `gh`.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-release.ps1 -Notes "Qué hay de nuevo"
#   powershell -ExecutionPolicy Bypass -File tools\make-release.ps1 -Version 1.2.0 -Notes "..."
#
# La versión tiene que coincidir con <Version> del .csproj: es la que la app compara
# contra el manifest, así que si no coincide, la app creería que hay actualización
# contra su propia versión (o que no la hay cuando sí).
param(
    [string]$Version = '',
    [string]$Notes = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = 'leomaresc/MonkiClock'

[xml]$csproj = Get-Content (Join-Path $root 'MonkiClock.csproj')
$csprojVersion = @($csproj.Project.PropertyGroup.Version) | Where-Object { $_ } | Select-Object -First 1

if (-not $Version) { $Version = $csprojVersion }
if ($Version -ne $csprojVersion) {
    throw "El csproj dice '$csprojVersion' y tú pides '$Version'. Cambia <Version> en MonkiClock.csproj primero."
}

$setupName = "MonkiClock-Setup-$Version.exe"
$url = "https://github.com/$repo/releases/download/v$Version/$setupName"

Write-Host "==> dotnet publish -c Release -r win-x64"
Push-Location $root
try {
    dotnet publish -c Release -r win-x64
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló (exit $LASTEXITCODE)" }

    $publish = Join-Path $root 'bin\Release\net8.0-windows\win-x64\publish'
    foreach ($f in 'MonkiClock.exe', 'vcruntime140_cor3.dll') {
        if (-not (Test-Path (Join-Path $publish $f))) { throw "Falta $f en la salida de publish" }
    }

    $iscc = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw "No encuentro ISCC.exe (Inno Setup 6). Instálalo con: winget install JRSoftware.InnoSetup" }

    Write-Host "==> Instalador $setupName"
    & $iscc "/DMyAppVersion=$Version" (Join-Path $root 'packaging\MonkiClock.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC falló (exit $LASTEXITCODE)" }

    $setup = Join-Path $root "dist\$setupName"
    if (-not (Test-Path $setup)) { throw "No se generó $setup" }

    $sha = (Get-FileHash $setup -Algorithm SHA256).Hash
    $manifest = [ordered]@{
        version = $Version
        url     = $url
        sha256  = $sha
        notes   = $Notes
    }
    $manifestPath = Join-Path $root 'dist\manifest.json'
    $manifest | ConvertTo-Json | Set-Content $manifestPath -Encoding UTF8

    Write-Host ''
    Write-Host "  version : $Version"
    Write-Host "  setup   : $setupName ($([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB)"
    Write-Host "  sha256  : $sha"
    Write-Host "  manifest: dist\manifest.json"
    Write-Host ''
    Write-Host 'Para publicarlo (necesita gh autenticado):'
    Write-Host "  gh release create v$Version `"$setup`" `"$manifestPath`" --title `"v$Version`" --notes `"$Notes`""

    if (Get-Command gh -ErrorAction SilentlyContinue) {
        Write-Host ''
        Write-Host '¿Lo publico yo? Pásame la orden y lo ejecuto.'
    } else {
        Write-Host ''
        Write-Host 'No hay gh CLI: publica el release a mano desde la web de GitHub.'
    }
}
finally {
    Pop-Location
}
