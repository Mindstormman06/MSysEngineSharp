using System.Globalization;
using MSysEngineSharp.Actors;
using MSysEngineSharp.Frame;

namespace MSysEngineSharp.Game.Actors;

/// <summary>A component of the game's own (slots 23 and up).</summary>
public abstract class GameComponent(ActorBase actor, MSysROMSharp.Actor.ActorComponent? data) : Component(actor, data)
{
    /// <summary>GameActor calls it. A component of the exe has a method of its own for each of these; here they come by name.</summary>
    /// <param name="method">The method of GameActor: preCalc, postCalc, postSensor, frameEndCalc ...</param>
    /// <param name="function">What it calls in the exe. "FUN_..." has no name there, and "v" with a number is that entry of the component's method table.</param>
    /// <param name="arg">The time of the actor's frame. Empty outside of it.</param>
    protected internal virtual void Call(string method, string function, in ActorCalcArg arg) { }
    /// <summary>The same for onRequestDelete, onRequestSleep and the like, which come with the reason, and for onRequestCancelSleep with the place where it begins.</summary>
    protected internal virtual void CallRequest(string method, string function, int reason, ActorStart? start) => Call(method, function, default);
    /// <summary>For the slots 31 (0x71008a9edc) and 125 (0x71008ac5b8): the actor calculates in full although it is far away.</summary>
    protected internal virtual bool KeepsCalculating => false;
    /// <summary>For the slot 31, in onPause (0x7100efb3a4): the bodies stay in the world while the actor is paused.</summary>
    protected internal virtual bool KeepsBodiesInPause => false;
    /// <summary>For the slot 57, Death::isTurnToPreActorOnDelete (0x71011b8c30): the model of the PreActor takes the place of the actor.</summary>
    protected internal virtual bool TurnsToPreActor => false;
    /// <summary>For the slot 69, the link at +0x20, and for 36, the one at +0x2f0: another actor whose time this one goes by.</summary>
    protected internal virtual ActorBase? TimeFrom => null;
    /// <summary>For the slot 136, +0x11c with +0x120: the time that it was given with the shot.</summary>
    protected internal virtual int? TimeRate => null;
    /// <summary>GameActor's isReady asks it.</summary>
    protected internal virtual bool IsReady() => true;
    /// <summary>And isIgnitable, for the slot 36 (0x7100d3730c).</summary>
    protected internal virtual bool IsIgnitable() => true;
    /// <summary>The player carries the actor, or has it in the pouch.</summary>
    protected internal virtual bool IsOfPlayer => false;
    /// <summary>For the slot 36: +0x420 of the attachment is 4. In the pause that leaves the player's equipment out it stands still like an actor with the slot 65.</summary>
    protected internal virtual bool PausesWithEquipment => false;
    /// <summary>For the slot 95: +8 of what it has at +0x1830 and +0x1838, the life there is and the life there can be, are not the same.</summary>
    protected internal virtual bool IsHurt => false;
    /// <summary>For the slot 163, WorldInfo: bit 12 at +0x30. In a simplified frame it is updated once in 30 frames then, and not once in 150.</summary>
    protected internal virtual bool IsUpdatedOften => false;
    /// <summary>For the slot 73, after its call in postCalc (0x710084a08c): +0x20, the place that the actor has from it. Null: none.</summary>
    protected internal virtual Transform? OwnTransform => null;
    /// <summary>For the slot 124, bit 9 at +0x220: the actor sinks into the ground. Null: it does not.</summary>
    protected internal virtual Sinking? Sinks => null;
    /// <summary>For the slot 136, Shootable::postUpdateMatrix (0x710085df50). Yes: it has moved the actor.</summary>
    protected internal virtual bool PostUpdateMatrix(in ActorCalcArg a) => false;
    /// <summary>For the slot 127, bits 7 and 8 at +0x80: the model gets its place even if the actor did not move.</summary>
    protected internal virtual bool PlacesModel => false;
    /// <summary>For the slot 162 (0x710140528c): the model moves by itself, and everything else goes by it.</summary>
    protected internal virtual bool ModelMovesItself => false;
    /// <summary>For the slot 130: what it rides, if its body goes along with that (getRiderType 1, getRidableType 6).</summary>
    protected internal virtual ActorBase? CarriedBy => null;
    /// <summary>For the slot 48: bit 0x3a at +0x20.</summary>
    protected internal virtual bool ReleasesActor => false;
    /// <summary>The same slot, bit 0x38: a paused actor still looks whether its body has ground.</summary>
    protected internal virtual bool ChecksGroundInPause => false;
    /// <summary>For the slot 43 (BSA), of the player: the state at +0x1f0 is 0x3e, by its number at +0x28 or, if that is 0x11c, the one at +0x4c. The body does not wait for the ground then.</summary>
    protected internal virtual bool KeepsBody => false;
    /// <summary>For the slot 38, AttentionSender: +0x70, what the actor can be to the player. GameActor asks for the bits 4, 8, 9 and 52.</summary>
    protected internal virtual ulong AttentionKinds => 0;
    /// <summary>For the slot 161, Weapon: 0x1a8 with 0x23. A weapon that says yes does not count as one.</summary>
    protected internal virtual bool IsWeaponLeftOut => false;
    /// <summary>For the slots 30 and 89: the actor can come back after it was too far away.</summary>
    protected internal virtual bool StaysEnabledWhenFar => false;
    /// <summary>For the slots 25, 96 and 130: actors that are only far together with this one.</summary>
    protected internal virtual IEnumerable<ActorBase> FarDeletePartners => [];
    /// <summary>For the slot 31, AIScheduleRef (0x7100c71e0c): where its schedule has the actor begin, as a place with the sine and cosine of the turn about Y. The place is null if it found none, and then the actor begins at 0. Null: where its PreActor says.</summary>
    protected internal virtual (System.Numerics.Vector3? Position, float Sin, float Cos)? GetStartPlace() => null;
}

