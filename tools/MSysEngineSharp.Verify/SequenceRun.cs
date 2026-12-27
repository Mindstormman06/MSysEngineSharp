using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Sequence;
using MSysEngineSharp.GameData;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Scenes;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Hashing;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using System.Numerics;



/// <summary>--sequence: goes from boot to the main field by the game's own main sequence, and lists what it did and what was a stand-in on the way.</summary>
internal static class SequenceRun
{
    // in the game many events lead from the opening to the main field. Here it is one, made up, which asks for the map as those do (EventReserveBancChange)
    private const string Leaves = "Dm_OP_0002";

    public static int Run(string[] args)
    {
        string how = args.Length > 2 ? args[2] : "new"; int limit = args.Length > 3 ? int.Parse(args[3]) : 3000; bool all = args.Contains("all");
        var inputs = new SequenceInputs { HasSave = how == "save", PressedButton = s => s switch { "Title_00" => "Pa_Button_00", "SystemLoadList_00" => "Pa_DataFileButton_01", "SystemSaveLoad_00" => "Pa_CheckButton_00", _ => null }, EventLength = _ => 30 }; var sequence = new MainSequence(inputs);
        var game = new ZeldaGameSystem { MainSequence = sequence }; var system = new ModuleSystem(game, ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English);
        system.Prepare(); var data = ((GameDataModule)system.Modules[GameDataModule.Slot].Module).Manager!; if (data.TryGetStruct(Murmur3.Hash("CaptionData"), out var caption)) data.Set(GameDataType.Int, caption, Murmur3.Hash("SelectedSavePathIndex"), 0);
        string at = "", map = ""; int nodes = 0, reached = -1, played = 0; bool main = false; HashSet<string> seen = [];
        inputs.LoadSaveData = (type, slot) => { data.Set(GameDataType.String64, Murmur3.Hash("Sequence_CurrentBanc"), "MainField"); };
        inputs.EventEnded = e => { Console.WriteLine($"{system.FrameCount,5}   event {e} ends"); if (e == Leaves) data.Set(GameDataType.String64, Murmur3.Hash("Sequence_ReservedNextBanc"), "MainField"); };
        sequence.NodeEntered += n =>
        {
            nodes++; string file = n.Context.File.Name; if (all) Console.WriteLine($"{system.FrameCount,5}   {file} {n.Data.Index} {n.Info.Name}"); else if (file != at) { at = file; if (seen.Add(file)) Console.WriteLine($"{system.FrameCount,5} {file}"); }
            main |= file == "MainUpdate.module";
        };
        for (int k = 0; k < limit; k++)
        {
            main = false; if (sequence.MapPath != map) seen.Clear(); system.RunFrame(0);
            if (sequence.MapPath != map) Console.WriteLine($"{system.FrameCount,5}   map {map = sequence.MapPath}");
            var c = (system.Modules[SceneModule.Slot].Module as SceneModule)?.CurrentScene?.Sequence?.Controller;
            if (main && map.Contains("/OpeningField.") && ++played == 60) Console.WriteLine($"{system.FrameCount,5}   event {Leaves}: {sequence.Events.Request(Leaves)}");
            if (reached < 0 && map.Contains("/MainField.") && main) reached = k; if (reached >= 0 && k > reached + 60) break;
            if (args.Contains("counts") && k % 10 == 0) Console.WriteLine($"{system.FrameCount,5}   {World(system, game)}");
        }
        if (args.Contains("walk") && reached >= 0) Walk(system, game);
        Console.WriteLine($"{nodes} nodes ran. Main field: {(reached >= 0 ? $"in frame {reached}" : "not reached")}"); foreach (var s in system.StandIns.Used.Keys.Where(k => k.StartsWith("sequence", StringComparison.Ordinal) || k.StartsWith("AI", StringComparison.Ordinal) || k.StartsWith("menus", StringComparison.Ordinal)).Order(StringComparer.Ordinal)) Console.WriteLine("  stand-in: " + s);
        return reached >= 0 ? 0 : 1;
    }

    private static string World(ModuleSystem system, ZeldaGameSystem game)
    {
        var actors = ((ActorModule)system.Modules[ActorModule.Slot].Module).Actors!; var maps = ((BancModule)system.Modules[BancModule.Slot].Module).Maps!; var all = actors.Processes.All.OfType<ActorBase>().ToArray();
        return $"maps {maps.Entities.Count(e => e.IsBound)}, places {actors.PreActors.Sets.Sum(s => s.Actors.Count)}, actors {all.Length} ({all.Count(a => a.PreActor is { } p && !p.Has(PreActorFlags.IsDynamic))} of a map), search {actors.Around?.State.ToString() ?? "none"}, at {game.PresenceJudge?.GetPosition(0)}; {actors.Around?.Flags}, search {actors.Around?.TraverseId}, found {actors.Around?.Found.Actors.Count}, queue {actors.Processes.Requests.Waiting}/{actors.Processes.Requests.WaitingDeletes}";
    }
    // goes over the map and lists which actors came and went
    private static void Walk(ModuleSystem system, ZeldaGameSystem game)
    {
        var actors = ((ActorModule)system.Modules[ActorModule.Slot].Module).Actors!; var at = game.PresenceJudge!.GetPosition(0) ?? default; HashSet<ulong> Now() => [.. actors.Processes.All.OfType<ActorBase>().Where(a => a.PreActor is { } p && !p.Has(PreActorFlags.IsDynamic)).Select(a => a.PreActor!.Hash)];
        Console.WriteLine($"walk: {World(system, game)}"); var before = Now(); HashSet<ulong> start = [.. before];
        foreach (var by in new Vector3[] { default, new(100, 0, 0), new(100, 0, 0), new(200, 0, 0), new(600, 0, 0), new(-1000, 0, 0) })
        {
            at += by; game.PresenceJudge.SetPosition(0, at); var time = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 400; i++) system.RunFrame(0); var now = Now();
            Console.WriteLine($"by {by}: {now.Except(before).Count()} came, {before.Except(now).Count()} went; {World(system, game)}; {time.ElapsedMilliseconds} ms"); before = now;
        }
        Console.WriteLine($"back where it began: {start.Except(before).Count()} are missing, {before.Except(start).Count()} are more");
    }
}
