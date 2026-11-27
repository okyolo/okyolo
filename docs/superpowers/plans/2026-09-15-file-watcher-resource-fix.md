# File Watcher Resource Fix Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace recursive polling with bounded two-level event monitoring and race-free shutdown.

**Architecture:** `FileWatcherService` owns one non-recursive root watcher plus one non-recursive watcher per immediate category directory. All events enter one debounced notification path; root events first resynchronize category watchers. No polling, recursive enumeration, or snapshot allocation remains.

**Tech Stack:** .NET 9, WPF, C#, xUnit

## Global Constraints

- Preserve config format, category layout, sorting, and UI behavior.
- Add no runtime third-party dependency.
- Monitor only root and immediate category contents.
- Disposal must be idempotent and race-safe.

---

### Task 1: Create watcher regression test project

**Files:**
- Create: `DesktopIconManager.Tests/DesktopIconManager.Tests.csproj`
- Create: `DesktopIconManager.Tests/FileWatcherServiceTests.cs`
- Modify: `Services/FileWatcherService.cs`

**Interfaces:**
- Consumes: `new FileWatcherService(string rootDir, Action onChanged)` and `IDisposable`.
- Produces: executable tests for direct, deep, debounce, category sync, and disposal behavior.

- [ ] Write tests using a temporary root and `TaskCompletionSource`/bounded waits: root direct category creation notifies; category direct file creation notifies; nested file creation does not notify; burst writes produce one callback after quiet period; category created after startup gets watched; dispose prevents later callback and does not throw.
- [ ] Run `dotnet test DesktopIconManager.Tests/DesktopIconManager.Tests.csproj --no-restore` and confirm RED because current recursive watcher reports nested changes and disposal is racy.
- [ ] Keep the test project Windows-targeted and reference the application project without adding production dependencies.

### Task 2: Replace recursive polling with bounded watchers

**Files:**
- Modify: `Services/FileWatcherService.cs`

**Interfaces:**
- Keeps public constructor and `Dispose()` unchanged.
- Internally owns `FileSystemWatcher? _rootWatcher`, `Dictionary<string, FileSystemWatcher> _categoryWatchers`, one debounce CTS, and a disposed flag guarded by `_syncRoot`.

- [ ] Remove `PollIntervalMs`, `_pollTask`, `_lastSnapshot`, `PollLoopAsync()`, and `CaptureSnapshot()`.
- [ ] Create root watcher with `IncludeSubdirectories=false`, directory-name notifications, and handlers that synchronize category watchers then debounce one refresh.
- [ ] Enumerate only immediate root directories when synchronizing; add/remove non-recursive category watchers.
- [ ] Category watchers observe direct file/directory name, last-write, and size changes only.
- [ ] Debounce with a captured CTS/token; under lock reject work after disposal. Observe task completion and swallow cancellation only.
- [ ] Dispose under lock: mark disposed, detach/disable/dispose every watcher, cancel/dispose debounce CTS, clear dictionary. Never access a disposed CTS from an async continuation.
- [ ] On watcher error, resynchronize bounded watchers and schedule one notification without enabling polling.

### Task 3: Verify behavior and resource ceiling

**Files:**
- Modify: `.planning/desktop-watcher-fix/progress.md`

- [ ] Run full `dotnet test` and require zero failures.
- [ ] Run `dotnet build DesktopIconManager.csproj -c Release` and require exit code 0.
- [ ] Publish the single-file executable using the existing project profile/settings.
- [ ] Launch against existing `E:\000part` config and sample CPU, working/private memory, handles, and threads for at least 20 seconds.
- [ ] Create/modify a temporary file below a grandchild directory and verify no refresh/resource spike; create a direct category item and verify one debounced refresh.
- [ ] Review `git diff --check`, changed files, and ensure unrelated untracked user files remain untouched.
