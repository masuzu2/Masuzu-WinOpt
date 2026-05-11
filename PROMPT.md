# WinOpt — Complete Session Handoff

**Last updated:** end of session that built the heavy 50-round Win32PrioritySeparation tester.
**Purpose:** paste this whole file to Claude at the start of next session so the AI keeps full context, doesn't re-explore, doesn't repeat mistakes, and continues at the same quality level.

---

## 0. How to use this file next session

> **First message to Claude next session, copy this:**
>
> "อ่านไฟล์ `C:\Users\Administrator\WinOptimizerSuite\PROMPT.md` ทั้งหมดก่อน เป็น handoff จาก session ที่แล้ว. จะทำต่อ — [บอกสิ่งที่อยากทำ]. ก่อนเริ่มให้รัน `dotnet build` เพื่อยืนยันว่า build ยังผ่าน, แล้วเปิดแอปสั้นๆ verify ว่า launch ได้, แล้วเริ่มทำเลย ไม่ต้องถามอะไรเพิ่มถ้า request ชัดเจน."

**Claude must:**
1. Read this whole file from top to bottom — don't skim.
2. Run `dotnet build C:\Users\Administrator\WinOptimizerSuite\WinOptimizerSuite.sln -c Release` to verify the build is still clean.
3. Launch + kill the EXE briefly to verify the WPF shell still loads.
4. THEN start the requested work without re-discovering basics.

---

## 1. User profile & communication style

