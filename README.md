# MSysEngineSharp

The part of Module System that runs the game, after the TotK 1.2.1 exe. .NET 10, no packages. It gets its data from
[MSysROMSharp](../MSysROMSharp), which has to be in the folder next to this one. The plan with all stages is in [PLAN.md](PLAN.md).

**All 7 stages are built: modules and startup, the frame, processes, actors, scenes with the AI runner, the main sequence, and the placement.** With the game's files it goes from boot over the title to the main field, by the game's own sequence. There it loads the maps around a position, and their actors come and go as the position moves. Every actor of the romfs can be made, live in the frames of the game and go again. What the components of an actor do (AI, animation, physics, drawing, sound) is for other libraries.

| Project | Holds |
|---|---|
| `src/MSysEngineSharp` | The engine: module slots 0-40, job graphs and the three cores that run them, the order of the startup and of a frame, frame time, time rates, pauses, processes, actors, scenes, AI runner. It does not refer to the game part |
| `src/MSysEngineSharp.Game` | The Zelda part: module slots 41-76, their jobs, the settings of all modules, the names of the time rates, `GameActor` and `FormalScene` |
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

A process is something that lives over many frames and has jobs in them:

```csharp
sealed class Clock(BaseProcMgr manager, ProcessArg arg) : BaseProc(manager, arg)
{
    protected override bool Initialize(EngineHeap heap)
    {
        Jobs[1, 3] = new(this, new("tick", _ => Console.WriteLine(Name)), 3);  // stage 1 of the frame, priority 3
        return true;
    }
}

var actors = (ActorModule)system.Modules[ActorModule.Slot].Module;            // after Prepare
using var request = new ProcessCreateRequest(arg => new Clock(actors.Processes, arg), new() { Name = "Clock" });
var clock = actors.Processes.Create(request);           // at once. Processes.Requests takes those that can wait
clock?.RequestSleep(0);            // reason 0, from the next frame on, until RequestCancelSleep
```

An actor is made by its name. Its files come from the romfs that the library was started with:

```csharp
var all = actors.Actors;                                // the ActorMgr
var bokoblin = all.Create("Enemy_Bokoblin_Junior", out var result, new() { Start = new() { Position = new(100, 20, 50) } });     // null if result is not Ok
all.RequestCreate("Weapon_Sword_001", new() { OnCreated = a => Console.WriteLine(a.Name) });                                     // when there is time
bokoblin?.RequestDelete(0);
```

A component that no library supplies holds its data and does nothing. A library supplies its own with `RegisterComponent(type, (actor, data) => ...)`.

An AI file runs in an `AIController`. The nodes with a name (what a character really does) come from an `IAINodeFactory`; the library knows only the kinds that the engine has itself:

```csharp
var ai = new AIController(new() { Files = [root, .. modules], Factory = myNodes, Random = new(seed), Report = Console.WriteLine });   // the modules in the order of AIFile.LoadModules
ai.SetCommand("Root");
ai.Calc(frames: 1, seconds: 1 / 30f);
Console.WriteLine(ai.Contexts[0].GetResult());
```

The scene changes on request. It loads after the frame, and starts in the next one:

```csharp
var scenes = (SceneModule)system.Modules[SceneModule.Slot].Module;
scenes.ComponentFactories["TimerMgr"] = (scene, info, path) => new MyTimers(scene, info, path);       // before the scene loads
scenes.SequenceNodes = component => myNodes;                                                          // for the sequence of the scene
scenes.RequestChangeScene("Work/Scene/FormalScene.engine__scene__SceneParam.gyml");                    // false: it changes already
```

What the game remembers (health, places visited, everything a save has) are flags in a `GameDataMgr`. A new value counts from the next frame on:

```csharp
var data = ((GameDataModule)system.Modules[GameDataModule.Slot].Module).Manager!;
data.Set(GameDataType.Int, Murmur3.Hash("PlayerStatus.MaxLife"), 40);          // false: there is no such flag
data.TryGetStruct(Murmur3.Hash("PlayerStatus"), out var player);
data.TryGet(GameDataType.Int, player, Murmur3.Hash("MaxLife"), out int life);   // the same flag, by its struct
```

A save file is written from a second copy of the values, which stands still while the writing goes on. Both ways are requests that frames work off, as in the game:

