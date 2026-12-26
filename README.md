# MSysEngineSharp

The part of Module System that runs the game, after the TotK 1.2.1 exe. .NET 10, no packages. It gets its data from
[MSysROMSharp](../MSysROMSharp), which has to be in the folder next to this one. The plan with all stages is in [PLAN.md](PLAN.md).

**Stages 1 and 2 of 7 are built: modules and startup, and the frame.** Frames run with the time, pauses and job order of the game. What the modules do inside them is still missing.

| Project | Holds |
|---|---|
| `src/MSysEngineSharp` | The engine: module slots 0-40, job graphs and the three cores that run them, the order of the startup and of a frame, frame time, time rates, pauses. It does not refer to the game part |
| `src/MSysEngineSharp.Game` | The Zelda part: module slots 41-76, their jobs, the settings of all modules, and the names of the time rates |
| `tools` | What gets the tables out of the exe, and the checker ([tools/README.md](tools/README.md)) |

## Use

```csharp
var resources = ResourceSystem.OpenRomfs(romfs);
var game = new ZeldaGameSystem();
var system = new ModuleSystem(game, resources, SystemRegion.America, SystemLanguage.English);
system.StandIns.Reported += Console.WriteLine;      // what the exe does here and this library does not
system.Prepare();

while (running)
{
    if (hit) system.TimeRates!.SetFrames((int)TimeRateReason.HitStop, 5);       // slow for 5 frames
    if (openMenu) system.PauseMgr.Request("GamePause");                         // until Release("GamePause")
    system.RunFrame(gpuTicks);          // 19,200,000 ticks are a second; 0 if the time for the picture is not known
    Console.WriteLine($"{system.FrameCount}: {system.Time.DeltaTime} s");
}
```

`RunFrame` does not wait for the time of a frame to pass. That is up to whoever shows the picture, by `system.Presentation.Interval` (in 1/60 s).

A later library plugs in by giving a module for a slot, before `Prepare`:

```csharp
game.ModuleMgr.Factories[34] = (system, info) => new MyCameraModule();      // an IModule
```

Another game than TotK derives from `GameSystem`. If its `GetModuleMgr` gives null, only the engine's modules are made, as in the exe.

## What is built

- `IModule`, `GameSystem` and both module managers, with the methods of the exe.
- `ModuleSystem.Prepare`: all steps in the order of the exe, with the heaps by name and size, the module that can be put off to the end, and the bootup pack.
- The four job graphs of a frame: system, background, graphics calculation and drawing, with every dependency.
- `ModuleSystem.RunFrame`: the frame counter, drawing, the background jobs, the system jobs and the graphics calculation, in the order of the exe.
- Both orders of the exe. Without `ActorModule.SystemJobsWithDraw`: background, then system. With it, as in TotK: the system jobs are handed out at the end of drawing and the background jobs come after them.
- `JobWorkers`: the queue with its priorities, and which core gets which job.
- `PresentationInfo` and `FrameTime`: 30 pictures a second, or 20 if the graphics chip is too slow, and the time that a frame counts for.
- `TimeRateMgr` (hit stop, bow, Recall and the like) and `PauseMgr`, both with the table from the romfs.
- What the frame tells the physics, the controllers and gsys about time and pauses.
- The settings of each module. They are kept by their offset in the exe's object, as most have no known name.

## Stand-ins

Where the exe does something that is not built yet, the library notes it in `ModuleSystem.StandIns` when it gets there. These are all of them:

| Stand-in | In the exe |
|---|---|
| The modules, all 77 | What a module does inside its own methods. Each method that does something in the exe is noted by itself. Of slots 9 (Actor), 15 (Physics) and 24 (Sound), the job registration is built |
| System tasks | `createSystemTasks` |
| Jobs of ActorModule, ActorAIGroupMgr, FootprintMgr, PhysicsModule and SoundModule | Nine kinds of jobs that are not the calculation of a module. They run at the right place and do nothing |
| Stages of gsys | The graphics work, for another library |
| `SystemExtensionInfo::update` | Messages of the console: focus, docked or not |
| Queue for parameter files | Pausing, resuming and waiting for it. Files are loaded at once here |
| Loading threads | Moving the second one to another core during the startup |
| Threads for loading at boot | `BootupBackgroundWorkMgr` |
| Work in the background once actors are ready | 0x7101057d9c |
| Actor class "GameActor" | Stage 4 |
| Scenes and last settings | `GameSystem::initialize` (stage 5) |
| Controllers | `sead::ControllerMgr`: reading them, once a frame |
| Scenes, RSDB manager | Two methods of `GameSystem` that nothing calls yet |

## Limits

- **Heaps.** C# objects have other sizes than the exe's. A module says itself how much of its heap it used; stand-ins use nothing, so their heaps are deleted right away.
- **Cores.** On the console three cores work at once, and which job comes first can differ from frame to frame. Here they take turns on one thread: a core goes on until it has nothing to do, then the next one. This is one of the orders that can happen on the console, and always the same one. The system jobs that are handed out while drawing start with the calculation here, on the console right away.
- **Time of the graphics chip** is an input. Without it, a picture stays 1/30 s.
- **Time rates of a core.** The exe keeps a rate for what each core works on at the moment. Those rates come with the actors (stage 3 and 4); until then every core has the first one.
- **Names.** `IModule` in the exe has nine more methods, at +0xb0, +0xc0, +0xd0, +0xd8, +0xe8, +0xf0, +0xf8, +0x100 and +0x108. The startup does not call them. They are left out: two give a description and a tool name, and what the others are for is not known yet.
- **Settings** marked as `function`, `class` or `object` are addresses in the exe, not something that can run.

## Checked

Against the exe's own code in an emulator, all without a difference:

| | Cases |
|---|---|
| Whole startups: every call in order, all four graphs, name hashes. With and without the game's modules, the heap file, the address table, the region file and the bootup pack | 23 |
| Orders of the prepare calls with made-up answers of the manager, module counts and heap use | 1,000 |
| Job graphs with random calls and little room | 3,000 |
| Runs of 40 whole frames: each job with its core and time, and the whole state after each frame. With random pauses and time rates, also from inside modules, both job orders, fixed and changing present interval, the game's tables, made-up ones and the file that the exe takes if the pause table is missing | 80 |
| Random job graphs on three cores that take turns at random. In 1,000 of them jobs often leave the middle of the queue | 5,000 |
| Runs of 60 frame times with random time rates, and 3 with rates that last 254 frames and longer | 203 |
| Runs of 60 present intervals with other limits. In 300 of them a scene fixes the interval and lets it go again | 1,300 |
| Made-up tables for pauses and time rates, also with parents and with missing cells | 600 |

In the emulator, the bodies of the modules' prepare and calculation methods, of the jobs in the stand-in table, of `GameSystem`'s methods and of the calls in the stand-in table are not run. Only their order is recorded.

The tables hold data from the exe. Do not publish them.
