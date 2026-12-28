# Runs single methods of game::actor::GameActor of the TotK 1.2.1 exe on actors made by chance: whether its body waits for the ground (updatePhysicsPause), what it does while it is asleep (sleepCalc_), whether it is ready
# (isReady_), whether it can begin (isIgnitable_), what its map says once it is made (prepare), and how it leaves its place in the map (updateUserState). Made up is what components, the placement and the maps answer. Usage: rulereference.py <image> <out.gz> <cases> <seed>
import sys, gzip, random, math
from beginreference import *
import beginreference as BR

A = lambda x: 0x7100000000 + x
GROUND, ASLEEP, READY, START, PREPARE, LEAVE = A(0xe49e1c), A(0xaecbf4), A(0xd3762c), A(0xd36898), A(0x1408288), A(0x1406cf8)
SCENE_NOW, STATUS, FORCE, OPTION, CARRIER, PUSH, ERASE = A(0xcdc904), A(0x826de0), A(0x8ae878), A(0x85c520), A(0x84e8f4), A(0x8aa77c), A(0x7fc9e0)
UPDATE, WORLD, BODIES, BODIES_ASK, OWN_PLACE, SHOT, ALONE, TIED, MOTION = A(0x82133c), A(0x823060), A(0x8983c8), A(0x8236d0), A(0x84a08c), A(0x85df50), A(0x140528c), A(0x82da10), A(0x8250f8)
CANCEL, WATCHED, SAFE, PROC, CULLING, TO_LIST, HOLD, SETTING, SETTING_ON, NO_SETTING, HANDLE = A(0xaedc50), A(0xaee2bc), A(0x74adbc), A(0x74ad6c), A(0xaed5f0), A(0x7fdb48), A(0x14043a0), A(0x1404244), A(0x1404318), A(0x8f323c), A(0x83b064)
SLEEP, POUCH_E, USER_A, POUCH_A, REFERENCE_2, IGNITABLE = A(0x83ac04), A(0x8a8eec), A(0x8a9a9c), A(0x8a912c), A(0x6cb510), A(0xd3730c)
ASKED = {A(0xd37ec8): 137, A(0xd3876c): 35, A(0xd37ae4): 25, A(0xd38af0): 64, A(0xd38664): 160, A(0xd38128): 105, A(0xcdb09c): 70, A(0xd37de4): 130, A(0xd384b4): 56}
G_ACTORS, G_WATCH, G_THREAD, G_SHOOTER, G_BANC, G_WORLD, G_TIME, G_LOADER, G_PAUSE = (A(0x4630000 + x) for x in (-0x1c08, -0xfc0, -0x2120, 0xa10, -0x320, -0x1fc8, 0x1230, -0x1040, 0x12a0))
PAUSES = dict(calc=0x9f0b75e7, exceptFar=0x5de8c4a1, pouch=0x7bf055fc, builder=0xe2c8d2ec, player=0xb95e7d6d, opening=0xeb7181da, equipment=0x0778e566)
words = lambda *v: ' '.join('%08x' % x for x in struct.unpack('<%dI' % len(v), struct.pack('<%df' % len(v), *v)))
NAN = float('nan')

WANTS, FAR, DISABLE, JUDGE_NOW, IN_VIEW, STAND_IN, IN_RANGE = A(0x7ece00), A(0x1408c8c), A(0x126fbcc), A(0x7ecfd0), A(0x1408510), A(0xb223c4), A(0xa17ba4)

def turn(r):
    k = r.randrange(5)
    if k == 0: return [1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0]
    a, b, c = (r.uniform(-3.2, 3.2) for _ in range(3)) if k > 1 else (0.0, r.uniform(-3.2, 3.2), 0.0); x, y, z, X, Y, Z = math.cos(a), math.cos(b), math.cos(c), math.sin(a), math.sin(b), math.sin(c)
    return [y * z, X * Y * z - x * Z, x * Y * z + X * Z, y * Z, X * Y * Z + x * z, x * Y * Z - X * z, -Y, X * y, x * y]
spot = lambda r, n=300: [round(r.uniform(-n, n), 3) for _ in range(3)]

