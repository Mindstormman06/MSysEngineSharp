using MSysEngineSharp.Modules;
using MSysROMSharp.Hashing;
using MSysROMSharp.Layouts;

namespace MSysEngineSharp.Game.Sequence;

/// <summary>The numbers are the exe's.</summary>
public enum ScreenState : byte { Closed, Opening, Open, Closing }

/// <summary>
/// A menu (eui::Screen) without what it shows: whether it is open, and how long opening and closing take. The lengths are those of its layout's animations "In" and "Out".
/// </summary>
public class Screen
{
    // eui::Animator, as far as it tells when an animation is over
    private protected sealed class Animation(int size)
    {
        public readonly int Size = size; public float Frame, Speed; public bool Enabled; private bool _listed;
        public void Play(float speed) { Frame = speed >= 0 ? 0 : Size; PlayFromHere(speed); }
        public void PlayFromHere(float speed) { Speed = speed; Enabled = _listed = true; }
        public void StopAt(float frame) { Frame = frame; Speed = 0; Enabled = _listed = true; }
        public void Disable() { Enabled = false; Speed = 0; }
        // one that has stopped is still enabled until the next step, and one that was switched off is also told to be over then (updateAnimator_ 0x71022afa90, UpdateFrame 0x7100756878)
        /// <returns>Whether it is over.</returns>
        public bool Step(float frames)
        {
            if (!_listed) return false;
            if (Speed == 0) { Enabled = _listed = false; return true; }
            if (!Enabled) return false;
            Frame += Speed * frames; if (Speed > 0 ? Frame >= Size : Frame <= 0) { Frame = Speed > 0 ? Size : 0; Speed = 0; }
            return false;
        }
    }
    private readonly Animation? _in, _out; private bool _isActive;              // ScreenMgr+0x20: a closed one is not updated until it is asked to open, so a request to close it stays as it is
    private ScreenState _layout;                                                 // LayoutEx+0x91: the same for its layout, which can be further on than the menu

    internal Screen(string name, int? opens, int? closes) { Name = name; Hash = Murmur3.Hash(name); _in = opens is { } a ? new(a) : null; _out = closes is { } b ? new(b) : null; }

    public string Name { get; }
    public uint Hash { get; }
    /// <summary>+0x16e.</summary>
    public ScreenState State { get; private set; }
    /// <summary>+0x16d: what was asked for and not done yet. 1: open, 2: from the start, 3: at once. -1: close, -4: at once.</summary>
    public sbyte Request { get; private set; }
    internal void SetForCheck(ScreenState state, sbyte request) { State = state; Request = request; _isActive = true; }
    internal virtual IEnumerable<(float Frame, float Speed, bool Enabled)> AnimationsForCheck => new[] { _in, _out }.OfType<Animation>().Select(a => (a.Frame, a.Speed, a.Enabled));
    /// <summary>+0x170.</summary>
    public bool IsVisible { get; set; } = true;
    /// <summary>What a click on it does counts (bit 1 of its ButtonGroup +0x40). A button that is pressed switches this off.</summary>
    public bool AcceptsButtons { get; set; } = true;
    /// <summary>+0xb0: what waits for its buttons.</summary>
    internal ButtonHitHandler Buttons { get; } = new();

    /// <summary>0x71010da870.</summary>
    public bool IsOpen => State == ScreenState.Open && Request >= 0;
    /// <summary>0x71010da890.</summary>
    public bool IsOpening => State == ScreenState.Opening || State is ScreenState.Closed or ScreenState.Closing && Request >= 1;
    /// <summary>0x71010e6988.</summary>
    public bool IsClosed => State == ScreenState.Closed && Request < 1;
    /// <summary>0x71011a4bac.</summary>
    public bool IsClosing => State == ScreenState.Closing || State is ScreenState.Opening or ScreenState.Open && Request < 0;

