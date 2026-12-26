using MSysEngineSharp.Jobs;

namespace MSysEngineSharp.Modules;

/// <summary>The job in which a module calculates (engine::module::IModule::invoke, 0x7102af1230). It does nothing while the module is paused.</summary>
public sealed class ModuleJob(ModuleSlot slot) : Job(slot.Module.ClassName)
{
    public override void Invoke(JobRun run) { if (slot.Enter("calc", run) is { } arg) slot.Module.Calc(arg); }
    public override IEnumerable<CoreEvent?>? Steps(JobRun run) => !slot.Module.CalcWaits ? null : slot.Enter("calc", run) is { } arg ? slot.Module.CalcSteps(arg) : [];
}

/// <summary>The job of a module in the graphics calculation, for <see cref="IModule.GetGSysCalcJob"/> (0x7102af119c). It does nothing while the module is paused.</summary>
public sealed class GSysCalcJob(int slot, string name) : Job(name)
{
    public override void Invoke(JobRun run) { var s = run.System!.Modules[slot]; if (s.Enter("gsysCalc", run) is { } arg) s.Module.GSysCalc(arg); }
}