/// <summary>How far an actor has sunk into the ground, from +0x178 of the slot 124.</summary>
/// <param name="Length">+0x178: how long it takes.</param>
/// <param name="Left">+0x17c: how much of that is left.</param>
/// <param name="Ground">+0x180: how far it goes down.</param>
/// <param name="Keeps">Bit 10 at +0x220: it does not get slower.</param>
public readonly record struct Sinking(float Length, float Left, float Ground, bool Keeps)
{
    internal float DepthAt(float height)
    {
        float part = Fz.Add(1, -Fz.Div(MathF.Max(Fz.F(Left), 0), Length)), way = Fz.Add(height, -Ground);
        return MathF.Max(Keeps ? Fz.Add(way, Fz.Mul(Length, Fz.Add(part, -1))) : Fz.Mul(part, way), 0);
    }
}

/// <summary>GameModelController (slot 80).</summary>
public abstract class ModelController(ActorBase actor, MSysROMSharp.Actor.ActorComponent? data) : GameComponent(actor, data)
{
    /// <summary>+0xc0: a link to another actor, which is there.</summary>
    protected internal virtual bool HasLinkedActor => false;
    /// <summary>+0xb4, bit 16: the actor is drawn again, or was paused, and has such a link.</summary>
    protected internal virtual void OnDrawnAgain() { }
}

/// <summary>A component by which the actor can be attached to another one: EquipmentBase, Attachment and Shootable (slots 69, 36, 136).</summary>
public abstract class Attachable(ActorBase actor, MSysROMSharp.Actor.ActorComponent? data) : GameComponent(actor, data)
{
    /// <summary>+0x44 bit 1 of an equipment, +0x429 bit 1 of an attachment; for a shot, that the one who shoots stays awake.</summary>
    protected internal virtual bool KeepsActor => false;
    /// <summary>connectAvoidDeleteActorLink and disconnectAvoidDeleteActorLink: the other actor waits with its end.</summary>
    protected internal virtual void HoldActor(bool on) { }
}

