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
| `ModuleTables/gameactor.py` | Follows the code of `GameActor` and writes the table of its calls to the game's components |
| `ModuleTables/gameexe.py` | Runs the exe's `GameActor` and writes its cases. With `sleep` at the end: the cases with its own rules for sleeping, waking and going |
| `ModuleTables/runnerexe.py` | Runs the exe's AI runner on AI files, with made-up nodes in place of those with a name |
| `ModuleTables/runnerreference.py` | Writes the cases for the AI runner, about 6 minutes. It needs the AI files in a folder: `--aifiles` |
| `ModuleTables/sceneexe.py` | Runs the exe's scene module, `FormalScene` and its three job modules with made-up components, and writes the cases, about 2 minutes. With `table`: writes the lists of scene components |
| `ModuleTables/gamedatareference.py` | Runs the exe's `GameDataMgr` on the game's list and writes its cases. It needs the unpacked list: `--file` |
| `ModuleTables/sequencereference.py` | Runs the exe's classes for the steps of the main sequence, its menus and its selector, and writes their cases, about 1 minute. It finds the classes in the image by itself, and first checks the table `SequenceNodes-1.2.1.txt`: what each class asks its file for. The other columns of that table (kind, when it ends, what it calls) were read in the disassembly by hand |
| `MSysEngineSharp.Verify` | Compares the library with those cases, a few seconds |

```
python tools/ModuleTables/extract.py <image prefix> <romfs> src/MSysEngineSharp/Data src/MSysEngineSharp.Game/Data
python tools/ModuleTables/reference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Startup-1.2.1.txt.gz
python tools/ModuleTables/framereference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Frames-1.2.1.txt.gz
python tools/ModuleTables/processreference.py <image prefix> <romfs> tools/MSysEngineSharp.Verify/Processes-1.2.1.txt.gz 1400 121
python tools/ModuleTables/actorreference.py <image prefix> <romfs> <out.txt.gz> <cases> <seed>
python tools/ModuleTables/gameexe.py <image prefix> <romfs> <out.txt.gz> <cases> <seed> [sleep]
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --aifiles <romfs> <folder>
python tools/ModuleTables/runnerreference.py <image prefix> <folder> tools/MSysEngineSharp.Verify/Runner-1.2.1.txt.gz 0 92
python tools/ModuleTables/sceneexe.py <image prefix> table src/MSysEngineSharp/Data src/MSysEngineSharp.Game/Data
python tools/ModuleTables/sceneexe.py <image prefix> cases tools/MSysEngineSharp.Verify/Scenes-1.2.1.txt.gz 1500 101
python tools/ModuleTables/sequencereference.py <image prefix> <GameDataList byml> src/MSysEngineSharp.Game/Data/SequenceNodes-1.2.1.txt tools/MSysEngineSharp.Verify/SequenceSteps-1.2.1.txt.gz 12000
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --startup <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --frames <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --processes <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --actors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --gameactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --sleepingactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --runner <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --scenes <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --gamedata <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --steps <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --sequence <romfs> [new|save] [frames] [all]
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --romactors <romfs>
dotnet run -c Release --project tools/MSysEngineSharp.Verify -- --show <romfs> [engine]
```

`--show` starts the game, or the engine alone, and prints the calls, the graphs, two frames and the stand-ins that were used.
