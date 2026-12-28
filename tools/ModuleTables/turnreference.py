# Runs what game::actor::GameActor of the TotK 1.2.1 exe does when an actor starts over, sleeps, is paused, is asked for something, or begins a frame (frameStartCalc_), on actors made by chance: with other states than
# gameactor.py has, where all is empty. Noted are the calls that components get, what is asked of the engine, and what the actor has afterwards. Usage: turnreference.py <image> <names> <out.gz> <cases> <seed>
import sys, gzip, random, struct, pickle, math
import gameactor as G
from gameactor import *

A = lambda x: BASE + x
O, PRE, INFO, ARG, REASON, MORE = HEAP + 0x1000, HEAP + 0x5000, HEAP + 0x6000, HEAP + 0x9000, HEAP + 0xb000, HEAP + 0x10000
PUSH, ERASE, ERASE_IN, FRAME_START, BIND, SCALE = A(0x8aa77c), A(0x7fc9e0), A(0x7fcaf8), A(0x8a9378), A(0x8266f8), A(0xe4d1f4)
FADE, LOD_CALC, PHYSICS, EQUIPMENT = 0xb0225ef5, 0x248e9a85, 0x992ea573, 0x063b5147
PAUSES = dict(calc=0x9f0b75e7, exceptFar=0x0dd5a812, pouch=0x7bf055fc, builder=0xe2c8d2ec, player=0xb95e7d6d, opening=0xeb7181da, equipment=0x0778e566, reverse=0x4fe69c14)
FAR_JOB, FRAMES, MODEL = 0x710140a1a0, (0x188, 0x190, 0x1a0, 0x710140a1a0), COMP + SIZE + 0x8000      # the job of an actor that is far away, and what the parts of the frame leave behind
KINDS = {0x170: 'reset', 0x178: 'reinitialize', 0x180: 'frameStartCalc', 0x188: 'preCalc', 0x190: 'postCalc', FAR_JOB: 'farJob', 0x1a0: 'frameEndCalc', 0x198: 'postSensor', 0x218: 'onDelete', 0x220: 'onSleep', 0x228: 'onPause', 0x230: 'onCancelPause', 0x238: 'onRequestDelete', 0x240: 'onRequestCancelDelete', 0x248: 'onRequestSleep', 0x250: 'onRequestCancelSleep', 0x258: 'onRequestPause', 0x260: 'onRequestCancelPause'}
# what is only asked of a component, or belongs to one that works by itself
ASKS = ('isCreatedByPouch', 'getEquipmentUserType', '::getProc', '::getProc_', 'getReference', 'isCreatedAsAttachment', 'isCreatedByPlayer', 'isTurnToPreActorOnDelete', 'FUN_71008a9edc', 'FUN_71008ac5b8', 'getModelOnlyLODMode', 'checkActionVerbAttribute', 'getIsFixPostCalcJobInterval', 'FUN_7100e4d0cc')
OWN = ('AttentionSender::', 'AttentionMgr::')