    /// <summary>0x7102a69044.</summary>
    public void Open(int how = 1) { if (Request <= how) { Request = (sbyte)how; _isActive = true; } }
    /// <summary>0x7102a6908c.</summary>
    public void Close(int how = -1) { if (Request >= how) Request = (sbyte)how; }

    // isOpenEnd_ (0x7100da746c) and isCloseEnd_ (0x7100e44e54); one that closes by going back also waits until its animation is off
    private bool OpenEnd => _in == null || _in.Frame == _in.Size;
    private bool CloseEnd => _out != null ? _out.Frame == _out.Size && !_out.Enabled : _in == null || _in.Frame == 0 && !_in.Enabled;

    /// <summary>eui::Screen::update (0x7100ad13e8).</summary>
    /// <param name="frames">How far animations go.</param>
    internal void Update(float frames, GameData.GameDataMgr? data)
    {
        if (!_isActive) return;
        if (Request >= 1)
        {
            if (Request == 2 || State is ScreenState.Closed or ScreenState.Closing) OpenStart(Request);
            else if (Request == 3 && State == ScreenState.Opening) StartOpen(true);
            Request = 0;
        }
        else if (State == ScreenState.Closed) { Request = 0; _isActive = false; return; }
        if (State == ScreenState.Opening && OpenEnd) State = ScreenState.Open;
        Buttons.Update(AcceptsButtons ? Buttons.Pressed?.Invoke(Name) : null); Control(data);
        if (Request < 0)
        {
            if (State is ScreenState.Opening or ScreenState.Open) CloseStart(Request);
            else if (Request == -4 && _layout != ScreenState.Closed) StartClose(true);
            Request = 0;
        }
        if (State == ScreenState.Closing && CloseEnd) { State = ScreenState.Closed; Request = 0; _isActive = false; }
        if (_in?.Step(frames) == true) { if (_in.Frame == 0) { if (_layout == ScreenState.Closing) _layout = ScreenState.Closed; } else if (_in.Frame == _in.Size && _layout == ScreenState.Opening) _layout = ScreenState.Open; }        // animatorDisableCallback 0x7100a257f0
        if (_out?.Step(frames) == true && _out.Frame == _out.Size && _layout == ScreenState.Closing) _layout = ScreenState.Closed;
        Animate(frames);
    }
    /// <summary>updateImpl_: what the class of the menu does in each frame. Only that of the loading screen is here, as the sequence waits for it.</summary>
    private protected virtual void Control(GameData.GameDataMgr? data) { }
    private protected virtual void Animate(float frames) { }

    // openStart_ (0x7100f72a08), startAnimOpenImpl_ (0x7100f93070)
    private void OpenStart(int how)
    {
        if (how == 2) StartClose(true);
        StartOpen(how == 3); State = ScreenState.Opening;
    }
    private void StartOpen(bool atOnce)
    {
        bool goesBack = _out == null && _in is { Speed: < 0 }; if (_in == null) _out?.StopAt(0); else _out?.Disable();
        if (atOnce) _in?.StopAt(_in.Size); else if (goesBack) _in!.PlayFromHere(1); else _in?.Play(1);
        _layout = _in == null || atOnce ? ScreenState.Open : ScreenState.Opening;
    }
    // closeStart_ (0x71022afd3c)
    private void CloseStart(int how) { StartClose(how == -4); State = ScreenState.Closing; }
    // startAnimCloseImpl_ (0x7100d24dbc)
    private void StartClose(bool atOnce)
    {
        if (_out != null) { _in?.Disable(); if (atOnce) _out.StopAt(_out.Size); else _out.Play(1); }
        else if (_in != null) { if (atOnce) _in.StopAt(0); else if (_in.Speed > 0) _in.PlayFromHere(-1); else _in.Play(-1); }
        _layout = atOnce || _in == null && _out == null ? ScreenState.Closed : ScreenState.Closing;
    }
}