```csharp
var file = data.SaveFiles[0];                                                  // "slot_%02d/progress.sav"
var bytes = new byte[file.Size];
data.RequestSave(bytes, 0);                                                    // false: a save is being written already
while (file.IsSaving) system.RunFrame();                                       // now "bytes" is what the game would put on the disk
data.RequestLoad(File.ReadAllBytes("progress.sav"), 0);
system.RunFrame();                                                             // file.IsLoadGood: it was a save file, and all of it was read
```

The main sequence of the game is `FormalSequence.root.ainb`. With `MainSequence` its steps do what they do in the game. What comes from outside (buttons, saves, how long an event lasts) is an input:

```csharp
var inputs = new SequenceInputs { HasSave = false, PressedButton = menu => menu == "Title_00" ? "Pa_Button_00" : null, EventLength = name => 30 };
var sequence = new MainSequence(inputs);
var game = new ZeldaGameSystem { MainSequence = sequence };           // the rest as above
sequence.NodeEntered += n => Console.WriteLine($"{n.Context.File.Name} {n.Info.Name}");
sequence.Events.Request("Dm_OP_0002");                                 // an event flow of the game begins
sequence.Screens                                                       // the menus: which are there, open, playing which animation
```

In the field, the maps and their actors follow a position. What the rules ask besides (weather, time, camera) can be supplied too:

