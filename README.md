# MSysEngineSharp

The part of Module System that runs the game, after the TotK 1.2.1 exe. .NET 10, no packages. It gets its data from
[MSysROMSharp](../MSysROMSharp), which has to be in the folder next to this one. The plan with all stages is in [PLAN.md](PLAN.md).

**Stage 1 of 7 is built: modules and startup.** Nothing runs per frame yet.

| Project | Holds |
|---|---|
| `src/MSysEngineSharp` | The engine: module slots 0-40, job graphs, the order of the startup. It does not refer to the game part |
| `src/MSysEngineSharp.Game` | The Zelda part: module slots 41-76, their jobs, and the settings of all modules |
| `tools` | What gets the tables out of the exe, and the checker ([tools/README.md](tools/README.md)) |

## Use

```csharp
var resources = ResourceSystem.OpenRomfs(romfs);
var game = new ZeldaGameSystem();
var system = new ModuleSystem(game, resources, SystemRegion.America, SystemLanguage.English);
system.StandIns.Reported += Console.WriteLine;      // what the exe does here and this library does not
system.Prepare();

foreach (var job in system.SystemJobs.Jobs) Console.WriteLine($"{job.Id} {job.Job.Name}, priority {job.Priority}, core {job.Core}");
```

A later library plugs in by giving a module for a slot, before `Prepare`:

```csharp
game.ModuleMgr.Factories[34] = (system, info) => new MyCameraModule();      // an IModule
```

Another game than TotK derives from `GameSystem`. If its `GetModuleMgr` gives null, only the engine's modules are made, as in the exe.

## What is built

- `IModule`, `GameSystem` and both module managers, with the methods of the exe.
- `ModuleSystem.Prepare`: all steps in the order of the exe, with the heaps by name and size, the module that can be put off to the end, and the bootup pack.
- The four job graphs of a frame: system, background, graphics calculation and drawing, with every dependency.
- The settings of each module. They are kept by their offset in the exe's object, as most have no known name.

## Stand-ins

Where the exe does something that is not built yet, the library notes it in `ModuleSystem.StandIns` when it gets there. These are all of them:

| Stand-in | In the exe |
|---|---|
| The modules, all 77 | What a module does inside its own methods. Each method that does something in the exe is noted by itself. Of slots 9 (Actor), 15 (Physics) and 24 (Sound), the job registration is built |
| System tasks | `createSystemTasks` |
| Frame time | `VFRMgr` (stage 2) |
| Pause manager | `PauseMgr` (stage 2). Until then nothing is paused |
| Workers that run jobs | `initializeModuleSystemWorkers` (stage 2) |
| Queue for parameter files | Pausing, resuming and waiting for it. Files are loaded at once here |
| Loading threads | Moving the second one to another core during the startup |
| Threads for loading at boot | `BootupBackgroundWorkMgr` |
| Work in the background once actors are ready | 0x7101057d9c |
| Actor class "GameActor" | Stage 4 |
| Scenes and last settings | `GameSystem::initialize` (stage 5) |
| Time rates | `SpStepRateMgr` |
| Controllers, scenes, RSDB manager | Three methods of `GameSystem` that the startup does not call |

## Limits

- **Heaps.** C# objects have other sizes than the exe's. A module says itself how much of its heap it used; stand-ins use nothing, so their heaps are deleted right away.
- **Names.** `IModule` in the exe has nine more methods, at +0xb0, +0xc0, +0xd0, +0xd8, +0xe8, +0xf0, +0xf8, +0x100 and +0x108. The startup does not call them. They are left out: two give a description and a tool name, and what the others are for is not known yet.
- **Settings** marked as `function`, `class` or `object` are addresses in the exe, not something that can run.

## Checked

Against the exe's own code in an emulator, all without a difference:

| | Cases |
|---|---|
| Whole startups: every call in order, all four graphs, name hashes. With and without the game's modules, the heap file, the address table, the region file and the bootup pack | 23 |
| Orders of the prepare calls with made-up answers of the manager, module counts and heap use | 1,000 |
| Job graphs with random calls and little room | 3,000 |

In the emulator, the bodies of the modules' prepare methods, of `GameSystem`'s methods and of the calls in the stand-in table are not run. Only their order is recorded.

The tables hold data from the exe. Do not publish them.