/// <summary>eui::ButtonHitCallback.</summary>
internal class ButtonCall(Func<ButtonCall, string?, bool> work)
{
    /// <summary>The one that was added before it. <see cref="Done"/> once it was taken from there.</summary>
    internal ButtonCall? Next; internal static readonly ButtonCall Done = new((_, _) => true);
    /// <summary>+0x10: it waits. +0x1d: it was asked before.</summary>
    public bool Waits { get; internal set; } public bool WasAsked { get; internal set; }
    internal bool Ask(string? button) => work(this, button);
}

/// <summary>
/// eui::ButtonHitHandler: each call is asked in every update of the menu until it gives true. New ones are in a chain, and one that is taken out is only noted, with the rest of the chain behind it, until the next update.
/// One that was taken out and came again in between is lost with those before it, as in the exe.
/// </summary>
internal sealed class ButtonHitHandler
{
    private sealed class Removed(ButtonCall call, ButtonCall? next) { public readonly ButtonCall Call = call; public ButtonCall? Next = next; public bool IsFound; }
    private readonly List<ButtonCall> _calls = []; private readonly List<Removed> _removed = []; private ButtonCall? _new;
    /// <summary>Which button has been pressed. All that wait hear of the same one.</summary>
    public Func<string, string?>? Pressed;

    /// <summary>registerCallback (0x7100d40300).</summary>
    public void Add(ButtonCall c) { if (c.Waits) return; c.Waits = true; c.WasAsked = false; c.Next = _new; _new = c; }
    /// <summary>unregisterCallback (0x710111dcfc).</summary>
    public void Remove(ButtonCall c) { _removed.Add(new(c, c.Next)); c.Waits = false; }

    private bool Find(ButtonCall c) { foreach (var r in _removed) if (!r.IsFound && r.Call == c) return r.IsFound = true; return false; }
    // getReservedCallback (0x7100ad2210)
    private ButtonCall? Behind(ref int at) { while (at < _removed.Count) { var r = _removed[at++]; if (r.Next != ButtonCall.Done) { var n = r.Next; r.Next = ButtonCall.Done; return n; } } return null; }

    /// <summary>0x7100ad1a68.</summary>
    public void Update(string? button)
    {
        foreach (var r in _removed) if (r.Next is not { } n || Find(n)) r.Next = ButtonCall.Done;
        _calls.RemoveAll(c => { if (Find(c)) return true; if (!c.Ask(button)) return false; c.Waits = false; return true; });
        int at = 0; var next = _new; _new = null; List<ButtonCall> all = []; next ??= Behind(ref at);
        while (all.Count < 256)
        {
            if (next == null || Find(next)) next = Behind(ref at);
            if (next == null) break;
            all.Add(next); (next, next.Next) = (next.Next, ButtonCall.Done);
        }
        for (int i = all.Count; i-- > 0;) if (all[i].Ask(button)) all[i].Waits = false; else { all[i].WasAsked = true; _calls.Add(all[i]); }
        _removed.RemoveAll(r => r.IsFound);
    }
}

/// <summary>LoadingFade_00 (game::ui::UILoadingFadeScreen): asked to close, it lets five animations go first.</summary>
internal sealed class LoadingFadeScreen : Screen
{
    private static readonly uint Pattern = Murmur3.Hash("Sequence_BancChangeFadePattern"), Slow = Murmur3.Hash("LoadingFade"), Black = Murmur3.Hash("BlackFade");
    private readonly Animation[] _ends; private bool _leaves;
    internal LoadingFadeScreen(string name, int? opens, int? closes, IEnumerable<int> ends) : base(name, opens, closes) => _ends = [.. ends.Select(n => new Animation(n))];
    private static uint? How(GameData.GameDataMgr? data) => data != null && data.TryGet(GameData.GameDataType.Enum, Pattern, out uint v) ? v : null;

