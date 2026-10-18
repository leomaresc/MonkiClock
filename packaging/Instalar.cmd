@echo off
setlocal
set "HERE=%~dp0"
if "%HERE:~-1%"=="\" set "HERE=%HERE:~0,-1%"
set "EXE=%HERE%\MonkiClock.exe"

echo.
echo   MonkiClock - configuracion inicial
echo   ==================================
echo.
echo   Carpeta: %HERE%
echo.

if not exist "%EXE%" (
    echo   [ERROR] No se encontro MonkiClock.exe junto a este archivo.
    echo           Asegurate de ejecutar Instalar.cmd dentro de la carpeta
    echo           completa de MonkiClock.
    echo.
    pause
    endlocal
    exit /b 1
)

echo   [1/3] Registrando el inicio automatico con Windows...
"%EXE%" --install
if errorlevel 1 (
    echo   [ERROR] No se pudo registrar el inicio automatico.
    echo.
    pause
    endlocal
    exit /b 1
)

echo   [2/3] Creando acceso directo en el menu Inicio...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=[Environment]::GetFolderPath('Programs'); $s=(New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $d 'MonkiClock.lnk')); $s.TargetPath='%EXE%'; $s.WorkingDirectory='%HERE%'; $s.Description='Convertidor de hora'; $s.Save()" >nul 2>&1
if errorlevel 1 echo   (aviso) No se pudo crear el acceso directo. No es grave.

echo   [3/3] Iniciando MonkiClock...
start "" "%EXE%"

echo.
echo   Listo. MonkiClock ya se inicia automaticamente con Windows.
echo.
echo   - Lo encontraras junto al reloj (bandeja del sistema). Si no ves el
echo     icono, haz clic en la flecha "^" y arrastralo hacia afuera.
echo   - Atajo para abrir el convertidor: Alt + Shift + T
echo.
echo   IMPORTANTE: no muevas ni renombres esta carpeta. El inicio
echo   automatico apunta a esta ruta exacta. Si la mueves, vuelve a
echo   ejecutar Instalar.cmd.
echo.
pause
endlocal
