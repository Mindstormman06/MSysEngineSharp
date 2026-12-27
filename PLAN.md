# MSysEngineSharp: plan

`MSysEngineSharp` is a working name. Stages 1 to 6 are built and checked; see [README.md](README.md). Addresses are for the TotK 1.2.1 exe, base 0x7100000000.

## What it is

The part of Module System that runs the game: it starts the modules, runs a frame, changes scenes, and creates, updates and deletes actors.
It gets all its data from MSysROMSharp.

It does not do physics, animation, drawing, sound, menus or save data. Those are later libraries that plug into it.

## Rules

1. Every behaviour comes from the exe. Nothing is guessed, and there are no options the game lacks.
2. Something the exe does that is not built yet is a named stand-in. It is listed in the README, and the library reports it when it is used.
3. The engine part (`engine::`) never refers to the Zelda part (`game::`). In the exe, the engine reaches the game through the `GameSystem` interface.
4. Each stage is checked against the exe's own code before the next one starts.

## Layout

| Project | Holds |
|---|---|
| `MSysEngineSharp` | The engine: 41 module slots (0-40), jobs, frame, process layer, actors, scenes, placement |
| `MSysEngineSharp.Game` | The Zelda part: 36 module slots (41-76), `GameActor`, `FormalScene`, game scene components |
| `tools/` | Table extractors, exe runners and the checker, as in MSysROMSharp |

A later library plugs in by supplying one of these:

- a module for a slot (`IModule`)
- an actor component for one of the 167 component slots
- a scene component (`FormalScene` lists 53 of its own, plus 2 from the base scene)
- an AI node type

An empty slot keeps its place in the order and does nothing.

## Stages

### 1. Modules and startup (done)

- `IModule` with the exe's methods, `GameSystem` with its 10 methods, both `ModuleMgr` classes, and the settings each module is created with.
- The prepare order: modules 0, 1 and 2 one at a time, then the bootup pack, then the other phases across all modules. One deferred module comes last.
- The job lists and their dependencies, extracted from the exe into a data table.
- **Exe:** `ModuleSystem::prepare` 0x71007f4cc8, `initializeModules` 0x71007f5bc4, slots 0x71011d1b14 and 0x71011ca430, engine jobs 0x7100f877b4 and 0x71012bc470, game jobs 0x7100f86358 and 0x71012bc304, module settings 0x71012b79c4.
- **Done when:** the order of every prepare call and every job dependency match a trace of the exe's code, with and without the game modules.

### 2. The frame (done)

- Frame counter, frame time, time rates and pause.
- Job groups in order: background, system, then graphics calculation. The option that lets actor work run into the next frame is included.
- **Exe:** `ModuleSystem::moduleCalc_` 0x71007ed0e4.
- **Done when:** the order, times and pause states match over many frames of made-up input.

### 3. Processes (done)

The layer under actors: states, parent links and requests.

- Create, start, calculate, pause, sleep, wake, reset and delete, with the 11 sleep reasons and 6 pause reasons.
- Four job stages per frame, eight priorities each, with dependencies between processes and "every N frames" rates.
- **Exe:** `processRequests` 0x71008edf78, `createProc` 0x71007fd2c4, `initializeProc` 0x71007fd3d8, `registerJobsToGraph` 0x7100a87a28.
- **Done when:** long random series of requests end in the same states, in the same order, as the exe.

### 4. Actors (done)

- Creating an actor, at once or in the background, with the exe's 8 refusal reasons.
- `ActorBase` and `GameActor` life cycle, blackboards, time rate, and sleep by distance. The AI groups moved to stage 7, since they need the list of placed actors.
- Components are made in the order MSysROMSharp already gives. A component without real code is a stand-in that holds its data.
- **Exe:** `requestCreateActorAsync` 0x7100ab92cc, `requestCreateActorSync` 0x71012a8b44, `ActorBase::initialize` 0x7100d2ba4c, `PreCalcJob` 0x71007dd208, `ActorModule::calc` 0x7100a85380.
- **Done when:** every actor in the romfs can be created, run for some frames and deleted, and a chosen set matches the exe step by step.

### 5. Scenes (done)

- The scene change: ask to leave, leave, finalize, destroy, load, start, calculate.
- The scene component set, `FormalScene`, and the startup scene from `GameRomConfig`.
- The AI runner: blackboards, expressions, and the 23 built-in node kinds. Named nodes are plug-ins.
- **Exe:** `SceneModule::calc` 0x71009370e8, `loadScene` 0x71011ec7e0, `IScene::initialize` 0x7100cb8014, `FormalScene::initialize` 0x7100cb73a0, `SequenceComponent::initialize` 0x71011b7da0.
- **Done when:** the scene change matches the exe, and AI files that use only built-in nodes give the same results as the exe.

### 6. The startup sequence (done)

`Sequence/FormalSequence.root.ainb` takes the game from boot to the field. It uses 139 files, 4,190 nodes and 442 named node types.

- The game data store that these nodes read and write is done, and matches the exe.
- The way from boot to the main field is done. The steps that do something match the exe one by one.

- First the node types on the path from boot to the main field, then the rest.
- Many of them wait for terrain, physics, nav mesh or menus. Until those libraries exist, each such wait is a listed stand-in.
- **Done when:** the library goes from boot to the main field by the game's own sequence, with every stand-in it used listed.

### 7. Placement (done)

- The AI groups of the map (`ActorAIGroupMgr`): which of them think in a frame, in the order of the placement.
- Placed map actors, and the rules that turn them into real ones: presence, game data flags, distance and the traverser.
- **Exe:** `PreActorMgr`, `PlacementMgr`, `PlacementTraverser`, `doPresenceJudge` 0x71007ecfd0.
- **Needs:** a small game data store for the flags, with the start values from the romfs. Save files stay out.
- **Done when:** moving a position through the map creates and deletes the same actors as the exe.

## How it is checked

- The exe's own functions run in the emulator, as in MSysROMSharp's `tools/ActorSchema`. The same made-up cases go through both, and the order of calls and the states are compared.
- This works well for single functions and managers. A whole boot is too big for it.
- For a whole boot, a mod could log the order of modules, scenes and actors in the real game. That needs someone to run it. It is the only full check for stages 6 and 7.

## Known limits

- **Threads.** The game runs jobs on several cores, so the order of independent jobs can differ between runs. The library uses one fixed order that obeys every dependency, so runs repeat exactly.
- **Loading time.** On the console, how many frames a load takes depends on the hardware. The library cannot get this from the exe. It takes it as an input.
- **Memory.** Some refusals happen because a heap is full. C# objects have other sizes, so those limits only match where the exe counts things, not bytes.
- **AI nodes.** The AI files in the global and actor packs alone use 6,710 named node types. This library runs only the ones the startup sequence needs. The rest belong to a later AI library.

## Later libraries, in a sensible order

1. Game data and saves
2. Events
3. AI nodes
4. Animation
5. Physics
6. Drawing, effects, sound and menus
