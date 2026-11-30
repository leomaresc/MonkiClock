# MonkiClock 🐵🕐

Convertidor de husos horarios para Windows que vive en la **bandeja del sistema**.

Sin instalador, sin runtime que instalar: un único `.exe` nativo que arranca en ~140 ms y
ocupa alrededor de **15 MB de RAM** en reposo. Por defecto sólo está en la bandeja; si
necesitas más sitio, el menú **Abrir** levanta una ventana normal con la misma vista.

Hecho para una persona concreta (mi esposa) que trabaja con gente en Estados Unidos y
sólo necesita saber *"¿qué hora es allá?"* sin abrir el navegador ni la calculadora.

---

## ¿Por qué se llama MonkiClock?

Porque mi esposa y yo nos decimos **"monkey"** o **"mono"** cariñosamente. De ahí salió
el nombre, y de ahí también el 🐵.

Y hay una segunda razón: es una app **deliberadamente sencilla**. Hace una sola cosa, la
hace rápido y no pretende ser un producto serio ni competir con nada. El nombre tan poco
serio es honesto con lo que es.

---

## Cómo se ve

Una **tabla ancha con línea de tiempo de 24 horas por ciudad**: cada fila pinta su día
completo (celdas de noche, crepúsculo y día) y la hora elegida queda marcada en la misma
columna de todas las filas, porque es un solo instante visto desde varias ciudades.

Esa hora queda enmarcada por un **cuadro de esquinas redondeadas** en el color del tema, que
recorre la columna entera dentro de la lista —sin meterse ni en la tira de días ni en el pie—,
por encima de las celdas. Así la hora que estás viendo nunca se pierde: se ve igual con siete
filas que con una sola, y sigue ahí aunque desplaces la lista.

Hay **cuatro temas**: automático (sigue a Windows), claro, oscuro y pastel. Se eligen desde
el botón **Tema** de la cabecera o desde el menú de la bandeja y se aplican al instante,
sin cerrar el panel.

| Automático / Claro | Oscuro | Pastel |
|:---:|:---:|:---:|
| ![Tema claro](docs/tema-claro.png) | ![Tema oscuro](docs/tema-oscuro.png) | ![Tema pastel](docs/tema-pastel.png) |

*(El diseño original de referencia está en [`referencia.png`](referencia.png).)*

---

## Qué hace

- **Una sola línea de tiempo compartida.** Arrastras sobre cualquier fila y todas las
  ciudades se mueven juntas: es el mismo instante visto desde cada ciudad. También puedes
  hacer clic en la hora exacta que te interesa.
- **Hora por hora y media hora.** La línea de tiempo se lee en pasos de 30 minutos: la celda
  iluminada es la hora y la **cápsula blanca** de dentro dice en qué mitad estás (izquierda
  en punto, derecha en y media). Clic donde quieras, arrastra, o escribe `15:30`, `1530`
  o `15.30` en el campo.
- **Marco de la hora.** La hora elegida queda encerrada en un recuadro redondeado que recorre
  su columna dentro de la lista: se ve siempre, por encima de las celdas, sin importar cuántas
  filas haya ni dónde estés desplazado. Al arrastrar se pega al puntero sin saltos, y en los
  saltos (clic, cambio de día) se desliza hasta su columna.
- **Selector de días.** Chips con la semana (`VIE 20`, `SÁB 21`…) y flechas para mover la
  semana; ves el salto de día (viernes/sábado) en cada fila y el offset real de esa fecha,
  incluido el horario de verano.
- **Convierte la hora entre ciudades al instante.** Eliges una ciudad de origen, escribes
  una hora (o dejas la hora actual) y ves esa misma hora en todas las ciudades de tu lista.
- **Siglas en inglés.** Cada ciudad muestra su abreviatura oficial (EST/EDT, CST/CDT,
  MST/MDT, PST/PDT, AKST/AKDT, HST, CLT/CLST) junto al offset UTC y un offset compacto
  (`−3`, `+5:30`).
- **Modo en vivo.** Por defecto muestra la hora real, actualizándose sola. En cuanto
  escribes una hora o eliges un día, pasa a modo fijo. El botón **Ahora** vuelve a la hora real.
- **Ordenar a tu gusto.** Arrastra el asa de una fila para moverla; el orden se guarda.
- **Quitar ciudades.** La **×** de la fila, o clic derecho → *Quitar de la lista*.
- **Sólo Chile y Estados Unidos.** No hay países ni ciudades de fuera: la lista por defecto es
  **Santiago + los ocho husos de EE. UU.**, y el menú de agregar trae **~56 ciudades
  estadounidenses** agrupadas por huso (Este, Central, Montaña, Arizona, Pacífico, Alaska,
  Hawái) más Santiago. Ninguna lleva país debajo: sólo la ciudad y su offset.
