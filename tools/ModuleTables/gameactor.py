"""Which components GameActor calls in each of its methods, in which order, and which bits of the pause mask leave a call out.

The exe's own methods run on an actor whose 167 component slots are all filled with empty (zeroed) components. A call whose first argument is a component is noted and not carried out.
What a method only does if a component says something else than zero, or if other actors are there, does not show. Usage: gameactor.py <image> <out file>"""
import struct, sys, pickle, difflib
from unicorn import *
from unicorn.arm64_const import *

BASE, ACTOR_VT, SLOTS = 0x7100000000, 0x71042eba20, 167
X = [UC_ARM64_REG_X0 + i for i in range(29)] + [UC_ARM64_REG_X29, UC_ARM64_REG_X30]
HEAP, COMP, STACK, END, SIZE = 0x200000000, 0x300000000, 0x400000000, 0x500000000, 0x20000
METHODS = {0x58: 'finishInitialization', 0x70: 'onFinalize', 0x80: 'onReset', 0x170: 'reset', 0x178: 'reinitialize', 0x180: 'frameStartCalc', 0x188: 'preCalc', 0x190: 'postCalc', 0x198: 'postSensor', 0x1a0: 'frameEndCalc', 0x1a8: 'sleepCalc', 0x1b0: 'makeupCalc',
           0x1c0: 'frameStartLOD', 0x1f0: 'leaveAI', 0x1f8: 'requestDraw', 0x208: 'isReady', 0x210: 'isIgnitable', 0x218: 'onDelete', 0x220: 'onSleep', 0x228: 'onPause', 0x230: 'onCancelPause', 0x238: 'onRequestDelete', 0x240: 'onRequestCancelDelete', 0x248: 'onRequestSleep',
           0x250: 'onRequestCancelSleep', 0x258: 'onRequestPause', 0x260: 'onRequestCancelPause'}