class RuleExe(BeginExe):
    def __init__(s):
        super().__init__(); u = s.u; s.said = []; s.woken = 0; say = lambda *a: s.said.append(' '.join(map(str, a)))
        def stub(a, f): u.mem_write(a, RETURN); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
        def scene(): s.ret(s.scene)
        stub(SCENE_NOW, scene); stub(STATUS, lambda: (say('ground?'), s.ret(s.status))); stub(FORCE, lambda: (say('moves', s.x(2) & 1, words(*s.m34(s.x(1)))), s.ret(0))); stub(OPTION, lambda: say('model', s.x(1) & 1)); stub(CARRIER, lambda: s.ret(s.carrier))
        def mask(on): o, k, b = s.x(0), s.x(1) & 0xffffffff, s.x(2) & 0xffffffff; assert k == 0x992ea573; say('push %x' % b if on else 'erase')
        stub(PUSH, lambda: mask(1)); stub(ERASE, lambda: mask(0))
        stub(CANCEL, lambda: say('wake %x %x' % (s.x(1) & 0xffffffff, u.mem_read(s.x(2) + 0x48, 1)[0]), *([words(*struct.unpack('<12f', u.mem_read(s.x(2), 48)))] if u.mem_read(s.x(2) + 0x48, 1)[0] == 3 else [])))
        stub(WATCHED, lambda: (say('watched?', words(*s.f32(1))), s.ret(s.watched))); stub(SAFE, lambda: s.ret(1)); stub(PROC, lambda: s.ret(s.links.get(s.x(0), 0))); stub(CULLING, lambda: say('culling', s.x(1) & 1)); stub(TO_LIST, lambda: say('asks')); stub(HOLD, lambda: say('holds')); stub(HANDLE, lambda: say('body'))
        stub(SETTING, lambda: s.w(s.x(8), s.setting)); stub(SETTING_ON, lambda: s.ret(s.setting + 0x100)); stub(NO_SETTING, lambda: None); stub(REFERENCE_2, lambda: s.reference()); stub(IGNITABLE, lambda: s.ret(s.can)); stub(SLEEP, lambda: (say('sleep', s.x(1) & 0xffffffff), s.ret(1)))
        stub(POUCH_E, lambda: s.ret(s.pouch69)); stub(POUCH_A, lambda: s.ret(s.pouch36)); stub(USER_A, lambda: s.ret(s.user36)); s.asked = []
        for a, c in ASKED.items(): stub(a, lambda c=c: (s.asked.append(c), s.ret(int(c not in s.no) if c != 64 else int(64 in s.no))))
        for a in (0xd37900, 0xd37c20): stub(A(a), lambda: s.ret(1))
        stub(A(0xc12d70), lambda: s.ret(0)); stub(A(0x86a170), lambda: s.held()); stub(A(0x9ee828), lambda: (s.asked.append(97), s.ret(int(97 not in s.no)))); stub(A(0xfc128c), lambda: s.ret(0)); stub(A(0x809ecc), lambda: s.ret(1)); stub(A(0x2b17c60), lambda: None)
        stub(A(0x9bb2c0), lambda: s.ret(s.flag)); stub(A(0xabab98), lambda: s.ret(s.made())); stub(A(0x1407218), lambda: None); stub(A(0xabcb5c), lambda: None); stub(A(0x12acebc), lambda: say('makes', 'old' if s.x(0) == s.pre else 'new')); stub(A(0x1407294), lambda: say('logic'))
        stub(A(0x1407358), lambda: say('home')); stub(A(0x634aa8), lambda: say('lets go')); stub(A(0x1407404), lambda: say('presence')); u.mem_write(REFERENCE, RETURN); s.refs = True; s.pool0 = s.pool
        stub(JUDGE_NOW, s.judged); stub(IN_VIEW, lambda: (say('view?', words(*s.f32(1))), s.ret(s.view_))); stub(STAND_IN, lambda: (say('stands in?'), u.mem_write(s.x(8), bytes([0, s.stand])))); stub(IN_RANGE, lambda: (say('range?'), s.ret(s.within))); stub(A(0xb94088), lambda: s.ret(s.stays)); stub(A(0x757b24), lambda: s.ret(s.put(struct.pack('<Q', s.side)))); stub(A(0x1408240), lambda: s.ret(0))
        for a, f in ((WORLD, lambda: say('world')), (BODIES, lambda: say('bodies')), (BODIES_ASK, lambda: (say('bodies?'), s.ret(0))), (OWN_PLACE, lambda: None), (SHOT, lambda: s.shot()), (ALONE, lambda: s.ret(s.alone)), (TIED, lambda: None), (MOTION, lambda: s.ret(0)), (A(0x84c6d0), lambda: None)): stub(a, f)
    def f32(s, n): return [struct.unpack('<f', struct.pack('<I', s.u.reg_read(UC_ARM64_REG_S0 + i) & 0xffffffff))[0] for i in range(n)]
    def m34(s, a): return struct.unpack('<12f', s.u.mem_read(a, 48))
    def reference(s): s.u.mem_write(s.x(8), struct.pack('<QQ', s.links.get(s.x(0), 0), 0))
    def held(s): s.asked.append(65); s.u.mem_write(s.x(8), struct.pack('<QQ', s.keeper if 65 in s.no else 0, 0))
    def _trap(s, u, a, n, d):
        a -= T
        if a == 0xf08: s.ret(s.scene); return
        if a == 0xe08 + 0x90 - 8: s.ret(s.view if s.player else 0); return     # the placement: who looks for actors
        if a == 0xe00 + 0x78: s.said.append('far?'); s.ret(s.far); return
        if a == 0xe00 + 0x70: s.said.append('near?'); s.ret(s.near); return
        if a == 0x900: s.ret(1); return            # isCreate
        if a == 0xc00 + 0x30: s.u.mem_write(s.x(8), struct.pack('<3f', *s.player)); return
        if a == 0x800 + 0xe8: s.ret(s.model); return
        super()._trap(u, a + T, n, d)
    def begin(s):
        u = s.u; u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; s.said = []; s.links = {}; s.o = s.zero(0x700); s.w(s.o, s.put(struct.pack('<96Q', *[T] * 64, A(0x8ae7bc), *[T] * 16, T + 0x900, *[T] * 14))); s.comps = s.zero(8 * 167); s.w(s.o + 0x228, s.comps); s.pre = s.zero(0x200); s.w(s.o + 0x370, s.pre); i = s.zero(0x100); s.w(s.pre + 0x18, i); s.W(i + 0xd0, 'i', -1); return s.o
    def made(s):
        """createPreActor: the caller's function puts the old one into the new one. It is told apart by its table: only for bit 27 the old one stays in use."""
        f = s.x(3); go = s.q(f); ok = s.q(f + 16)
        if s.room == 0: return 0
        p = s.zero(0x200); was = s.i(s.pre + 0x98); fits = was >> 4 & 1 and not was >> 22 & 1
        if fits: s.w(p + 0x18, s.q(s.pre + 0x18)); s.W(p + 0x98, 'I', was | 1 << 22); s.off = int(go != A(0x42ebfc8)); s.W(ok, 'B', 1); s.w(p + 0x80, 0); s.W(p + 0x14, 'I', s.i(s.pre + 0x14) & 0x20000)
        return p
    def W(s, a, f, *v): s.u.mem_write(a, struct.pack('<' + f, *v))
    def slot(s, c, n=0x500): m = s.zero(n); s.w(s.comps + 8 * c, m); s.w(m, s.table(0x400)); s.w(m + 0x18, s.o); return m
    def map_scene(s, there):
        """The scene has the loader of the maps as its component 6."""
        ca = s.zero(0x40); s.scene = s.zero(0x100) if there else 0
        if there: s.W(s.scene + 0x50, 'I', 7); s.w(s.scene + 0x58, ca); s.w(ca + 0x30, s.put(struct.pack('<Q', s.put(struct.pack('<Q', T + 0xf00)))))
    def place(s, m, at): s.W(s.o + 0x2b4, '12f', *at, *m)
    def ground(s, r, out):
        o = s.begin(); W = s.W; never, paused, field, busy = r.random() < .1, r.randrange(2), r.randrange(2), r.random() < .15; W(s.o + 0x5ac, 'I', never << 11 | paused << 10 | 0x20); W(o + 0x668, 'I', field << 22)
        body = r.choice([0, 1, 2, 2, 2, 2, 2]); kind = r.choice([0, 0, 0, 1, 2, 3]); s.status = r.choice([0, 0, 1, 3, 4, 5, 6]); there = r.random() < .9; s.map_scene(there); carried = r.random() < .5; event = r.choice([0, 0, 0, 1, 2, 4, 8]) if r.random() < .5 else None
        state = r.choice([None, None, None, (0x3e, 0), (0x11c, 0x3e), (0x3e, 1), (5, 0x3e), (0x11c, 4)]); at, m = spot(r), turn(r); s.place(m, at); c, cm = spot(r), turn(r); local = r.choice([None, (spot(r, 20), turn(r))]); player = r.choice([None, 1, 1, 1]); s.player = [at[0] + r.choice([0, 150, 199, 201, -260]), at[1] + 900, at[2] + r.choice([0, 0, 30, 199])] if player else None
        s.model = r.choice([0, 1, 1]); has = r.random() < .85; s.carrier = s.put(struct.pack('<12f', *cm[:3], c[0], *cm[3:6], c[1], *cm[6:], c[2]))
        if has: s.slot(1); s.w(s.q(s.comps + 8), s.table(0x800))
        if body:
            p = s.slot(10)
            if body == 2: k = s.zero(0x200); s.w(p + 0x20, k); a = s.zero(0x40); W(a + 0xc, 'H', 7 if carried else 0xffff); s.w(k + 0x140, a if carried or r.randrange(2) else 0); main = r.random() < .85; b = s.zero(0x100); W(b + 0x68, 'Q', kind << 6); s.w(k + 0x150, b if main else 0)
            else: main = carried = False
        else: main = carried = False
        if event is not None: e = s.slot(17); l = s.zero(0x100); s.w(e + 0x18, l); [s.w(l + 0x10 + 0x38 * i, l) for i in range(4) if event >> i & 1]
        if state: q = s.slot(117); b = s.slot(43); v = s.zero(0x80); s.w(b + 0x1f0, v); W(v + 0x28, 'I', state[0]); W(v + 0x4c, 'I', state[1])
        W(o + 0x538, '12f', *((local[1][0:3] + [local[0][0]] + local[1][3:6] + [local[0][1]] + local[1][6:] + [local[0][2]]) if local else [NAN] + [0.0] * 11)); am = s.zero(0x40); s.w(s.q(G_ACTORS), s.put(struct.pack('<Q', s.put(struct.pack('<Q', s.table(0xe00))))));  s.view = s.put(struct.pack('<Q', s.table(0xc00)))
        s.w(s.q(G_WORLD), s.zero(0x200)); s.w(s.q(s.q(G_WORLD)) + 200, s.zero(0x200)); W(o + 0x24, 'I', r.choice([1, 4, 4, 5]))
        out.append('ground never=%d paused=%d field=%d state=%d body=%d main=%d kind=%d maps=%d status=%d event=%s player=%s model=%s carrier=%s local=%s near=%s at=%s' % (never, paused, field, s.i(o + 0x24), min(body, 1), main, kind, there, s.status, '-' if event is None else event, '-' if not state else '%x,%x' % state, s.model if has else '-',
            words(*c, *cm).replace(' ', ',') if carried else '-', words(*local[0], *local[1]).replace(' ', ',') if local else '-', words(*s.player).replace(' ', ',') if player else '-', words(*at, *m).replace(' ', ',')))
        s.call(GROUND, o); l = s.m34(o + 0x538); f = s.i(o + 0x5ac)
        out.append('= %d %d %x %s at %s local %s' % (f >> 10 & 1, s.i(o + 0x668) >> 22 & 1, s.i(o + 0x440), '; '.join(s.said) or '-', words(*struct.unpack('<12f', s.u.mem_read(o + 0x2b4, 48))), '-' if math.isnan(l[0]) else words(*l)))
    def tables(s, near):
        s.near = near; view = s.zero(0x200); s.w(view, s.table(0xe00)); s.w(s.q(G_ACTORS), s.put(struct.pack('<Q', view))); return view
    def asleep(s, r, out):
        o = s.begin(); W = s.W; flags = sum(1 << b for b in (0, 1, 7, 9, 9, 12) if r.random() < .4); flags &= 0x1fff; state = r.choice([5, 6, 6]); judge = r.choice([0, 0, 4]); pf = sum(1 << b for b in (1, 5, 6, 22) if r.random() < .4); near = r.randrange(2); view = s.tables(near)
        stay = r.choice([0.0, 0.0, 0.0, -1.0, 2.0]); at, m = spot(r), turn(r); s.place(m, at); d = r.choice([None, None, [3.9, 0, 0], [0, 4.0, 0], [0, 0, -4.1], [2.3, 2.3, 2.3], [2.4, 2.4, 2.2]]); W(view + 0xb8, 'f', stay); sp = [a + b for a, b in zip(at, d)] if d else [NAN, 0.0, 0.0]; W(view + 0xbc, '3f', *sp); sp = list(struct.unpack('<3f', s.u.mem_read(view + 0xbc, 12)))
        home, hm = spot(r), turn(r); W(o + 0x284, '12f', *home, *hm); W(o + 0x28, 'I', flags); W(o + 0x24, 'I', state); W(s.pre + 0x14, 'I', judge); W(s.pre + 0x98, 'I', pf); on = r.randrange(2) << 20 | 1; W(o + 0x440, 'I', on); watch = r.choice([0, 1, 1]); g = s.zero(0x60); s.w(s.q(G_WATCH), g); s.w(g + 0x48, g if watch else 0); s.watched = r.choice([0, 0, 0, 1])
        gf = r.randrange(2) << 1 | r.choice([0, 0, 0, 1 << 21, 1 << 22]); W(o + 0x5ac, 'I', gf); flag = r.choice([0, 6, 0x106, 7, 0xffff0000]); W(o + 0x5bc, 'I', flag); s.setting = r.choice([0, s.zero(0x200), s.zero(0x200)]); on2 = r.randrange(2); inner = r.random() < .9
        if s.setting: s.w(s.setting + 0x150, s.setting if inner else 0); W(s.setting + 0x100, 'B', on2)
        # what it stands on: up to three others
        n = r.choice([0, 0, 1, 2, 3, 8]); others = [(sum(1 << b for b in (0, 1, 7, 8, 9, 10, 21, 23, 4, 22) if r.random() < .06), 0x200 if r.random() < .12 else 0) for _ in range(n)]
        for i, (a, b) in enumerate(others): p = s.zero(0x200); W(p + 0x98, 'I', a); W(p + 0x14, 'I', b); s.w(o + 0x628 + 8 * i, p)
        W(o + 0x668, 'I', (1 << n) - 1); parts = {}
        for c, p in ((69, .35), (36, .35), (136, .35), (48, .3)):
            if r.random() < p: parts[c] = r.randrange(2)
        extra = r.randrange(4); body = r.randrange(3)
        for c, v in parts.items():
            q = s.slot(c)
            if c == 69: W(q + 0x44, 'B', v << 1 | extra << 2 & 4)
            if c == 36: W(q + 0x429, 'B', v << 1); W(q + 0x348, 'I', 5); W(q + 0x300, 'i', -1)
            if c == 136 and extra: a = s.zero(0x500); s.links[q + 0x70] = a; W(a + 0x440, 'I', v << 20)
            if c == 136 and not extra: parts[c] = 0
            if c == 48: W(q + 0x20, 'Q', v << 0x3a | (extra & 1) << 0x38)
        if body: q = s.slot(10); k = s.zero(0x200); s.w(q + 0x20, k); s.w(q + 0x38, o); e = s.zero(0x40); s.w(k + 0x148, e); s.w(k + 0x150, s.zero(0x100)); W(e + 0x18, 'I', body - 1)
        s.map_scene(True); s.status = 0         # updatePhysicsPause is looked at by itself: here there is ground
        W(s.q(G_SHOOTER), 'B', 1); shooter = r.random() < .6; other = r.random() < .3; typ = s.q(G_SHOOTER + 8); s.maker = s.q(G_SHOOTER + 8) if shooter else 0; s.w(o + 0x3e8, s.put(struct.pack('<Q', s.table(0))) if shooter or other else 0); link = r.choice([None, 0, 69, 36, 136, 5]) ; W(o + 0x3e0, 'i', -1)
        if link is not None: b = s.zero(0x500); ba = s.zero(8 * 167); s.w(b + 0x228, ba); (s.w(ba + 8 * link, b) if link else None); s.links[o + 0x3d0] = b; W(o + 0x3e0, 'i', 3)
        jl = s.zero(0x40); job = s.zero(0x40); s.w(o + 0x130, jl); s.w(jl + 0x10, job); W(job + 0x12, 'B', 1); g = s.q(G_PROCS); s.w(g, s.zero(0x500))
        out.append('asleep flags=%x state=%d judge=%d pre=%x near=%d stay=%s place=%s watch=%s on=%x game=%x flag=%x setting=%s others=%s parts=%s extra=%d body=%d shooter=%d link=%s home=%s at=%s' % (flags, state, judge, pf, near, words(stay), words(*sp).replace(' ', ',') if d else '-', s.watched if watch else '-', on, gf, flag, '-' if not s.setting else int(on2 and inner),
            ','.join('%x.%x' % x for x in others) or '-', ','.join('%d.%d' % x for x in sorted(parts.items())) or '-', extra, body, shooter, '-' if link is None else link, words(*home, *hm).replace(' ', ','), words(*at, *m).replace(' ', ',')))
        s.call(ASLEEP, o); t = s.q(s.comps + 8 * 36)
        out.append('= %x on %x pre %x game %x timer %s job %d let %s %s' % (s.i(o + 0x28), s.i(o + 0x440), s.i(s.pre + 0x98), s.i(o + 0x5ac), words(*struct.unpack('<f', s.u.mem_read(o + 0x5b0, 4))), s.u.mem_read(job + 0x12, 1)[0], int(s.i(t + 0x348) == 0xffffffff) if t else '-', '; '.join(s.said) or '-'))
    def ready(s, r, out):
        o = s.begin(); slots = {c for c in (137, 97, 35, 25, 65, 64, 160, 105, 70, 130, 56, 24, 104, 106) if r.random() < r.choice([.3, .8])}; s.no = {c for c in slots if r.random() < .12}; s.asked = []; s.keeper = s.zero(0x40); s.W(s.keeper + 0x24, 'I', r.randrange(3))
        for c in slots:
            q = s.slot(c, 0x4400)
            if c == 97: s.W(q + 0x1b8, 'BB', 0, 1)
            if c == 64: s.W(q + 0x40, 'I', 1); s.w(q + 0x48, s.zero(16))
            if c == 70: s.W(q + 0x43a4, 'I', 1)
        out.append('ready %s no %s' % (','.join(map(str, sorted(slots))) or '-', ','.join(map(str, sorted(s.no))) or '-')); v = s.call(READY, o) & 1; out.append('= %d %s' % (v, ' '.join(map(str, s.asked)) or '-'))
    def can_begin(s, r, out):
        o = s.begin(); W = s.W; game = sum(1 << b for b in (0, 2, 3) if r.random() < .3) | r.choice([0, 1 << 26, 1 << 27]); W(o + 0x5ac, 'I', game); keeps = r.random() < .15; there = r.random() < .9; view = s.tables(0); W(view + 0xd0, 'B', keeps)
        if not there: s.w(s.q(s.q(G_ACTORS)), 0)
        info = s.q(s.pre + 0x18); tags = {t for t in (0,) if r.random() < .7}; tag = 5; W(info + 0xd0, 'i', 0); m = s.q(G_TAGS); [W(m + 4 * i, 'i', -1) for i in range(128)]; W(m + 0xb8, 'i', tag); tb = s.zero(0x40); ta = s.zero(0x100); s.w(tb + 0x30, ta); s.w(s.q(G_TABLES), tb); s.w(ta + 0x68, 1); W(ta + 0x60, 'I', 128); s.w(ta + 0x70, s.put(bytes([0x20 if tags else 0]) + bytes(31)))
        kind = r.choice([0, 2, 2, 2, 2]) << 16; W(info + 0xbc, 'I', kind); more = r.choice([0, 0, 0, 0x200, 0x100]); W(s.pre + 0x9c, 'I', more); pf = sum(1 << b for b, q in ((6, .8), (22, .1), (1, .3)) if r.random() < q); W(s.pre + 0x98, 'I', pf); judge = r.choice([0, 0, 4]); W(s.pre + 0x14, 'I', judge)
        g = r.choice([None, None, 0, 1, 2, 3]); (s.w(s.pre + 0xe0, s.zero(0x40)), W(s.q(s.pre + 0xe0) + 0x2c, 'B', g)) if g is not None else None; s.can = r.random() < .85; at36 = r.random() < .5; 
        # which kinds of pause there are
        table = s.zero(0x40); n = 64; names = sorted(PAUSES); keys = s.zero(4 * n); bits = s.zero(n); on = set()
        for i, k in enumerate(names):
            h = PAUSES[k] % n
            while s.i(keys + 4 * h): h = (h + 1) % n
            W(keys + 4 * h, 'I', PAUSES[k]); W(bits + h, 'B', 9 * i + 3)
            if r.random() < (.06 if k in ('calc', 'exceptFar') else .15): on.add(k)
        s.w(table, keys); s.w(table + 8, bits); W(table + 0x14, 'I', n); pm = s.zero(0x60); s.w(s.q(G_PAUSE), pm); s.w(pm + 0x40, table); [W(pm + 0x30 + 4 * ((9 * i + 3) // 32), 'I', s.i(pm + 0x30 + 4 * ((9 * i + 3) // 32)) | 1 << (9 * i + 3) % 32) for i, k in enumerate(names) if k in on]
        W(o + 0x3f4, 'II', PAUSES['calc'], PAUSES['exceptFar']); own = {}; s.pouch69 = s.pouch36 = s.user36 = 0
        for c, p in ((69, .3), (136, .3), (117, .2), (118, .2)):
            if r.random() < p: own[c] = r.randrange(2)
        if at36: own[36] = r.randrange(2)
        for c, v in own.items():
            q = s.slot(c)
            if c == 69: k = r.randrange(2); W(q + 0x38, 'I', v and k); s.pouch69 = int(v and not k)
            if c == 36: k = r.randrange(2); s.user36 = r.choice([1, 1, 2, 0]); W(q + 0x420, 'I', (r.choice([4, 5]) if s.user36 == 1 and v else r.choice([4, 5]) if s.user36 != 1 else r.choice([3, 6, 0]))); s.pouch36 = int(v and s.user36 != 1)
            if c == 136:
                ok = r.randrange(6) if not v else 9; W(q + 0x20, 'I', int(ok != 0)); W(q + 0x24, 'I', int(ok != 1)); W(q + 0x80, 'i', -1 if ok == 2 else 4); b = s.zero(0x400); ba = s.zero(8 * 167); s.w(b + 0x228, ba)
                if ok != 3: s.links[q + 0x70] = b
                if ok not in (4, 5): s.w(ba + 8 * 117, b)
                if ok == 5: s.w(ba + 8 * 118, b)
        out.append('begin game=%x placement=%d tag=%d info=%x more=%x pre=%x judge=%d group=%s can=%d paused=%s slots=%s' % (game, 2 if there and keeps else int(there), int(bool(tags)), kind, more, pf, judge, '-' if g is None else g, s.can, ','.join(sorted(on)) or '-', ','.join('%d.%d' % x for x in sorted(own.items())) or '-'))
        v = s.call(START, o) & 1; out.append('= %d game %x on %x %s' % (v, s.i(o + 0x5ac), s.i(o + 0x440), '; '.join(s.said) or '-'))

    def prepare(s, r, out):
        o = s.begin(); W = s.W; s.flag = r.choice([0, 1, 6, 7, 7, 0x106, 0x107]) if r.random() < .8 else None; s.map_scene(s.flag is not None); scenes = s.zero(0x500); s.w(s.q(A(0x462e180)), scenes); s.w(scenes + 0x1e8, s.scene); pf = sum(1 << b for b in (5, 6, 22) if r.random() < .5); judge = r.choice([0, 0x20000, 0x20004, 4]); W(s.pre + 0x98, 'I', pf); W(s.pre + 0x14, 'I', judge)
        game, on, state = r.choice([0, 0, 3, 0xfffff000]), r.randrange(4) << 20, r.randrange(4) << 10; W(o + 0x5ac, 'I', game); W(o + 0x440, 'I', on); W(o + 0x444, 'I', state); a = s.zero(0x100); maker = r.randrange(3); m = s.q(G_SHOOTER + 8); s.w(a + 0x78, s.zero(16) if maker == 1 else m if maker == 2 else 0); W(o + 0x3e0, 'i', -1); W(o + 0x3e4, 'B', 1)
        out.append('prepare flag=%s pre=%x judge=%x game=%x on=%x state=%x' % ('-' if s.flag is None else '%x' % s.flag, pf, judge, game, on, state)); s.loader = s.zero(0x40); v = s.call(PREPARE, o, a) & 1; out.append('= %d game %x on %x state %x' % (v, s.i(o + 0x5ac), s.i(o + 0x440), s.i(o + 0x444)))
    def wants(s, r, out):
        """wantsSleep, isFarDelete or isDisable."""
        what = r.choice(['sleep', 'sleep', 'far', 'far', 'disable']); o = s.begin(); W = s.W; there = what == 'far' or r.random() < .95; view = s.tables(0); q = lambda p: int(r.random() < p); mostly = r.choice([0, .15])     # mostly as it is needed for a yes
        if not there: s.w(s.q(s.q(G_ACTORS)), 0)
        judge = r.choice([0, 0, 4]) | q(.1) << 9; asks = q(.6); s.absent = q(.3); pf = 1 << 6 if not q(mostly) else 0; pf |= q(mostly) << 22 | q(.1) << 1 | q(.1) << 4; more = q(mostly) << 9 | r.choice([0, 0x100, 0x400]); info = (0 if q(mostly) else 2 << 16) | r.choice([0, 1 << 16, 4 << 16]); game = (0 if q(mostly) else 1 << 26) | q(.3) << 10 | q(.2) << 25 | q(.2) << 27
        on = q(.4) << 26 | q(.3) << 29 | q(.8) << 21 | q(.2) << 28; state = r.choice([0, 0, 0, 0x40, 0x200, 0x400, 0x20]); timer = r.choice([0.0, 0.0, 0.0, -1.0, .5]); keeps = q(mostly); group = r.choice([None, None, 0, 1, 2, 3]); ai = r.choice([None, None, 0, 1]); s.far = q(.7); view_, s.stand, s.within = q(mostly), int(not q(mostly)), q(.2 if q(.5) else mostly)
        stay = r.choice([0.0, 0.0, -1.0, 2.0]) if q(mostly * 2) else 0.0; hm = turn(r); home = spot(r); away = r.choice([None, None, None, 'near', 'moved', 'turned', 'little']); at = list(home); m = list(hm)
        if away == 'near': at[0] += .06; at[2] -= .07
        if away == 'moved': at[1] += .11
        if away in ('turned', 'little'): a = .19 if away == 'turned' else .16; m = [hm[3 * i + j] if j == 1 else (hm[3 * i] * math.cos(a) - hm[3 * i + 2] * math.sin(a) if j == 0 else hm[3 * i] * math.sin(a) + hm[3 * i + 2] * math.cos(a)) for i in range(3) for j in range(3)]
        d = r.choice([[3.9, 0, 0], [0, 4.0, 0], [0, 0, -4.1], [2.3, 2.3, 2.3], [2.4, 2.4, 2.2]]) if q(mostly * 2) else None; W(view + 0xb8, 'f', stay); W(view + 0xbc, '3f', *([a + b for a, b in zip(at, d)] if d else [NAN, 0.0, 0.0])); sp = list(struct.unpack('<3f', s.u.mem_read(view + 0xbc, 12))); W(view + 0xd0, 'B', keeps)
        s.place(m, at); W(o + 0x284, '12f', *home, *hm); W(o + 0x24, 'I', 4); W(o + 0x440, 'II', on, state); W(o + 0x5ac, 'I', game); W(o + 0x5b0, 'f', timer); W(s.pre + 0x14, 'I', judge); W(s.pre + 0x98, 'II', pf, more); W(s.pre + 0xc, 'I', 0x1234 if asks else 0); i = s.q(s.pre + 0x18); W(i + 0xbc, 'I', info)
        if group is not None: g = s.zero(0x40); s.w(s.pre + 0xe0, g); W(g + 0x2c, 'B', group)
        if ai is not None: g = s.zero(0xc0); s.w(s.pre + 0xd8, g); W(g + 0xba, 'B', ai)
        watch = q(.7); g = s.zero(0x60); s.w(s.q(G_WATCH), g); s.w(g + 0x48, g if watch else 0); s.watched = q(mostly); s.view_ = view_
        n = r.choice([0, 0, 1, 2]) if q(.5) else 0; others = [(sum(1 << b for b in (0, 1, 7, 8, 9, 10, 21, 23, 4, 22) if q(.04)), 0x200 if q(.1) else 0) for _ in range(n)]
        for j, (a, b) in enumerate(others): p = s.zero(0x200); W(p + 0x98, 'I', a); W(p + 0x14, 'I', b); s.w(o + 0x628 + 8 * j, p)
        W(o + 0x668, 'I', (1 << n) - 1); many = r.choice([.08, .4]) if what != 'disable' else .3; slots = {c for c in (10, 22, 30, 31, 43, 89, 93, 95) if q(many)}; lod = r.randrange(4) if q(.5) else 0; hurt = q(.3); own = spot(r, 5); extra = r.choice([0.0, 0.0, -1.0, 2.0, NAN]); s.stays = q(.4); s.side = r.randrange(1, 14); inner = q(.8); W(s.pre + 0x10, 'f', extra)
        W(o + 0x4b1, 'B', (presence := r.choice([0, 2, 2])))
        if 10 in slots: k = s.zero(0x200); b = s.zero(0x40); s.w(s.slot(10) + 0x20, k); s.w(k + 0x140, b); own = [x + y for x, y in zip(at, own)] if q(.5) else at; W(b + 0x10, '3f', *own); own = list(struct.unpack('<3f', s.u.mem_read(b + 0x10, 12)))
        if 22 in slots: l = s.slot(22); W(l + 0xb4, 'B', (lod & 1) << 7); W(l + 0x5e, 'B', (lod >> 1) << 1)
        if 95 in slots: l = s.slot(95, 0x1900); a, b = s.zero(16), s.zero(16); s.w(l + 0x1830, a); s.w(l + 0x1838, b); W(a + 8, 'i', 30); W(b + 8, 'i', 20 if hurt else 30)
        for c in slots & {31, 43, 89, 93}: s.slot(c)
        if 30 in slots: s.w(s.slot(30) + 0x20, o if inner else 0)
        tag = q(.2); W(i + 0xd0, 'i', 0); mt = s.q(G_TAGS); [W(mt + 4 * j, 'i', -1) for j in range(128)]; W(mt + 0x164, 'i', 5); tb = s.zero(0x40); ta = s.zero(0x100); s.w(tb + 0x30, ta); s.w(s.q(G_TABLES), tb); s.w(ta + 0x68, 1); W(ta + 0x60, 'I', 128); s.w(ta + 0x70, s.put(bytes([tag << 5]) + bytes(31)))
        reason = r.choice([3, 3, 3, 10, 2, 5, 0]); fl = lambda *v: words(*v).replace(' ', ',')
        out.append('wants %s placement=%d judge=%x asks=%d absent=%d pre=%x more=%x info=%x game=%x on=%x state=%x timer=%s keeps=%d group=%s ai=%s far=%d view=%d stand=%d within=%d stay=%s place=%s home=%s at=%s watch=%s others=%s slots=%s lod=%d hurt=%d own=%s bits=%d extra=%s stays=%d side=%d tag=%d reason=%d' % (what, there, judge, asks, s.absent, pf, more, info, game, on, state, words(timer), keeps, '-' if group is None else group,
            '-' if ai is None else ai, s.far, view_, s.stand, s.within, words(stay), fl(*sp) if d else '-', fl(*home, *hm), fl(*at, *m), s.watched if watch else '-', ','.join('%x.%x' % x for x in others) or '-', ','.join(map(str, sorted(slots))) or '-', lod, hurt, fl(*own), presence, words(extra), s.stays, s.side if inner else 0, tag, reason))
        res = s.zero(16); W(res, 'i', -5); v = s.call(WANTS, o, res) & 1 if what == 'sleep' else s.call(FAR, o) & 1 if what == 'far' else s.call(DISABLE, o, reason) & 1
        out.append('= %d %s on %x pre %x %s' % (v, struct.unpack('<i', s.u.mem_read(res, 4))[0] if v and what == 'sleep' else '-', s.i(o + 0x440), s.i(s.pre + 0x98), '; '.join(s.said) or '-'))
    def judged(s): s.said.append('judge'); f = s.i(s.pre + 0x98); s.W(s.pre + 0x98, 'I', f | 2 if s.absent else f & ~2)
    def keep(s, r, out):
        """isCalc of the ActorPresenceJudge when it shows all: then only those count that the actor depends on. The phase of the process manager is never 3 here: that is while it takes the deleted ones apart."""
        o = s.begin(); W = s.W; q = lambda p: int(r.random() < p); W(s.pre + 0x98, 'I', q(.1) << 22 | 1 << 6); s.w(s.pre + 0x18, 0); w = s.zero(0x200); s.w(s.q(A(0x462e148)), w); s.w(w + 0xd0, s.put(struct.pack('<Q', s.put(struct.pack('<96Q', *[A(0xb94088)] * 96))))); s.stays = 0
        m = s.zero(0x500); s.w(s.q(A(0x462ded8)), m); phase, odd = r.choice([0, 2, 2, 4]), r.randrange(2); W(m + 0x424, 'I', phase | 0xfefe00); W(m + 0x418, 'I', odd); mostly = r.choice([.03, .3]); n = r.choice([1, 1, 2, 3, 8]); k = []; left = 0
        for i in range(n):
            f = sum(1 << b for b in (0, 1, 7, 8, 9, 10, 21, 23, 2, 6, 22) if q(.05)); mark = q(mostly); state = r.randrange(1, 13) if q(mostly) else r.choice([4, 4, 5]); on = r.choice([2, 4, 6, 14, 14, 14, 10, 12, 8]); there = 0 if q(mostly / 2) else 1; left |= (r.choice([1, 0x100, 0x101]) if q(mostly) else 0) << i
            p = s.zero(0x200); s.w(o + 0x628 + 8 * i, p); W(p + 0x98, 'I', f); a = s.zero(0x700) if there else 0; s.w(p + 0x20, a | mark)
            if there: W(a + 0x24, 'I', state); W(a + 0x440, 'I', on)
            k.append('%x.%d.%d.%d.%x' % (f, mark, there, state, on))
        W(o + 0x668, 'I', left); j = s.zero(0x200); W(j + 0xd0, 'B', 1); out.append('keep pre=%x phase=%d odd=%d left=%x of=%s' % (s.i(s.pre + 0x98), phase, odd, left, ','.join(k))); out.append('= %d' % (s.call(A(0x140f2e8), j, o) & 1))
    def leave(s, r, out):
        o = s.begin(); W = s.W; bits = 0
        while not bits: bits = sum(1 << b for b in range(27, 32) if r.random() < .25)
        there = r.random() < .9; pf = sum(1 << b for b, q in ((4, .85), (22, .25), (5, .3), (6, .5)) if r.random() < q); judge = r.choice([0, 0x10000, 0x18000, 0x20000]); s.room = int(r.random() < .85); W(s.pre + 0x98, 'I', pf); W(s.pre + 0x14, 'I', judge); W(s.pre + 0xa4, 'H', 3); on = r.randrange(2) << 20; W(o + 0x440, 'I', on); game = r.choice([0, 0x5f000]); W(o + 0x5ac, 'I', game)
        logic, body, held = r.randrange(2), r.randrange(2), r.randrange(2); [s.slot(c) for c, x in ((26, logic), (10, body), (36, held)) if x]; old = s.pre; s.off = 0
        if not there: s.w(o + 0x370, 0)
        out.append('leave bits=%x there=%d pre=%x judge=%x room=%d on=%x game=%x logic=%d body=%d held=%d' % (bits, there, pf, judge, s.room, on, game, logic, body, held)); s.call(LEAVE, o, bits); n = s.q(o + 0x370)
        out.append('= %s on %x game %x down %d old judge %x off %d new %s %s' % ('none' if not n else 'old' if n == old else 'new', s.i(o + 0x440), s.i(o + 0x5ac), s.i(o + 0x668) >> 23 & 1, s.i(old + 0x14), s.off, '-' if not n or n == old else '%x' % (s.i(n + 0x98) & 0x400070), '; '.join(s.said) or '-'))

    def moves(s, r, out):
        """updateMatrix: where the actor is now, with the components that have a say in it."""
        o = s.begin(); W = s.W; s.w(o, s.put(struct.pack('<96Q', *[T + 0x700] * 96))); at, m = spot(r), turn(r); s.place(m, at); fl = lambda *v: words(*v).replace(' ', ','); near = lambda v: [x + r.choice([0, 0, 0, 1e-7, 1e-3, .06]) for x in v]
        nxt = r.choice([None, near(at), spot(r)]) if r.random() < .6 else None; rot = r.choice([None, m, turn(r)]) if r.random() < .5 else None; W(o + 0x2f0, '3f', *(nxt or [NAN, 0, 0])); W(o + 0x2fc, '9f', *(rot or [NAN] + [0.0] * 8))
        home, hm = r.choice([(spot(r), turn(r)), (near(at), m), (near(at), turn(r))]); W(o + 0x284, '12f', *home, *hm); on = sum(1 << b for b in (15, 22, 23, 30, 31) if r.random() < .3); W(o + 0x440, 'I', on); game = sum(1 << b for b, p in ((0, .3), (5, .7), (8, .3), (9, .15)) if r.random() < p); W(o + 0x5ac, 'I', game)
        mask = r.choice([0, 0, 0, 4, 0x100, 0x104, 0x10000, 0x1040, 0x80]); W(o + 0x3fc, 'I', mask); judge = r.choice([0, 0, 0, 0x200, 4, 0x204]); W(s.pre + 0x14, 'I', judge); W(o + 0x4b0, 'I', r.randrange(2) << 9); by = s.i(o + 0x4b0) >> 9 & 1
        has, unit = r.random() < .9, r.randrange(2); s.model = s.zero(0x400) if has else 0; there = spot(r), turn(r); row = lambda p, m: [*m[:3], p[0], *m[3:6], p[1], *m[6:], p[2]]
        if has: s.slot(1); s.w(s.q(s.comps + 8), s.table(0x800)); W(s.model + 0x1f8, '12f', *row(*there)); W(s.model + 0x30, 'I', 1); u = s.zero(0x80); s.w(s.model + 0x38, s.put(struct.pack('<Q', u))); s.w(u, s.zero(0x40)); W(u + 0x18, 'hh', -1, -1); t = s.zero(0x40); s.w(s.model + 0x28, s.put(struct.pack('<Q', t))); W(t + 0x1e, 'B', unit << 4)
        body = r.choice([0, 1, 2, 2, 2]); other, carrier = r.random() < .1 and body == 2, r.random() < .5 and body == 2; ch = r.choice([spot(r), near(at)])
        if body: p = s.slot(10); s.w(p + 0x38, o)
        if body == 2: k = s.zero(0x200); s.w(p + 0x20, k); s.w(k + 0x10, s.zero(0x40)); W(k + 0x188, 'I', other << 6); c = s.zero(0x60); W(c + 0x10, '3f', *ch); s.w(k + 0x140, c if carrier else 0)
        own = r.choice([None, 0, 1, 2]) if has else None; mine = None
        if own is not None: q = s.slot(73); mine = [(NAN, 0, 0, 0) + (0.0,) * 8, row(*(spot(r), turn(r))), row(near(nxt or at), rot or m)][own]; W(q + 0x20, '12f', *mine)
        sink = None
        if r.random() < .4: q = s.slot(124); f = r.choice([0, 0x200, 0x200, 0x600, 0x400]); sink = [r.choice([30.0, 45.0]), r.choice([-1.0, 0.0, 7.5, 20.0, 45.0]), at[1] + r.choice([-10.0, -40.0, 3.0])]; W(q + 0x178, '3f', *sink); W(q + 0x220, 'I', f); sink = [f] + sink
        s.shot = None; shot = r.choice([None, 0, 1, 1]) if r.random() < .5 else None; to = near(at)
        if shot is not None: s.slot(136); s.shot = lambda: (W(o + 0x2b4, '3f', *to), s.ret(1)) if shot else s.ret(0)
        kind = r.choice([None, 0, 0x80, 0x100, 0x40]) if r.random() < .4 else None
        if kind is not None: q = s.slot(127); W(q + 0x80, 'I', kind)
        alone = r.choice([None, 0, 1]) if has and r.random() < .3 else None; s.alone = s.zero(16); W(s.alone, 'B', alone or 0)
        if alone is not None: q = s.slot(162); a = s.zero(0x200); s.w(q + 0x48, a); s.w(a + 0x150, a)
        s.w(s.q(G_ACTORS), 0); arg = s.put(struct.pack('<ffQQ', 1, 1 / 30, s.zero(0x100), 0)); res = s.zero(0x40); g = s.zero(0x200); s.w(s.q(A(0x462e038)), g); s.w(g + 200, g); s.w(s.q(A(0x462df08)), s.zero(0x200)); s.w(s.q(A(0x462f400)), s.zero(0x100))
        out.append('moves on=%x game=%x mask=%x judge=%x by=%d at=%s next=%s turn=%s home=%s model=%s unit=%d body=%d other=%d carrier=%s own=%s sink=%s shot=%s kind=%s alone=%s' % (on, game, mask, judge, by, fl(*at, *m), fl(*nxt) if nxt else '-', fl(*rot) if rot else '-', fl(*home, *hm), fl(*there[0], *there[1]) if has else '-', unit, body, other,
            fl(*ch) if carrier else '-', '-' if own is None else 'none' if own == 0 else fl(mine[3], mine[7], mine[11], *mine[:3], *mine[4:7], *mine[8:11]), '%x,%s' % (sink[0], fl(*sink[1:])) if sink else '-', '-' if shot is None else fl(*to) if shot else '0', '-' if kind is None else '%x' % kind, '-' if alone is None else alone))
        s.call(UPDATE, o, res, arg); f = lambda a: words(*s.m34(a))
        out.append('= to %s on %x game %x judge %x at %s model %s %s' % (f(res), s.i(o + 0x440), s.i(o + 0x5ac), s.i(s.pre + 0x14), words(*struct.unpack('<12f', s.u.mem_read(o + 0x2b4, 48))), f(s.model + 0x1f8) if has else '-', '; '.join(s.said).replace('bodies?; bodies', 'bodies') or '-'))        # it asks the bodies even if they have to follow anyway

if __name__ == '__main__':
    P.load_image(sys.argv[1]); n, r = int(sys.argv[3]), random.Random(int(sys.argv[4])); e = RuleExe(); out = []; bad = 0
    e.refs = None; e.u.hook_add(UC_HOOK_CODE, lambda *_: e.reference(), begin=REFERENCE, end=REFERENCE)
    for f, part in ((e.ground, 3), (e.asleep, 3), (e.ready, 1), (e.can_begin, 3), (e.prepare, .5), (e.leave, 1.5), (e.moves, 4), (e.wants, 6), (e.keep, 3)):
        for k in range(int(n * part / 12)):
            at = len(out)
            try: f(r, out)
            except Exception as x:
                bad += 1
                if bad < 6: print(f.__name__, x, (out[at:] or ['-'])[0][:400], 'at %x lr %x' % (e.u.reg_read(UC_ARM64_REG_PC), e.u.reg_read(UC_ARM64_REG_X30)))
                del out[at:]
    with gzip.GzipFile(sys.argv[2], 'wb', 9, mtime=0) as z: z.write(('\n'.join(out) + '\n').encode())
    print(len(out) // 2, 'cases,', bad, 'stopped')