- **Ciudades que comparten hora.** Cada fila es una ciudad, no un huso: **Miami y Nueva York
  pueden estar las dos a la vez**, con el mismo offset y la misma hora, para verlas juntas.
  Al agregar, sólo se oculta lo que ya está en la lista (por ciudad, nunca por huso).
- **Lista desplazable.** Rueda del ratón sobre la lista para recorrer todas las filas.
- **Cambiar el origen sin rodeos.** Clic derecho sobre cualquier fila → *Usar como origen*,
  o desde el menú del campo de origen (el origen actual sale marcado).
- **Cuatro temas.** Automático (sigue a Windows), claro, oscuro y pastel. Se cambian desde
  el botón **Tema** de la cabecera o desde el menú de la bandeja, y se aplican al instante
  sin cerrar el panel.
- **Elegir si arranca con Windows.** El pie del panel lleva el interruptor
  **Arrancar con Windows**, que lee y escribe la clave `Run` real (el menú de la bandeja
  hace lo mismo y se marca al abrirse, así que nunca mienten entre sí).
- **Panel o ventana.** Clic izquierdo / `Alt + Shift + T` abre el panel de bandeja;
  clic derecho → **Abrir** levanta una ventana normal, redimensionable, con barra de título.
- **Atajo global.** `Alt + Shift + T` abre/cierra el panel desde cualquier parte.
- **Todo salvo las actualizaciones, offline.** Las reglas de husos horarios las trae Windows:
  no hay cuentas ni telemetría. Lo único que toca la red es la comprobación de versión nueva
  (una petición al día, silenciosa si no hay nada).

La conversión entiende el **horario de verano** de cada huso, porque delega en
`TimeZoneInfo` del propio sistema operativo.

---

## Cómo funciona (por dentro)

```
Program.cs ─┬─ arranque, instancia única, hotkey, menú de bandeja
            └─ --install / --uninstall / --window
Core/
  TimeConverter.cs    el "motor": instante + zona -> hora local, medianoche, fechas
  ZoneCatalog.cs      Santiago + ciudades de EE. UU. agrupadas por huso <-> zona IANA
  Settings.cs         preferencias en %APPDATA%\MonkiClock\settings.json
  AutoStart.cs        inicio con Windows (clave Run de HKCU)
  SingleInstance.cs   mutex + mensajes para pedir "ábrete" (panel o ventana)
  UpdateChecker.cs    comprueba y descarga releases de GitHub (verificando el SHA-256)
  Diag.cs             error.log / trace.log
Tray/
  TrayIcon.cs         icono de bandeja con Shell_NotifyIcon
  ConverterHost.cs    crea el panel o la ventana al abrir, los destruye al cerrar
UI/
  ConverterForm.cs    contenedor: modo popup (sin borde, topmost) o modo ventana
  ConverterView.cs    la tabla: cabecera, chips de día, lista, scroll, reordenado
  CityRow.cs          fila: asa, ×, offset, ciudad, sigla, hora y timeline de 24 h
  Theme.cs            paletas (clara, oscura, pastel), métricas y tipografías
  ThemePicker.cs      elige el tema y lo aplica en caliente
  MenuTheme.cs, FlagPainter.cs, AppIcons.cs, ...
```