/// <summary>A call that a method of GameActor makes.</summary>
/// <param name="Slot">-1: a method of the actor itself.</param>
/// <param name="Function">What is called.</param>
/// <param name="Without">One of these in the pause mask is enough for it to be left out.</param>
/// <param name="Only">One of these has to be in the pause mask. 0: none has to.</param>
/// <param name="Needs">Slots that have to be filled as well.</param>
/// <param name="Empty">Of each of these groups of slots, one has to be empty.</param>
public sealed record GameActorCall(int Slot, string Function, uint Without, uint Only, int[] Needs, int[][] Empty)
{
    internal bool Counts(ActorBase a) => (a.PauseMask & Without) == 0 && (Only == 0 || (a.PauseMask & Only) != 0) && Array.TrueForAll(Needs, s => a.GetComponent(s) != null) && Array.TrueForAll(Empty, any => Array.Exists(any, s => a.GetComponent(s) == null));
}

/// <summary>
/// In which order GameActor calls its components. The table comes from running the exe with components that hold only zeros (tools/ModuleTables/gameactor.py). So calls that depend on what is in a component may be missing,
/// or are made here although the exe would look at the component first.
/// </summary>
public static class GameActorCalls
{
    private static readonly Dictionary<string, List<GameActorCall>> All = Load();
    public static IEnumerable<string> Methods => All.Keys;
    public static IReadOnlyList<GameActorCall> Of(string method) => All.TryGetValue(method, out var l) ? l : [];

    private static Dictionary<string, List<GameActorCall>> Load()
    {
        var all = new Dictionary<string, List<GameActorCall>>(); using var r = new StreamReader(typeof(GameActorCalls).Assembly.GetManifestResourceStream("GameActorCalls-1.2.1.txt")!);
        static int[] Slots(string s) => s == "-" ? [] : [.. s.Split(',').Select(int.Parse)]; static uint Hex(string s) => uint.Parse(s, NumberStyles.HexNumber);
        while (r.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue; var v = line.Split('\t');
            if (!all.TryGetValue(v[0], out var l)) all[v[0]] = l = []; l.Add(new(int.Parse(v[1]), v[3], Hex(v[4]), Hex(v[5]), Slots(v[6]), v[7] == "-" ? [] : [.. v[7].Split(';').Select(Slots)]));
        }
        return all;
    }

    /// <summary>Goes through the calls of a method. What the engine's components get is done by <see cref="GameActor"/> itself, in between.</summary>
    internal struct Walk(GameActor actor, string method, ActorCalcArg arg, int reason = -1, ActorStart? start = null)
    {
        private readonly IReadOnlyList<GameActorCall> _calls = Of(method); private int _at;
        /// <summary>Makes the calls that come before this one.</summary>
        public void Until(int slot, string function)
        {
            int end = _at; while (end < _calls.Count && !(_calls[end].Slot == slot && _calls[end].Function == function)) end++;
            if (end == _calls.Count) throw new InvalidOperationException($"{method}: no call of {function} from {_at} on"); Run(end); _at++;
        }
        /// <summary>The same, but this one is still to come.</summary>
        public void Before(int slot, string function) { Until(slot, function); _at--; }
        /// <summary>Leaves out all that comes before this one, and it as well.</summary>
        public void Skip(int slot, string function) { while (_at < _calls.Count && !(_calls[_at].Slot == slot && _calls[_at].Function == function)) _at++; _at++; }
        public void Rest() => Run(_calls.Count);
        // what it rides: CarriedBy says that
        private void Run(int end) { for (; _at < end; _at++) { var c = _calls[_at]; if (c.Function != "game::component::Rider::getRidableActor" && c.Slot >= ComponentSlots.FirstOfGame && c.Counts(actor) && actor.GetComponent(c.Slot) is GameComponent g) { if (reason < 0) g.Call(method, c.Function, arg); else g.CallRequest(method, c.Function, reason, start); } } }
    }
}
