using MSysEngineSharp.AI;
using MSysEngineSharp.GameData;
using MSysROMSharp.AI;
using MSysROMSharp.Hashing;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>
/// The local modules that are compiled into the exe (game::ai::localmodule). Their files are empty or not there at all: the exe looks for a class with the name of the module before it
/// calls one (ai::Context::addNode, 0x710077a08c). 67 have one. Three are in the main sequence.
/// </summary>
internal static class CompiledModules
{
    private const string MainSelector = "_LocalModule_cf31571495c4.module", Tips = "_LocalModule_4010bb74713c.module", BossLife = "_LocalModule_93fe4226ca8e.module";
    public static AIElement? Create(AIContext context, AINode data, MainSequence sequence) => data.Name switch
    {
        MainSelector => new MainSelectorNode(context, data, sequence),
        Tips => new NoModuleNode(context, data, sequence, "tips in the corner"), BossLife => new NoModuleNode(context, data, sequence, "the life of a boss"),
        _ => null
    };

    private sealed class NoModuleNode(AIContext context, AINode data, MainSequence sequence, string what) : AIElement(context, data)
    {
        protected override void Update(in AIStep step) => sequence.System.StandIns.Report($"sequence: {Data.Name}, which is compiled into the exe ({what})");
    }
}

/// <summary>_LocalModule_cf31571495c4: while the player plays, says what comes next (0x710109db80). The names of flags that only the hash is known of are left as they are.</summary>
internal sealed class MainSelectorNode(AIContext context, AINode data, MainSequence sequence) : AIElement(context, data)
{
    private const uint IsBusy = 0xc3b4f7e8, OpensPlusMenu = 0xba6921d6, OpensMinusMenu = 0x1ebc8dcd, CanOpenMinusMenu = 0xb0e23924, OpensMapLater = 0x62c0fa3a, UsesAbility = 0xf6e7eacd, AutoBuild = 0x84328ce6;
    private static readonly uint Counter = Murmur3.Hash("Sequence_SpecialPowerShortcutOpenCounter"), Map = Murmur3.Hash("Map"), GameOverTrig = Murmur3.Hash("IsGameOverTrig"), PlayerStatus = Murmur3.Hash("PlayerStatus");
    private static readonly uint[] Abilities = [.. ((string[])["Obj_UltraHand", "Obj_OneTouchBond", "Obj_Tooreroof", "Obj_ReverseRecorder", "Obj_Camera", "Obj_AutoBuilder"]).Select(s => Murmur3.Hash(s))];
    private int _plus, _minus, _special, _over, _event, _film, _build, _gimmick, _none, _later; private bool _waits;

    protected internal override void Parse()
    {
        _plus = FindChild("PlusMenu"); _minus = FindChild("MinusMenu"); _special = FindChild("SpecialPowerShortCut"); _over = FindChild("GameOver"); _event = FindChild("Event"); _film = FindChild("SheikahCameraFilming");
        _build = FindChild("AutoBuilderShortCut"); _gimmick = FindChild("ResetGimmick"); _none = FindChild("None");
    }
    protected override void Enter(in AIStep step) => Select();
    protected override void Update(in AIStep step) => Select();

    internal void Check(AIStep step) => Update(step);
    internal string StateForCheck => $"{Child} {(_waits ? 1 : 0)} {(_waits ? _later : "-")}";
    private GameDataMgr Data => sequence.Data!;
    private bool Is(uint flag) => Data.TryGet(GameDataType.Bool, flag, out bool v) && v;

    private void Select()
    {
        if (sequence.Data == null) return;
        if (Is(GameOverTrig)) Go(_over); else if (sequence.Events.Current != null) Go(_event); else if (Chosen()) { } else { TrySetChild(_none); return; }
        if (_waits) TrySetChild(_none);
    }

    // setChildNode (0x710109f0d8): anything but these two waits until no event is asked for
    private bool Go(int child)
    {
        Data.Set(GameDataType.Float, Counter, 0f);
        if (child != _over && child != _event && (sequence.Inputs.UIFlags & (1UL << 0x23 | 6) | (sequence.Events.IsRequested ? 1UL : 0)) != 0) { _waits = true; _later = child; }
        else { TrySetChild(child); _waits = false; }
        return true;
    }