Alrededor: `assets\` (el icono, `MonkiClock.ico`, y su origen), `packaging\` (el `.iss` de
Inno, `LEEME.txt`, los `.cmd` portátiles) y `tools\` (`make-portable`, `make-release`,
`make-icon`).

Puntos clave del diseño:

1. **Por defecto no hay ventana principal.** Sólo un icono en la bandeja y un panel que
   aparece encima del icono. No aparece en la barra de tareas ni en Alt+Tab. La ventana
   normal sólo existe si la pides (menú **Abrir** o `--window`).
2. **El panel y la ventana se crean cuando los abres y mueren cuando los cierras.** Mientras
   la app está en segundo plano no existe nada de UI viva: por eso el consumo en reposo es
   tan bajo. Una sola vista (`ConverterView`) alimenta los dos modos, así que se comportan
   idénticos.
3. **Una sola línea de tiempo.** El ancla es la medianoche local del origen en la fecha
   elegida; cada fila convierte ese mismo instante a su huso. Por eso la celda seleccionada
   cae siempre en la misma columna y el salto de día se ve fila a fila.
4. **Native AOT.** El `.exe` es código máquina nativo, no IL. Arranca en milisegundos y no
   requiere tener .NET instalado en el PC.
5. **El registro de Windows manda.** Al arrancar, la app lee la clave `Run` y reconcilia
   con el archivo de ajustes, para que un `settings.json` perdido no desactive el
   arranque automático sin avisar.
6. **Sin permisos de administrador.** El inicio automático usa `HKCU\...\Run`, que es del
   usuario. Nada de servicios, tareas programadas, UAC ni instalación en `Program Files`.

### Números reales (medidos en Windows 11)

| Métrica | Valor |
|---|---|
| RAM en reposo (privada) | ~14,8 MB |
| RAM con el panel abierto | ~19 MB |
| RAM con la ventana abierta | ~17,4 MB |
| Arranque en frío hasta el bucle de mensajes | ~141 ms |
| Tamaño del `.exe` (autocontenido) | ~42,6 MB |

---

## Cómo instalarlo

### Opción A: instalador (recomendada)

Doble clic en **`MonkiClock-Setup-X.Y.Z.exe`** (del release de GitHub, o de `dist\` si lo
compilas tú). Es un instalador **por usuario**: no pide administrador ni escribe en
`Program Files`; va a `%LOCALAPPDATA%\Programs\MonkiClock`.

Durante la instalación hay dos casillas:

- **Iniciar con Windows** (marcado por defecto; también se alterna desde el menú de la bandeja).
- **Acceso directo en el escritorio** (desmarcado).

Al terminar quedan: el acceso directo en el menú Inicio, la entrada en **Aplicaciones y
características** con su desinstalador, y la app en marcha junto al reloj.

> Puede salir el aviso azul de SmartScreen (*"Windows protegió tu PC"*). Es normal en
> programas sin firma digital: **Más información → Ejecutar de todas formas**.
>
> En Windows 11 los iconos nuevos se esconden tras la flecha **`^`**: arrastra el icono
> hacia afuera una vez y queda fijo.

### Opción B: portátil (sin instalador)

Se copia una carpeta (generada con `tools\make-portable.ps1`, ver más abajo) a un lugar
definitivo — por ejemplo `C:\MonkiClock` — y se ejecuta **una sola vez**:

```
MonkiClock.exe            la app
vcruntime140_cor3.dll     runtime que el .exe necesita al lado
Instalar.cmd              puesta en marcha (una vez)
Desinstalar.cmd           quitar el inicio automático
LEEME.txt                 las mismas instrucciones para quien la use
```

`Instalar.cmd` hace tres cosas: registra el inicio con Windows en
`HKCU\...\Run\MonkiClock`, crea el acceso directo del menú Inicio y abre la app.

Sin scripts, la app acepta los comandos directamente:

```powershell
.\MonkiClock.exe --install      # activa el inicio automático
.\MonkiClock.exe --uninstall    # lo desactiva
.\MonkiClock.exe --window       # abre la ventana (si la app ya corre, se la pide)
.\MonkiClock.exe --check-update # comprueba si hay versión nueva (ver Actualizaciones)
```

Doble clic normal (sin argumentos) sencillamente abre la app. El inicio automático apunta a
la ruta exacta: si mueves la carpeta, vuelve a ejecutar `Instalar.cmd`.

---

## Actualizaciones desde GitHub

La app comprueba si hay versión nueva **8 segundos después de arrancar y luego una vez al
día**. Si la hay, sale un aviso en la bandeja y el menú muestra **Actualizar a X.Y.Z…**:
**nada se instala hasta que tú lo pidas** (clic en el aviso o en el menú).

Al aceptar:

1. Descarga el instalador a `%TEMP%` con `HttpClient`. Al no pasar por el navegador no lleva
   *Mark of the Web*, así que no aparece el aviso de "archivo descargado de otro equipo".
2. Verifica su **SHA-256** contra el del `manifest.json`. Si no coincide, no se ejecuta nada.
3. Lanza `MonkiClock-Setup-X.Y.Z.exe /SILENT /CLOSEAPPLICATIONS /UPDATE /DIR="<carpeta actual>"`
   y la app se cierra: el instalador la reemplaza en su sitio y la vuelve a arrancar.

Sin red, sin releases publicados o estando al día: no pasa nada y no hay mensajes.

Para publicar una versión nueva, sube `<Version>` en `MonkiClock.csproj` y:

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-release.ps1 -Notes "Qué hay de nuevo"
```