```csharp
game.PresenceJudge!.SetPosition(0, new(1000, 150, -500));              // where the player is; null: nowhere
foreach (var a in actors.Actors.Processes.All.OfType<ActorBase>()) Console.WriteLine(a.Name);
game.PresenceJudge.Weather = myWeather;                                 // an IPlacementWeather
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
- `BaseProc` and `BaseProcMgr`: the 12 states of a process, its requests (delete, 11 reasons to sleep, 6 to pause, wake, reset), and in which order they are dealt with in a frame.
- Links between processes, which keep them awake or alive, and dependencies between them, which put their jobs in order.
- The queue of creations: four kinds with their own order, three threads, and the units through which one asks for a process and waits for it.
- The jobs of processes: four stages with eight priorities each, "every N frames", jobs that several processes share, and those for processes that sleep.
- `ActorModule.calc`: what runs before physics, what after it, and what already with the graphics calculation. `PhysicsModule` gives its two processes, between which physics will be.
- `ActorBase`: making an actor with its components in the order of the exe, its steps in a frame before and after physics, fading in and out, pause masks, going home, sleeping and being deleted when far, groups of actors that sleep and go together, and changing into another one of its kind.
- `PreActor`, `ActorMgr`: the place of an actor in the map while it is not there itself, the 8 reasons to refuse one, the numbers of actors, groups by constraints.
- `GameActor`: what TotK adds. Which time rate counts for it, its own pauses, the simple calculation of actors far away, when it goes to sleep and wakes, and in which order it calls the game's components, from a table that was taken out of the exe.
- `AIController`: the runner for AI, Logic and Sequence files. Commands, nodes that enter, update and leave, queries, attachments, transitions, modules with their inputs, outputs and children, blackboards that are linked to each other, all kinds of nodes without a name, and expressions with all 73 functions that the exe registers.
- `SceneModule`: the first scene from the game's settings, and the change of scenes over several frames, with all that is asked, left, finalized, destroyed, loaded and started on the way.
- `Scene` and `FormalScene`: the 55 components, their files, when each one is made, starts, calculates, draws and goes, and on which of three modules it calculates. `SequenceComponent` runs the AI file of the scene, also in the background while the game loads.
- `GameDataMgr`: all flags of `GameData/GameDataList` with their start values, structs and expressions of bools; new values that wait for the end of the frame, the list of what changed, and the resets by kind. Save files of all kinds of the game, written and read byte for byte as the game does, also files from another list, whose flags have become arrays or are gone.
- `MainSequence`: the steps of the main sequence. 442 kinds of nodes are in its 139 files. The library knows for each what it asks for, what kind it is and when it ends. Those that ask or set flags, menus, events, timers, sums, buttons, or the map to load do so. The others are stand-ins with a name: they end when the exe's would if its part of the game had nothing to do.
- `Screens`: loading, opening, closing and unloading the menus with the length of their real animations, and the fade of the loading screens.
- The three parts of the sequence that are classes in the exe and not files. Building with Autobuild's selector is done, the tips and the life of a boss are stand-ins. 67 modules are compiled into the exe like this; their files in the romfs are empty or missing. One of them, `_LocalModule_db753ea66923`, has a file with content. The exe does not look at it.
- `BancModule` with `BancMgr`: loads map files, makes a `PreActor` of each actor in them with its links and groups, and takes the maps away again over several frames.
- `BancLoadMgr`: which maps of a scene are loaded for a position. The squares of the field in their sizes, islands in the sky, caves, ways into the depths, large dungeons, and the change between ground and depths.
- `MapFiller`: what TotK takes from the map and the game data into each `PreActor`.
- `PreActorMgr`, `PlacementMgr`, `PlacementTraverser`: the places around the player, found through a tree of squares, and a budget for each frame for how many become actors. Groups that begin together, groups that go together, and the AI groups that think in turns.
- `ActorPresenceJudge`: TotK's rules for each place. Distances by kind and row of the tables, heights, holes and depths, weather, time, temperature, game data flags, and what comes back when.
- The settings of each module. They are kept by their offset in the exe's object, as most have no known name.

## Stand-ins

Where the exe does something that is not built yet, the library notes it in `ModuleSystem.StandIns` when it gets there. These are all of them:

| Stand-in | In the exe |
|---|---|
| The modules, all 77 | What a module does inside its own methods. Each method that does something in the exe is noted by itself. Of slots 9 (Actor), 15 (Physics) and 24 (Sound), the job registration is built |
| System tasks | `createSystemTasks` |
| Jobs of FootprintMgr, PhysicsModule and SoundModule | Kinds of jobs that are not the calculation of a module. They run at the right place and do nothing |
| "physics: world" and "physics: sensors" | The work of physics, `phive::DynamicsFramework::scheduleCalc` |
| "actors: component ..." | A component without a library behind it. It holds its data and is asked everything at the right time |
| "maps: the models that stand in for actors" | whether the model of a PreActor is loaded (0x71008d433c) and shown (0x710245ac6c) |
| "maps: terrain that loads", "... models of actors", "... the rails of the roads", "... events that wait while the field changes" | What `BancLoadMgr` waits for or tells others. The answer is that it is done |
| "maps: the dragons, which have a manager of their own" | `DragonMgr`. The dragons are marked as in the exe, but nobody moves them |
| "maps: the AI that groups of actors share" | What an `ActorAIGroup` thinks. When it thinks is built |
| "maps: weather, camera and what hides actors, ..." | Nobody supplied `Weather`, `Culling` or `Save` of the judge. Without them no rule about them refuses an actor |
| The members of `MapWorld` | What the map loader asks of others: physics bodies, whether models, the forest and the graphics are ready, how thick the mist is, how high the camera is, and drawing the far sky. A program that has these derives from it |
| `IGameActorPlacement.HasEvent` | Whether an event is running (+0x58 of the event manager). No, until somebody says so |
| "actors: the models that stand in for actors" | `PreActorRenderer` |
| "actors: the collision and the nav mesh of a PreActor" | What stays in the world while the actor is not there |
| "AI: the node ...", "AI: the attachment ..." | A node or attachment with a name that no factory makes. The node says at once that it succeeded; this answer is made up |
| "AI: the expression function ..." | A file asks for a function that the exe does not register. No file of the game does |
| "GameActor: what is culled by area and system" | `AreaCullingMgr`, `SystemCullingMgr` |
| "GameActor: which signboards..." | `CraftSignboardMgrComponent` |
| Stages of gsys | The graphics work, for another library |
| `SystemExtensionInfo::update` | Messages of the console: focus, docked or not |
| Queue for parameter files | Pausing, resuming and waiting for it. Files are loaded at once here |
| Loading threads | Moving the second one to another core during the startup |
| Threads for loading at boot | `BootupBackgroundWorkMgr` |
| Work in the background once actors are ready | 0x7101057d9c |
| Last settings | `GameSystem::initialize`: settings of modules that are not built |
| "scene: component ..." | A component of the scene without a library behind it. It holds its parameters and notes what the exe does in it |
| "scene: ..." with the name of a manager | What `FormalScene` starts and ends besides its components: `UMiiConstructionMgr`, `CookingMgr`, `PouchMgr`, `GameLodMgr`, `TravelerMgr`, `HorseInnMgr`, `AttentionMgr`, `GraphicsModule` |
| "scene: reports of too little memory..." | The end of `FormalScene::calc` |
| "scene: BlackboardAccessor" | How a scene reaches shared blackboards |
| ParamViewerScene, RsdbViewerScene, "scene: SceneSelector" | Scenes and a menu for the developers. The game's files do not use them |
| "game data: the disk that save files are on" | `gmd::SaveDataMgr`: a thread that reads, writes, copies and deletes files with the functions of the console, and says when it is done. The bytes of the files are made and read here; where they are kept is up to the program |
| "sequence: Seq..." | A step of the main sequence whose part of the game is not built: sound, sky, caves, physics, pouch, camera, play reports and so on. In brackets: what the exe calls there. From boot to the main field there are about 180 of them, in all 205 on both ways. `--sequence` lists them |
| "sequence: ..., which is compiled into the exe" | A compiled part of the sequence that is not built (tips in the corner, the life of a boss) |
| "menus: the layout of ..." | A menu whose layout is in none of the layout archives that the library opens. It opens and closes at once: AppMenuFrame_00, EventSkipFade_00, PickUp_00, ReverseRecorderGauge_00, SystemBG_00, Timer_00 |
| "sequence: ..." with the pouch | The selector of the main sequence: the lists of weapons, shields, bows and materials of the pouch are empty |
| Controllers | `sead::ControllerMgr`: reading them, once a frame |
| RSDB manager | `GameSystem::createRSDBMgr`. Its only caller is the inside of the RSDB module. The tables themselves are read by MSysROMSharp |

## Limits

- **Heaps.** C# objects have other sizes than the exe's. A module says itself how much of its heap it used; stand-ins use nothing, so their heaps are deleted right away.
- **Cores.** On the console three cores work at once, and which job comes first can differ from frame to frame. Here they take turns on one thread: a core goes on until it has nothing to do, then the next one. This is one of the orders that can happen on the console, and always the same one. The system jobs that are handed out while drawing start with the calculation here, on the console right away.
- **Time of the graphics chip** is an input. Without it, a picture stays 1/30 s.
- **Memory of processes.** Each has a heap in the exe. If there is no memory for it, the process is not made. Here that never happens by itself.
- **Threads that create processes.** On the console they work at the same time as the frame. Here they do all that waits at the end of `RunFrame`.
- **Loading a scene** takes no time by itself: it is done at the end of the same `RunFrame`. On the console it takes many frames.
- **What `GameActor` leaves to its components.** At the end of its initialization it also writes into some of them: the level of detail, the animation, the size of what it wears, fear, and which actor the bodies of the physics belong to. What they answer is asked of them: `AttentionKinds`, `IsWeaponLeftOut`, `GetBool`, `GetBox`, `GetStartPlace`, `StopCharacter`, `HasLinkedActor`. How far away an actor counts as simple, and in which frames its jobs run then, is the work of the LOD component (0x7100dde8e0, 0x7100d39708); what the actor makes of it is here. Putting an actor away as an event wants it (`goOffstage`) belongs to a component too. When it starts over, sleeps, is paused or asked for something, these parts of others are left out: what the level of detail notes in itself, who is told of its attention (`AttentionMgr`), and the counters and lists of `ActorCountTracker`, `LimiterActorCountMgr`, `DropMgr` and `CraftSignboardMgr`.
- **AI.** The runner writes values at once, as the exe does for everything but one component: the `ActorLogic` of actors has a node creator of its own (0x71008c1918, 0x71027f05b4), which asks for outputs that are held back until the component hands them out, and for another version of the module caller. Both belong to that component; `IAINodeFactory` is the place for its nodes. The exe also marks what changed, for its tools, which makes no difference to what runs. Eight commands of the game's files name a second start node. The exe has a switch for it, and `AIModule` always sets it so that the first one counts (0x71011b69e0).
- **Shared values of AIs.** Of the 21,391 blackboard entries in the AI files of the game, 11,335 take their value from outside: from a value of the same name in the actor's blackboard, or from its game parameters (`.gdyml`). The runner asks `AIControllerArg.Shared` for them, at the same time and with the same outcome as the exe. The actor's blackboard component itself (`bb::Blackboard`) is a stand-in here; [MSysComponentSharp](../MSysComponentSharp) has the real one. Without it the program has to give those values. Without `Shared` an entry keeps the value of its file.
- **The main sequence.** How long an event lasts, what is pressed and whether there is a save come from the program. Loading takes no time, so the waits for it end at once. A step that is a stand-in answers its question with no, 0 or an empty text.
- **Maps** load at once: the file is there in the next frame. The thread that builds them works between two frames.
- **What the placement leaves out.** The cave streaming, the terrain and the forest; the fog and the effects of the ways into the depths; what is in the lists of files that are loaded ahead of time (which of the lists are wanted, and when, is here: `BancLoadMgr.Bundles`); models that are baked into one; rails; which physics object belongs to a place (+0xac). In the exe the numbers of the sky maps (+0xc2a0) are read before anything sets them, but only in the very first scene: leaving a scene sets them to "none". Here they always start with that.
- **Names.** `IModule` in the exe has nine more methods, at +0xb0, +0xc0, +0xd0, +0xd8, +0xe8, +0xf0, +0xf8, +0x100 and +0x108. No function of the module system calls them, so they are left out. +0xd0 gives a description, +0xd8 the name for the tools on a PC and +0xf8 a colour (0xc0c0c0ff if the module has none of its own). +0xe8 does nothing. +0x100 and +0x108 answer yes for all modules, +0xb0 for all but the scene module, which looks whether anything still waits in its scene. +0xc0 answers yes for Actor, AI, Event, UI, Effect, GameData and Bake, +0xf0 for Actor, Scene, Event, UI, Effect, Sound and GameData; what is asked there has no name in the exe.
- **Settings** marked as `function`, `class` or `object` are addresses in the exe, not something that can run.

## Checked

Against the exe's own code in an emulator, all without a difference:

| | Cases |
|---|---|
| Whole startups: every call in order, all four graphs, name hashes. With and without the game's modules, the heap file, the address table, the region file and the bootup pack | 23 |
| Orders of the prepare calls with made-up answers of the manager, module counts and heap use | 1,000 |
| Job graphs with random calls and little room | 3,000 |
| Runs of 40 whole frames: each job with its core and time, and the whole state after each frame. With random pauses and time rates, also from inside modules, both job orders, fixed and changing present interval, the game's tables, made-up ones and the file that the exe takes if the pause table is missing | 80 |
| Long random series of requests to processes: every call, state and list after each step. In part of them, whole frames with the exe's own `ActorModule::calc` in between | 1,400 |
| The same for actors of the class `ActorBase`: every call to a component, and the state of actor, place and level of detail after each step | 800 |
| The same for `GameActor`, with every call it makes to the game's components | 450 |
| The same with `GameActor`'s own rules for sleeping, waking and going | 565 |
| Single rules of `GameActor` on made-up actors: whether the body waits for the ground, what a sleeping actor does, whether it is ready and can begin, how it is prepared, how it leaves its place in the map, where it, its model and its bodies move with what it stands on, rides, sinks into or is shot from, whether it wants to sleep, is far away or is switched off, and whether it waits for the actors that it depends on | 27,665 |
| `GameActor` starting over, going to sleep, being paused, asked to go, sleep or pause, and the parts of a frame with the job of far actors, with states made by chance: the masks and flags, how often its jobs run, when a frame ends early, whose time it goes by, its bodies, the place of its model, and what is called | 11,929 |
| Which components `GameActor` calls in each of its methods, in which order, with components, pause masks and simplified frames made by chance, what time each gets, and what the body and the AI are told: 68,041 calls | 12,000 |
| What an actor finds out about itself once it is made, its box, where it begins, and the actors of prefabs | 4,000 + 400 + 1,000 + 1,000 |
| Asking for an actor that the map does not have: every way in which the game does it, and what comes of it | 4,000 |
| AI files of the game, each root file and part of the others, with commands, changed blackboard values and frames of different length: every value that a node reads, the order of all calls, and the state of all nodes after each frame. In part of them the settings of the built-in nodes are changed. In half of them some values are shared with other AIs, and change from outside. Expressions that ask the blackboard by name or number are called by themselves in between | 6,619 |
| Small AI files made by chance, with 1 to 4 nodes that run at once: `Fork`, `Join`, `Alert`, transitions, children. In a longer run 8,000 more. (Six cases in all are left out: the exe itself reads a bad address in them) | 2,771 |
| Changes of scenes, with components that answer at random, scenes that take a random time to load, pauses and requests at any time. In one of ten the sequence component by itself | 1,500 |
| Long random series of what the game does with flags, on the game's own list: every getter, setter, struct, expression, reset and frame, for every kind of flag that the list has, the values that wait for the next frame, and what has changed. Also a list asked for as a single value and the other way round | 1,500 |
| The same on 150 small made-up lists: every step of the expressions, broken expressions, arrays in the structs of an array, two flags with one hash, and the start values of all arrays | 1,950 |
| How many new values each kind of flag takes until the game stops | 2 |
| Save files on 450 small made-up lists with all 33 kinds of flags, and on the game's own list with its seven files. New values, resets and frames before, while and after a file is written; loading it into the same list and into others, whole and with numbers in it that were changed; how many changes are noted. Every byte of 1,673 files, and what 1,949 loads change. In longer runs 700 cases more | 181 |
| The places around a position: a made-up map with random links and groups, positions that jump and walk, actors that fail, all states of the search. Every call and state after each frame | 1,500 |
| TotK's rules for a place, each asked by itself, with random rows, flags, weather, time and heights: 101,418 answers. In longer runs 100,000 cases more | 6,000 |
| The distances of all actors from the game's tables | 15,369 |
| Walks over the maps of the game's scenes: which map loads and goes when, what `BancLoadMgr` tells the others, its questions, the far sky, prefabs, lists of files, and which actors are judged. They begin as the main sequence does, and some have maps without actors. In longer runs 5,300 | 400 |
| Whether a point is in a place that the game data knows of, on 4,000 made-up places | 32,000 |
| Loading maps, making their places, and giving them back over several frames, with calls in any order | 800 |
| What a map puts into its actors: whole maps of the game with random game data, in random places of the list. Hash, all flags, place, groups and links of each of 140,679 actors. The maps with rare actors (dragons, those that also calculate while the game loads) are in it on purpose. In a longer run 5,115 maps with 437,035 actors | 601 |
| The numbers of each way into the depths and each island: how steep and wide the view into it is, how far below it still counts | 4,109 |
| What becomes of an actor when the player goes into the depths or comes back: whether it stays, goes, sleeps or is taken over. What components and managers say about it is made up | 20,000 |
| Steps of the main sequence: one node or a menu or the selector by itself, for many frames, with random parameters, flags, buttons and requests. Every output, flag and state after each frame. 107 kinds of nodes, those that really do something | 14,000 |
| What each of the 442 kinds of nodes asks its file for: name, type and place of every parameter, input and output | 442 |
| Each expression function that does not need the blackboard or an actor, with random and odd numbers. The math functions are the console's own on both sides. In a longer run 51 x 3,000 | 51 x 200 |
| Random job graphs on three cores that take turns at random. In 1,000 of them jobs often leave the middle of the queue | 5,000 |
| Runs of 60 frame times with random time rates, and 3 with rates that last 254 frames and longer | 203 |
| Runs of 60 present intervals with other limits. In 300 of them a scene fixes the interval and lets it go again | 1,300 |
| Made-up tables for pauses and time rates, also with parents and with missing cells | 600 |

The processes of those cases are made up: the exe's own class, whose methods answer at random and send requests themselves. The managers of places at the end of `ActorModule::calc` were left out of them.

The answers of what is not built are made up in those cases, for the exe and the library alike: whether an actor is in view or watched, whether its place is within reach, whether something stands in for it. What the game's own components do does not show in them; that is not part of this library.

`--romactors` makes every one of the 15,369 actors of the romfs with all its components, runs it for some frames and deletes it. The result: 15,180 actors have 258,662 components, and every one comes, runs and goes as it should. The other 189 do not come, and must not: they have no files, or files that the exe refuses too (four doors, whose shape list has an empty path). This shows that nothing breaks. What the 155 kinds of components without a library would do is not part of it.

Mistakes were put into the library on purpose, to see whether the checks find them. Not all were found. These stayed without a difference, so the matching rules were read in the exe but the cases do not prove them:

- Frames, 4 of 44: whether a core first looks at its own job (makes no difference), taking a heap away without going up in the list, the pause of actors while drawing, old jobs that were already handed out.
- Processes, 8: 0xff as a priority that also refuses, looking after processes that nobody owns, ids of the user, counting the low jobs, waiting for the drawing, the pause of the calculation, a queue with workers of its own, the "unsafe" mark.
- `ActorBase`, 14 of 37: how far away fading ends, asking before sleep while fading, three of four pauses for far actors, looking for the nearest traverser each time, making tied actors and pairs at once, the limits of ties, of pairs and of the 9th mask, keeping the home place on waking, the make-up timer, the reason for the end of a fade, skipping the drawing at 16, and the number -1.
- `GameActor`, 6 of 23: what the LOD component pauses (two), that a place whose actor is absent is not asked, that a paused actor is not found to be far, user state 27 (the actor of one place taking over another), and `WantsDelete` asking for the actor to be deleted.

- Scenes, 8 of 40. None of them can make a difference: they concern a scene that calculates while it leaves, a component in two slots, a second read of the controllers in a frame, and loading that is done in one go here.
- AI runner, 14 of 42: an attachment that runs for each of its nodes, leaving a node before or after its child is forgotten, clearing "child failed" on entering and "cut off" on choosing, the start values that an expression gets, an attachment whose blackboard entry has a double name, the frame counter after 4 billion frames, the join node, a state end without a command, a result of several slots, the number that tells a new caller, `SplitTiming` with one child for two times, users of a module's queries after it is left, and which of several callers a blackboard entry belongs to. Several of these cannot make a difference with the files of the game.

- The main sequence, 10 of 75: whether a menu without an animation counts as open or closed at once for its parts (three), a black fade that waits for its last frame, closing a fade that closes already, whether an animation that is set not to update still does, texts longer than 255 letters, comparing two numbers when one is missing, index 0 of a list, and the selector when the album is full
- What a map puts into its actors, 14 of 96: a hash of 0 or 2, masks with bits that no map sets, an empty name of a flag, map 1023, and more than 128 models that belong to one island.
- Map loader, 82 of 306, with 1,500 walks instead of the 200 that are kept here. 35 turn "less" into "less or equal" or the like, which counts only when a limit is reached exactly. 40 change a number by one: distances, start values, waits of some frames, sizes of lists. 7 are about islands that lie inside each other or have the same priority, and about scenes without a file of static or dynamic actors.
- The places around a position, 21 of 139: the bound of the number of nodes (15), limits that are reached exactly, masks with bits that never occur together, a search that was forbidden twice, and what happens if a list of AI groups is full.
- TotK's rules for a place, 117 of 727. 41 of these turn "less" into "less or equal" or the like, which counts only when a limit is reached exactly. 63 change a number by one, mostly a distance or height, or a 0 that stands for "none". 8 change one digit of the hash of a single actor. 5 are about answers of parts that are not built.
- Game data, 10 of 45: steps of expressions that the game's list does not use (`EnumArray` and the two that compare its order), expressions that are broken, arrays in the structs of an array, and lists of values that are shorter than their flag says

The game's list has no flags of the kinds Int64, wide texts of 32 and 64 letters, and lists of Int64, of wide texts of 32 and 64 letters and of texts of 16 and 32. For these only the start values, resets, saving and loading were compared, and not the setters and getters. If a save file is damaged so that a place in it lies outside of the file, the game reads whatever is there in its memory; here that is an error. What stands behind the end of a short text in a new save is, in the exe, whatever its memory had there before; here it is 0.

No file of the game has a `Fork` or `Join` node or an expression that asks the blackboard by name; the made-up files and the single calls are there for them.

For the hashes and masks there is another check, `tools/ModuleTables/constants.py`: each of the 205 long constants in the library is also in the exe's code or data. Two masks are written there in another way and were looked up by hand.

Of the maps, two things were only read in the exe: what the scene does when an event changes the map (`OnEventMapChange`), and the end of the map loader with its scene (`FinalizeScene`).

The components are made up in the scene cases, and so are the managers of `FormalScene`; which of them is called when is compared.

The nodes with a name are made up in the AI cases, for the exe and the library alike: they answer at random. What the real ones do is not part of this library.

Of the main sequence, these were read in the exe but not compared: the queue of menus to unload, the nodes that save or stop modules, four menus that wait for parts inside them, and how the manager of events picks one if several are asked for. The way from boot to the field as a whole is not compared with the game either: that needs the real game.

`--sequence` goes that way with made-up inputs. Every event lasts 30 frames, and one made-up event leads out of the opening. A new game is in the main field in frame 342 after 5,467 nodes, a save in frame 250 after 3,338. With `walk` it moves the position then and prints which actors came and went. This runs all parts together, and there is nothing of the exe to compare it with.

In the emulator, the bodies of the modules' prepare and calculation methods, of the jobs in the stand-in table, of `GameSystem`'s methods and of the calls in the stand-in table are not run. Only their order is recorded.

The tables hold data from the exe. Do not publish them.
