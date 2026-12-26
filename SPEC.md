
# SPEC.md — `w10k` (Fast, Native Async Prompt for PowerShell 7+)

## 1. Visión y Objetivo
**`w10k`** es un motor de *prompt* de latencia cero para **PowerShell 7+ (`pwsh`)**, inspirado en **Powerlevel10k (Zsh)** y **Tide (Fish)**, construido como un módulo binario nativo en **C# (.NET 8/9+)** con integración asíncrona hacia **`gitstatusd`**.

* **Meta v1.0:** Reemplazar la lentitud de los motores basados en procesos externos (Oh My Posh, Starship) mediante ejecución en memoria, renderizado instantáneo sin bloquear el cursor y configuración interactiva en un comando (`w10k configure`).
* **Target exclusivo:** PowerShell 7.4+ (`net8.0` / `net9.0`) en Windows. (Windows PowerShell 5.1 queda descartado por limitaciones de rendimiento y falta de soporte nativo ANSI).

---

## 2. Arquitectura del Sistema

### 2.1. Módulo Binario en C# (`W10k.dll`)
* **SDK:** `System.Management.Automation` (sin dependencias pesadas).
* **Ciclo de Vida (`IModuleAssemblyInitializer` / `IModuleAssemblyCleanup`):**
  * `OnImport()`: Inicializa el pool de configuración, arranca el proceso demonio `gitstatusd` en segundo plano y registra los hooks de `PSReadLine`.
  * `OnRemove()`: Termina limpiamente el proceso hijo `gitstatusd.exe` para evitar procesos huérfanos.
* **Punto de entrada ultra rápido:** La función `prompt` de PowerShell invoca directamente un método estático compilado (`[W10k.PromptEngine]::Render($?)`) evitando el *overhead* de *pipelines* de *cmdlets*.

### 2.2. Renderizado Asíncrono en 3 Fases (Cero Bloqueo)
1. **Fase 1 — Instantáneo (0 ms):** Al presionar `Enter`, `PromptEngine` dibuja de inmediato los segmentos locales cacheados (ruta actual acortada estilo Tide, código de salida `$?`, duración del comando anterior, indicador de administrador) usando `Span<char>` y secuencias ANSI TrueColor (`\e[38;2;...m`).
2. **Fase 2 — Asíncrono (~2–5 ms):** Si el directorio pertenece a un repositorio Git, se envía una consulta no bloqueante a `gitstatusd`. Al recibir respuesta en un hilo secundario (`Task.Run`), se actualiza la caché del repo y se invoca `[Microsoft.PowerShell.PSConsoleReadLine]::InvokePrompt()` para refrescar la línea sin mover el cursor ni perder teclas escritas.
3. **Fase 3 — Transient Prompt:** Antes de ejecutar el comando ingresado, el *prompt* anterior colapsa a un símbolo minimalista (`❯ `) manteniendo limpio el historial visual.

### 2.3. Cliente `gitstatusd` por Pipes (`stdin`/`stdout`)
* **Proceso persistente:** Ejecuta `gitstatusd-windows-x86_64.exe` una sola vez con `RedirectStandardInput = true` y `RedirectStandardOutput = true` usando `UTF8Encoding(false)` (sin BOM).
* **Protocolo:** Delimitador de campos `\x1f` (ASCII 31) y delimitador de registros `\x1e` (ASCII 30).
* **Control de concurrencia:** Cada petición incluye un `RequestId` incremental; las respuestas con IDs obsoletos (por cambios rápidos de `cd`) se descartan automáticamente.

### 2.4. Modelo Modular de Segmentos (`IPromptSegment`)
Inspirado en la simplicidad de **Tide**, el *prompt* se compone de listas configurables (`LeftSegments`, `RightSegments`):
* `DirectorySegment`: Acortamiento inteligente de rutas padres (`~/P/w/src`), indicador de solo lectura.
* `GitSegment`: Rama, *commits* ahead/behind, *staged*, *unstaged*, *untracked*, *conflicts*, con cambio dinámico de color según estado (limpio / sucio / conflicto).
* `DurationSegment`: Tiempo de ejecución del último comando (visible solo si supera el umbral, ej. `> 2000ms`).
* `StatusSegment`: Código de salida del último comando y estado de elevación (Admin).

