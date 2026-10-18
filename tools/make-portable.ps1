# Arma la carpeta portable que se copia al PC destino.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-portable.ps1
#
# Resultado: dist\MonkiClock\  con MonkiClock.exe + Instalar.cmd + Desinstalar.cmd + LEEME.txt
#
# Native AOT produce un unico .exe autocontenido, asi que la carpeta no lleva nada mas:
# ni runtime de .NET, ni DLLs, ni instalador.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist\MonkiClock'

Push-Location $root
try {
    # Windows no deja sobrescribir el .exe si la app esta corriendo desde publish\.
    $running = Get-Process MonkiClock -ErrorAction SilentlyContinue
    if ($running) {
        Write-Host "==> Cerrando $($running.Count) instancia(s) de MonkiClock para poder recompilar"
        $running | Stop-Process -Force
        Start-Sleep -Milliseconds 600
    }

    Write-Host '==> dotnet publish -c Release -r win-x64'
    dotnet publish -c Release -r win-x64
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish fallo (exit $LASTEXITCODE)" }

    $built = Join-Path $root 'bin\Release\net8.0-windows\win-x64\publish\MonkiClock.exe'
    if (-not (Test-Path $built)) { throw "No se genero $built" }

    # Native AOT delay-loads vcruntime140_cor3.dll (it is NOT in the import table, so it only blows
    # up at runtime). Without it next to the .exe the app crashes on exit with DllNotFoundException.
    # The other cor3 DLLs in publish\ are unused WPF leftovers and are deliberately not shipped.
    $vcRuntime = Join-Path (Split-Path $built -Parent) 'vcruntime140_cor3.dll'
    if (-not (Test-Path $vcRuntime)) { throw "Falta vcruntime140_cor3.dll en la salida de publish" }

    if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
    New-Item -ItemType Directory -Path $dist -Force | Out-Null

    Copy-Item $built $dist
    Copy-Item $vcRuntime $dist
    Copy-Item (Join-Path $root 'packaging\Instalar.cmd') $dist
    Copy-Item (Join-Path $root 'packaging\Desinstalar.cmd') $dist

    # Notepad de cualquier version lee UTF-8 con BOM sin equivocarse con los acentos.
    $leeme = Get-Content (Join-Path $root 'packaging\LEEME.txt') -Raw
    Set-Content -Path (Join-Path $dist 'LEEME.txt') -Value $leeme -Encoding UTF8

    Write-Host ''
    Write-Host '==> Carpeta portable lista'
    Get-ChildItem $dist | ForEach-Object {
        '{0,-20} {1,10:N1} KB' -f $_.Name, ($_.Length / 1KB)
    }
    $totalMb = (Get-ChildItem $dist -Recurse | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ('{0,-20} {1,10:N1} MB' -f 'TOTAL', $totalMb)
    Write-Host ''
    Write-Host "Copia esta carpeta al PC destino y ejecuta Instalar.cmd una vez:"
    Write-Host "  $dist"
}
finally {
    Pop-Location
}
