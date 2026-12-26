// Compares MSysEngineSharp with what the TotK 1.2.1 exe did.
// usage: MSysEngineSharp.Verify --startup <romfs> [Startup-1.2.1.txt.gz]     every case; exit code 1 if one differs
//        MSysEngineSharp.Verify --show <romfs> [engine]                      starts the game (or the engine alone) and prints the calls, the jobs and the stand-ins

if (args.Length > 1 && args[0] == "--startup") return StartupCheck.Run(args);
if (args.Length > 1 && args[0] == "--show") return StartupCheck.Show(args);
Console.WriteLine("usage: --startup <romfs> [reference file] | --show <romfs> [engine]"); return 2;
