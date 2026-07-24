# Roslyn workspaces are unusable on browser-wasm from .NET 11

`AdhocWorkspace.AddProject` throws `PlatformNotSupportedException` on single-threaded Blazor
WebAssembly under .NET 11. The same call, with the **same Roslyn version**, succeeds on .NET 10.

Adding one empty project is enough — no documents, no compilation, no completion:

```csharp
var workspace = new AdhocWorkspace();
workspace.AddProject(ProjectInfo.Create(
    ProjectId.CreateNewId(), VersionStamp.Default, "Probe", "Probe", LanguageNames.CSharp));
```

| | Target framework | Roslyn | Result |
|---|---|---|---|
| `Net10/` | net10.0 | 5.3.0 | AddProject succeeds |
| `Net11/` | net11.0 | 5.3.0 | **`PlatformNotSupportedException`** |

The Roslyn version is identical in both projects and is **not** the variable. `Workspace.cs` and
`BlazorMain.cs` are *linked* into both, so the code under test is byte-identical and the target
framework is the only difference.

## Running it

```bash
dotnet run --project Net10/Net10.csproj
```

```bash
dotnet run --project Net11/Net11.csproj
```

Open the page (`http://localhost:5110` and `:5111`) and read the status block. Each page also keeps
the first 200 console lines in `window.reproLog`; in the browser console:

```js
copy(reproLog.join('\n'))
```

## Observed output

```
[repro] Roslyn 5.3.0.0 on .NET 11.0.0-preview.6.26359.118: calling AdhocWorkspace.AddProject
[repro] threw: System.PlatformNotSupportedException: Arg_PlatformNotSupported
   at System.Runtime.CompilerServices.RuntimeFeature.ThrowIfMultithreadingIsNotSupported()
   at System.Threading.SemaphoreSlim.WaitCore(Int64 millisecondsTimeout, CancellationToken cancellationToken)
   at System.Threading.SemaphoreSlim.Wait(CancellationToken cancellationToken)
   at Roslyn.Utilities.SemaphoreSlimExtensions.DisposableWait(SemaphoreSlim semaphore, CancellationToken cancellationToken)
   at Microsoft.CodeAnalysis.ProjectDependencyGraph.GetProjectsThatTransitivelyDependOnThisProject(ProjectId projectId)
   at Microsoft.CodeAnalysis.SolutionCompilationState.AddProjects(ArrayBuilder`1 projectInfos)
   at Microsoft.CodeAnalysis.Solution.AddProjects(ArrayBuilder`1 projectInfos)
   at Microsoft.CodeAnalysis.Solution.AddProject(ProjectInfo projectInfo)
   at Microsoft.CodeAnalysis.Workspace.CheckAndAddProject(Solution newSolution, ProjectInfo project)
   ...
   at Microsoft.CodeAnalysis.Workspace.OnProjectAdded(ProjectInfo projectInfo)
   at Microsoft.CodeAnalysis.AdhocWorkspace.AddProject(ProjectInfo projectInfo)
   at WorkspaceProbe.Run() in Workspace.cs:line 27
```

On net10 the same page reports `OK — AddProject succeeded, 1 project in the solution.`

## What changed

`SemaphoreSlim.WaitCore` gained an unconditional multithreading check in .NET 11.

**release/10.0** — guarded, so it only applied to the *threaded* wasm build:

```csharp
CheckDispose();
#if FEATURE_WASM_MANAGED_THREADS
    Thread.AssureBlockingPossible();
#endif
```

**main** — unconditional, so it now also fires in the single-threaded build that Blazor WebAssembly
uses by default:

```csharp
RuntimeFeature.ThrowIfMultithreadingIsNotSupported();
```

Worth stating plainly: `SemaphoreSlim.Wait` and `WaitCore` carry `[UnsupportedOSPlatform("browser")]`
in release/10.0 too. That annotation is not new, so .NET 10 was not offering a supported guarantee —
it simply never enforced the restriction outside the threaded build, and code that took an
uncontended wait kept working. .NET 11 turns that into a hard failure.

Two observations that may matter regardless of where the fix belongs:

- **The check runs before the uncontended fast path.** The only early return ahead of it is
  `millisecondsTimeout == 0 && m_currentCount == 0`. An infinite-timeout `Wait` on a semaphore whose
  count is available returns immediately and never blocks — yet it now throws. Roslyn's call is
  exactly that case, which is why net10 worked. Checking whether the wait would actually block before
  throwing would preserve this without weakening the guard against genuine blocking.
- **Roslyn takes this wait on a core, unavoidable path.** `AddProject` is the entry point to every
  workspace scenario, so from .NET 11 there is no way to construct a Roslyn workspace on
  single-threaded browser-wasm at all.

The documented alternative — `WasmEnableThreads=true`, which would satisfy the check — does not work
either: the .NET 11 runtime fails to start. Separate repro:
https://github.com/SimonCropp/wasm-threads-startup-crash

## Environment

| | |
|---|---|
| SDK | 11.0.100-preview.6.26359.118 (pinned in `global.json`) |
| Runtimes | .NET 11.0.0-preview.6.26359.118 and .NET 10.0.9 |
| `Microsoft.CodeAnalysis.CSharp.Workspaces` | 5.3.0 (both projects) |
| OS | Windows 11 |
| Browser | Chromium 148 |

Both projects build with the .NET 11 SDK; `Net10` targets net10.0 and runs on the .NET 10 runtime.

## Where this came from

The affected app is the in-browser query explorer in
[Scry](https://github.com/Papyrine/Scry), which hosts Roslyn in Blazor WebAssembly to provide
completion over a synthesized query model. It works on .NET 10 and cannot initialize on .NET 11.

It surfaced while migrating to .NET 11 to pick up the fix for a *different* wasm bug
([dotnet/runtime#124477](https://github.com/dotnet/runtime/issues/124477),
[repro](https://github.com/SimonCropp/mono-wasm-interpreter-bug)) — that one is fixed in .NET 11, but
this blocks the migration.
