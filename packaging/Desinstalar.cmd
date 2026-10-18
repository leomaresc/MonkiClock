@echo off
setlocal
set "HERE=%~dp0"
if "%HERE:~-1%"=="\" set "HERE=%HERE:~0,-1%"
set "EXE=%HERE%\MonkiClock.exe"

echo.
echo   MonkiClock - quitar del inicio automatico
echo   ========================================
echo.

if exist "%EXE%" (
    "%EXE%" --uninstall
) else (
    echo   Aviso: no se encontro MonkiClock.exe, se limpia el registro igual.
    reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v MonkiClock /f >nul 2>&1
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=[Environment]::GetFolderPath('Programs'); Remove-Item (Join-Path $d 'MonkiClock.lnk') -Force -ErrorAction SilentlyContinue" >nul 2>&1

echo   Listo. MonkiClock ya no se inicia con Windows y se cerro la app.
echo.
echo   Para eliminarlo por completo, borra esta carpeta. Si quieres
echo   borrar tambien tus ciudades y preferencias, elimina la carpeta:
echo     %APPDATA%\MonkiClock
echo.
pause
endlocal