class Tracer:
    def __init__(s, image, names):
        s.image, s.names = image, names; s.tells = False; s.u = u = Uc(UC_ARCH_ARM64, UC_MODE_ARM); u.mem_map(BASE, len(image) + 0xfff & ~0xfff); u.mem_write(BASE, image)
        for a, n in ((0, 0x100000), (HEAP, 0x1000000), (COMP - 0x10000, SLOTS * SIZE + 0x10000), (STACK, 0x200000), (END, 0x1000)): u.mem_map(a, n + 0xffff & ~0xffff)
        u.reg_write(UC_ARM64_REG_CPACR_EL1, 3 << 20); u.hook_add(UC_HOOK_CODE, s._code); u.hook_add(UC_HOOK_MEM_UNMAPPED, s._unmapped)
    def q(s, a): return struct.unpack('<Q', s.u.mem_read(a, 8))[0]
    def _unmapped(s, u, kind, a, n, v, d):
        page = a & ~0xffff
        try: u.mem_map(page, 0x10000)
        except UcError: return False
        s.extra.append(page); return True
    def _code(s, u, pc, n, d):
        s.steps += 1
        if s.steps > 40000: s.why = 'too long'; u.emu_stop(); return
        w = struct.unpack('<I', u.mem_read(pc, 4))[0]; x0 = u.reg_read(X[0])
        if w >> 26 == 0b100101: t = pc + ((w & 0x3ffffff ^ 0x2000000) - 0x2000000) * 4
        elif w & 0xfffffc1f == 0xd63f0000: t = u.reg_read(X[w >> 5 & 31])
        elif w >> 26 == 0b000101:       # a jump to the start of another function is a call as well
            t = pc + ((w & 0x3ffffff ^ 0x2000000) - 0x2000000) * 4
            if t not in s.names or s.start <= t < s.stop: return
            if s._call(u, pc, t, x0): u.reg_write(UC_ARM64_REG_PC, u.reg_read(X[30]))
            return
        else: return
        if s._call(u, pc, t, x0): u.reg_write(UC_ARM64_REG_PC, pc + 4)
    def _call(s, u, pc, t, x0):
        if s.still:
            if t == MOVE:       # that one has a check of its own (actorexe.py); here nothing moves
                f = struct.unpack('<9f', u.mem_read(x0 + 0x2c0, 36)); p = struct.unpack('<3f', u.mem_read(x0 + 0x2b4, 12)); u.mem_write(u.reg_read(X[1]), struct.pack('<12f', *f[:3], p[0], *f[3:6], p[1], *f[6:], p[2])); u.reg_write(X[0], 0); return True
            if t == WITHIN and not s.tells: s.out.append((73, 0x20, s.names[t])); s.when.append('-'); u.reg_write(X[0], 1); return True
        if s.tells:
            if t in STEPS: return False
            f0, f1 = struct.unpack('<ff', b''.join(struct.pack('<I', u.reg_read(r) & 0xffffffff) for r in (UC_ARM64_REG_S0, UC_ARM64_REG_S1))); w = lambda n: str(u.reg_read(X[n]) & 1); at = lambda a: struct.unpack('<f', u.mem_read(a, 4))[0]; place = lambda a, none: none if at(a) != at(a) else PLACE.get(at(a + 12), '?')
            if t == AI_CALC: s.told.append(('ev' if x0 == EVENT else 'ai%d' % ((x0 - AIS - 0x9000) >> 8)) + when(f1, f0)); u.reg_write(X[0], 0); return True
            # seconds and frames, then: calculates, only drawing, cloth waits, not posed, rough, commits; where from (the actor, its model, what it rides), and whether the own place comes along
            if t in (UPDATE_BODY, UPDATE_SENSOR) or x0 == CONTROLS:
                a = u.reg_read(X[1]) - (12 if t == UPDATE_SENSOR else 0); b = u.mem_read(a, 0x80); s.told.append(('matrix' if t == UPDATE_BODY else 'sensor' if t == UPDATE_SENSOR else 'controller') + when(at(a), at(a + 4)) + ''.join(map(str, b[0x79:0x7e])) + '-' + place(a + 12, '?') + place(a + 0x3c, '0')); u.reg_write(X[0], 0); return True
            if t == CALC_GRAPHICS: s.told.append('graphics' + when(f0, f1) + w(1) + w(3) + '0' + w(7) + w(4) + w(5) + place(u.reg_read(X[2]), 'a') + place(u.reg_read(X[6]), '0')); u.reg_write(X[0], 0); return True
            if t == CONTROLLER: s.told.append('controller' + when(f0, f1) + w(5) + w(2) + '00' + w(3) + '-' + place(u.reg_read(X[1]), 'a') + place(u.reg_read(X[4]), '0')); u.reg_write(X[0], 0); return True
            if t == SENSOR: s.told.append('sensor' + when(f0, f1) + '1' + w(2) + '00' + w(3) + '-' + place(u.reg_read(X[1]), 'a') + place(u.reg_read(X[4]), '0')); u.reg_write(X[0], 0); return True
            if t == GRAPHICS: s.told.append('matrix' + when(f0, f1) + w(6) + w(2) + w(4) + '0' + w(3) + '-' + place(u.reg_read(X[1]), 'a') + place(u.reg_read(X[5]), '0')); u.reg_write(X[0], 0); return True
            if x0 == RIDE: return False
            if s.rides and t in RIDING: u.reg_write(X[0], RIDING[t]); return True
        if x0 == s.actor and BASE <= t < BASE + 0x3000000:
            v = LEAF.get(t)
            if v is None: return False
            s.out.append((-1, 0, v)); s.when.append('-'); u.reg_write(X[0], s.answer); return True
        if s.names.get(t, '').endswith('LinkBase::getReference'): u.mem_write(u.reg_read(UC_ARM64_REG_X8), bytes(16))         # there is nobody
        if COMP - 8 <= x0 < COMP + SLOTS * SIZE - 8:       # a component can have a second class before it, at -8
            slot, off = divmod(x0 - COMP + 8, SIZE); off -= 8; name = 'v%x' % (t - BASE - 0x5000000) if t >= BASE + 0x5000000 else s.names.get(t, '%x' % t); s.out.append((slot, off & 0xffffffff, name)); s.when.append('-' if t in TIMELESS else s._when()); u.reg_write(X[0], x0 + 0x8000 if slot == 1 and name == 've8' else s.answer); u.reg_write(UC_ARM64_REG_S0, 0); return True
        u.reg_write(X[0], 0); u.reg_write(UC_ARM64_REG_S0, 0); return True
    # which time a call gets: that of the frame (r), or the system's, which things of the pouch have (s)
    def _when(s):
        x = s.u.reg_read(X[1])
        if HEAP <= x < HEAP + 0x40000 or STACK <= x < STACK + 0x200000: p, q = struct.unpack('<ff', s.u.mem_read(x, 8)); return next((w[0] for w in (when(p, q), when(q, p)) if w in ('rr', 'ss')), '-')
        return '-'
    def run(s, method, mask=0, answer=0, slots=None, flags=0, turn=(0, 0, 0), tells=False, game=0, rides=False, event=0, still=False):
        u = s.u; s.extra = []; s.when = []; s.rides = rides; s.still = still; s.out = []; s.steps = 0; s.why = None; s.answer = answer; u.mem_write(0, bytes(0x100000)); u.mem_write(HEAP, bytes(0x40000)); u.mem_write(COMP - 0x10000, bytes(0x10000)); u.mem_write(COMP, bytes(SLOTS * SIZE)); u.mem_write(BASE, s.image[0x4600000:0x4600000]); s._data()
        s.actor = o = HEAP + 0x1000; arr = HEAP + 0x3000; pre = HEAP + 0x5000; info = HEAP + 0x6000; vt = HEAP + 0x8000
        u.mem_write(o, s.image[0:0]); u.mem_write(o, struct.pack('<Q', ACTOR_VT)); u.mem_write(o + 0x24, struct.pack('<II', 4, flags)); u.mem_write(o + 0x3fc, struct.pack('<I', mask)); u.mem_write(o + 0x220, struct.pack('<QQ', SLOTS, arr)); u.mem_write(o + 0x370, struct.pack('<Q', pre)); u.mem_write(pre + 0x18, struct.pack('<Q', info))
        u.mem_write(o + 0x280, struct.pack('<f', 1)); u.mem_write(vt, b''.join(struct.pack('<Q', BASE + 0x5000000 + 8 * i) for i in range(0x200)))
        for i in range(SLOTS):
            if slots is None or i in slots: u.mem_write(arr + 8 * i, struct.pack('<Q', COMP + i * SIZE)); u.mem_write(COMP + i * SIZE - 8, struct.pack('<QQ', vt, vt)); u.mem_write(COMP + i * SIZE + 0x10, struct.pack('<Q', o))
        # the number of the frame, the number of the actor, and that WorldInfo is updated more often: what is done only now and then in a simplified frame
        u.mem_write(0x154, struct.pack('<I', turn[0])); u.mem_write(o + 0x10, struct.pack('<I', turn[1])); u.mem_write(o + 0x5b4, struct.pack('<I', turn[0])); u.mem_write(COMP + 163 * SIZE + 0x30, struct.pack('<I', turn[2] << 12)); c = COMP + 8 * SIZE; u.mem_write(c + 0x18, struct.pack('<Q', c + 0x9000)); u.mem_write(c + 0x9018, struct.pack('<Q', c + 0x8000))
        u.mem_write(o + 0x5ac, struct.pack('<I', game)); u.mem_write(VFR, struct.pack('<Q', HEAP + 0xc000)); u.mem_write(HEAP + 0xc008, struct.pack('<ff', *SYSTEM[::-1])); u.mem_write(EVENTS, bytes(8))
        s.tells = tells; s.told = []
        if tells:       # four controllers of AIs for the parts of the frame (0 pre, 1 post, 3 after the matrix, 2 after the sensors), and a body
            u.mem_write(AIS + 0x10, struct.pack('<4I', 0, 1, 3, 2)); u.mem_write(AIS + 0x28, struct.pack('<Q', AIS + 0x8800)); u.mem_write(AIS + 0x8800, struct.pack('<QQ4Q', 4, AIS + 0x8810, *[AIS + 0x8a00 + 0x100 * i for i in range(4)]))
            for i in range(4): u.mem_write(AIS + 0x8a18 + 0x100 * i, struct.pack('<Q', AIS + 0x9000 + 0x100 * i))
            b = COMP + 10 * SIZE; u.mem_write(b + 0x20, struct.pack('<Q', b + 0x9000)); u.mem_write(b + 0x38, struct.pack('<Q', o)); u.mem_write(b + 0x9160, struct.pack('<Q', b + 0xa000)); u.mem_write(b + 0xa010, struct.pack('<Q', b + 0xb000)); u.mem_write(b + 0x9128, struct.pack('<Q', CONTROLS)); u.mem_write(CONTROLS, struct.pack('<Q', vt))
            u.mem_write(COMP + 73 * SIZE + 0x2c, struct.pack('<f', 3))
            # the event that it plays in, in one of the parts of the frame, what it rides, and three places that can be told apart
            e = COMP + 18 * SIZE; u.mem_write(e + 0x48, struct.pack('<QQQ', EVENT, 1, 1)); u.mem_write(e + 0x84, bytes([2, 0, event])); u.mem_write(EVENTS, struct.pack('<Q', HEAP + 0xd000)); u.mem_write(HEAP + 0xd058, struct.pack('<Q', 1))
            u.mem_write(RIDE + 0x228, struct.pack('<Q', RIDE + 0x1000)); u.mem_write(RIDE + 0x1408, struct.pack('<Q', RIDE + 0x2000)); u.mem_write(RIDE + 0x24, struct.pack('<I', 4))
            for a, v in ((o + 0x2b4, 5), (COMP + SIZE + 0x8204, 7), (RIDE + 0x2b4, 9)): u.mem_write(a, struct.pack('<f', v))
        arg = HEAP + 0x9000; u.mem_write(arg, struct.pack('<ffQQ', 1 / 30, 1, HEAP + 0xa000, 0)); u.mem_write(HEAP + 0xb000, bytes(0x100))
        t = method if method >= BASE else struct.unpack_from('<Q', s.image, ACTOR_VT - BASE + method)[0]; order = sorted(s.names); import bisect; s.start = t; s.stop = order[bisect.bisect_right(order, t)]
        for r in X[1:29]: u.reg_write(r, 0)
        u.reg_write(X[0], o); u.reg_write(X[1], arg if method in range(0x180, 0x1c8) else HEAP + 0xb000); u.reg_write(X[30], END); u.reg_write(UC_ARM64_REG_SP, STACK + 0x100000); u.reg_write(UC_ARM64_REG_TPIDRRO_EL0, HEAP + 0x20000)
        if hasattr(s, 'begin'): s.begin()        # turnreference.py makes an actor that is not empty
        try: u.emu_start(t, END)
        except UcError as e: s.why = '%s at %x' % (e, u.reg_read(UC_ARM64_REG_PC))
        for a in s.extra: u.mem_unmap(a, 0x10000)
        return list(s.out)
    def _data(s): s.u.mem_write(BASE + 0x4600000, s.image[0x4600000:0x4640000])