    private bool Chosen()
    {
        if (!Data.TryGet(GameDataType.Bool, IsBusy, out bool busy)) return false;
        var inputs = sequence.Inputs; ulong ui = inputs.UIFlags; bool Ui(int bit) => (ui >> bit & 1) != 0;
        var (pressed, released, _) = inputs.HasController ? inputs.Buttons() : default; bool Pressed(PadButtons b) => (pressed & b) != 0; bool chosen = false;
        if (!busy)
        {
            if (_waits) chosen = Go(_later);
            else if (Pressed(PadButtons.Plus) && !Pressed(PadButtons.RightStick) || Is(OpensPlusMenu)) chosen = Go(_plus);
            else if (Pressed(PadButtons.Minus) && !Pressed(PadButtons.RightStick) || Is(OpensMinusMenu)) { if (Is(CanOpenMinusMenu)) chosen = Go(_minus); }
            else if (!inputs.CanUseAbilities || Data.TryGetStruct(PlayerStatus, out var player) && Data.TryGet(GameDataType.Bool, player, Murmur3.Hash("IsForceDisableUseSpecialPower"), out bool no) && no) Data.Set(GameDataType.Bool, OpensMapLater, false);
            else if (Data.TryGet(GameDataType.Enum, UsesAbility, out uint ability) && ability == Map)
            {
                if ((released & PadButtons.L) == 0) { if (Is(OpensMapLater) && Is(CanOpenMinusMenu)) { Data.Set(GameDataType.Bool, OpensMapLater, false); Missing("MinusMenuMgr::setCategory(2)"); chosen = Go(_minus); } }
                else if (sequence.Screens["ShortCutMainItem_00"] != null) { Missing("what ShortCutMainItem_00 did (+0x290)"); if (Is(CanOpenMinusMenu)) { Missing("MinusMenuMgr::setCategory(2)"); chosen = Go(_minus); } }
            }
            if (!chosen && !Ui(0x35) && !Ui(0x36) && Data.TryGet(GameDataType.Float, Counter, out float held) && held > 6 && !Ui(0x18) && Data.TryGet(GameDataType.Bool, 0x7152c6f4, out bool off) && !off
                && Data.TryGetStruct(Murmur3.Hash("IsGet"), out var got) && Abilities.Any(a => Data.TryGet(GameDataType.Bool, got, a, out bool has) && has)) chosen = Go(_special);
        }
        // the arrows of the pad open lists of weapons, shields, bows and materials
        if (!chosen && !busy && Ui(0x21) && Pressed(PadButtons.Up | PadButtons.Left | PadButtons.Right)) Missing("PouchMgr::getPouchStructHandle, and so the lists of weapons, shields, bows and materials");
        if (!chosen && !busy && Pressed(PadButtons.A | PadButtons.R) && Ui(0x38) && sequence.Screens["CameraPointer_00"] is { IsOpen: true } && sequence.Screens["AppMenuFrame_00"] is { IsOpen: true } && HasFreePhotograph()) return Go(_film);
        if (!chosen && !busy)
        {
            if (Pressed(PadButtons.Y)) { if (Data.TryGet(GameDataType.Enum, UsesAbility, out uint ability) && ability == AutoBuild && Is(0xcff9dad5) && Is(0x604e2b13)) chosen = Go(_build); }
            else if (Is(0xcff9dad5) && Is(0x1d6d96e7)) chosen = Go(_build);
        }
        return chosen || Is(0x3fc35576) && Go(_gimmick);
    }

    private bool HasFreePhotograph()
    {
        uint list = Murmur3.Hash("Photograph"), index = Murmur3.Hash("Index"); if (!Data.TryGetStruct(Murmur3.Hash("AlbumData"), out var album)) return false;
        for (int k = 0; Data.TryGetStruct(album, list, k, out var photograph); k++) if (Data.TryGet(GameDataType.Int, photograph, index, out int i) && i < 0) return true;
        return false;
    }
    private void Missing(string what) => sequence.System.StandIns.Report("sequence: " + what);
}