- **Language:** mixes Thai + English freely. Code/technical terms in English, conversational in Thai. Respond the same way — short Thai sentences with English technical terms is the right register.
- **Brevity:** wants short, dense responses. Don't pad. End-of-turn summary should be 1–2 sentences unless there's a real delta to explain.
- **Quality bar:** wants PRODUCTION quality, not prototypes or stubs. When they say "ทำให้ดีที่สุด" (make it as good as possible) they mean it — invest in polish, statistical rigor, real implementations.
- **Decision style:** when given options, they pick by number ("1", "B", "A"). When they say "ทำเลย" / "ลุย" / "ลุยเลย" they mean GO — don't ask more questions, just execute.
- **What they care about:** gaming performance, low latency, FPS stability, scheduler tuning. They are technically literate (asked specifically for Win32PrioritySeparation — that's an enthusiast/power-user question).
- **Trust pattern:** they trust me to make architectural calls when I explain trade-offs. Don't over-ask.
- **What annoys them:** repeating the same answer, going in circles, asking the same clarification twice. They DID push back politely once ("มันไม่มีอ่ะ" — "it's not there") when I claimed something was added but actually wasn't. Always Grep after Edit to verify XAML changes took effect.

---

## 2. Project overview

**WinOpt** is a Windows-only optimization suite at `C:\Users\Administrator\WinOptimizerSuite`.
- Real working code, not a prototype.
- Builds clean: 0 warnings, 0 errors, 7 projects.
- Requires admin elevation (manifest does this automatically).
- Last working PID was healthy at ~174 MB working set.
- Target framework: `net8.0-windows10.0.17763.0` (NOT bare `net8.0-windows` — see §6).

---

## 3. Solution layout (7 projects)

```
C:\Users\Administrator\WinOptimizerSuite\
├── WinOptimizerSuite.sln                         — 7 projects total
├── PROMPT.md                                     — this file (handoff doc)
├── README.md                                     — user-facing doc
├── .gitignore
├── docs/
│   └── ARCHITECTURE.md                           — architecture notes (early version)
└── src/
    ├── WinOpt.Core/                              — class lib (net8.0-windows)
    │   ├── Models/                               — HardwareProfile, CpuInfo, GpuInfo, etc.
    │   ├── Abstractions/                         — IHardwareAnalyzer, IPowerPlanService, etc.
    │   └── PowerSettings/PowerSettingGuids.cs    — every PowerCfg subgroup + setting GUID
    │
    ├── WinOpt.Infrastructure/                    — class lib (net8.0-windows10.0.17763.0, AllowUnsafeBlocks)
    │   ├── Hardware/                             — WmiHardwareAnalyzer, CpuTopologyReader, CpuFeatureDetector
    │   ├── Power/                                — PowerCfgRunner, PowerPlanService (PowrProf P/Invoke), PowrProfInterop, PlanBackupService
    │   └── Generation/                           — AdaptivePlanGenerator, PlanApplicationService
    │
    ├── WinOpt.Benchmarks/                        — class lib (net8.0-windows10.0.17763.0)
    │   ├── IBenchmark.cs, BenchmarkResult.cs, BenchmarkRunner.cs, BenchmarkHistory.cs
    │   └── Implementations/
    │       ├── CpuSingleCoreBenchmark.cs         — FNV-1a hash loop, 3s pinned
    │       ├── CpuMultiCoreBenchmark.cs          — same kernel × all logical procs
    │       ├── MemoryBandwidthBenchmark.cs       — STREAM triad, SIMD via Vector<double>, 384 MB working set
    │       ├── StorageRandom4kBenchmark.cs       — 1 GB temp file, random 4K reads, FileOptions.RandomAccess
    │       └── SchedulerJitterBenchmark.cs       — Thread.Sleep(1) p99 overshoot, 5000 samples
    │
    ├── WinOpt.Monitoring/                        — class lib (net8.0-windows10.0.17763.0)
    │   ├── IMonitoringService.cs, MonitoringSnapshot.cs, MonitoringService.cs, HardwareReadings.cs
    │   └── Sources/
    │       ├── PerfCounterSource.cs              — CPU%, per-core %, RAM, disk%
    │       ├── HardwareSensorSource.cs           — LibreHardwareMonitor wrapper (temps, power, clocks)
    │       └── JitterProbe.cs                    — 1 sample/tick scheduler-latency probe
    │
    ├── WinOpt.Gaming/                            — class lib (net8.0-windows10.0.17763.0)
    │   ├── IGamingTweak.cs                       — IGamingTweak + ITestableTweak interfaces
    │   ├── TweakRecords.cs                       — GamingCategory enum + TweakReading/Action/TestResult records
    │   ├── RegistryHelper.cs                     — Reg + RegBackup utilities
    │   ├── GamingBackupService.cs                — .reg-file snapshot/restore
    │   ├── GamingOrchestrator.cs                 — coordinates tweaks + backup
    │   └── Tweaks/                               — 10 individual tweaks
    │       ├── Win32PrioritySeparationTweak.cs   — IGamingTweak + ITestableTweak (the heavy 50-round tester)
    │       ├── SystemResponsivenessTweak.cs
    │       ├── NetworkThrottlingIndexTweak.cs
    │       ├── GamesTaskProfileTweak.cs          — composite: GPU Priority + Priority + Scheduling Category + SFIO Priority
    │       ├── PowerThrottlingOffTweak.cs
    │       ├── TdrDelayTweak.cs                  — requires reboot
    │       ├── DisablePagingExecutiveTweak.cs    — requires reboot, only ≥8 GB RAM
    │       ├── MouseAccelerationTweak.cs         — HKCU
    │       ├── GameBarDvrTweak.cs                — HKCU + HKLM policy
    │       └── HwSchModeTweak.cs                 — info-only (HAGS — manual toggle via Settings)
    │
    ├── WinOpt.Presentation/                      — class lib (net8.0-windows10.0.17763.0, UseWPF=FALSE)
    │   ├── Services/IDialogService.cs            — abstraction so VMs don't depend on WPF MessageBox
    │   ├── WinOpt.Presentation.csproj            — has Mvvm-analyzer-removal Target (CRITICAL — see §6)
    │   └── ViewModels/
    │       ├── MainWindowViewModel.cs
    │       ├── DashboardViewModel.cs
    │       ├── HardwareViewModel.cs
    │       ├── PowerPlansViewModel.cs
    │       ├── GeneratorViewModel.cs
    │       ├── BackupsViewModel.cs
    │       ├── BenchmarksViewModel.cs            — uses BenchmarkRow with [ObservableProperty]
    │       ├── MonitoringViewModel.cs            — ring-buffer sparkline arrays, SynchronizationContext marshalling
    │       └── GamingViewModel.cs                — CandidateRow with BarPixelWidth + CvQualityLabel
    │
    └── WinOpt.App/                               — WPF exe (net8.0-windows10.0.17763.0, UseWPF=true)
        ├── App.xaml + App.xaml.cs                — Generic Host DI bootstrap, ALL registrations
        ├── MainWindow.xaml + MainWindow.xaml.cs  — FluentWindow + NavigationView + page service
        ├── app.manifest                          — requireAdministrator
        ├── Resources/Theme.xaml                  — type scale + brushes + Pill styles
        ├── Converters/
        │   ├── CommonConverters.cs               — Bool/NotNull/Safety/Active/Bytes/Ratio
        │   └── BenchmarkConverters.cs            — DeltaToBrush, DeltaToSoftBrush
        ├── Controls/
        │   └── Sparkline.cs                      — custom FrameworkElement, OnRender path drawing
        ├── Behaviors/
        │   └── MouseWheelRouter.cs               — global PreviewMouseWheel → nearest scrollable ancestor
        ├── Services/
        │   └── WpfDialogService.cs               — WPF impl of IDialogService
        └── Views/
            ├── DashboardPage.xaml + .cs
            ├── HardwarePage.xaml + .cs
            ├── PowerPlansPage.xaml + .cs
            ├── GeneratorPage.xaml + .cs
            ├── BackupsPage.xaml + .cs
            ├── BenchmarksPage.xaml + .cs
            ├── MonitoringPage.xaml + .cs         — 6 sparklines + per-core grid
            └── GamingPage.xaml + .cs             — tester hero card + 9 tweak cards
```

**Dependency direction (strict, downward only):**

```
WinOpt.App → WinOpt.Presentation → {WinOpt.Core, .Infrastructure, .Benchmarks, .Monitoring, .Gaming} → WinOpt.Core
```

`WinOpt.Core` has zero infrastructure deps (only `Microsoft.Extensions.Logging.Abstractions`).
This is enforced — DO NOT add registry or WMI references into Core.

---

## 4. Navigation order (MainWindow.xaml menu items)

This is the order users see in the left nav:

| # | Content | Icon Symbol | Page class |
|---|---|---|---|
| 1 | Dashboard | `Home24` | `DashboardPage` |
| 2 | Generate | `Wand24` | `GeneratorPage` |
| 3 | Hardware | `Desktop24` | `HardwarePage` |
| 4 | Power Plans | `BatteryCharge24` | `PowerPlansPage` |
| 5 | Gaming | `Games24` | `GamingPage` |
| 6 | Monitor | `Pulse24` | `MonitoringPage` |
| 7 | Benchmarks | `Timer24` | `BenchmarksPage` |
| 8 | Backups | `History24` | `BackupsPage` |

**Bottom status bar** (under nav): green dot + "Active plan · {name}" on left, "{OS caption} ({admin/NOT elevated})" on right.

---

## 5. NuGet package matrix (exact pins — do not bump without testing)

| Project | Package | Version | Reason |
|---|---|---|---|
| Core | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | Logging interface |
| Infrastructure | System.Management | 8.0.0 | WMI queries |
| Infrastructure | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | |
| Benchmarks | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | |
| Monitoring | System.Diagnostics.PerformanceCounter | 8.0.0 | PerfCounter API |
| Monitoring | LibreHardwareMonitorLib | 0.9.4 | Temps/power/clocks (loads WinRing0 driver) |
| Monitoring | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | |
| Gaming | Microsoft.Win32.Registry | 5.0.0 | RegistryKey API |
| Gaming | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | |
| Presentation | **CommunityToolkit.Mvvm** | **8.2.2** ← CRITICAL PIN | See §6 for why |
| Presentation | Microsoft.Extensions.Logging.Abstractions | 8.0.1 | |
| App | WPF-UI | 3.0.5 | Fluent components |
| App | CommunityToolkit.Mvvm | (none — only Presentation has it) | |
| App | Microsoft.Extensions.DependencyInjection | 8.0.1 | DI |
| App | Microsoft.Extensions.Hosting | 8.0.1 | Generic Host |
| App | Microsoft.Extensions.Logging.{Console,Debug} | 8.0.1 | Console + Debug log providers |

---

## 6. CRITICAL TECH-DEBT — DO NOT VIOLATE THESE

### 6.1 CommunityToolkit.Mvvm pinned to 8.2.2

**Problem:** versions 8.3.x and 8.4.x ship BOTH a `roslyn4.0` and a `roslyn4.3` source-generator DLL in the same NuGet package under `analyzers/dotnet/roslyn4.0/` and `analyzers/dotnet/roslyn4.3/`. On the SDK installed on this machine (.NET 8.0.420), both get added to `@(Analyzer)` and the source generator runs TWICE — emitting two virtual copies of every `WinOpt.App.ViewModels.X.g.cs` file. This produces **200+ duplicate-definition errors** (CS0102 / CS0111 / CS0756 / CS0579).

**Fix already in place:** `WinOpt.Presentation.csproj` contains this MSBuild Target:

```xml
<Target Name="RemoveDuplicateMvvmAnalyzer" BeforeTargets="CoreCompile">
  <ItemGroup>
    <Analyzer Remove="@(Analyzer)" Condition="$([System.String]::Copy('%(Analyzer.FullPath)').Replace('\','/').Contains('/roslyn4.0/'))" />
  </ItemGroup>
</Target>
```

**Don't:** bump the package version, remove this Target, or delete the comment block above it.

### 6.2 WinOpt.Presentation MUST stay `<UseWPF>false</UseWPF>`

**Problem:** if `UseWPF=true`, the WPF XAML markup-compilation step creates a temporary `*_wpftmp.csproj` that re-builds the project with all sources, re-runs the MVVM source generators, and the same duplicate-generator bug fires again (different cause, same symptom).

**Why this works:** View models depend on no WPF types directly. Anywhere a VM needed `MessageBox` or `OpenFileDialog` we abstracted it behind `IDialogService` (interface in Presentation, implementation `WpfDialogService` in App).

**Don't:** flip UseWPF to true. Don't add direct `using System.Windows` to any VM. If you need WPF behavior in a VM, add a method to `IDialogService` instead.

### 6.3 TargetFramework is `net8.0-windows10.0.17763.0` (NOT `net8.0-windows`)

**Why:** bare `net8.0-windows` defaults `TargetPlatformVersion=7.0` (Windows 7 baseline). When `[SupportedOSPlatform("windows")]` is used with no version (which the analyzers infer as Win10), we get `error NETSDK1135: SupportedOSPlatformVersion 10.0.17763.0 cannot be higher than TargetPlatformVersion 7.0`. Setting the version on the TFM fixes it.

### 6.4 `AllowUnsafeBlocks=true` in WinOpt.Infrastructure

Needed for `CpuTopologyReader.cs` which creates a `ReadOnlySpan<byte>` from a raw `void*` (kernel32 returned buffer).

### 6.5 SymbolRegular enum names that DO NOT EXIST in WPF-UI 3.0.5

Hit these the hard way during the session — XAML parsing fails with `FormatException` and the entire MainWindow can't load:

- `Cpu24` ❌
- `XboxController24` ❌
- `ArchiveSettings24` ❌
- `DeveloperBoard24` ❌

**Safe symbols that DO exist** (verified by successful builds):

`Home24`, `Wand24`, `Desktop24`, `BatteryCharge24`, `Games24`, `Pulse24`, `Timer24`, `History24`, `Save24`, `Play24`, `ArrowSync24`, `ArrowDownload24`, `ArrowUpload24`, `Delete24`, `Copy24`, `FolderOpen24`, `ArrowUndo24`, `Sparkle24`, `Checkmark24`, `Board24`, `Server24`, `Settings24`, `BookmarkAdd24`.

If you need an icon not in this list, **test the symbol name first** — write `Symbol="Whatever24"` in MainWindow.xaml, build, run, check `%LOCALAPPDATA%\WinOpt\Logs\crash.log` for `'X is not a valid value for SymbolRegular'`.

### 6.6 XAML pitfalls observed during this session

- **Style set twice:** `<Border Style="{StaticResource Pill}"><Border.Style><Style>...</Style></Border.Style>` throws `MC3024 'Style' property has already been set`. Pattern: keep ONE of them — drop the attribute, keep the `<Border.Style>` element with `BasedOn="{StaticResource Pill}"`.
- **Visibility set twice:** same pattern with `Visibility`. Keep one.
- **Run.Text two-way binding:** `<Run Text="{Binding X}"/>` against a read-only string property throws `A TwoWay or OneWayToSource binding cannot work on the read-only property`. Fix: `<Run Text="{Binding X, Mode=OneWay}"/>`.

### 6.7 Edit tool sometimes silently fails

During this session there was at least one case where my Edit call returned "successfully updated" but the file content didn't actually change (cause unknown — possibly stale file state in the tool). **Always Grep after Edit on XAML files** to verify the change is real. If Grep doesn't find the new content, re-run the Edit.

### 6.8 ManagementScope isn't IDisposable

`WmiHardwareAnalyzer` originally had `using var scope = new ManagementScope(...)`. Compiler error CS1674. Drop the `using`, just use `var scope`.

### 6.9 GamingOrchestrator name collision

`GamingOrchestrator.cs` lives in `namespace WinOpt.Gaming`. Inside a static method `TargetsFor`, references to `Tweaks.X` resolve to the orchestrator's `Tweaks` PROPERTY first (instance member), shadowing the `WinOpt.Gaming.Tweaks` sub-namespace. Compile errors: `CS0120 An object reference is required for the non-static field 'GamingOrchestrator.Tweaks'`. Already fixed by:
1. Renaming the property `Tweaks` → `AllTweaks`.
2. Using `global::WinOpt.Gaming.Tweaks.X.SubKey` everywhere inside the static method (fully qualified).

If you add new tweaks to the orchestrator's `TargetsFor` switch, use the fully-qualified `global::WinOpt.Gaming.Tweaks.YourTweak.SubKey` form.

---

## 7. Win32PrioritySeparation — full deep-dive (the centrepiece feature)

### 7.1 Registry location
- `HKLM\SYSTEM\CurrentControlSet\Control\PriorityControl\Win32PrioritySeparation` — REG_DWORD, 6-bit value.

### 7.2 Bit decomposition

```
bits 5..4 = foreground priority bump factor    (0 = none, 1 = small, 2 = large)
bits 3..2 = variable vs. fixed quantum         (0 = SKU default, 1 = variable, 2 = fixed)
bits 1..0 = short vs. long quantum             (0 = SKU default, 1 = long, 2 = short)
```

### 7.3 Candidate values we test (in `Win32PrioritySeparationTweak.cs`)

| Hex | Binary | Length | Type | Boost | Identity |
|---|---|---|---|---|---|
| 0x02 | 000010 | SKU-default | SKU-default | none | vanilla server-ish |
| 0x14 | 010100 | SKU-default | variable | small | gentle gaming |
| 0x18 | 011000 | SKU-default | fixed | small | Windows "Background services" default |
| 0x26 | 100110 | short | variable | large | Windows "Programs" client default |
| 0x28 | 101000 | SKU-default | fixed | large | competitive variant |
| 0x29 | 101001 | long | fixed | large | alternative competitive |
| 0x2A | 101010 | short | fixed | large | aggressive responsiveness |

### 7.4 Test algorithm (heavy mode)

```csharp
TestOptions.Heavy = { Rounds: 50, MeasurementMs: 500, SettleMs: 150 }
```

For each round 1..50:
1. Shuffle the 7 candidates (new RNG order each round — defeats time-correlated noise from Defender / Windows Update / indexers).
2. For each candidate in the shuffled order:
   a. Write the registry value.
   b. Wait 150 ms for kernel to settle (it reads the registry on scheduling decisions).
   c. Spawn `(cores - 2)` background workers at `BelowNormal` priority running FNV-1a hash kernel.
   d. Spawn 1 memory-bandwidth saturator at `Normal` priority (16 MB → 16 MB byte stream — memory bandwidth doesn't respect thread priority so this creates real bus pressure).
   e. Wait 80 ms for background to ramp up.
   f. Raise calling thread to `AboveNormal`, run mixed workload for 500 ms (integer hash + 64 KB L1-resident array reads + ~1/256 branch jumps), count operations.
   g. Cancel + join background threads.
   h. Record score in Mops/s.

After all rounds (total = 350 samples), aggregate per candidate:
- **Trimmed mean** (drop top/bottom 10% → average middle 40 of 50). PRIMARY winner-selection criterion.
- Median, mean, stddev, **coefficient of variation** (stddev/mean), min, max.

Winner = highest trimmed mean. Always restore original registry value at the end of the test (even on cancellation).

### 7.5 Test duration

~4 minutes total (estimated: `(SettleMs + MeasurementMs + ~130 overhead) × Rounds × Candidates = (150+500+130)×50×7 = 273_000 ms ≈ 4.6 min`).

### 7.6 Why the foreground vs background contention works

The OS sees WinOpt's process as the foreground process (its window has focus). The Win32PrioritySeparation boost factor applies to the foreground process's threads. Within our process:
- Background workers at `BelowNormal` are scheduled at a lower priority bin.
- The measurement thread at `AboveNormal` is scheduled at a higher bin.
- The Win32PrioritySeparation value affects HOW MUCH extra quantum the foreground process gets and HOW THE QUANTUM IS DIVIDED.

Different values produce measurably different foreground throughput under contention, which is what we measure. The result is hardware-specific (depends on core count, microarchitecture, cache size, memory bandwidth) — that's why a per-machine test is more accurate than blindly applying `0x26`.

### 7.7 UI display details

After test completes the GamingViewModel builds an `ObservableCollection<CandidateRow>` with each row having:
- `ValueDisplay` (e.g. "0x26") — monospace 20pt, accent color
- `Description` — body text
- `IsRecommended` flag — triggers green border + tinted background + ★ BEST pill
- `IsCurrentSystem` flag — CURRENT pill (blue)
- `BarPixelWidth` — pre-computed `(trimmedMean / bestTrimmedMean) * 240 px` for the score bar
- Score bar gradient: green for winner, blue for others
- `CvQualityLabel`: "EXCELLENT" (<2%) / "GOOD" (<5%) / "FAIR" (<10%) / "NOISY" (≥10%) — color-coded pill on right
- Stats line: `median X · mean Y · range A–B · 50 samples · +12.3% vs worst`
- Apply-best footer with one-click action

---

## 8. All 9 other gaming tweaks (per-tweak reference)

| Tweak | Path | Recommended | Notes |
|---|---|---|---|
| SystemResponsiveness | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile` | DWORD 10 (default 20) | % CPU reserved for low-priority bg work. 10 = MS official low-latency value. <10 risks audio glitches. |
| NetworkThrottlingIndex | same as above | DWORD 0xFFFFFFFF | Disable the packet throttle (drops 5–20 ms ping). Pre-Vista behavior. |
| GamesTaskProfileTweak | `HKLM\...\SystemProfile\Tasks\Games` | composite: GPU Priority=8 (DWORD), Priority=6 (DWORD), Scheduling Category="High" (REG_SZ), SFIO Priority="High" (REG_SZ) | Tunes the MMCSS profile every modern engine registers under |
| PowerThrottlingOff | `HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling` | DWORD 1 | Disables EcoQoS background throttling system-wide |
| TdrDelay | `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers` | DWORD 10 (default 2) | GPU watchdog seconds. Requires reboot. Prevents UE5 shader-compile false-positive resets. |
| DisablePagingExecutive | `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management` | DWORD 1 | Locks kernel image in RAM. Requires reboot. **Only recommended on ≥8 GB RAM** — generator returns null otherwise. |
| MouseAcceleration | `HKCU\Control Panel\Mouse` | REG_SZ "0" for MouseSpeed, MouseThreshold1, MouseThreshold2 | Disables "Enhance pointer precision" — linear 1:1 mouse input |
| GameBarDvr | `HKCU\System\GameConfigStore\GameDVR_Enabled=0` + `HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR\AllowGameDVR=0` | both DWORD 0 | Disables background DXGI-present-hooking recorder; keeps Game Bar UI usable |
| HwSchMode (HAGS) | `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode` | **info-only** | Recommend() returns null; user toggles via Windows Settings → Display → Graphics so OS validates driver |

### 8.1 Apply workflow

1. User clicks per-tweak **Apply** or top-level **Apply all recommended**.
2. `GamingOrchestrator.Apply` / `ApplyMany` is called.
3. Before writing, `GamingBackupService.Snapshot()` exports targeted reg keys to `%LocalAppData%\WinOpt\GamingBackups\gaming-backup-YYYYMMDD-HHmmss.reg`.
4. Each `IGamingTweak.Apply(action)` writes its values.
5. Results returned as `ApplyResult` / `BatchApplyResult` with success/error per tweak.

### 8.2 Restore

User double-clicks the `.reg` file in File Explorer — Windows prompts for confirmation, then `regedit /s` applies it. Or `GamingBackupService.Restore(filePath)` runs `regedit /s` programmatically.

---

## 9. Power plan generator (separate from gaming registry tweaks)

`AdaptivePlanGenerator` in `WinOpt.Infrastructure/Generation/AdaptivePlanGenerator.cs` produces a list of `PowerSettingDelta`s based on:

**Input:** `ProfileIntent` enum + `HardwareProfile`
- ProfileIntent: Gaming, UltraLowLatency, ExtremePerformance, IntelligentBalanced, WorkstationCreator, BatterySaverAi, SilentEfficiency

**Output:** Per-intent set of `PowerSettingDelta` objects, each with:
- SubgroupGuid + SettingGuid (from `PowerSettingGuids.cs`)
- AC value + DC value (uint each)
- FriendlyName + Rationale (string)
- SafetyLevel: Safe / Moderate / Advanced

**Applied via `IPowerPlanService`** (in `WinOpt.Infrastructure/Power/PowerPlanService.cs`) using **PowrProf.dll P/Invoke** (not powercfg.exe — avoids localization issues). Only `.pow` export/import uses powercfg.exe.

**Backup before apply:** `IPlanBackupService.BackupAllAsync` exports every existing scheme to `%LocalAppData%\WinOpt\Backups\backup-<timestamp>\` before any modification.

### 9.1 Hybrid CPU detection

`CpuTopologyReader` uses `GetLogicalProcessorInformationEx(RelationProcessorCore)` and inspects each `PROCESSOR_RELATIONSHIP.EfficiencyClass`. Class 0 = E-core, class 1+ = P-core. When the generator sees `HardwareProfile.HasHybridCpu == true`, it emits additional `Heterogeneous*` subgroup deltas (`HeteroPolicy`, `HeteroThreadScheduling`, etc.) for Intel Alder Lake+ / AMD Zen 5 hybrid SKUs.

---

## 10. Benchmark suite

5 real benchmarks, all in `WinOpt.Benchmarks/Implementations/`:

| ID | Name | Unit | HigherIsBetter | Notes |
|---|---|---|---|---|
| cpu_single | CPU single-core | Mops/s | yes | FNV-1a hash loop on 1 thread, 3 s |
| cpu_multi | CPU multi-core | Mops/s | yes | Same kernel × `Environment.ProcessorCount`, 3 s |
| mem_triad | Memory bandwidth (triad) | GB/s | yes | STREAM-style `a[i] = b[i] + scalar*c[i]`, SIMD via `Vector<double>`, 384 MB working set, 8 iterations |
| storage_random4k | Storage random 4K | IOPS | yes | 1 GB temp file, random 4K reads, `FileOptions.RandomAccess` (note: reflects OS cache + driver path, not raw hw IOPS) |
| scheduler_jitter | Scheduler jitter | µs p99 overshoot | NO (lower=better) | 5000 × `Thread.Sleep(1)` samples, report p99 - 1000 |

### 10.1 History store

`BenchmarkHistory` persists up to 50 runs to `%LocalAppData%\WinOpt\Benchmarks\runs.json`. Each run captures CPU model, OS caption, active power plan name + GUID, admin state, timestamp.

`baseline.json` separately holds the chosen baseline run for delta computation.

### 10.2 UI

- **Run all** button → ticks each benchmark sequentially, updates `BenchmarkRow.Current` live via `IProgress<BenchmarkProgress>`.
- **Save as baseline** stores the latest run.
- Per-card delta pill: green if improved (sign-corrected for HigherIsBetter), red if regressed, neutral if within ±0.5%.
- Notes line under each row shows checksum / percentile breakdown / file path.

---

## 11. Monitoring service

Background thread at 2 Hz (500 ms interval), `BelowNormal` priority, ticks regardless of which page is open.

### 11.1 Data sources

1. **PerfCounterSource** — `Processor\% Processor Time` total + per-core, `Memory\Available Bytes` (subtracted from `GlobalMemoryStatusEx` total), `PhysicalDisk\% Disk Time`. Counter constructors wrapped in try/catch — falls back to 0 if a counter category is corrupted by Windows hardening.
2. **HardwareSensorSource** — LibreHardwareMonitorLib. Opens the WinRing0 kernel driver on `Open()`. Wrapped in try/catch — if signed-driver enforcement or virtualization blocks driver load, `SensorsAvailable = false` and only PerfCounter data flows. CPU temp prefers "Package" sensor, falls back to hottest core. GPU only reads first GPU (NVIDIA/AMD/Intel detected via `HardwareType` enum).
3. **JitterProbe** — one `Thread.Sleep(1)` per tick, reports overshoot in µs. Continuous version of the scheduler-jitter benchmark.

### 11.2 UI marshalling

VM captures `SynchronizationContext.Current` at construction (UI thread context). Snapshots arrive on the monitoring worker thread; `_ui.Post()` marshals back to UI before mutating observable properties. **Don't** try to use `Application.Current.Dispatcher` from a VM — that would require WPF dependency in Presentation (violates §6.2).

### 11.3 Sparkline rendering

`Sparkline.cs` is a custom `FrameworkElement` (NOT a templated `Control`). Overrides `OnRender(DrawingContext)`. Renders area fill + stroked polyline directly from a `double[]` DependencyProperty. Frozen brushes + frozen geometry → cheap to invalidate at 2 Hz with 120 points × 6 charts.

VM holds ring buffers (`_cpuBuf` etc., size 120 = 60 s at 500 ms cadence). Each tick advances `_pos`, then `Rotate()` builds a fresh array starting from the oldest sample and assigns it to the observable property — Sparkline gets `OnRenderTrigger` notification and re-renders.

---

## 12. Visual system / theme

In `src/WinOpt.App/Resources/Theme.xaml`:

### 12.1 Type scale
- HeroDisplay: 32pt SemiBold (page heroes)
- SectionTitle: 20pt SemiBold (section headers)
- CardTitle: 15pt SemiBold
- BodyText / MutedText: 13pt Regular
- CaptionText / MetricLabel: 11pt (MetricLabel adds AllSmallCaps + SemiBold)
- MetricValue: 22pt SemiBold

### 12.2 Color tokens
Use `DynamicResource` from WPF-UI's theme dictionary where possible:
- `TextFillColorPrimaryBrush` / Secondary / Tertiary
- `ControlFillColorDefaultBrush`
- `ControlStrokeColorDefaultBrush`
- `SubtleFillColorSecondaryBrush`
- `AccentTextFillColorPrimaryBrush`
- `SystemAccentColorPrimaryBrush`

Custom fixed colors (defined in CommonConverters.cs as Frozen SolidColorBrush):
- Safe/Improved: `#3FB950` (green), soft variant `#283A2C`
- Moderate/Caution: `#D29922` (amber), soft `#3A2E1B`
- Advanced/Danger: `#F85149` (red), soft `#3D1F22`
- Accent gradient: `#5B8DEF` → `#8763E7` (HeroAccentBrush)
- Hero surface: gradient `#252836` → `#1A1D29` (HeroSurfaceBrush)

### 12.3 Shape tokens
- `CornerRadiusLarge` = 12 (cards)
- `CornerRadiusSmall` = 6 (sub-elements)
- `CornerRadiusPill` = 100 (pills)
- `CardPadding` = 20
- Page outer margin: `32,28,32,28`

### 12.4 Pill pattern
```xaml
<Border Style="{StaticResource Pill}">
    <TextBlock Style="{StaticResource PillText}" Text="LABEL" />
</Border>
```
For color-coded pills with triggers (safety, CV quality, etc.), use the `<Border.Style>` element form with `BasedOn="{StaticResource Pill}"` — do NOT also set the `Style="..."` attribute (see §6.6).

---

## 13. Mouse wheel routing

`src/WinOpt.App/Behaviors/MouseWheelRouter.cs` is hooked once on `MainWindow.PreviewMouseWheel` in `MainWindow.xaml.cs` constructor.

For each wheel event:
1. Start from `e.OriginalSource` (the control under the cursor).
2. Walk up the visual tree (with logical-tree fallback for popups).
3. Stop at the first ScrollViewer that has slack in the wheel direction (offset > 0.5 going up, offset < scrollable-height - 0.5 going down).
4. Scroll it by `SystemParameters.WheelScrollLines × 16 px` per notch (matches Windows mouse-properties setting).
5. Mark event handled.

This fixes the "page doesn't scroll when cursor is over a button" issue and supports nested scrollables (inner scrolls first, bubble to outer at edge). DO NOT REMOVE.

---

## 14. Build / run / debug commands

```powershell
# ALWAYS export the cli telemetry opt-out at start of session:
$env:DOTNET_CLI_TELEMETRY_OPTOUT="1"

# Verify build is clean (run this FIRST when resuming):
dotnet build C:\Users\Administrator\WinOptimizerSuite\WinOptimizerSuite.sln -c Release -nologo 2>&1 | Select-Object -Last 12

# Hard clean (if cached XAML is stale):
Get-ChildItem C:\Users\Administrator\WinOptimizerSuite\src -Recurse -Directory -Include obj,bin |
  Remove-Item -Recurse -Force

# Publish single-file EXE (run AFTER build succeeds):
dotnet publish C:\Users\Administrator\WinOptimizerSuite\src\WinOpt.App\WinOpt.App.csproj `
  -c Release -r win-x64 --self-contained false /p:PublishSingleFile=true -nologo

# EXE path:
# C:\Users\Administrator\WinOptimizerSuite\src\WinOpt.App\bin\Release\net8.0-windows10.0.17763.0\win-x64\publish\WinOpt.exe

# Stop any running instance:
Get-Process -Name WinOpt -ErrorAction SilentlyContinue | Stop-Process -Force

# Crash log (XAML errors, unhandled exceptions):
# %LOCALAPPDATA%\WinOpt\Logs\crash.log
Get-Content $env:LOCALAPPDATA\WinOpt\Logs\crash.log | Select-Object -First 20

# Smoke-launch pattern (start, wait, verify, optionally kill):
$p = Start-Process "C:\Users\Administrator\WinOptimizerSuite\src\WinOpt.App\bin\Release\net8.0-windows10.0.17763.0\win-x64\publish\WinOpt.exe" -PassThru
Start-Sleep -Seconds 6
if ($p.HasExited) { 'CRASHED'; Get-Content $env:LOCALAPPDATA\WinOpt\Logs\crash.log | Select -First 15 }
else { 'OK — PID {0}  Title="{1}"  Mem={2:N0}' -f $p.Id, $p.MainWindowTitle, $p.WorkingSet64 }
```

### 14.1 Common "always works" recovery sequence
If something goes weird mid-session:
```powershell
# 1. Kill any running app
Get-Process -Name WinOpt -ErrorAction SilentlyContinue | Stop-Process -Force
# 2. Remove crash log so we see only new ones
Remove-Item $env:LOCALAPPDATA\WinOpt\Logs\crash.log -ErrorAction SilentlyContinue
# 3. Full clean
Get-ChildItem C:\Users\Administrator\WinOptimizerSuite\src -Recurse -Directory -Include obj,bin | Remove-Item -Recurse -Force
# 4. Rebuild + republish + relaunch
```

---

## 15. State of the codebase at handoff time

### 15.1 Last build status
- `dotnet build` → **Build succeeded. 0 Warning(s) 0 Error(s)**.
- `dotnet publish` → single-file EXE produced.
- Smoke launch → PID alive at ~174 MB after 12 seconds, no crash log.

### 15.2 What runs / works
- All 8 pages navigate without errors.
- Mouse wheel scrolls everywhere via MouseWheelRouter.
- Hardware analyzer: real WMI + GetLogicalProcessorInformationEx.
- Power plan list / activate / duplicate / delete / export / import — real PowrProf calls.
- Plan generator: 7 intents, hybrid-aware, real settings writes.
- Backup service: real `.pow` export under `%LocalAppData%\WinOpt\Backups\backup-*\`.
- Benchmark suite: all 5 benchmarks produce real numbers, baseline + delta work.
- Monitor: 2 Hz sparklines update live, sensors load if WinRing0 driver accepts.
- Gaming page: tester button + 9 tweak cards visible.

### 15.3 What's NOT tested by me but I think works
- The Win32PrioritySeparation 50-round test has been built but I did NOT actually click Run-test to watch all 50 rounds complete. The user will be the first to do this end-to-end. The code is correct (it compiles + the per-iteration logic is sound) but there might be a runtime edge case I haven't seen.

### 15.4 What might need attention
- Some tweak `Apply()` methods write to HKLM paths that may not exist yet (e.g. `SOFTWARE\Policies\Microsoft\Windows\GameDVR`). `Reg.WriteDword` uses `CreateSubKey` so the key is auto-created. Should work but verify with a real apply.
- `HardwareSensorSource.TryOpen()` on a fresh machine may take 1-3 seconds the first time (driver load). UI doesn't block — service Start() is fire-and-forget — but the first sparkline tick may have null temp data.

---

## 16. What user might ask for next

Recent conversation arc was:
1. Build it all → done (the original mega-prompt)
2. Make UX/UI as good as possible → done (rewrite with Dashboard, hero cards, color-coded safety pills, etc.)
3. Add benchmarks → done
4. Add live monitoring → done
5. Add gaming module (Win32PrioritySeparation tester + all the deep registry tweaks) → done
6. **Latest:** 50-round heavy version with statistical aggregation → done

### 16.1 Most-likely next-asks

**A. Run the heavy test and inspect results.** User may want to actually click the test, watch it run for ~4 minutes, and have me interpret which value won and why. If they do this, also offer to: (a) save the result with timestamp, (b) compare it to before/after on a benchmark to verify the test recommendation actually translates to bench improvement.

**B. Auto game-detection + system tray + global hotkeys.** Watch `GetForegroundWindow()` + active process exe name. When the exe matches a known game list (or any non-system fullscreen exe), switch power plan to Gaming + apply MMCSS Games profile. Revert when game exits. Minimize to tray with `H.NotifyIcon.Wpf`. Global hotkeys via `RegisterHotKey` Win32 API.

**C. Plan diff page.** Pick two `PowerPlan`s, show settings that differ side-by-side with friendly names (via `PowerSettingGuids` reverse lookup).

**D. More registry tweaks** (not yet built):
- TcpAckFrequency + TCPNoDelay per-NIC (network adapter level — needs adapter GUID lookup)
- MSI mode for GPU IRQ (registry path includes GPU PCI ID — needs PnP enumeration)
- Per-process power-throttling exclusion list
- HKEY_USERS\.DEFAULT mouse acceleration (so RDP/system-account sessions also get it)
- Disable Spectre/Meltdown mitigations toggle (very advanced, dangerous)

**E. Per-game power-plan profile.** Map game.exe → ProfileIntent. UI to add/remove mappings. Combine with (B).

**F. ETW DPC-latency real measurement** (not the sleep-jitter proxy). Use `Microsoft.Diagnostics.Tracing.TraceEvent` NuGet, open a kernel session, subscribe to `Thread/DPCSWI` events, compute distribution. Replaces JitterProbe with the real thing. **Heavy work** — kernel ETW sessions need careful resource management.

**G. AI workload classifier.** Sample running-process top-N every few seconds, feature-vector includes process names + CPU/GPU/disk utilization + foreground hwnd. Train a small ONNX gradient-boost classifier on labels (Gaming/Creator/Office/Idle). Inference with `Microsoft.ML.OnnxRuntime`. Wire to `PlanApplicationService` for auto-switching. The biggest project of all the remaining options.

### 16.2 Decision tree for common requests

| User says | Do |
|---|---|
| "ทำต่อ" / "ลุย" / "ลุยเลย" | Continue the last work item. If nothing in flight, ask what they want — but suggest one option to anchor. |
| "1" or "ก" or "A" | They picked the first option I most recently offered. Re-read the latest message that had options. |
| "มีอะไรแนะนำอีก" / "ต่อไปทำอะไรดี" | Offer 2–3 options with trade-offs (impact vs effort). Recommend one. Don't write code yet. |
| "หนักๆ" / "ดีที่สุด" / "deep" / "ลึก" | They want production rigor. Statistical sampling. Real implementations. Don't take shortcuts. |
| "มันไม่มี" / "ไม่เจอ" / "หาไม่เจอ" | Something I claimed to add isn't actually there. **Stop, Grep first**, find the truth, fix it, verify with another Grep. |
| "เร็วๆ" / "เอาแบบเร็ว" | Tight scope. Cut features, keep core. |

---

## 17. File-by-file inventory (what's in each .cs file)

### WinOpt.Core
- `Models/HardwareProfile.cs` — top-level record (CPU, GPUs, Memory, Storage, Battery?, OS, CapturedAt). Convenience props: `IsLaptop`, `HasDiscreteGpu`, `HasHybridCpu`.
- `Models/CpuInfo.cs` — Name/Manufacturer/Architecture/cores/threads/PCore/ECore/Numa/L2/L3/MaxClock/SMT/AVX2/AVX-512/Socket. CpuVendor enum, IsHybrid.
- `Models/GpuInfo.cs` — Name/Vendor/Kind enum (Integrated/Discrete/Virtual)/VRAM/Driver/Date/Processor.
- `Models/MemoryInfo.cs` — TotalBytes/ModuleCount/ConfiguredMHz/MaxMHz/FormFactor + Modules list.
- `Models/StorageInfo.cs` — Model/Serial/Size/Interface/Media enum (Hdd/Ssd/Nvme)/Partitions/Firmware.
- `Models/BatteryInfo.cs` — Name/Manufacturer/Design/Full/Charge%/Chemistry/CycleCount. HealthRatio computed.
- `Models/OsInfo.cs` — Caption/Version/Build/Arch/TotalRam/IsServer/ComputerName/RunningAsAdministrator.
- `Models/PowerPlan.cs` — Id/Name/Description/IsActive + Settings dict.
- `Models/PowerSettingDelta.cs` — SubgroupGuid/SettingGuid/FriendlyName/AcValue/DcValue/Rationale/Safety. SafetyLevel enum (Safe/Moderate/Advanced) lives here too.
- `Models/ProfileIntent.cs` — enum + extension methods (DisplayName, Description).
- `Models/GeneratedPlan.cs` — Name/Description/Intent/BasePlanGuid/Deltas/SourceProfile.
- `Abstractions/IHardwareAnalyzer.cs`, `IPowerCfg.cs`, `IPowerPlanService.cs`, `IPlanGenerator.cs`, `IPlanBackupService.cs`.
- `PowerSettings/PowerSettingGuids.cs` — exhaustive GUID reference. Top-level classes: `Schemes` (Balanced/HighPerformance/PowerSaver/UltimatePerf), `Processor` (MinState/MaxState/BoostMode/BoostPolicy/CoreParkingMin/Max/LatencyHintPerf/SystemCoolingPolicy/MaxFrequency/DistributeUtilization/PerfInc/Dec thresholds/times/IdleDisable/IdlePromote/Demote thresholds/Hetero*), `Sleep`, `Video`, `Disk`, `Pcie` (AspmLinkState), `Usb` (SelectiveSuspend, HubSuspendTimeout, Usb3LinkPower), `Graphics` (PreferencePolicy), `InterruptSteering` (newer Win11), `Buttons`, `Battery`.

### WinOpt.Infrastructure
- `Hardware/WmiHardwareAnalyzer.cs` — `IHardwareAnalyzer`. WMI queries for CPU/GPU/RAM/storage/battery/OS. Decodes Win32_Processor.Architecture (0=x86, 9=x64, 12=ARM64). Detects discrete vs integrated GPU via PNPDeviceID heuristic.
- `Hardware/CpuTopologyReader.cs` — P/Invoke `GetLogicalProcessorInformationEx`. Detects P/E-core counts, L1/L2/L3 cache sizes.
- `Hardware/CpuFeatureDetector.cs` — `System.Runtime.Intrinsics.X86` probes for AVX2/AVX-512.
- `Power/PowerCfgRunner.cs` — `IPowerCfg`. Wraps `powercfg.exe`. Captures stdout/stderr. Used only for .pow export/import.
- `Power/PowrProfInterop.cs` — `[DllImport("powrprof.dll")]` declarations. PowerEnumerate / PowerReadFriendlyName / PowerGetActiveScheme / PowerSetActiveScheme / PowerDuplicateScheme / PowerDeleteScheme / PowerRead/WriteAC/DCValueIndex / PowerWriteFriendlyName/Description.
- `Power/PowerPlanService.cs` — `IPowerPlanService`. List/active/duplicate/delete/rename/LoadSettings/ApplySetting via PowrProf. Export/Import via powercfg.
- `Power/PlanBackupService.cs` — `IPlanBackupService`. Snapshots every scheme to `%LocalAppData%\WinOpt\Backups\backup-<timestamp>\` with a manifest.txt.
- `Generation/AdaptivePlanGenerator.cs` — `IPlanGenerator`. 7 builder methods (one per intent). Hybrid-CPU branch when `HasHybridCpu`. Filters Advanced-safety deltas unless opted in.
- `Generation/PlanApplicationService.cs` — orchestrates: snapshot → duplicate base → apply deltas → activate. Returns `PlanApplicationResult`.

### WinOpt.Benchmarks
- `IBenchmark.cs`, `BenchmarkResult.cs`, `BenchmarkRunner.cs`, `BenchmarkHistory.cs` as described in §10.
- 5 benchmark .cs files in `Implementations/` as described.

### WinOpt.Monitoring
- All as described in §11.

### WinOpt.Gaming
- All as described in §7–§8.

### WinOpt.Presentation
- All view models as described above.
- `Services/IDialogService.cs` — `ConfirmYesNo` / `ShowMessage` / `PickFileToOpen` / `PickFileToSave`. DialogSeverity enum.

### WinOpt.App
- All as described in §3.

---

## 18. Specific runtime details Claude should know

- **Process start command** for the EXE: `Start-Process <exepath> -PassThru` — UAC prompt appears IF the calling shell isn't already elevated. From the Claude harness session this seems to work fine.
- **First-run latency:** ~3-5 seconds to first paint due to LibreHardwareMonitor driver load. Don't decide the app is broken before 8 seconds.
- **Working set:** healthy at 150–200 MB. 22-23 threads (1 monitoring worker, 1 UI, ~20 .NET runtime threads).
- **Backup folder grows** but is capped: power plan backups never auto-prune (user's responsibility), benchmark history capped at 50 runs, gaming reg backups never pruned.

---

## 19. End-of-session state machine

When user wraps up a session:
1. They might say "เขียน prompt ไว้" / "save context" / "นอนละ" → write/update this PROMPT.md.
2. Don't take destructive actions (delete files / push code / reset registry) at end of session.
3. Verify everything still builds before ending.

When user resumes:
1. Read THIS file completely first.
2. Run a quick `dotnet build` to verify nothing rotted.
3. Optionally smoke-launch to confirm the EXE still works.
4. Don't ask "what do you want to do?" — they'll tell you. If they say "continue" or "ทำต่อ" without specifics, pick up the last in-flight item from §16.

---

## 20. Code style conventions to maintain

- **Records for immutable data** (TweakReading, TweakAction, MonitoringSnapshot, BenchmarkResult, etc.).
- **Sealed records** unless extension is intended.
- **Interfaces in Abstractions/ folder** (Core) so infrastructure can be swapped.
- **One concrete class per file** for tweaks/benchmarks/sources.
- **XML doc comments** on public surface, especially for tweaks (rationale + technical reasoning).
- **`[SupportedOSPlatform("windows")]`** on classes that use Win32 APIs.
- **Null-forgiving operator (`!`) sparingly** — only where the framework guarantees non-null but the compiler can't prove it.
- **`async Task`** not `async void` (except event handlers).
- **`ConfigureAwait(false)`** in library code (Infrastructure/Benchmarks/Monitoring/Gaming).
- **DI registration in App.xaml.cs** — singleton for services, transient for VMs/Pages, singleton for `IBenchmark` registrations (5 of them).
- **WinOpt.Gaming Tweaks**: each tweak has `Id`, `Title`, `Description`, `Rationale` (multi-sentence), `Category`, `Safety`, `RequiresReboot`, `Read()`, `Recommend()`, `Apply()`. Add new ones to `GamingOrchestrator.TargetsFor` switch AND to App.xaml.cs DI.

---

## 21. Quick mental checklist before any code change

- [ ] Will this break the `WinOpt.Presentation` UseWPF=false constraint?
- [ ] Will this add a NuGet that introduces a duplicate source generator? (avoid CommunityToolkit.Mvvm 8.3+)
- [ ] If editing XAML: do I have both `Style="..."` attribute AND `<X.Style>` element? Pick one.
- [ ] If editing XAML: am I using a SymbolRegular name I haven't verified exists?
- [ ] If editing a static method in `WinOpt.Gaming` namespace that references `Tweaks.X`: am I shadowing the sub-namespace? Use `global::WinOpt.Gaming.Tweaks.X` or import via `using static`.
- [ ] After Edit on XAML: did I Grep to verify the change actually applied?
- [ ] After build success: did I republish so the smoke-launch actually picks up the change?
- [ ] After adding a registry write: did I add corresponding entry to `GamingOrchestrator.TargetsFor` so backups capture it?

---

## 22. Glossary (terms used in this codebase)

- **AC** = "alternate current", code for "plugged in" power-source state.
- **DC** = "direct current", code for "on battery".
- **MMCSS** = Multimedia Class Scheduler Service. Provides priority profiles like "Games", "Pro Audio", "Capture" that apps register threads under via `AvSetMmThreadCharacteristics`.
- **HAGS** = Hardware-Accelerated GPU Scheduling. Win10 2004+ feature.
- **TDR** = Timeout Detection and Recovery. Windows watchdog for GPU hangs.
- **TBR** = trimmed mean — the primary score used to pick Win32PrioritySeparation winner.
- **CV** = coefficient of variation (StdDev / Mean) — relative noise metric.
- **DPC** = Deferred Procedure Call. Kernel-level work item. DPC latency is the time between an interrupt and the DPC firing.
- **ISR** = Interrupt Service Routine. Hardware-driven kernel handler.
- **P-core / E-core** = Performance core / Efficient core (Intel Alder Lake+ hybrid CPUs).
- **MMSI / Message-Signaled Interrupts** = PCIe interrupt mechanism that's lower-latency than legacy IRQ pin sharing.
- **EcoQoS / Power Throttling** = Win10 1709+ per-process power-state hint where the OS clocks down background processes.
- **Mops/s** = Million operations per second. Used as the foreground throughput metric in the priority test.

---

## 23. Quick reference: what's in each tweak's Apply()

In case the Apply implementations are needed for a fresh sanity check:

- **Win32PrioritySeparationTweak**: `Reg.WriteDword(HKLM, "SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", <int parsed from action>)`
- **SystemResponsivenessTweak**: `WriteDword(HKLM, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness", 10)`
- **NetworkThrottlingIndexTweak**: same path, `"NetworkThrottlingIndex"`, value `unchecked((int)0xFFFFFFFF)`
- **GamesTaskProfileTweak**: opens `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games` for write, sets 4 values via `key.SetValue(name, value, RegistryValueKind.DWord|String)`.
- **PowerThrottlingOffTweak**: `WriteDword(HKLM, "SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling", "PowerThrottlingOff", 1)`
- **TdrDelayTweak**: `WriteDword(HKLM, "SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "TdrDelay", 10)`
- **DisablePagingExecutiveTweak**: `WriteDword(HKLM, "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management", "DisablePagingExecutive", 1)`
- **MouseAccelerationTweak**: opens HKCU `Control Panel\Mouse`, sets MouseSpeed/MouseThreshold1/MouseThreshold2 to REG_SZ "0".
- **GameBarDvrTweak**: HKCU `System\GameConfigStore`/`GameDVR_Enabled`=0 + HKLM `SOFTWARE\Policies\Microsoft\Windows\GameDVR`/`AllowGameDVR`=0.
- **HwSchModeTweak**: Apply throws — info-only, manual via Settings.

---

## 24. Last words

This project is **production quality**. Maintain that bar. Don't ship stubs. Don't ship placeholder text in user-facing UI. Don't ship features without a backup/undo path for anything that modifies the system. Don't ship without verifying the build is clean.

If something doesn't compile, **fix it before declaring done** — don't paper over by removing the feature.

If user reports something doesn't work, **trust them and check** — don't double down on a previous claim. The "มันไม่มีอ่ะ" moment was a real Edit-failed-silently case; that can happen again.

ฝันดี 🌙 — see you next session.

---

# Session 2 — May 2026 — Major additions

**Last updated:** end of session that shipped Maximum Auto-Tune, Network page (~50 tweaks), Gaming-page expansion (~45 tweaks total), and pushed the project to GitHub as `masuzu2/Masuzu-WinOpt`.

## 25. New top-level features

### 25.1 One-Click Boost on Dashboard
- **Quick Boost (~30 s)**: snapshot → apply Safe+Moderate tweaks → generate+activate Gaming power plan.
- **Maximum Auto-Tune (~12–15 min)**: snapshot → analyze → generate baseline Gaming plan + activate → 50-round Win32PrioritySeparation test → AutoTuneEngine sweeps 3 tunables (SystemResponsiveness, ProcessorBoostMode, MinProcessorState) — each candidate benchmarked under contention — → applies winners → applies remaining gaming tweaks INCLUDING Advanced (TdrDelay + DisablePagingExecutive) → prompts reboot via `shutdown /r /t 10`.
- Hero card on Dashboard with idle/running/results states, live stage+sub-detail progress, per-tunable winner list with +% gain vs worst, undo button.

### 25.2 Network page (`/Network` nav, Server24 icon)
- **~50 tweaks** across 3 sections × 12 subsections:
  - Adapter Advanced (~25): Offloads, Power & Wake, RSS, Buffers, Misc — driver-dependent, unsupported entries auto-disabled.
  - Per-Interface TCP (3): TcpAckFrequency, TCPNoDelay, TcpDelAckTicks.
  - Global Stack (~14): Throttling & Latency, TCP/IP Core, DNS Cache, Global Offloads.
- **4 preset profiles** (one-click apply): Competitive Gaming, Streaming, Balanced, Reset to Windows Defaults.
- WMI enumeration of physical adapters, registry-path resolution via PNPDeviceID → Class\{4d36e972-...}\NNNN.
- Backup writes a .reg file per adapter under `%LocalAppData%\WinOpt\NetworkBackups\`. Restore via `regedit /s`.

### 25.3 Gaming page expansion (~45 tweaks total — 10 original + ~35 new)
- **12 Windows Debloat tweaks**: 6 services (DiagTrack, dmwappush, SysMain, WSearch, XblAuthManager, XblGameSave) + 6 registry (Telemetry off, Cortana off, Visual Effects → Best Performance, FSE allowed, Auto Game Mode on, Background UWP Apps off).
- **8 Per-game profiles** (FiveM 🚓 / Valorant 🎯 / CS2 🔫 / PUBG 🪖 / Apex 🛰 / R6S 🛡 / OW2 👁 / The Finals 🏆): auto-scan known install paths, apply anti-cheat-safe HKCU writes only — `AppCompatFlags\Layers` (DISABLEDXMAXIMIZEDWINDOWEDMODE + HIGHDPIAWARE) + `UserGpuPreferences` (GpuPreference=2). No IFEO, no process tampering.
- **6 more debloat services**: Spooler, Themes, bthserv, WerSvc, BITS, RemoteRegistry.
- **4 Latency tweaks**: MouseDataQueueSize=16, KeyboardDataQueueSize=16, NoLazyMode (MMCSS stays hot), USB Selective Suspend global off.
- **3 Graphics tweaks**: Disable Multi-Plane Overlay (OverlayTestMode=5 — fixes flicker), HAGS toggle (HwSchMode=2), MMCSS Games extended (Latency Sensitive=True / Clock Rate=10000 / Affinity=0).
- **3 Filesystem tweaks**: NTFS Disable Last-Access (0x80000001), NTFS Disable 8.3 names, Disable Storage Sense.
- **1 Advanced** (Spectre/Meltdown mitigations off — FeatureSettingsOverride=3 — gated behind explicit Apply click; never in "Apply all recommended").

## 26. Architecture additions

### 26.1 Tuning framework (`WinOpt.Core/Tuning/`)
- `IBenchmarkProbe` + `ContentionProbe` — extracted reusable mixed-workload measurement (CPU + memory-bandwidth contention) from the heavy 50-round test. Returns Mops/s.
- `ITunable` interface + `TunableCandidate` / `TunableCandidateScore` / `TunableSweepResult` records.
- Implementations: `SystemResponsivenessTunable` (in Gaming), `BoostModeTunable` + `MinProcessorStateTunable` (in Infrastructure — they write to active power plan via IPowerPlanService).

### 26.2 Auto-tune engine (`WinOpt.Presentation/Orchestration/`)
- `AutoTuneEngine`: coordinate-descent sweep. For each ITunable, N rounds × shuffled candidate order × benchmark probe; pick winner by trimmed mean; apply; move on. Default = 25 rounds × 500 ms measurement.
- `MaximumOptimizer`: top-level 7-stage pipeline (Backup → Analyze → Generate Plan → Scheduler Test → AutoTune Sweeps → Static Tweaks → Done). Returns `MaximumResult` with scheduler winner + per-tunable winners + applied/failed lists + reboot-required flag.
- `OneClickOptimizer`: simpler 5-stage pipeline for Quick mode (no test, no autotune). Both share `OneClickStage` enum + backup/undo infrastructure.

### 26.3 `IExtensibleTargetTweak` interface (`WinOpt.Gaming/`)
- Optional interface tweaks can implement to declare their own `RegistryTarget`s for backup purposes — used by all the new debloat tweaks + per-game tweaks (which have dynamic targets based on detected install paths).
- `GamingOrchestrator.TargetsFor` now checks `if (t is IExtensibleTargetTweak ext) return ext.GetTargets()` first, falls back to the legacy static switch.

### 26.4 Per-game system (`WinOpt.Gaming/PerGame/`)
- `KnownGameProfile` record + `KnownGameProfiles.All` (8 entries) with candidate exe paths covering Steam / Epic / Battle.net / Riot / Origin / Ubisoft Connect on C: / D: / E: drives.
- `PerGameTweak`: single concrete class wrapping a profile. One DI registration per profile (loop in App.xaml.cs).

### 26.5 Network infrastructure (`WinOpt.Infrastructure/Network/`)
- `NetworkAdapterService`: WMI enumeration → registry path resolution → read/write per-NIC + per-interface + global registry → profile apply → .reg snapshot/restore.
- `NetworkTweakCatalog`: 50 `NetworkTweakDef` records with `Section` + `Subsection` for grouped UI rendering.
- `NetworkProfiles`: 4 preset bundles as `IReadOnlyDictionary<string, int>` (tweak-id → option-index).

## 27. UI additions

### 27.1 New page + nav item
- `NetworkPage.xaml` + `NetworkPage.xaml.cs` + `NetworkViewModel.cs`.
- Nav menu item between Gaming and Monitor, icon `Server24` (verified safe).
- Profile cards row at top → adapter ComboBox + Backup/Restore/Apply-all buttons → 3 sections with nested `ItemsControl` (`TweakSubsectionGroup`s) for subsection headers.
- `TweakRowTemplate` defined in `<StackPanel.Resources>` at the TOP of the StackPanel (XAML requires property elements at start or end of content — not middle).

### 27.2 Dashboard hero card (One-Click Boost)
- Replaces the previous "Quick optimization" section position (it's now BELOW the active-plan card).
- 3 visibility states via `MultiDataTrigger` on `IsBoosting` + `BoostResult`/`MaximumResult` null-checks: idle / running / results.
- Custom gradient progress bar via `ProgressToWidthMultiConverter` (multi-value: fraction + container width → pixel width).
- Results display per-tunable winner list as `ItemsControl` bound to `MaximumResult.TunableSweeps` with green +% pills.

### 27.3 New converter
- `ProgressToWidthMultiConverter` (in `CommonConverters.cs`, registered in `App.xaml` as `ProgressToWidth`) — used by the custom progress bar in the boost hero card.

## 28. Bug fixes shipped this session

### 28.1 MouseWheelRouter and Run elements
- `MouseWheelRouter.OnPreviewMouseWheel` walked `e.OriginalSource` up via `VisualTreeHelper.GetParent()`. When the cursor was over a `<Run>` (a `TextElement`/`ContentElement`, NOT a Visual), this threw `System.InvalidOperationException: 'System.Windows.Documents.Run' is not a Visual or Visual3D.`
- **Fix:** in `GetVisualOrLogicalParent`, check `if (d is Visual or Visual3D)` before calling `VisualTreeHelper.GetParent`; otherwise drop straight to `LogicalTreeHelper.GetParent`. Affects EVERY page with `<Run>` content (Dashboard / Gaming / Backups / Monitor / Network).

### 28.2 GamingPage XAML — Run.Text 2-way binding crash
- 12 `<Run Text="{Binding ...}" />` bindings against read-only properties on `CandidateRow` + `TweakTestResult` were crashing the Gaming page on test completion. Documented in §6.6.
- **Fix:** added `, Mode=OneWay` to all 12 (and to 2 in MonitoringPage as a preventive measure on `Latest.Ram*Bytes` record fields).

## 29. GitHub publish

- Repo: **https://github.com/masuzu2/Masuzu-WinOpt** (public).
- Auth: gh CLI 2.92.0 installed via winget; user authenticated as `masuzu2`.
- Initial commit `154d367` — 131 files (bin / obj / publish / Logs excluded via `.gitignore`).
- Default branch `main`, tracking `origin/main`.
- Repo `masuzu2/Masuzu` already existed (Feb 2025 content, unrelated), so we used `Masuzu-WinOpt` instead.
- Future commits: `git push` works out of the box (tracking is set).
- Internal namespace/assembly names stayed `WinOpt.*` per user choice ("Repo only" rename scope). The README + window title + paths still say WinOpt.

## 30. Updated state at handoff

### 30.1 Last build
- `dotnet build` → **0 warning(s) 0 error(s)** across 7 projects.
- `dotnet publish` → single-file EXE produced.
- Smoke launch → PID alive at ~130 MB, ~20–22 threads, no crash log.

### 30.2 What works end-to-end
- All 9 nav pages (Dashboard / Generate / Hardware / Power Plans / Gaming / Network / Monitor / Benchmarks / Backups) render and function.
- Maximum Auto-Tune pipeline launches but has NOT been fully run by the user end-to-end (~15 min commitment). Same caveat as the Win32PrioritySeparation 50-round test in §15.3.
- Network adapter enumeration tested at launch (no crash); profile apply + per-tweak apply not yet end-to-end tested by user.

### 30.3 Updated decision tree
On resume, the user might ask for:
- **A. Continue scope creep on Gaming / Network** — they've asked twice for "ทำให้ดีที่สุด" expansions. Be ready to add another 10–15 tweaks (NVIDIA-specific GPU registry, BCD `useplatformclock` / `disabledynamictick`, more service disables, IPv6 stack tweaks).
- **B. Test Maximum Auto-Tune end-to-end** + interpret per-tunable winners.
- **C. Apply Per-Game profiles** for actually-installed games + verify path detection works.
- **D. Add the InterruptAffinity ps1 features** they originally mentioned but pivoted away from — pin NIC ISRs/DPCs to specific CPUs via `MSISupported` / `DevicePolicy` / `DevicePriority` registry under `\HKLM\...\Class\{4d36e972...}\NNNN\Interrupt Management\Affinity Policy`. Pairs with the RSS Base Proc Number tweak on the Network page.
- **E. Rename to Masuzu for real** (full namespace rebrand) — they previously chose "Repo only" but might change their mind.
- **F. Build a release artifact** — publish single-file, code-sign maybe, post a Release on the GitHub repo.

## 31. New CRITICAL tech-debt notes

### 31.1 XAML `<StackPanel.Resources>` placement
Property-element children (e.g. `<StackPanel.Resources>`, `<X.Style>`) must be the FIRST or LAST child of their parent — never in the middle. Putting `<StackPanel.Resources>` between regular content children throws `MC3088 Property elements cannot be in the middle of an element's content`. Fix: move it to right after the opening tag.

### 31.2 `Setter.Value` cannot contain a `<Binding>`
Trying to put a `Binding` inside `Setter.Value` (e.g. binding visibility to a converted property from inside a `MultiDataTrigger.Setters`) silently fails on .NET WPF — Setters expect static values. Workaround: invert the trigger logic so the value is static.

### 31.3 `BestRawValue` is `object`, not `int`
`TweakTestResult.BestRawValue` is typed as `object` (boxed int). Cast before using: `int bestRawInt = (int)testResult.BestRawValue;`. The format specifier `{value:X2}` works in structured-logging template strings (ILogger boxes anyway) but won't compile in a C# string-interpolation context against `object`.

### 31.4 `gh` CLI install path
Installed by `winget install --id GitHub.cli`. On this machine: `C:\Program Files\GitHub CLI\gh.exe`. PATH refresh requires new terminal — in the current shell session, use the full path to invoke. The user can do `! "C:\Program Files\GitHub CLI\gh.exe" ...` style or just open a new terminal for ambient `gh`.

### 31.5 Git config
Global `user.name` + `user.email` were unset on this machine at session start. Per CLAUDE.md the user's email is `chinnapatsamsung123@gmail.com`. Committed using inline `git -c user.email="..." -c user.name="Chinnapat" commit ...` rather than modifying global config (per the harness's git-safety protocol). On resume, future commits will need either the same inline flags or a one-time `git config --global user.{name,email} "..."` from the user.

## 32. New file inventory (additions to §17)

### WinOpt.Core/Tuning/
- `IBenchmarkProbe.cs`, `ContentionProbe.cs` — extracted from Win32PrioritySeparationTweak.
- `ITunable.cs` — interface + records.

### WinOpt.Gaming/Tunables/
- `SystemResponsivenessTunable.cs`.

### WinOpt.Gaming/PerGame/
- `KnownGameProfile.cs`, `PerGameTweak.cs`.

### WinOpt.Gaming/Tweaks/Debloat/
- `ServiceControl.cs` — sc.exe wrapper helper.
- `DebloatServiceTweaks.cs` — DiagTrack/dmwappush/SysMain/WSearch/XblAuth/XblSave.
- `DebloatRegistryTweaks.cs` — Telemetry/Cortana/VisualEffects/FSE/GameModeAuto/BackgroundApps.
- `MoreServiceTweaks.cs` — Spooler/Themes/bthserv/WerSvc/BITS/RemoteRegistry.

### WinOpt.Gaming/Tweaks/Latency/, Tweaks/Graphics/, Tweaks/Filesystem/, Tweaks/Advanced/
- `LatencyTweaks.cs` — Mouse/Keyboard queue size + NoLazyMode + USB suspend.
- `GraphicsTweaks.cs` — MPO disable + HAGS toggle + Games task extended.
- `FilesystemTweaks.cs` — NTFS LastAccess + 8.3 names + StorageSense.
- `MitigationsTweak.cs` — Spectre/Meltdown off (Advanced).

### WinOpt.Gaming/
- `IExtensibleTargetTweak.cs` — interface for tweaks that compute their own targets.

### WinOpt.Infrastructure/Network/
- `NetworkTweakCatalog.cs`, `NetworkProfiles.cs`, `NetworkAdapterService.cs`.

### WinOpt.Infrastructure/Tunables/
- `BoostModeTunable.cs`, `MinProcessorStateTunable.cs`.

### WinOpt.Presentation/Orchestration/
- `OneClickOptimizer.cs`, `AutoTuneEngine.cs`, `MaximumOptimizer.cs`.

### WinOpt.Presentation/ViewModels/
- `NetworkViewModel.cs`.

### WinOpt.App/Views/
- `NetworkPage.xaml` + `NetworkPage.xaml.cs`.

---

ฝันดีอีกครั้ง 🌙 — repo อยู่ที่ github.com/masuzu2/Masuzu-WinOpt, จะกลับมาทำต่อตรงไหนก็ได้.
