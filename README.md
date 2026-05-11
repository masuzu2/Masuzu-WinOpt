# WinOpt — Intelligent Power Plan Suite

A Windows-only optimization utility that builds custom Windows power schemes tuned to your specific
hardware and the workload you tell it to optimize for. This is the **vertical slice #1** of a larger
suite — it implements real hardware analysis and real power-plan generation/application end-to-end,
on top of a clean DI-based architecture that is meant to extend into benchmarking, live monitoring,
and adaptive AI scheduling.

> **Scope honesty.** This codebase implements one full pipeline (hardware analysis → AI-tuned plan
> generation → safe apply with backup/rollback). The features in the original spec that aren't here
> yet — live ETW DPC-latency monitoring, GPU sensor graphs, benchmark suite, AI workload classifier —
> are deliberately stubbed at the architectural level so the next slice can drop in without rework.
> See `docs/ARCHITECTURE.md` for the extension points.

---

## What's real, what's not

| Subsystem | Status |
|---|---|
| Hardware analysis (CPU topology, P/E-core, GPU, RAM, NVMe vs SSD vs HDD, battery health, OS facts) | **Real** — WMI + `GetLogicalProcessorInformationEx` + `System.Runtime.Intrinsics` |
| Power-scheme operations (list, activate, duplicate, delete, rename, read/write values, export/import) | **Real** — direct P/Invoke to `powrprof.dll`, `powercfg.exe` for `.pow` file I/O |
| Adaptive plan generator (7 intents, hardware-aware, hybrid-CPU aware, battery-health aware) | **Real** — each delta carries technical rationale + safety classification |
| Backup / rollback | **Real** — every apply snapshots all existing schemes to `%LocalAppData%\WinOpt\Backups\backup-<timestamp>\` |
| WPF-UI Fluent shell (Mica backdrop, NavigationView, Hardware / Plans / Generate / Backups pages) | **Real** |
| ETW DPC-latency / live perf-counter dashboards / benchmark suite / AI scheduler | **Not in this slice** — see Architecture doc for where to plug in |

---

## Building

Requires **.NET 8 SDK** and a Windows 10 1809+ / Windows 11 machine.

```powershell
cd C:\Users\Administrator\WinOptimizerSuite
dotnet build -c Release
dotnet publish src/WinOpt.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

The published EXE will be at:

```
src\WinOpt.App\bin\Release\net8.0-windows\win-x64\publish\WinOpt.exe
```

## Running

WinOpt writes to user power schemes via `powrprof.dll`, which requires elevation. The application
manifest (`src/WinOpt.App/app.manifest`) already requests `requireAdministrator`, so launching the
EXE triggers UAC automatically.

If you want to run it from `dotnet run` during development:

```powershell
# Run an elevated shell, then:
dotnet run --project src/WinOpt.App -c Release
```

A non-elevated launch will still open the UI — you'll see *"NOT elevated — plan writes will fail"* in
the status bar, and any apply attempt fails cleanly with an error message. Read-only operations
(listing schemes, hardware analysis) still work.

## Using

1. **Hardware** page runs the WMI + topology analyzer and shows what was detected. Re-run on demand.
2. **Power Plans** lists every scheme registered on this machine and lets you activate / duplicate /
   delete / export / import them. Active scheme is marked with a ✓.
3. **Generate** is the headline feature. Pick an optimization intent (AI Gaming, Ultra Low Latency,
   Extreme Performance, Intelligent Balanced, Workstation/Creator, AI Battery Saver, Silent
   Efficiency). The right pane previews every individual setting that will be written, with the
   AC value, the DC value, and the **technical rationale** for the choice. Toggle "Include advanced
   (expert) settings" to expose deltas that disable C-states or otherwise touch stability.
   Click **Generate & apply** to: (a) snapshot existing schemes, (b) duplicate the appropriate base
   scheme, (c) write every delta, (d) activate the new plan (optional).
4. **Backups** lists every snapshot WinOpt has taken, with a one-click **Restore** that re-imports
   all `.pow` files in the snapshot folder. You can also take an explicit snapshot at any time, or
   open the folder in Explorer.

## Safety model

- The generator never writes to the registry directly — it only produces a list of
  `PowerSettingDelta`s with safety classifications (`Safe`, `Moderate`, `Advanced`).
- `Advanced` deltas are stripped unless the UI's *Include advanced* toggle is on.
- Before any apply, every existing scheme is exported to a timestamped backup folder.
- Apply works on a freshly-duplicated scheme, not on a built-in one. The active scheme is unchanged
  until the very last step (`PowerSetActiveScheme`).
- Activation is opt-out: you can generate + write the plan without making it active.
- Settings that don't exist on this Windows build (e.g. `SUB_INTSTEER` on pre-22H2) fail with
  `ERROR_FILE_NOT_FOUND` and are silently skipped — they aren't counted as failures.

## Project layout

```
WinOptimizerSuite/
├── WinOptimizerSuite.sln
├── README.md
├── docs/
│   └── ARCHITECTURE.md
└── src/
    ├── WinOpt.Core/              ← domain models, abstractions, GUID reference
    ├── WinOpt.Infrastructure/    ← WMI + PowrProf + plan generator + backup service
    └── WinOpt.App/               ← WPF + WPF-UI shell, view models, pages
```

Built and tested against the November 2026 WPF-UI 3.0.x release and .NET 8.0.

## License

Internal — not licensed for redistribution.
