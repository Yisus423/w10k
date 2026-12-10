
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
  * Genera `~/.config/w10k/w10k.json`.

---

## 3. Estructura del Repositorio

```text
w10k/
├── src/
│   ├── W10k.Core/                 # Proyecto C# (ClassLib -> net8.0/net9.0)
│   │   ├── W10k.Core.csproj
│   │   ├── ModuleLifecycle.cs     # IModuleAssemblyInitializer & Cleanup
│   │   ├── PromptEngine.cs        # Renderizador ANSI de baja asignación (Span<T>)
│   │   ├── Git/
│   │   │   └── GitStatusClient.cs # Cliente stdin/stdout para gitstatusd
│   │   ├── Segments/              # IPromptSegment (Directory, Git, Duration, Status)
│   │   ├── Config/                # Serialización JSON y asistente `w10k configure`
│   │   └── Cmdlets/               # Cmdlet `Invoke-W10kConfigure`
│   └── W10k.Module/               # Manifiesto PowerShell (.psd1) y script bootstrap (.psm1)
├── bin/
│   └── gitstatusd/                # Binario gitstatusd-windows-x86_64.exe
├── scripts/
│   └── install.ps1                # Instalador 1-liner (verifica pwsh 7+, ExecutionPolicy, Nerd Font)
├── tests/
│   └── W10k.Benchmarks/           # BenchmarkDotNet (latencia de renderizado y memoria)
├── SPEC.md
└── README.md
```

---

## 4. Plan de Ejecución (4 Semanas)
* **Semana 1:** Esqueleto `.csproj`, `PromptEngine` con ANSI TrueColor, segmentos locales (`Directory`, `Status`, `Duration`) y *Transient Prompt*.
* **Semana 2:** `GitStatusClient` por *pipes*, manejo de ciclo de vida del demonio y redibujado asíncrono seguro con `PSConsoleReadLine::InvokePrompt()`.
* **Semana 3:** Implementación de `w10k configure` con vista previa en vivo y presets (*Lean*, *Rainbow*, *Pure*).
* **Semana 4:** Script `install.ps1` automatizado, *benchmarks* contra Oh My Posh/Starship y publicación en PowerShell Gallery.
