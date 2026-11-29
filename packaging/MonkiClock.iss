; MonkiClock — instalador por usuario (sin privilegios de administrador).
;
; Compilar:
;   ISCC.exe /DMyAppVersion=1.2.0 packaging\MonkiClock.iss
; tools\make-release.ps1 lo hace por ti, además escribe el manifest.json
; que la app busca en los releases de GitHub.
;
; La app se actualiza a sí misma con:
;   MonkiClock-Setup-X.Y.Z.exe /SILENT /CLOSEAPPLICATIONS /UPDATE /DIR="<carpeta actual>"
; por eso el modo /UPDATE relanza el programa al terminar.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppName "MonkiClock"
#define MyAppExeName "MonkiClock.exe"
; Ruta de la salida de `dotnet publish` (relativa a este .iss).
#define PublishDir "..\bin\Release\net8.0-windows\win-x64\publish"

[Setup]
; Id fijo: es lo que Windows usa para saber que es "la misma app" al actualizar o desinstalar.
AppId={{7B7F0E9C-3A2D-4E5B-9C1F-6A8D2E4B7C31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=MonkiClock
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Per-user: sin UAC y sin escribir en Program Files.
PrivilegesRequired=lowest
; .NET 8 no arranca en anteriores a Windows 10 1607.
MinVersion=10.0.14393
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=MonkiClock-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
; El mono también en el propio instalador.
SetupIconFile=..\assets\MonkiClock.ico
; Si la app sigue viva al actualizar, la cerramos: sólo copiamos ficheros en silencio.
CloseApplications=yes
RestartApplications=no

[Tasks]
; Arranca con la sesión (se puede desmarcar; la app también lo alterna desde su menú).
Name: "startup"; Description: "Iniciar con Windows"; Flags: checkedonce
Name: "desktopicon"; Description: "Acceso directo en el escritorio"; Flags: unchecked

[Files]
Source: "{#PublishDir}\MonkiClock.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\vcruntime140_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; \
  ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
; Tras una actualización (la app nos lanzó y ya salió): la volvemos a arrancar.
Filename: "{app}\{#MyAppExeName}"; Flags: nowait runasoriginaluser; Check: IsUpdate
; Instalación normal: opción en la última página (en modo silencio no se lanza nada).
Filename: "{app}\{#MyAppExeName}"; Description: "Abrir {#MyAppName}"; \
  Flags: nowait postinstall skipifsilent; Check: not IsUpdate

[Code]
function CmdLineParamExists(const Value: string): Boolean;
var
  I: Integer;
  Upper: string;
begin
  Upper := UpperCase(Value);
  for I := 1 to ParamCount do
    if UpperCase(ParamStr(I)) = Upper then
    begin
      Result := True;
      Exit;
    end;
  Result := False;
end;

function IsUpdate: Boolean;
begin
  Result := CmdLineParamExists('/UPDATE');
end;
