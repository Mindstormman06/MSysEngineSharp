// Compares MSysEngineSharp with what the TotK 1.2.1 exe did.
// usage: MSysEngineSharp.Verify --startup <romfs> [Startup-1.2.1.txt.gz]     every case; exit code 1 if one differs
//        MSysEngineSharp.Verify --frames <romfs> [Frames-1.2.1.txt.gz]       the same for frames, job queue, frame time and pauses
//        MSysEngineSharp.Verify --processes <romfs folder> [Processes-1.2.1.txt.gz]   the same for processes
//        MSysEngineSharp.Verify --actors <romfs folder> [Actors-1.2.1.txt.gz]         the same for actors
//        MSysEngineSharp.Verify --gameactors <romfs folder> [GameActors-1.2.1.txt.gz] the same for actors of the class GameActor
//        MSysEngineSharp.Verify --placement <romfs folder> [Placement-1.2.1.txt.gz] the same for what is around the player: PreActors and AI groups
//        MSysEngineSharp.Verify --bancmodule <romfs folder> [BancModule-1.2.1.txt.gz] the same for loading maps and taking them away
//        MSysEngineSharp.Verify --presence <romfs folder> [Presence-1.2.1.txt.gz] the same for the rules of the game: which actors are there
//        MSysEngineSharp.Verify --requests <romfs folder> [Request-1.2.1.txt.gz]  asks for actors as the cases of tools/ModuleTables/requestreference.py do, and compares with what the exe makes of it
//        MSysEngineSharp.Verify --beginnings <romfs folder> [Begin-1.2.1.txt.gz] the same for what an actor finds out about itself once it is made (GameActor::finishInitialization), and its box
//        MSysEngineSharp.Verify --maps <romfs> [Maps-1.2.1.txt.gz]           the same for which maps are loaded around a position
//        MSysEngineSharp.Verify --fill <romfs> [Fill-1.2.1.txt.gz]           the same for what a map puts into its actors
//        MSysEngineSharp.Verify --romactors <romfs>                          makes, runs and deletes every actor of the romfs; nothing of the exe to compare with
//        MSysEngineSharp.Verify --runner <romfs folder> [Runner-1.2.1.txt.gz] the same for the AI runner, on the AI files of the game
//        MSysEngineSharp.Verify --scenes <romfs folder> [Scenes-1.2.1.txt.gz] the same for scenes
//        MSysEngineSharp.Verify --gamedata <romfs> [GameData-1.2.1.txt.gz]   the same for the flags of the game
//        MSysEngineSharp.Verify --savedata <romfs> [SaveData-1.2.1.txt.gz]   the same for writing and loading save files
//        MSysEngineSharp.Verify --file <romfs> <path in it> <file>           writes one file of the game, unpacked, for tools/ModuleTables/gamedatareference.py
//        MSysEngineSharp.Verify --aifiles <romfs> <folder>                   writes all AI files of the game there, for tools/ModuleTables/runnerreference.py
//        MSysEngineSharp.Verify --show <romfs> [engine]                      starts the game (or the engine alone) and prints the calls, the jobs, two frames and the stand-ins

if (args.Length > 1 && args[0] == "--startup") return StartupCheck.Run(args);
if (args.Length > 1 && args[0] == "--frames") return FrameCheck.Run(args);
if (args.Length > 1 && args[0] == "--processes") return ProcessCheck.Run(args);
if (args.Length > 1 && args[0] == "--actors") return ActorCheck.Run(args);
if (args.Length > 1 && args[0] is "--gameactors" or "--sleepingactors") return ActorCheck.Run(args);
if (args.Length > 1 && args[0] is "--placement" or "--bancmodule") return PlacementCheck.Run(args);
if (args.Length > 1 && args[0] == "--beginnings") return BeginCheck.Run(args);
if (args.Length > 1 && args[0] == "--rules") return RuleCheck.Run(args);
if (args.Length > 1 && args[0] == "--calls") return RuleCheck.RunCalls(args);
if (args.Length > 1 && args[0] == "--requests") return RequestCheck.Run(args);
if (args.Length > 1 && args[0] == "--presence") return JudgeCheck.Run(args);
if (args.Length > 1 && args[0] == "--maps") return MapCheck.Run(args);
if (args.Length > 1 && args[0] == "--fill") return FillCheck.Run(args);
if (args.Length > 1 && args[0] == "--romactors") return RomActorCheck.Run(args);
if (args.Length > 1 && args[0] == "--runner") return RunnerCheck.Run(args);
if (args.Length > 1 && args[0] == "--scenes") return SceneCheck.Run(args);
if (args.Length > 1 && args[0] == "--gamedata") return GameDataCheck.Run(args);
if (args.Length > 1 && args[0] == "--savedata") return SaveDataCheck.Run(args);
if (args.Length > 1 && args[0] == "--sequence") return SequenceRun.Run(args);
if (args.Length > 1 && args[0] == "--steps") return StepCheck.Run(args);
if (args.Length > 3 && args[0] == "--file") return GameDataCheck.WriteFile(args);
if (args.Length > 2 && args[0] == "--aifiles") return RunnerCheck.WriteFiles(args);
if (args.Length > 1 && args[0] == "--show") return StartupCheck.Show(args);
Console.WriteLine("usage: --startup <romfs> [reference file] | --frames <romfs> [reference file] | --processes <romfs> [reference file] | --actors <romfs> [reference file] | --gameactors <romfs> [reference file] | --placement <romfs> [reference file] | --bancmodule <romfs> [reference file] | --presence <romfs> [reference file] | --romactors <romfs> | --runner <romfs> [reference file] | --scenes <romfs> [reference file] | --gamedata <romfs> [reference file] | --savedata <romfs> [reference file] | --steps <romfs> [reference file] | --sequence <romfs> [new|save] [frames] [all] | --file <romfs> <path> <output file> | --aifiles <romfs> <folder> | --show <romfs> [engine]"); return 2;