LEAF = {}
SYSTEM = (.05, 1.5); VFR, EVENTS, RIDE, EVENT = 0x7104725bb8, 0x71047258c8, HEAP + 0x20000, COMP + 18 * SIZE + 0x9000; CONTROLS = COMP + 10 * SIZE + 0xc000; PLACE = {5: 'a', 7: 'm', 9: 'c', 3: 'o'}
UPDATE_SENSOR, CALC_GRAPHICS, CONTROLLER, SENSOR, GRAPHICS, MOVE, WITHIN = 0x7100812e24, 0x7100639c98, 0x7100843160, 0x710140506c, 0x710089822c, 0x7100823fd8, 0x7100837ecc; RIDING = {0x7100822f3c: RIDE, 0x7100c504d0: 1, 0x7101370680: 6}      # getRidableActor, getRiderType, getRidableType
TIMELESS = {0x71009de72c, 0x7100652210, 0x7100661c7c, 0x71009dd938, 0x71009def88, 0x7100666e24, 0x710083066c, 0x7100f25514}       # these take no time: what is left in the register is of the call before
def when(seconds, frames): return ''.join('r' if abs(v - r) < 1e-6 else 's' if abs(v - s) < 1e-6 else '-' for v, r, s in ((seconds, 1 / 30, SYSTEM[0]), (frames, 1, SYSTEM[1])))
AIS, AI_CALC, UPDATE_BODY, STEPS = COMP + 9 * SIZE, 0x71007ddab8, 0x71008983c8, {0x7102455dd0, 0x71014049bc, 0x7102455e10, 0x7102455e50}      # ai::AIControllerActor::calc, what PhysicsComponent::updateGraphicsMatrix does, and the actor's own four steps
LEAF_METHODS = {0x1c8: 'preCalcAI', 0x1d0: 'postCalcAI', 0x1d8: 'postSensorCalcAI', 0x1e0: 'frameEndCalcAI', 0x1e8: 'afterAnimation', 0x2a0: 'fix', 0x1c0: 'frameStartLOD', 0x118: 'getDeleteReason', 0x2b8: 'updateFarDeleteGroup', 0x2b0: 'isFarDelete', 0x128: 'wantsSleep'}