### 2.5. Asistente Interactivo (`w10k configure`)
* Configurador TUI ligero en consola (sin dependencias externas) con vista previa en vivo mediante teclas numéricas (`1`, `2`, `3`):
  * Presets visuales: **Lean** (minimalista), **Classic**, **Rainbow** (bloques Powerline), **Pure**.
  * Selección de separadores (Nerd Fonts vs. ASCII fallback), *Transient Prompt* (Sí/No) y *Right Prompt*.
  * Escribe solo sus siete ajustes como variables de entorno de usuario `W10K_*` y las aplica de inmediato (sin archivo de configuración).

---

## 3. Configuración por variables de entorno y extensibilidad

No existe archivo de configuración: `w10k.json` y `W10K_CONFIG_PATH` fueron eliminados. Cada ajuste se lee de variables de entorno `W10K_*` en este orden: entorno del proceso, entorno de usuario de Windows y valor por defecto. Se leen al importar el módulo, en `w10k reload` y después de guardar desde el asistente.

* **Ajustes**: `W10K_PRESET` (lean|classic|rainbow|pure), `W10K_SEPARATOR` (nerd|ascii), `W10K_HEIGHT` (one|two), `W10K_TRANSIENT` y `W10K_RIGHT_PROMPT` (booleanos), `W10K_TIME` (none|12|24), `W10K_COLOR_MODE` (truecolor|256|8|auto), `W10K_DURATION_THRESHOLD` y `W10K_WAIT_BUDGET` (ms), `W10K_LEFT_ITEMS`, `W10K_RIGHT_ITEMS` y `W10K_COLOR_<ROLE>`. Los valores inválidos vuelven al valor por defecto y se reportan como advertencias en `w10k status` y `w10k doctor`.
* **Asistente**: `w10k configure` escribe solo sus siete claves (`W10K_PRESET`, `W10K_SEPARATOR`, `W10K_COLOR_MODE`, `W10K_HEIGHT`, `W10K_TRANSIENT`, `W10K_RIGHT_PROMPT`, `W10K_TIME`) como variables de entorno de usuario, las replica en el proceso actual y las aplica de inmediato; `(p)` imprime líneas `$env:W10K_* = '...'` sin guardar.
* **Ítems y diseño**: listas `W10K_LEFT_ITEMS` / `W10K_RIGHT_ITEMS` con los integrados `dir`, `git`, `duration`, `time`, `status` y `newline`; sin lista explícita se conserva el diseño por defecto. `newline` traslada el salto de línea a la lista; los ítems derechos distintos de `duration`/`time` se dibujan en línea.
* **Colores**: `W10K_COLOR_<ROLE>` acepta `#RRGGBB`, índice xterm 16-255, `ansi:0-7`/`theme:0-7` o `none`/`default`. Las paletas personales (Ayu) viven en el entorno del usuario, nunca en los presets del repositorio.
* **Ítems personalizados síncronos**: `function global:w10k_item_<nombre> { param($Context) ... }` devuelve un texto o un objeto con `Text` y opcionales `Foreground`/`Background`. Se resuelven una vez al importar o en `w10k reload` y solo se invocan si están en la lista activa. Bloquean el prompt: son para consultas rápidas; más de 50 ms se reporta como ítem lento.
* **Ítems de comando asíncronos**: `function global:w10k_command_<nombre> { @{ Command; Arguments; Pattern; Format; Prefix; Suffix; CacheMs; TimeoutMs; Foreground; Background } }` es un descriptor puro evaluado al importar o recargar. El motor ejecuta el proceso en segundo plano, guarda en caché el texto formateado por directorio, refresca tras `CacheMs`, mata el proceso al vencer `TimeoutMs` conservando el último valor bueno y reporta fallos en `w10k status`/`doctor`. El primer render no muestra nada y el valor aparece en el prompt siguiente. Si existen ambos ítems para un nombre, gana el síncrono con advertencia.
* **Recarga**: `w10k reload` relee las variables y vuelve a registrar las funciones `w10k_item_*` / `w10k_command_*`.
* **Gaps documentados**: actualización del comando asíncrono recién en el prompt siguiente (sin repintado en Windows), caché en memoria por shell, ítems síncronos bloqueantes, ítems derechos personalizados en línea, el asistente solo toca sus claves, `doctor -Fix` no edita variables de entorno y no hay ruta de migración desde JSON.
* **Skill para usuarios**: `skills/w10k-extend/SKILL.md` guía a agentes y usuarios para extender w10k con ítems y paletas propias.