Compila la app y el instalador, escribe `dist\manifest.json` (versión, URL, SHA-256, notas)
e imprime el comando de `gh release create` para subir el `.exe` y el manifiesto juntos.

La app busca ese manifiesto en
`https://github.com/leomaresc/MonkiClock/releases/latest/download/manifest.json`, que es una
redirección directa al archivo del último release: **sin API, sin token y sin límite de
peticiones**. Para probarlo contra un manifiesto propio existe
`MONKICLOCK_UPDATE_URL=http://…/manifest.json`.

---

## Cómo desinstalarlo o quitar el inicio automático

Tres formas, de la más cómoda a la más manual:

1. **Desde la app:** clic derecho en el icono de la bandeja → desmarca **"Iniciar con Windows"**.
   Se apaga al instante.
2. **Desinstalando:** *Aplicaciones y características → MonkiClock → Desinstalar* si la
   instalaste con el instalador; o ejecuta `Desinstalar.cmd` si es la copia portátil. Quita
   el inicio automático, el acceso directo del menú Inicio y cierra la app. Tus ciudades y
   preferencias (`%APPDATA%\MonkiClock`) se conservan.
3. **A mano:** borra el valor `MonkiClock` de
   `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (editor del Registro) o con:

   ```powershell
   Remove-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name MonkiClock -ErrorAction SilentlyContinue
   ```

### Borrarlo del todo

1. Quita el inicio automático (arriba).
2. Borra la carpeta de MonkiClock.
3. Opcional: borra `%APPDATA%\MonkiClock` para eliminar también ciudades y preferencias.

El `settings.json` vive en `%APPDATA%\MonkiClock\settings.json` y no se deja nada más por
ahí aparte de un `error.log` si alguna vez algo falla.

---

## Compilar desde el código

Requisitos (sólo para quien compila, **no** para quien usa la app):

- **.NET 8 SDK**
- **Visual Studio Build Tools** con el workload *"Desarrollo de escritorio con C++"*
  (Native AOT necesita MSVC; no lo trae el SDK de .NET).
- **Inno Setup 6** (sólo para el instalador): `winget install JRSoftware.InnoSetup`
- `dumpbin`/`cl.exe` se localizan solos si MSVC está instalado.

```powershell
# Compilar y probar
dotnet build -c Release

# Publicar el .exe nativo autocontenido
dotnet publish -c Release -r win-x64

# Armar la carpeta portable en dist\MonkiClock
powershell -ExecutionPolicy Bypass -File tools\make-portable.ps1

# Instalador + manifest.json de una release (y el comando de gh)
powershell -ExecutionPolicy Bypass -File tools\make-release.ps1 -Notes "Qué hay de nuevo"
```

`tools\make-portable.ps1` cierra cualquier instancia en ejecución (Windows no deja
sobrescribir el `.exe` mientras corre), publica, y arma `dist\MonkiClock` con los 5 archivos
listos para copiar.

`tools\make-release.ps1` hace lo mismo, compila `packaging\MonkiClock.iss` con
`ISCC.exe /DMyAppVersion=<Version>` y escribe `dist\manifest.json` con el SHA-256 del
instalador: es el archivo que la app descarga desde el último release.

> **Detalle fácil de romper:** `vcruntime140_cor3.dll` no aparece en la tabla de imports del
> `.exe` (se carga de forma diferida), así que el binario compila y publica sin protestar pero
> falla **en tiempo de ejecución** si esa DLL no está al lado. El script de empaquetado lo
> copia y verifica explícitamente.

---

## Uso diario

| Acción | Cómo |
|---|---|
| Abrir/cerrar el panel | Clic izquierdo en el icono, o `Alt + Shift + T` |
| Abrir la ventana | Clic derecho en el icono → **Abrir** (o `MonkiClock.exe --window`) |
| Menú (iniciar con Windows, salir) | Clic derecho en el icono |
| Mover la hora de todas las ciudades | Arrastrar sobre cualquier fila de la línea de tiempo |
| Elegir una hora concreta | Clic en la celda de esa hora (**en su mitad izquierda para la hora
  en punto, en la derecha para y media**), o escribirla en el campo (`15:30`, `1530`, `15.30`) |
| Cambiar de día | Chips de la semana, o las flechas `<` `>` |
| Volver a la hora real | Botón **Ahora** |
| Cambiar el origen | Clic derecho en una fila → **Usar como origen**, o menú del campo de origen |
| Reordenar filas | Arrastrar el asa de la fila |
| Cambiar de tema | Botón **Tema** de la cabecera, o clic derecho en el icono → **Tema** |
| Arrancar con Windows | Interruptor del pie del panel, o menú del icono → **Iniciar con Windows** |
| Buscar actualizaciones | Clic derecho en el icono → **Buscar actualizaciones…** |
| Instalar una versión nueva | Clic derecho → **Actualizar a X.Y.Z…**, o clic en el aviso |
| Quitar una ciudad | La **×** de la fila, o clic derecho → **Quitar de la lista** |
| Agregar una ciudad | **+ Agregar ciudad o zona horaria** |
| Desplazar la lista | Rueda del ratón |

### Diagnóstico

Si algo falla, revisa `%APPDATA%\MonkiClock\error.log`. Para un rastro detallado del ciclo
de vida de la bandeja y el panel, define `MONKICLOCK_TRACE=1` antes de arrancar y mira
`trace.log`. También puedes forzar un tema con `MONKICLOCK_THEME=light`, `dark` o `pastel`,
útil para capturas, y apuntar la comprobación de actualizaciones a un manifiesto propio con
`MONKICLOCK_UPDATE_URL=http://…/manifest.json`.