def merge(t, m, mask=0, answer=0, slots=None):
    """All calls. A component whose empty lists make the exe go round for ever is left out from there on."""
    slots = set(range(SLOTS)) if slots is None else set(slots); r = t.run(m, mask, answer, slots)
    while t.why == 'too long':
        at = next(x[0] for x in reversed(r) if x[0] >= 0) if r else None; bad = None
        for c in ([at] if at is not None else []) + sorted(slots):
            u = t.run(m, mask, answer, slots - {c})
            if t.why != 'too long': bad = c; break
        if bad is None: return r, 'too long'
        n = len([x for x in r if x[0] != bad]); slots -= {bad}; LOOPS.add((METHODS[m], bad)); r = r + u[n:]
    return r, t.why
# What only shows when two slots are empty at once, read from the exe: method, call, slots that have to be filled, slots of which all have to be empty, and after which call it comes with which bits it is left out (None: at the start; a number: this one of the calls that are there already).
PAIRS = [('postCalc', (1, 0, 've8'), (), (), 0), ('postCalc', (1, 0, 've8'), (10, 73), (), 1), ('onPause', (40, 0, 'game::component::BattlePresentation::clearBattlePresentation'), (), (31, 131), ((57, 'v80'), 0)), ('onCancelPause', (40, 0, 'FUN_71013ff9e8'), (), (31, 131), None), ('requestDraw', (1, 0, 've8'), (), (29, 147), None),
         ('frameStartCalc', (69, 0, 'game::component::EquipmentBase::isCreatedByPouch'), (), (117, 118), 'end'), ('frameStartCalc', (36, 0, 'game::component::Attachment::getEquipmentUserType'), (), (117, 118), 'end'), ('frameStartCalc', (36, 0, 'game::component::Attachment::isCreatedByPouch'), (), (117, 118), 'end'),
         ('preCalc', (130, 0, 'game::component::Rider::getRidableActor'), (10,), (73,), 'instead')] + [('postCalc', (130, 0, 'game::component::Rider::getRidableActor'), (10,), (73,), x) for x in ('instead', ((10, 'engine::component::PhysicsComponent::updateCharacterController'), 0xc4), ((3, 'shaft::baseproc::BaseProcLinkBase::getProc_'), 0))]