    /// <summary>0x710128cd38.</summary>
    internal void RequestClose(GameData.GameDataMgr? data) { _leaves = true; var how = How(data); foreach (var a in _ends) if (how == Slow) a.Play(1); else if (how == Black) a.StopAt(a.Size); }
    /// <summary>0x7100e5a480.</summary>
    private protected override void Control(GameData.GameDataMgr? data)
    {
        if (!_leaves || State is ScreenState.Closed or ScreenState.Closing) return;
        var how = How(data); if (how == Black || how == Slow && _ends.All(a => a.Frame == a.Size)) Close();
    }
    private protected override void Animate(float frames) { foreach (var a in _ends) a.Step(frames); }
    internal override IEnumerable<(float Frame, float Speed, bool Enabled)> AnimationsForCheck => base.AnimationsForCheck.Concat(_ends.Select(a => (a.Frame, a.Speed, a.Enabled)));
}

/// <summary>The menus that are loaded (eui::ScreenMgr, and what game::ui::GameUIModule does with them).</summary>
public sealed class Screens(ModuleSystem system)
{
    private static readonly string[] Archives = ["Common", "Title", "Boot"];
    private static readonly string[] Ends = ["TipsOut", "GuideOut", "LogoOut", "StatusOut", "BarOut"];
    private readonly Dictionary<uint, Screen> _screens = []; private readonly Dictionary<string, (int?, int?, LayoutArchive?)> _lengths = []; private readonly List<uint> _unload = [];

    public IReadOnlyCollection<Screen> All => _screens.Values;
    public Screen? this[uint hash] => _screens.GetValueOrDefault(hash);
    public Screen? this[string name] => this[Murmur3.Hash(name)];

    /// <summary>GameUIModule::loadScreen (0x7100ec8714). It is there at once, and closed.</summary>
    public Screen Load(string name)
    {
        if (!_lengths.TryGetValue(name, out var l))
        {
            LayoutArchive? a = null; foreach (string n in Archives) if (system.Resources.LoadLayoutArchive(n) is var x && x.FindLayout(name) != null) { a = x; break; }
            if (a == null) system.StandIns.Report($"menus: the layout of {name} is not in this romfs, so it opens and closes at once");
            _lengths[name] = l = (a?.FindAnimation(name + "_In")?.FrameCount, a?.FindAnimation(name + "_Out")?.FrameCount, a);
        }
        return _screens[Murmur3.Hash(name)] = name == "LoadingFade_00" ? new LoadingFadeScreen(name, l.Item1, l.Item2, Ends.Select(e => l.Item3?.FindAnimation($"{name}_{e}")?.FrameCount ?? 0)) : new Screen(name, l.Item1, l.Item2);
    }
    internal static Screen ForCheck(string name, int[] sizes) => name == "LoadingFade_00" ? new LoadingFadeScreen(name, Size(sizes[0]), Size(sizes[1]), sizes[2..]) : new Screen(name, Size(sizes[0]), Size(sizes[1]));
    private static int? Size(int n) => n < 0 ? null : n;
    /// <summary>GameUIModule::unloadScreen (0x7101145f8c).</summary>
    public void Unload(uint hash) => _screens.Remove(hash);
    /// <summary>requestUnloadScreen (0x71011460b4). False: 16 others are waiting.</summary>
    public bool RequestUnload(uint hash) { if (!_screens.ContainsKey(hash) || _unload.Contains(hash)) return true; if (_unload.Count >= 16) return false; _unload.Add(hash); return true; }
    /// <summary>eui::ScreenMgr::unloadAllScreens (0x71019cd874).</summary>
    public void UnloadAll() => _screens.Clear();

    /// <summary>GameUIModule::calc (0x7100b5e69c): one of those that wait goes, the last one first.</summary>
    internal void CalcUnload() { if (_unload.Count == 0) return; uint h = _unload[^1]; _unload.RemoveAt(_unload.Count - 1); Unload(h); }
    /// <summary>GameUIUpdateModule::calc (0x71009d2428). The exe shares them out between two modules.</summary>
    internal void Update(float frames, GameData.GameDataMgr? data) { foreach (var s in _screens.Values.ToArray()) s.Update(frames, data); }
}