---

## Estado del proyecto

App personal, terminada y en uso. No hay roadmap.

**Limitaciones conocidas:**

- El `.exe` no está firmado digitalmente, así que SmartScreen avisa la primera vez (y una
  actualización, aunque se verifique por SHA-256, tampoco está firmada: sin certificado no
  hay forma de demostrarle a Windows quién la hizo).
- La lista de "agregar" no tiene buscador: son ~56 ciudades de EE. UU. repartidas en siete
  submenús por huso (más Santiago), así que hay que moverse por el submenú del huso buscado.
- El panel es ancho (~1040 px): en pantallas pequeñas se ajusta al área de trabajo
  (mínimo 820 px) y la lista pasa a hacer scroll.
- Mover la carpeta después de instalar invalida la ruta del inicio automático (hay que
  re-ejecutar `Instalar.cmd`).
- Sólo Windows (usa WinForms y las zonas horarias del sistema).

**Créditos:** el icono es la carita de mono de
[Noto Color Emoji](https://github.com/googlefonts/noto-emoji) (Apache 2.0), regenerable con
`tools\make-icon.ps1` — detalles en `assets\CREDITS.txt`. El instalador usa
[Inno Setup](https://jrsoftware.org/isinfo.php) (freeware).

---

## English

**MonkiClock** is a tiny time-zone converter for Windows that lives in the system tray. No
installer, no .NET runtime required: a single native (Native AOT) `.exe` that starts in
~140 ms and idles at ~15 MB of RAM. By default it is tray-only; the **Abrir** menu entry
opens a regular, resizable window with the same view.

The view is a wide table with one 24-hour timeline per city: drag anywhere on a row and
every city moves together, because it is a single instant seen from several cities. The
timeline reads in half-hour steps (a capsule inside the lit cell says whether you are on the
hour or on the half). Day chips let you jump to another date and see each city's day rollover.
The hour being viewed sits inside a rounded outline that runs down its column within the list,
and four themes are available (follow Windows, light, dark and a pastel one) from the
**Tema** button.

The catalog is only Chile and the United States: Santiago plus ~56 US cities grouped by time
zone, with no country labels anywhere. Rows are identified by city, not by zone, so Miami and
Nueva York can be on the list at the same time — same hour, two rows to compare.

The name comes from "monkey"/"mono", a pet name my wife and I use with each other — and
also from the fact that this is a deliberately simple app that doesn't take itself too
seriously.

**To install:** run `MonkiClock-Setup-X.Y.Z.exe` (per-user, no admin, installs to
`%LOCALAPPDATA%\Programs\MonkiClock`, adds a Start Menu entry and an uninstaller). The
portable route still works: copy the folder anywhere and run `Instalar.cmd` once.
(Accept the SmartScreen prompt; the exe is unsigned.)

**Updates:** the app checks GitHub releases 8 s after starting and then once a day, shows a
tray balloon when a newer version exists, and only installs it after you accept — the
download is SHA-256-verified against the release's `manifest.json`.

**To remove the startup entry:** right-click the tray icon and untick *"Iniciar con
Windows"*, run `Desinstalar.cmd`, or uninstall from *Apps & features*.

Built with C# / .NET 8 / WinForms / Native AOT. Time-zone data comes from Windows itself,
so the app is fully offline.