LOOPS, ALL_LOOPS = set(), set()
ASKS = {'isReady', 'isIgnitable'}      # here an answer of 0 ends it, so all of them say yes

if __name__ == '__main__':
    import random, gzip
    image = open(sys.argv[1] + '.bin', 'rb').read(); names = pickle.load(open(sys.argv[2], 'rb')); t = Tracer(image, names)
    for o, n in LEAF_METHODS.items(): LEAF[struct.unpack_from('<Q', image, ACTOR_VT - BASE + o)[0]] = n
    out = ['# game::actor::GameActor of the 1.2.1 exe: what each of its methods calls, in order, with empty components in all slots (tools/ModuleTables/gameactor.py).',
           '# method, slot (-1: the actor itself), offset in the component, function (v and a number: the entry of its method table), bits of the pause mask of which one is enough to leave it out, bits of which one has to be set, slots that have to be filled as well, slots of which one has to be empty (with ; between them: all)']
    everyone = set(range(SLOTS))
    for m, name in METHODS.items():
        ans = int(name in ASKS); LOOPS.clear(); full, why = merge(t, m, 0, ans); bad = {c for _, c in LOOPS}; ALL_LOOPS.update(LOOPS); assert why in (None, 'too long'), (name, why)
        rows = [[x, set(), set(), 0, 0] for x in full]      # what, needs, not with, bits that stop it, bits that make it
        for c in sorted(everyone - bad):        # without one of them
            want = [w for w in rows if w[0][0] != c and w[0][0] not in bad and not w[2]]; got = t.run(m, 0, ans, everyone - bad - {c})
            for tag, a, b, e, f in difflib.SequenceMatcher(None, [w[0] for w in want], got, False).get_opcodes():
                if tag in ('delete', 'replace'):
                    for w in want[a:b]: w[1].add(c)
                if tag in ('insert', 'replace'):
                    at = next((k for k, w in enumerate(rows) if a and w is want[a - 1]), -1) + 1
                    for x in got[e:f]:
                        old = next((w for w in rows if w[2] and w[0] == x), None)
                        if old: old[2].add(c)
                        else: rows.insert(at, [x, set(), {c}, 0, 0]); at += 1
        for b in range(0 if name == 'makeupCalc' else 2, 21):        # the bits 0 and 1 make a simplified frame, which is written out in GameActor
            r = t.run(m, 1 << b, ans, everyone - bad)
            for c in bad: r += [x for x in t.run(m, 1 << b, ans, {c}) if x[0] == c]
            have = [w for w in rows if not w[2] and not w[4] and w[0][0] not in bad]; plain = [x for x in r if x[0] not in bad]; new = []
            for tag, a, b1, e, f in difflib.SequenceMatcher(None, [w[0] for w in have], plain, False).get_opcodes():
                if tag in ('delete', 'replace'):
                    for w in have[a:b1]: w[3] |= 1 << b
                if tag in ('insert', 'replace'): new.append((have[a - 1] if a else None, plain[e:f]))
            for w in rows:
                if w[2] and w[0] not in t.run(m, 1 << b, ans, everyone - bad - w[2]) or w[0][0] in bad and w[0] not in r: w[3] |= 1 << b
            for before, calls in new:       # only while it is paused
                at = next((k for k, w in enumerate(rows) if w is before), -1) + 1
                for x in calls:
                    old = next((w for w in rows if w[4] and w[0] == x), None)
                    if old: old[4] |= 1 << b
                    else: rows.insert(at, [x, set(), set(), 0, 1 << b]); at += 1
        for w in rows:          # what only a bit of the mask brings about can be left out for another one
            if w[4] and w[0][0] not in bad:
                for b in range(0 if name == 'makeupCalc' else 2, 21):
                    if not w[4] >> b & 1 and all(w[0] not in t.run(m, 1 << b | 1 << o, ans, everyone - bad - w[2]) for o in range(21) if w[4] >> o & 1): w[3] |= 1 << b
        for k, x, need, empty, place in PAIRS:
            if k != name: continue
            row = [x, set(need), empty, place[1] if isinstance(place, tuple) else 0, 0]
            if isinstance(place, int): rows[[i for i, w in enumerate(rows) if w[0] == x][place]] = [x, set(need), set(), 0, 0]
            elif place == 'instead': rows[next(i for i, w in enumerate(rows) if w[0] == x)] = row
            elif place == 'end': rows.append(row)
            else: rows.insert(0 if place is None else next(i for i, w in enumerate(rows) if (w[0][0], w[0][2]) == place[0]) + 1, row)
        for x, need, without, bits, only in rows: out.append('%s\t%d\t%x\t%s\t%x\t%x\t%s\t%s' % (name, *x, bits, only, ','.join(map(str, sorted(need))) or '-', (';' if isinstance(without, tuple) else ',').join(map(str, sorted(without))) or '-'))
        print(name, len(rows), bad, sum(bool(w[1]) for w in rows), sum(bool(w[2]) for w in rows), sum(bool(w[4]) for w in rows))
    open(sys.argv[3], 'w', encoding='utf8', newline='\n').write('\n'.join(out) + '\n'); print(len(out) - 2, 'calls,', sorted(ALL_LOOPS))
    FRAME = {'frameStartCalc', 'preCalc', 'postCalc', 'postSensor', 'frameEndCalc', 'makeupCalc'}; r = random.Random(1); bad = {c for _, c in ALL_LOOPS}; ref = []
    for i in range(int(sys.argv[5])):
        m = r.choice(list(METHODS) + [m for m in METHODS if METHODS[m] in FRAME]); p = r.choice([.05, .3, .7, 1]); slots = {c for c in range(SLOTS) if r.random() < p} - bad; slots |= {1} & {1 if 73 in slots else 0} | ({1, 8, 9, 10, 18} if r.random() < .5 else set()); mask = r.choice([0, 0, sum(1 << b for b in range(2, 21) if r.random() < r.choice([.1, .3]))])
        simple = r.choice([0, 0, 0, 1, 2, 3]) if METHODS[m] in FRAME else 0; mask |= simple; turn = (r.choice([0, 30, 60, 77, 150, 300, r.randrange(1000)]), r.choice([0, 0, 17, 30, r.randrange(1000)]), r.randrange(2)) if simple else (0, 0, 0)
        # of the pouch or not, a model that has a place, paused, paused with its picture, a model that was updated, and no AI
        game = sum(1 << b for b in (0, 5, 6, 7, 8, 25) if r.random() < (.08 if b in (6, 7) else .4)) if METHODS[m] in FRAME else 0
        c = t.run(m, mask, int(METHODS[m] in ASKS), slots, 0, turn, False, game, still=METHODS[m] in FRAME); assert t.why is None, (METHODS[m], t.why, slots); time = ''.join(t.when)
        told = '-'; rides, event = r.random() < .3, r.randrange(4)
        if METHODS[m] in FRAME: t.run(m, mask, 0, slots, 0, turn, True, game, rides, event, True); assert t.why is None, (METHODS[m], t.why, slots); told = ' '.join(t.told) or '-'
        ref.append('%s\t%x\t%s\t%s' % (METHODS[m], mask, ','.join(map(str, sorted(slots))), ' '.join('%d:%x:%s' % x for x in c)) + '\t%d %d %d\t%s\t%x %d %d\t%s' % (*turn, told, game, rides, event, time or '-'))
    with gzip.open(sys.argv[4], 'wt', encoding='utf8', newline='\n', compresslevel=9) as z: z.write('\n'.join(ref) + '\n')
    print(len(ref), 'cases')
