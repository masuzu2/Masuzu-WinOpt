# Architecture

## Three-project layered solution

```
┌─────────────────────────────────────────────────────────┐
│  WinOpt.App  (WPF + WPF-UI)                             │
│  ─ Pages + ViewModels + Converters                      │
│  ─ Composition root (Microsoft.Extensions.Hosting DI)   │
└─────────────────────┬───────────────────────────────────┘
                      │ depends on
┌─────────────────────┴───────────────────────────────────┐
│  WinOpt.Infrastructure                                   │
│  ─ WmiHardwareAnalyzer   (WMI + GetLogicalProcessor…)   │
│  ─ PowerCfgRunner        (Process wrapper)              │
│  ─ PowerPlanService      (powrprof.dll P/Invoke)        │
│  ─ AdaptivePlanGenerator (intent → deltas)              │
│  ─ PlanBackupService     (snapshot + restore)           │
│  ─ PlanApplicationService (orchestrator)                │
└─────────────────────┬───────────────────────────────────┘
                      │ depends on
┌─────────────────────┴───────────────────────────────────┐
│  WinOpt.Core                                             │
│  ─ Domain records (HardwareProfile, PowerPlan, etc.)    │
│  ─ Abstractions (interfaces only — no impls)            │
│  ─ PowerSettings.PowerSettingGuids (canonical reference)│
└─────────────────────────────────────────────────────────┘
```

The dependency arrows are strictly downward. `Core` has no UI / Windows / WMI references at all
beyond `Microsoft.Extensions.Logging.Abstractions`, which makes it cheap to unit-test the generator
in isolation.

## Why P/Invoke instead of `powercfg.exe` for the read/write surface

`powercfg.exe`'s stdout is **localized** — friendly names and even structural anchors ("Power Scheme
GUID:", "Subgroup GUID:", "Current AC Power Setting Index:") render in the system UI language. Parsing
that output produces a fragile, locale-specific app. `powrprof.dll` returns raw GUIDs and uint32
indices, so it works the same way on any localized Windows.

`powercfg.exe` is still used for **export / import of `.pow` files** because the file format is
private and there is no documented PowrProf alternative.

## Plan-generation pipeline

```
ProfileIntent  ──┐
                 ▼
   AdaptivePlanGenerator.Generate(intent, profile)
                 │
                 ▼
   List<PowerSettingDelta>   ◄── each carries:
                 │              SubgroupGuid, SettingGuid
                 │              AcValue, DcValue
                 │              FriendlyName (for UI)
                 ▼              Rationale (technical justification)
   PlanApplicationService     SafetyLevel (Safe / Moderate / Advanced)
                 │
                 ▼
   1. BackupAllAsync ──→ %LocalAppData%\WinOpt\Backups\backup-YYYYMMDD-HHmmss\
   2. DuplicateAsync   ──→ new GUID derived from intent-appropriate base scheme
   3. ApplySettingAsync (per delta — AC + DC) ──→ powrprof.dll
   4. SetActiveAsync (optional)
```

Each step is recoverable. If step 3 fails mid-way, the partially configured plan exists but the
*active* plan is untouched (since activation is step 4). The backup folder from step 1 holds the
state to roll back to.

## Hybrid-CPU support

`CpuTopologyReader` calls `GetLogicalProcessorInformationEx(RelationProcessorCore)` and inspects the
`EfficiencyClass` byte of each `PROCESSOR_RELATIONSHIP`. Cores with class 0 are E-cores; classes 1+
are P-cores. The generator uses this to decide whether to write the heterogeneous-scheduling subgroup
(GUIDs under `PowerSettingGuids.Processor.Hetero*`). On a homogeneous CPU, those deltas are simply
not emitted.

## How to add the next slice

### Live monitoring (DPC latency, perf counters, sensor data)

1. Add `WinOpt.Monitoring` project (net8.0-windows). Reference `WinOpt.Core`.
2. Add an `IMonitoringService` interface in `WinOpt.Core.Abstractions` that streams
   `MonitoringSnapshot` records.
3. Implement it with `TraceEventSession` (Microsoft.Diagnostics.Tracing.TraceEvent NuGet package)
   for DPC/ISR latency and `System.Diagnostics.PerformanceCounter` for the rest.
4. Register in `App.xaml.cs` DI:
   ```csharp
   services.AddSingleton<IMonitoringService, EtwMonitoringService>();
   ```
5. Add a `MonitoringPage` + viewmodel; bind a charting library (LiveCharts2 plays well with WPF).

### Benchmark suite

1. New `WinOpt.Benchmarks` project. Reference `WinOpt.Core`.
2. Add `IBenchmark` interface with `Run(BenchmarkContext) → BenchmarkResult`.
3. Implementations:
   - `CpuSingleCoreBenchmark` — a tight pinned-thread integer/FP loop (use `Process.ProcessorAffinity`).
   - `CpuMultiCoreBenchmark` — `Parallel.For` over the work.
   - `MemoryBandwidthBenchmark` — STREAM-style copy/scale/add/triad.
   - `StorageRandom4kBenchmark` — `FileStream` with `FileOptions.WriteThrough` + `RandomAccess.Read`.
   - `LatencyBenchmark` — `timeBeginPeriod(1)` + busy-loop timing distribution to estimate timer resolution.
4. Surface results via a new "Benchmarks" navigation entry.

### AI workload classifier

1. New `WinOpt.Intelligence` project.
2. Sample running-process top-N every few seconds; feature-vector = process names + CPU/GPU/disk
   utilization + foreground hwnd class name.
3. Train a tiny ONNX classifier (gradient-boosted trees or a 2-layer MLP) on labels: Gaming /
   Creator / Office / Idle. Inference with `Microsoft.ML.OnnxRuntime`.
4. Wire to `PlanApplicationService` so the active plan auto-switches based on classification —
   gate behind a setting so users can disable it.

### Plugin host

The project namespace `WinOpt.Core.Abstractions` is intentionally the place where third-party
plugins would register additional intents, additional analyzers, or alternative generators. The
simplest plugin model: add a `IPlanGenerator` enumerable + a `Plugins/` folder scanned with
`AssemblyLoadContext` at startup.

## Settings precedence

For the current slice WinOpt has no persisted settings of its own — the *user state* lives in
Windows power schemes themselves. When the persisted-settings layer is added (likely a JSON file
under `%LocalAppData%\WinOpt\settings.json`), it should hold:

- Default `ProfileIntent`
- "Activate after apply" boolean
- Backup retention policy (days / count)
- Telemetry opt-in

…and **nothing else**. Anything that affects the system itself belongs in the power scheme so the
state survives uninstalling WinOpt.

## Threading model

- UI thread runs only XAML and view-model property setters.
- All WMI / PowrProf calls run on `Task.Run` continuations, so the UI stays responsive even on
  slow WMI initialization (first-time WMI queries on a cold profile can take >2s).
- DataGrid bindings are populated on the UI thread by enumerating an `ObservableCollection<T>`
  after the background work completes.
- No locks: each viewmodel owns its own collections; the analyzer / generator / plan service are
  re-entrant but cheap to call from concurrent threads if needed.
