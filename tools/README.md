# Tools

Needs Python with `unicorn` and `zstandard`, a decompressed image of the 1.2.1 exe as MSysROMSharp's tools use it, and MSysROMSharp next to this library.

| File | Does |
|---|---|
| `ModuleTables/bootexe.py` | Runs `ModuleSystem::prepare` of the exe. The exe makes the modules, settings, graphs and jobs itself; the methods of modules and the system calls are recorded |
| `ModuleTables/extract.py` | Writes the tables in the two `Data` folders |
| `ModuleTables/reference.py` | Writes the cases for the checker, about 2 minutes |
| `ModuleTables/frameexe.py` | Runs whole frames of the exe after that: drawing and `moduleCalc_`, with the exe's own job queue, workers, frame time, time rates and pause manager. The three threads take turns |
| `ModuleTables/framereference.py` | Writes the cases for frames, about 4 minutes |
| `ModuleTables/procexe.py` | Runs the process layer of the exe with made-up processes, by itself and in whole frames. The six threads take turns |
| `ModuleTables/processreference.py` | Writes the cases for processes, about 6 minutes |
| `ModuleTables/actorexe.py` | Runs the exe's `ActorBase`, `ActorMgr` and `PreActor` with made-up components |
| `ModuleTables/actorreference.py` | Writes the cases for actors |
| `ModuleTables/gameactor.py` | Runs the methods of `GameActor` in the exe with empty components, writes the table of its calls to them, and cases with components and pause masks made by chance (`--calls`) |
| `ModuleTables/gameexe.py` | Runs the exe's `GameActor` and writes its cases. With `sleep` at the end: the cases with its own rules for sleeping, waking and going |
| `ModuleTables/runnerexe.py` | Runs the exe's AI runner on AI files, with made-up nodes in place of those with a name |
| `ModuleTables/runnerreference.py` | Writes the cases for the AI runner, about 6 minutes. It needs the AI files in a folder: `--aifiles` |
| `ModuleTables/sceneexe.py` | Runs the exe's scene module, `FormalScene` and its three job modules with made-up components, and writes the cases, about 2 minutes. With `table`: writes the lists of scene components |
| `ModuleTables/gamedatareference.py` | Runs the exe's `GameDataMgr` on the game's list and writes its cases. It needs the unpacked list: `--file` |
| `ModuleTables/savedatareference.py` | The same for its save files: writes and loads them with the exe on made-up lists and on the game's own |
| `ModuleTables/sequencereference.py` | Runs the exe's classes for the steps of the main sequence, its menus and its selector, and writes their cases, about 1 minute. It finds the classes in the image by itself, and first checks the table `SequenceNodes-1.2.1.txt`: what each class asks its file for. The other columns of that table (kind, when it ends, what it calls) were read in the disassembly by hand |
| `ModuleTables/placementexe.py`, `placementreference.py` | Run the exe's `PreActorMgr`, `PlacementMgr` and `PlacementTraverser` on made-up maps, and write their cases |
| `ModuleTables/judgeexe.py`, `judgereference.py`, `rangesreference.py` | Run TotK's rules for a place, and its distances for every actor, and write their cases |
| `ModuleTables/areareference.py` | Runs the exe's test of which points are inside a place that the game data knows of, on made-up places |
| `ModuleTables/mapexe.py`, `mapreference.py` | Run the exe's `BancLoadMgr` on walks over the game's scenes, and write their cases |
| `ModuleTables/leavereference.py` | Records what the exe does with one actor when the player changes between the ground and the depths. Also checks the names of the five tags that the library uses |
| `ModuleTables/maptables.py` | Asks the exe for its numbers of each way into the depths and each island |
| `ModuleTables/fillreference.py` | Has the exe load maps of the game and writes what is in each `PreActor` then. Uses `MSysROMSharp/tools/BancFiles`, whose README says where `sdk121.bin` and `infos.pickle` come from |
| `ModuleTables/beginreference.py` | Has the exe finish actors, and records what they know about themselves then, their boxes and where they begin |
| `ModuleTables/rulereference.py` | Has the exe run single methods of `GameActor` on made-up actors: whether the body waits for the ground, what a sleeping actor does, whether it is ready and can begin, how it is prepared, and how it leaves its place in the map (`--rules`) |
| `ModuleTables/requestreference.py` | Asks the exe for actors in every way that the game has |
| `ModuleTables/bancreference.py` | Runs the exe's `BancModule` on made-up maps: loading, the places, giving back |
| `ModuleTables/madeai.py` | Makes the small AI files for the runner |
| `ModuleTables/coverage.py` | Notes which instructions of the exe a recorder has reached. What it never reached is not compared, so this shows where cases are missing |
| `ModuleTables/constants.py` | Looks for each long constant of the library in the exe |
| `MSysEngineSharp.Verify` | Compares the library with those cases, a few seconds |

```
python tools/ModuleTables/extract.py <image prefix> <romfs> src/MSysEngineSharp/Data src/MSysEngineSharp.Game/Data
python tools/ModuleTables/reference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Startup-1.2.1.txt.gz
python tools/ModuleTables/framereference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Frames-1.2.1.txt.gz
python tools/ModuleTables/processreference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Processes-1.2.1.txt.gz 1400 121
python tools/ModuleTables/actorreference.py <image prefix> <romfs> <out.txt.gz> <cases> <seed>
python tools/ModuleTables/gameexe.py <image prefix> <romfs> <out.txt.gz> <cases> <seed> [sleep]
python tools/ModuleTables/fillreference.py <image prefix> <sdk121.bin> <infos.pickle> <romfs> tools/MSysEngineSharp.Verify/Fill-1.2.1.txt.gz 500 3
python tools/ModuleTables/maptables.py <image prefix> tools/MSysEngineSharp.Verify/MapTables-1.2.1.txt.gz
python tools/ModuleTables/leavereference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Leaving-1.2.1.txt.gz 20000 1
python tools/ModuleTables/constants.py <image>.bin
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --aifiles <romfs> <folder>
python tools/ModuleTables/runnerreference.py <image prefix> <folder> tools/MSysEngineSharp.Verify/Runner-1.2.1.txt.gz 0 92
python tools/ModuleTables/sceneexe.py <image prefix> table src/MSysEngineSharp/Data src/MSysEngineSharp.Game/Data
python tools/ModuleTables/sceneexe.py <image prefix> cases tools/MSysEngineSharp.Verify/Scenes-1.2.1.txt.gz 1500 101
python tools/ModuleTables/sequencereference.py <image prefix> <GameDataList byml> src/MSysEngineSharp.Game/Data/SequenceNodes-1.2.1.txt <romfs> tools/MSysEngineSharp.Verify/SequenceSteps-1.2.1.txt.gz 14000 11
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --startup <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --frames <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --processes <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --actors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --gameactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --sleepingactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --rules <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --calls <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --runner <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --scenes <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --gamedata <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --steps <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --placement <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --presence <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --maps <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --fill <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --sequence <romfs> [new|save] [frames] [all] [counts] [walk]
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --romactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --show <romfs> [engine]
```

`--show` starts the game, or the engine alone, and prints the calls, the graphs, two frames and the stand-ins that were used.
