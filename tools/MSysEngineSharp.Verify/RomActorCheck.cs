using System.Diagnostics;
using MSysROMSharp;
using MSysROMSharp.Actor;
using MSysROMSharp.FileSystem;
using MSysROMSharp.Messages;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Game;
using MSysEngineSharp.Game.Actors;
using MSysEngineSharp.Modules;
using MSysEngineSharp.Processes;

/// <summary>Makes every actor of the romfs in the started game, lets it run and deletes it. This looks for errors in the library; there is nothing of the exe to compare with.</summary>
static class RomActorCheck
{
    public static int Run(string[] args)
    {
        var s = new ModuleSystem(new ZeldaGameSystem(), ResourceSystem.OpenRomfs(args[1]), SystemRegion.America, SystemLanguage.English); s.Prepare(); var actors = ((ActorModule)s.Modules[ActorModule.Slot].Module!).Actors;
        var loader = new ActorLoader(s.Resources); var stops = new List<string>(); var not = new HashSet<string>(); int missing = 0, refused = 0, bad = 0, no = 0, components = 0; var rates = new SortedDictionary<int, int>(); var results = new SortedDictionary<string, int>(); var all = actors.Infos!.Names.ToArray(); var clock = Stopwatch.StartNew(); void Wrong(string t) { if (bad++ < 20) Console.WriteLine($"WRONG: {t}"); }
        foreach (var part in all.Chunk(64))
        {
            var made = new List<ActorBase>(); var names = new Dictionary<ActorBase, string>(ReferenceEqualityComparer.Instance); int before = actors.Count, gone = refused + missing + stops.Count;
            foreach (string name in part)
            {
                bool sync = no++ % 2 == 0; ActorCreateResult r; ActorBase? a = null;
                try { if (sync) a = actors.Create(name, out r); else r = actors.RequestCreate(name, new() { OnCreated = x => { made.Add(x); names[x] = name; } }); } catch (Exception e) { Wrong($"{name}: {e.GetType().Name} {e.Message}"); continue; }
                string t = r.ToString(); results[t] = results.GetValueOrDefault(t) + 1; if (a != null) { made.Add(a); names[a] = name; } bool none = (actors.Infos.Find(name)!.Flags & MSysROMSharp.Actor.ActorInfoFlags.IsNotCreatePreActor) != 0; if (none) refused++; if (none && r != ActorCreateResult.NotInTable) Wrong($"{name}: {r}"); if (none) continue;
                // the exe makes nothing of these either: initializeActor_ gives up
                Actor? data = null; try { data = loader.Load(name); } catch (ResourceNotFoundException) { } if (data == null) { missing++; not.Add(name); if (a != null) Wrong($"{name}: made without files"); continue; }
                if (data.Refusals.Count > 0) { not.Add(name); stops.Add($"{name}: {string.Join("; ", data.Refusals)}"); if (a != null) Wrong($"{name}: made although {data.Refusals[0]}"); continue; }
                if (r != ActorCreateResult.Ok) Wrong($"{name}: {r}");
            }
            try
            {
                for (int i = 0; i < 6; i++) s.RunFrame();
                foreach (var a in made)
                {
                    string name = names[a]; if (not.Contains(name)) { if (a.State != ProcessState.Deleted) Wrong($"{name}: {a.State}, and it should not be there"); continue; }
                    if (a.State != ProcessState.Calc) Wrong($"{name}: {a.State} after 6 frames"); components += a.Components.Count(); if (a is GameActor g) rates[g.TimeRateTarget] = rates.GetValueOrDefault(g.TimeRateTarget) + 1; if (!a.RequestDelete(0)) Wrong($"{a.Name}: does not go");
                }
                for (int i = 0; i < 6; i++) s.RunFrame();
            }
            catch (Exception e) { Wrong($"{part[0]}...: {e}"); break; }
            if (made.Count(a => !not.Contains(names[a])) + refused + missing + stops.Count - gone != part.Length) Wrong($"{part[0]}...: {made.Count} of {part.Length} made"); if (actors.Count != before) Wrong($"{part[0]}...: {actors.Count - before} actors are left");
        }
        Console.WriteLine($"{no} actors with {components} components, {bad} wrong, {clock.Elapsed.TotalSeconds:0} s; {string.Join(", ", results.Select(r => $"{r.Key} {r.Value}"))}; time rates {string.Join(", ", rates.Select(r => $"{(TimeRateTarget)r.Key} {r.Value}"))}"); 
        Console.WriteLine($"not to be made: {refused} by their info, {missing} without files, {stops.Count} that the exe refuses: {string.Join(" | ", stops)}");
        Console.WriteLine($"stand-ins used: {s.StandIns.Used.Count(u => !u.Key.StartsWith("actors: component"))}, and {s.StandIns.Used.Count(u => u.Key.StartsWith("actors: component"))} kinds of components");
        foreach (var (n, c) in s.StandIns.Used) if (n.StartsWith("GameActor") || n.StartsWith("actors:") && !n.StartsWith("actors: component")) Console.WriteLine($"  {n} ({c})");
        return bad == 0 ? 0 : 1;
    }
}