class Turns(Tracer):
    def __init__(s, image, names):
        super().__init__(image, names); s.order = sorted(names); s.said = {}; u = s.u; w = lambda a, v: u.mem_write(a, struct.pack('<Q', v)); mem = lambda a, f: struct.unpack('<' + f, u.mem_read(a, struct.calcsize('<' + f)))
        s.W = lambda a, f, *v: u.mem_write(a, struct.pack('<' + f, *v)); s.R = lambda a, f: mem(a, f)[0]; x = s.x = lambda n: u.reg_read(X[n]); say = s.out_ = lambda t: s.out.append((-1, 0, t))
        def text(a): b = bytes(u.mem_read(mem(a, 'Q')[0], 64)); return b[:b.index(0)].decode()
        def push(): s.masks[x(1) & 0xffffffff] = x(2) & 0xffffffff; s.W(O + 0x440, 'I', s.R(O + 0x440, 'I') | 0x1000); return 1
        def erase(k): 
            if s.masks.pop(k, None) is None: return 0
            s.W(O + 0x440, 'I', s.R(O + 0x440, 'I') | 0x1000); return 1
        def start():        # the engine's part, which has a check of its own (actorexe.py): the masks become the one that counts
            on, mask = s.R(O + 0x440, 'I'), 0; s.W(O + 0x440, 'I', on & ~0x2000)
            if on & 0x3000:
                for v in s.masks.values(): mask |= v
                done = mem(O + 0x4b0, 'B')[0] & 7 or ~mask & 0x3c == 0; s.W(O + 0x3fc, 'I', mask if done else mask & 0xfffffa23)
                if done: s.W(O + 0x440, 'I', on & ~0x3000)
            say('frame'); return 0
        def moved(): f = s.bind; u.mem_write(x(1), struct.pack('<12f', 1, 0, 0, 77.5, 0, 1, 0, 78.5, 0, 0, 1, 79.5)); return s.free
        def bind(): f = s.bind; u.mem_write(x(1), struct.pack('<12f', *f[1][:3], f[0][0], *f[1][3:6], f[0][1], *f[1][6:], f[0][2])); s.W(x(2), '3f', *f[2]); return 1
        # called: what it says and gives. None: it runs
        s.stubs = {PUSH: push, ERASE: lambda: erase(x(1) & 0xffffffff), FRAME_START: start, A(0xe49e1c): lambda: say('ground'), A(0x802dec): lambda: say('visible'), A(0x802df4): lambda: say('visible'), A(0x12ca60c): lambda: say('compound'), A(0xb22298): lambda: say('enable'),
            A(0x7fdb48): lambda: say('asks'), A(0x85a684): lambda: say('emit ' + text(x(1))), A(0xbbc7c0): lambda: say('emit ' + text(x(1))), A(0x1217c84): lambda: say('stop'), A(0x82da10): lambda: say('placement'), A(0xaa3a00): lambda: say('character'), BIND: lambda: (s.m in FRAMES and say('bind %d' % x(2))) or O, SCALE: lambda: say('scale ' + s.words(x(1), 3)),
            A(0x8a9e88): lambda: MORE + 0x7f00, A(0x1407704): lambda: say('hidden'), A(0x13ff90c): lambda: O, A(0x7d3c58): lambda: s.first(1), A(0x750b88): lambda: s.first(2), BASE + 0x5000000 + 0xe8: lambda: bind() if x(0) == COMP + 3 * SIZE else None, A(0xefb6ec): lambda: 0, A(0x81cf2c): lambda: 0, s.v(0x200): lambda: say('turned %d' % (x(1) & 1)), A(0xe48f98): lambda: 0, s.name('phive::ControllerSet::getMtxAndVelocity'): moved}
        s.first = lambda way: int(s.others.get(x(1), (0, 0, 0))[2] == way)      # what runs before what
        s.runs = {A(0x2ad8190), A(0x1063150), A(0x11b92b8), A(0x140771c), A(0x848bec)}
    def v(s, m): return struct.unpack_from('<Q', s.image, ACTOR_VT - BASE + m)[0]
    def name(s, n): return next(a for a, k in s.names.items() if k == n)
    def words(s, a, n): return ','.join('%08x' % v for v in struct.unpack('<%dI' % n, s.u.mem_read(a, 4 * n)))
    def _call(s, u, pc, t, x0):
        if t == ERASE_IN:       # the same as erasePauseMask, written out in frameStartCalc_: the caller sets the bit
            k = s.R(s.x(1), 'I'); u.reg_write(X[0], int(s.masks.pop(k, None) is not None)); return True
        f = s.stubs.get(t)
        if f is not None:
            r = f()
            if not (r is None and t == BASE + 0x5000000 + 0xe8): u.reg_write(X[0], r or 0); return True
        if t in s.runs: return False
        n = s.names.get(t, '')
        if x0 in s.real and '::getProc' in n: return False
        if n.endswith('getReference') and x0 in s.links: u.mem_write(u.reg_read(UC_ARM64_REG_X8), struct.pack('<QQ', s.links[x0], 0)); u.reg_write(X[0], 0); return True
        if n.endswith(('::getProc', '::getProc_')): u.reg_write(X[0], s.links.get(x0, 0)); return True
        if n in s.answers: u.reg_write(X[0], s.answers[n]); return True
        return super()._call(u, pc, t, x0)
    def case(s, m, r):
        u, W = s.u, s.W; p = r.choice([.05, .2, .5]); slots = {c for c in range(SLOTS) if r.random() < p} | {c for c in (3, 10, 13, 22, 25, 31, 36, 40, 43, 57, 60, 69, 80, 121, 131, 136) if r.random() < .4}; slots -= {c for _, c in LOOPED}; c = lambda n: COMP + n * SIZE; has = lambda n: n in slots; bit = lambda q=.5: int(r.random() < q); s.links = {}; s.answers = {}; h = {}
        reason = r.choice([0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12]); state = r.choice([4, 4, 5] if m == 0x180 else [4, 4, 4, 5, 6]); flags = sum(1 << b for b in (0, 3, 7, 8, 9) if r.random() < .15); pre = sum(1 << b for b, q in ((0, .4), (1, .1), (7, .1), (8, .1), (11, .3), (13, .6), (18, .2), (19, .3), (22, .3), (23, .1), (30, .4)) if r.random() < q); judge = sum(1 << b for b in (2, 9, 17) if bit())
        on = sum(1 << b for b, q in ((4, .1), (5, .1), (19, .4), (20, .3), (28, .4), (30, .1), (31, .1)) if r.random() < q); rate, now = r.randrange(6), r.randrange(6); done = r.choice([0, 1, 3, 7, 0xf, 0x20]); ptrs = [int(r.random() < .12) for _ in range(3)]; interval = r.randrange(3)
        simple = bit(); game = simple << 18 | sum(1 << b for b, q in ((0, .35), (2, .3), (3, .3), (5, .6), (6, .1), (7, .1), (10, .4), (28, .3), (29, .2), (30, .4)) if r.random() < q); lod = r.randrange(3); game |= (lod > 0) << 16 | (lod > 1) << 17; fade = bit(.4); bodies = r.randrange(4) if m in (0x180, 0x228, 0x230) and r.random() < .8 else 0; out_ = r.choice([0, 1, 2, 3, 3])
        if m == 0x178: game &= ~0x400       # its body does not wait: reset_ was there before
        s.masks = {}
        if fade: s.masks[FADE] = 2
        if lod: s.masks[LOD_CALC] = 0x101 if lod > 1 else 1
        if game >> 10 & 1: s.masks[PHYSICS] = 0x200
        if bit(.3): s.masks[EQUIPMENT] = 0x51000
        if bit(.4): s.masks[0x1234] = r.choice([4, 0x20, 0x104, 0x3c, 0x10000, 0x1000])
        mask = 0
        for v in s.masks.values(): mask |= v
        if bit(.2): mask ^= r.choice([0x20, 4, 0x100])
        table = {k: int(r.random() < q) for k, q in zip(PAUSES, (.1, .1, .12, .12, .12, .12, .4, .3))}; at, turn = [round(r.uniform(-300, 300), 2) for _ in range(3)], [0.0, 0.0, 1.0, 0.0, 1.0, 0.0, -1.0, 0.0, 0.0]; s.bind = (at, turn, r.choice([[math.nan, 0, 0], [2.0, 2.0, 2.5]]))
        far = r.choice([0, 0, 6, 6, 6, 2, 4]); long_, skips, keeps, fix, every, own = bit(.3), bit(.15), bit(.4), bit(.4), r.randrange(2), r.randrange(2); calc31, calc125, held = bit(.15), bit(.15), bit(); of = {n: bit() for n in (69, 36, 136)}; by = {n: r.choice([None, r.randrange(6)]) for n in (69, 36)}; shot = r.choice([None, r.randrange(6)]); bound, linked, turns, char = bit(), bit(), bit(), bit()
        frame = m in FRAMES; s.free = r.randrange(2); state = 4 if frame else state; jobs = [(int(r.random() < .6), r.randrange(2), r.randrange(3)) for _ in range(4)]; fades = r.choice([0, 0, 1, 2, 3]) if frame else 0; event = int(r.random() < .15); number = r.choice([8, 38, 68, 98, 158, 9]) if frame else 0; worn = r.randrange(2); model = frame and r.random() < .7
        if frame: slots -= {1} | (set() if mask & 3 or m == FAR_JOB else {10}); slots |= {1} if model and (mask & 3 or m == FAR_JOB) else set(); slots |= {22} if r.random() < .6 else set(); slots -= {133} if r.random() < .5 else set(); slots -= {117, 52, 64} if r.random() < .7 else set(); game &= ~(1 << 26); game |= sum(1 << b for b in (6, 13, 14, 15) if r.random() < .25); ptrs = [0, 0, 0]; pre &= ~2; judge &= ~4
        else: game &= 0xffffffff
        if m == 0x190 and not mask & 3 and r.random() < .5: s.masks[LOD_CALC] = s.masks.get(LOD_CALC, 0) | 1; mask |= 1
        if m == 0x190 and not mask & 3: slots -= {0, 3, 69, 73, 124, 127, 136, 162}      # what moves the actor has a check of its own
        phase = r.choice([0xfefe, r.randrange(4) | r.randrange(8) << 8, r.randrange(4) | r.randrange(8) << 8]) if m == 0x180 else 0; near = [(r.choice([4, 4, 4, 4, 5, 6, 1, 2, 7, 9]), bit(), r.randrange(3)) for _ in range(2)]; s.real = set(); s.others = {}
        def setup():
            W(0x424, 'I', phase << 8 | (2 if m == 0x180 else 4))        # frames run as jobs of a stage and a priority, the others while the manager goes through what was asked
            W(O + 0x24, 'II', state, flags); W(O + 0x3fc, 'I', mask); W(O + 0x440, 'I', on); W(O + 0x4b0, 'I', done); W(O + 0x530, 'II', now, rate); W(O + 0x5ac, 'I', game); W(O + 0x5b4, 'I', 7); W(O + 0x5b8, 'I', out_ if m in (0x180, 0x230) else 0); W(O + 0x668, 'I', fade << 21); W(0x154, 'I', 8)
            W(PRE + 0x98, 'I', pre); W(PRE + 0x14, 'I', judge); W(INFO + 0xd0, 'i', -1); [W(PRE + o, 'Q', MORE + 0x3000 if v else 0) for o, v in zip((0x80, 0xe0, 0xe8), ptrs)]; W(MORE + 0x3000, 'Q', HEAP + 0x8000)
            W(s.R(A(0x462f748), 'Q'), 'Q', MORE + 0x7000 if frame else 0)      # the placement is there
            if frame:
                W(O + 0x444, 'I', fades); W(0x58, 'Q', event)
                for i, (runs, shared, every_) in enumerate(jobs): a = MORE + 0x7800 + 0x80 * i; W(O + 0x258 + 8 * i, 'Q', a); W(a + 0x28, 'Q', a + 0x40); W(a + 0x50, 'hBBBB', 5 if runs else -1, every_, 0, 0, shared << 1)
            W(O + 0x130, 'Q', MORE + 0x100); W(MORE + 0x110, 'Q', MORE + 0x200); W(MORE + 0x212, 'B', 77); frame or W(O + 0x260, 'Q', MORE + 0x300); W(MORE + 0x328, 'Q', MORE + 0x400); W(MORE + 0x412, 'B', interval); W(O + 0x51a, 'B', interval); W(REASON, 'I', reason)
            # which kinds of pause there are: +0x10 of the pause info
            n = 64; keys, bits = MORE + 0x600, MORE + 0x800; W(HEAP + 0xa010, 'Q', MORE + 0x500); W(MORE + 0x500, 'QQII', keys, bits, 0, n)
            for i, (k, v) in enumerate(PAUSES.items()):
                x = v % n
                while s.R(keys + 4 * x, 'I'): x = (x + 1) % n
                W(keys + 4 * x, 'I', v); W(bits + x, 'B', 9 * i + 3); b = 9 * i + 3; a = HEAP + 0xa000 + 4 * (b // 32)
                if table[k]: W(a, 'I', s.R(a, 'I') | 1 << b % 32)
            W(O + 0x3f4, 'II', PAUSES['calc'], PAUSES['exceptFar'])
            for i, n in enumerate((69, 36)):        # another actor, by the time of which it goes
                q = c(n); link = q + (0x20 if n == 69 else 0x2f0); other = MORE + 0x1000 + 0x800 * i; there = MORE + 0x480 + 0x80 * i; W(other + 0x24, 'I', near[i][0]); near[i][1] and phase != 0xfefe and W(other + 0x30 + (phase & 0xff) * 0x40 + (phase >> 8) * 8, 'Q', 1); s.real.add(link); s.others[other] = near[i]; W(there + 0x40, 'QI', other, 3); has(n) and W(link + 8, 'QI', there, 3 if by[n] is not None else 0xffffffff); W(other + 0x530, 'I', by[n] or 0)
                if by[n] is not None and has(n): s.links[link] = other
            [W(a, 'i', 0xe00) for a in (0x3d4, 0x3ec, 0x404)]      # where the lists of the manager have their node in a process
            if frame: W(O + 0x2c0, '9f', 1, 0, 0, 0, 1, 0, 0, 0, 1); W(O + 0x2f0, 'I', 0x7fc00000); W(O + 0x2fc, 'I', 0x7fc00000); W(O + 0x10, 'I', number); has(36) and W(c(36) + 0x420, 'I', 4 * worn)
            if has(69): W(c(69) + 0x38, 'I', of[69])
            s.answers['game::component::Attachment::isCreatedByPouch'] = of[36]
            if has(136):
                q = c(136); W(q + 0x20, 'II', 1, 1); W(q + 0x80, 'i', 4); W(q + 0x11c, 'IB', shot or 0, shot is not None); b = MORE + 0x2000; W(b + 0x228, 'Q', b + 0x300); W(b + 0x300 + 8 * 117, 'Q', b if of[136] else 0); s.links[q + 0x70] = b
            if has(3): W(c(3) + 0x78, 'Q', MORE + 0xa100); W(MORE + 0xa140, 'Qi', MORE + 0xa000, 4); W(MORE + 0xa024, 'I', 4); W(c(3) + 0x80, 'i', 4 if bound else -1); s.links.update({c(3) + 0x70: MORE + 0x1000} if bound else {})
            if has(80): W(c(80) + 0xd0, 'i', 4 if linked else -1); s.links.update({c(80) + 0xc0: MORE + 0x1000} if linked else {})
            if has(22): q = c(22); W(q + 0xbc, 'H', far); W(q + 0xb2, 'B', long_ << 3); W(q + 0xb6, 'B', skips << 5); W(q + 0x5c, 'B', keeps << 3); W(q + 0xae, 'B', every); W(q + 0x83, 'B', own); W(q + 0x18, 'Q', MORE + 0x7e00 - 0x150); W(MORE + 0x7e00, 'Q', 1); W(MORE + 0x7f00, 'B', fix)
            s.answers.update({'FUN_71008a9edc': calc31, 'FUN_71008ac5b8': calc125, 'game::component::BSA::getModelOnlyLODMode': 1, 'game::component::Death::isTurnToPreActorOnDelete': turns})
            if has(57): W(c(57) + 0x18, 'Q', O)
            if has(10):
                k = MORE + 0x2800; W(c(10) + 0x20, 'Q', k); W(k + 0x10, 'Q', k + 0x500); W(k + 0x140, 'Q', k + 0x500); W(k + 0x188, 'I', char << 12); W(k + 0x158, 'Q', k + 0x200); W(k + 0x350, 'Q', 1); l = k + 0x400; W(k + 0x160, 'Q', k + 0x5c0); W(k + 0x5d0, 'Q', l); W(l + 0x1c, 'i', 0x10)
                nodes = [l + 0x40 + 0x20 * i for i in range(2)]; W(l + 0x10, 'Q', nodes[0] + 0x10)       # a list of two: body, and the links at +0x10
                for i, a in enumerate(nodes): b = k + 0x600 + 0x100 * i; W(a, 'IIQ', 0, 0, b); W(a + 0x18, 'Q', nodes[1] + 0x10 if i == 0 else l + 8); W(b, 'Q', HEAP + 0x8000); W(b + 0x60, 'QQ', b + 0x1000, (bodies >> i & 1) << 10)
            if has(31): W(c(31) + 0x18, 'Q', O); W(c(31) + 0x160, 'Q', 1 << 62 if held else 1 << 36)
        s.setup = setup; s.m, s.reason = m, reason; s.run(m, mask, 0, slots, flags); f = lambda a, t: s.R(a, t)
        if s.why: return None, s.why
        names = [(('%d:%s' % (a, n)) if a >= 0 else n) for a, _, n in s.out if not n.endswith(ASKS) and (m == 0x198 or not any(o in n for o in OWN)) and not (a == -1 and n in ('frameStartLOD', 'isReady'))]
        if frame and s.R(O + 0x2c, 'I') & 2 and 'asks' not in names: names.append('asks')      # it can also get into the list without the function
        k = MORE + 0x2800; gone = ''.join(str(s.R(k + 0x1600 + 0x100 * i + 0xd4, 'I') & 3) for i in range(2)) if has(10) else '-'
        slot = lambda n, v: '-' if not has(n) else 'n' if v is None else v
        head = 'turn %s slots=%s reason=%d state=%d flags=%x pre=%x judge=%x on=%x game=%x rate=%d,%d done=%x with=%s job=%d mask=%x masks=%s out=%x paused=%s far=%d,%d,%d,%d,%d,%d,%d held=%d,%d,%d of=%d,%d,%d by=%s,%s,%s bind=%s phase=%d,%d near=%s linked=%d turns=%d char=%d bodies=%d' % (KINDS[m], ','.join(map(str, sorted(slots))) or '-', reason, state, flags, pre, judge, on, game, now, rate, done, ''.join(map(str, ptrs)), interval, mask, s.before, out_ if m in (0x180, 0x230) else 0, ','.join(k for k, v in table.items() if v) or '-',
            far, long_, skips, keeps, fix, every, own, calc31, calc125, held, of[69], of[36], of[136], slot(69, by[69]), slot(36, by[36]), slot(136, shot), ','.join('%08x' % v for v in struct.unpack('<6I', struct.pack('<6f', *at, *s.bind[2]))) if bound else '-', phase & 0xff, phase >> 8, ','.join('%d.%d.%d' % v for v in near), linked, turns, char, bodies)
        ends = '' if not frame else ' fades=%d event=%d free=%d id=%d worn=%d jobs=%s' % (fades, event, s.free, number, worn, ','.join('%d.%d.%d' % v for v in jobs))
        # with the bits that other parts own left out: 23 (contacts), 19 and 31 (attention, shadows)
        line = '= on %x game %x pre %x judge %x mask %x masks %s rate %d sleep %d jobs %d %d out %x bodies %s again %d fade %d at %s: %s' % (f(O + 0x440, 'I'), f(O + 0x5ac, 'I') & 0x7f77ffff, f(PRE + 0x98, 'I'), f(PRE + 0x14, 'I'), f(O + 0x3fc, 'I'), ','.join('%x.%x' % v for v in sorted(s.masks.items())) or '-', f(O + 0x530, 'I'), f(MORE + 0x212, 'B'), f(MORE + 0x412, 'B'), f(O + 0x51a, 'B'),
            f(O + 0x5b8, 'I'), gone, s.R(c(80) + 0xb4, 'I') >> 16 & 1 if has(80) else 0, f(O + 0x668, 'I') >> 21 & 1, s.words(O + 0x2b4, 3), '; '.join(names) or '-')
        if frame: line += ' | done %x fades %x every %s off %d model %s' % (f(O + 0x4b0, 'B'), f(O + 0x444, 'I'), ','.join(str(f(MORE + 0x7852 + 0x80 * i, 'B')) for i in range(4)), s.R(c(22) + 0xb0, 'Q') >> 52 & 1 if has(22) else 0, s.words(MODEL + 0x1f8, 12) + ',' + s.words(MODEL + 0x228, 3) if has(1) else '-')
        return head + ends, line
    def begin(s): s.m == FAR_JOB and (s.W(MORE + 0x7f80, 'Q', 0), s.W(MORE + 0x7f98, 'QQ', HEAP + 0x9000, O), s.u.reg_write(X[0], MORE + 0x7f80), s.u.reg_write(X[1], 0)); s.before = ','.join('%x.%x' % v for v in sorted(s.masks.items())) or "-"; s.setup(); s.m in range(0x238, 0x268) and s.u.reg_write(X[1], REASON if s.m == 0x250 else s.reason)

LOOPED = set()
if __name__ == '__main__':
    image = open(sys.argv[1] + '.bin', 'rb').read(); names = pickle.load(open(sys.argv[2], 'rb')); t = Turns(image, names); r = random.Random(int(sys.argv[5])); out = []; bad = {}
    for o, n in LEAF_METHODS.items(): LEAF[t.v(o)] = n
    for i in range(int(sys.argv[4])):
        m = r.choice(list(KINDS) + [0x180] * 6 + list(FRAMES) * 4); h, l = t.case(m, r)
        if h is None: bad[KINDS[m], l] = bad.get((KINDS[m], l), 0) + 1
        else: out += [h, l]
    with gzip.GzipFile(sys.argv[3], 'wb', 9, mtime=0) as z: z.write(('\n'.join(out) + '\n').encode())
    print(len(out) // 2, 'cases, stopped:', bad)