---

## 4. Estructura del Repositorio

```text
w10k/
├── src/
│   ├── W10k.Core/                 # Proyecto C# (ClassLib -> net8.0/net9.0)
│   │   ├── W10k.Core.csproj
│   │   ├── ModuleLifecycle.cs     # IModuleAssemblyInitializer & Cleanup
│   │   ├── Engine.cs              # Renderizador ANSI y composición de ítems
│   │   ├── W10kConfig.cs          # Configuración desde variables de entorno W10K_*
│   │   ├── CustomItems.cs         # Ítems personalizados sync y comandos async con caché
│   │   ├── Git/
│   │   │   └── GitStatusClient.cs # Cliente stdin/stdout para gitstatusd
│   │   └── Segments/              # IPromptSegment (Directory, Git, Duration, Status, Time)
│   └── W10k.Module/               # Manifiesto PowerShell (.psd1) y script bootstrap (.psm1)
│       └── StartupDiscovery.ps1   # Descubrimiento del arranque compartido con el instalador
├── bin/
│   └── gitstatusd/                # Binario gitstatusd-windows-x86_64.exe
├── .github/
│   └── workflows/ci.yml           # CI en windows-latest: suite C#, sims, Pester 5 e instalador
├── scripts/
│   ├── install.ps1                # Instalador 1-liner (verifica pwsh 7+, ExecutionPolicy, Nerd Font)
│   └── install-helpers.ps1        # Bloqueos de archivo, hashes y versionado side-by-side
├── skills/
│   └── w10k-extend/SKILL.md       # Skill para extender w10k con ítems y paletas propias
├── tests/
│   ├── W10k.Core.Tests/           # Pruebas unitarias C# (dotnet test)
│   ├── W10k.Benchmarks/           # BenchmarkDotNet (latencia de renderizado y memoria)
│   ├── StartupDiscovery.Tests.ps1 # Pester 5: descubrimiento del archivo de arranque
│   └── Installer.Tests.ps1        # Pester 5: bloqueos, side-by-side y smoke del instalador
├── SPEC.md
└── README.md
```

### 4.1 Pruebas y CI

- `dotnet test tests/W10k.Core.Tests`: suite C# (127 pruebas).
- `tests/{colors,duration,duration-stale,time,extend}-sim.ps1`: simulaciones del prompt en ConsoleHost con salida redirigida.
- `tests/StartupDiscovery.Tests.ps1` y `tests/Installer.Tests.ps1` (Pester 5): descubrimiento del archivo de arranque y manejo de bloqueos/versiones side-by-side del instalador.
- `.github/workflows/ci.yml` (GitHub Actions `windows-latest`): instala desde cero, descarga `gitstatusd`, corre la suite C#, las cinco simulaciones, Pester 5 y un smoke del instalador en un destino temporal con `-NoProfileImport`.

---

## 5. Plan de Ejecución (4 Semanas)
* **Semana 1:** Esqueleto `.csproj`, `PromptEngine` con ANSI TrueColor, segmentos locales (`Directory`, `Status`, `Duration`) y *Transient Prompt*.
* **Semana 2:** `GitStatusClient` por *pipes*, manejo de ciclo de vida del demonio y redibujado asíncrono seguro con `PSConsoleReadLine::InvokePrompt()`.
* **Semana 3:** Implementación de `w10k configure` con vista previa en vivo y presets (*Lean*, *Rainbow*, *Pure*).
* **Semana 4:** Script `install.ps1` automatizado, *benchmarks* contra Oh My Posh/Starship y publicación en PowerShell Gallery.
