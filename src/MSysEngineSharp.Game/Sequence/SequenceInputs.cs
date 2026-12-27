namespace MSysEngineSharp.Game.Sequence;

/// <summary>The bits of the exe (sead::Controller).</summary>
[Flags]
public enum PadButtons : uint
{
    A = 1, B = 2, ZL = 4, X = 8, Y = 0x10, ZR = 0x20, RightStick = 0x40, LeftStick = 0x80, Minus = 0x200, Plus = 0x400, L = 0x2000, R = 0x4000, Up = 0x10000, Down = 0x20000, Left = 0x40000, Right = 0x80000,
}

/// <summary>
/// What the main sequence gets from things that are not in this library: the player, save files, and events. The exe has no such class. The values here are not from the exe;
/// set them to say what happens in your game.
/// </summary>
public class SequenceInputs
{
    /// <summary>There is a save file (CaptionMgr +0x4e). False: the game begins with the opening.</summary>
    public virtual bool HasSave { get; set; }
    /// <summary>The button of a menu that has been pressed when the menu is updated, such as "Pa_Button_00" of "Title_00". null: none. In the exe a button is that when its animation for it is over.</summary>
    public Func<string, string?> PressedButton { get; set; } = _ => null;
    /// <summary>What the player pressed and let go of in this frame, and what is held.</summary>
    public Func<(PadButtons Pressed, PadButtons Released, PadButtons Held)> Buttons { get; set; } = () => default;
    /// <summary>What counts as pressed again as it is held for long.</summary>
    public Func<PadButtons> RepeatedButtons { get; set; } = () => default;
    /// <summary>False: there is no controller, and nothing asks for its buttons.</summary>
    public bool HasController { get; set; } = true;
    /// <summary>GameUIModule +0x610: bits that many parts of the game set, such as the player. Bit 0x23: something has to end before a menu can open.</summary>
    public ulong UIFlags { get; set; }
    /// <summary>GameUIModule +0x659.</summary>
    public bool CanUseAbilities { get; set; }
    /// <summary>GameUIModule +0x660: which kind of shop is open. 0x17 and 0x32 are not closed for what comes next.</summary>
    public int ShopKind { get; set; }
    /// <summary>+0x578 of the menu Pouch_00: it may be closed.</summary>
    public bool IsPouchClosable { get; set; } = true;
    /// <summary>The same for closing it with the button B: neither +0x1dba0 nor +0x1fcbd of what has the player's things is set.</summary>
    public bool IsPouchClosableByB { get; set; } = true;
    /// <summary>+0x1b0 of the menu with the list of save files.</summary>
    public bool IsLoadListClosable { get; set; } = true;
    /// <summary>What reading a save file puts into the game data (GameDataModule::setSaveData). LoadType, slot.</summary>
    public Action<int, int>? LoadSaveData { get; set; }
    /// <summary>How long an event goes on, in frames.</summary>
    public Func<string, float> EventLength { get; set; } = _ => 0;
    /// <summary>EventType of an event: 2 is one of the small ones that do not stop the game.</summary>
    public Func<string, int> EventType { get; set; } = _ => 0;
    /// <summary>At the end of an event. Many set game data here, such as "Sequence_EventResult".</summary>
    public Action<string>? EventEnded { get; set; }
}

/// <summary>How far the current event is. In the exe it is there before it can run: its files are loaded first.</summary>
public enum EventState { None, Loading, Ready, Running }

/// <summary>
/// The events that the sequence asks for (engine::event::EventMgr), without what happens in them: when one is asked for, begins and ends. How long it goes on, <see cref="SequenceInputs"/> says.
/// </summary>
public sealed class SequenceEvents(SequenceInputs inputs)
{
    private readonly List<string> _queue = []; private float _left;
    /// <summary>+0xa8, bit 0.</summary>
    public bool IsRequestDisabled { get; set; }
    /// <summary>+0xa8, bit 3.</summary>
    public bool IsMainEventDisabled { get; set; }
    /// <summary>+0xa8, bit 14: one was asked for since the last frame.</summary>
    public bool IsRequested { get; private set; }
    /// <summary>+0x58. null: none.</summary>
    public string? Current { get; private set; }
    /// <summary>Without what happens in events there is nothing to load, so an event that is there runs.</summary>
    public EventState State { get; private set; }
    public int CurrentType => Current is { } c ? inputs.EventType(c) : 0;
    internal Action<string>? AskedForCheck;
    internal void SetForCheck(string? current, bool isRequested, EventState state = EventState.Running) { Current = current; IsRequested = isRequested; State = current == null ? EventState.None : state; }
    /// <summary>+0xb0: while a name is here, no other event can come.</summary>
    public string BootEvent { get; private set; } = "";

    internal void ForgetForCheck() { BootEvent = ""; AskedForCheck = null; IsRequestDisabled = IsMainEventDisabled = false; Current = null; State = EventState.None; IsRequested = false; }

    /// <summary>reserveBootEvent (0x71011d5ab0). The first one stays.</summary>
    public void ReserveBootEvent(string name) { if (name.Length != 0 && BootEvent.Length == 0) BootEvent = SequenceNodes.Cut(name, 127); }

    /// <summary>requestEvent (0x71011f0700, 0x71011f0884).</summary>
    public bool Request(string name)
    {
        name = SequenceNodes.Cut(name, 127);        // sead::FixedSafeString<128> of EventRequestInfo
        if (AskedForCheck != null) { AskedForCheck(name); return false; }
        if (name.Length == 0 || BootEvent.Length != 0 && BootEvent != name || IsRequestDisabled || IsMainEventDisabled || Current != null || _queue.Count != 0) return false;
        _queue.Add(name); return IsRequested = true;
    }

    /// <summary>calc (0x7100cfa7f0): an event begins in the frame after it was asked for.</summary>
    internal void Calc(float frames)
    {
        if (_queue.Count != 0) { Current = _queue[0]; _queue.RemoveAt(0); State = EventState.Running; _left = inputs.EventLength(Current); if (BootEvent == Current) BootEvent = ""; }
        else if (Current is { } c && (_left -= frames) <= 0) { Current = null; State = EventState.None; inputs.EventEnded?.Invoke(c); }
        IsRequested = false;
    }
}
