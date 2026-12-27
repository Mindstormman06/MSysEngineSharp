# Runs GameActor::finishInitialization of the TotK 1.2.1 exe, and the part of ActorBase::initializeActor_ that sets the actor's box, on actors made by chance: components, parameters, tags, layers, links and who asked for the actor.
# Made up is what the components say. What the function writes into components is not looked at. Usage: beginreference.py <image> <out.gz> <cases> <seed>
import sys, os, struct, gzip, random, zlib
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema'))
import ppexe as P
from ppexe import *

RETURN, T = code(0xd65f03c0), 0x7b00000000
FINISH, BASE_FINISH, OWNER, BB_BOOL, FLAG, DUMMY, REFERENCE, SYNC, FEAR, NO_HIT, APPLY, BOX, BOX_END, MODEL_BOX = (0x7100000000 + x for x in (0xd6319c, 0xd64e80, 0xd65310, 0xd64db8, 0x9bb2c0, 0x7b5b70, 0x753530, 0xd65d00, 0xd659cc, 0xab1e4c, 0x832640, 0xe59e44, 0xe59e1c, 0xa06a84))
PLACE, PLACE_END, ANCHOR = 0x7100e5852c, 0x7100e58544, 0x7100c71e0c
MADE, IGNITE, WAKE, G_PROCS, G_FREQUENCY = 0x7101959028, 0x71019593e8, 0x7100aedc50, 0x710462ded8, 0x710462def8
G_TAGS, G_TABLES, G_PRE_MGR, G_SCENES = 0x710462ec28, 0x710462e3d0, 0x710462e3c8, 0x710462e180
MAKERS = [(0x710462fe68, 0x710462fe70), (0x710462fe90, 0x710462fe98), (0x710462efc0, 0x710462efc8)]
TAGS = {0: 'DisableOutOfCllisionPhysicalPose', 11: 'CookInsect', 14: 'OpeningEventActor', 38: 'NoDeleteIfCulledByBoundingBox', 41: 'NoDeleteOnSwitchingMainAndMinus', 42: 'DeleteOnSwitchingMainAndMinus', 53: 'NoRemoveRigidBodyOnAreaCulling', 57: 'NoCalcAIIfImaginaryAutoBuilded',
        67: 'DisableCaveCulling', 79: 'CanDisableLODOnImpulse', 99: 'LiftingIfBuriedInDeep', 100: 'LiftingIfBuriedInDeepForFlimsy'}
SLOTS = [27, 38, 42, 43, 52, 65, 95, 96, 129, 133, 135, 136, 161]
LAYERS = 'Object SmallObject GroundObject Player Friendly Character HugeCharacter Water GroundHighRes GroundHighResSmooth GroundHighResRough GroundStaticTree HitOnlyGround CharacterSight CameraSight CameraBody NoHit CustomReceiver Fluid UltraHandBlocker Smoke Gas Tar LowTree IK RiddenRaumiGolem'.split() + ['', 'Ground', 'TarX']
NAMES = ['Obj_A', 'ImaginaryAutoBuildedActor', 'Enemy_Golem_Fort_A', 'Golem_Fort_', 'Enemy_Golem_Fort_A_Wander', 'golem_fort_a', 'Golem_Fort_B_Golem_Fort_A', 'ImaginaryAutoBuildedActor2']
CURE, ENEMY, RATE = 0x50f3ee36, 0x078a587d, 0x82938bed

class BeginExe(P.Exe):
    def __init__(s):
        super().__init__(); u = s.u; s.pool0 = s.pool = 0x7700000000; u.mem_map(s.pool, 0x400000); u.mem_map(T, 0x1000); u.mem_write(T, RETURN * 0x400); s.x = lambda i: u.reg_read(X[i]); s.ret = lambda v: u.reg_write(X[0], v)
        def stub(a, f): u.mem_write(a, RETURN); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=a, end=a)
        for a in (BASE_FINISH, OWNER, SYNC, FEAR, NO_HIT, APPLY): stub(a, lambda: s.ret(0))
        stub(BB_BOOL, lambda: s.ret(s.bb)); stub(FLAG, lambda: s.ret(s.flag)); stub(REFERENCE, lambda: u.mem_write(s.x(8), bytes(16))); stub(DUMMY, lambda: s.ret(s.dummies[s.cstr(s.q(s.x(0)))])); stub(MODEL_BOX, s._box)
        def woke(): s.woken += 1; s.ret(1)
        stub(WAKE, woke); u.mem_write(s.q(G_PROCS), struct.pack('<Q', s.put(bytes(0x600)))); s.w(s.tls, s.table(0x800)); s.pool0 = s.pool      # a thread of no known kind
        u.hook_add(UC_HOOK_CODE, s._trap, begin=T, end=T + 0xfff)
    def zero(s, n): a = s.pool; s.pool += n + 15 & ~15; assert s.pool < s.pool0 + 0x400000; return a
    def put(s, b): a = s.zero(len(b)); s.u.mem_write(a, b); return a
    def table(s, at): return s.put(struct.pack('<64Q', *[T + at + 8 * i for i in range(64)]))
    def text(s, t): return s.put(t.encode() + b'\0')
    def cstr(s, a): b = bytes(s.u.mem_read(a, 128)); return b[:b.index(0)].decode()
    def i(s, a): return struct.unpack('<I', s.u.mem_read(a, 4))[0]
    def _box(s): s.u.mem_write(s.x(1), struct.pack('<6f', *range(1, 7))); s.ret(1)
    def _trap(s, u, a, n, d):
        a -= T
        if a < 8: s.ret(int(s.x(1) == s.maker))       # type info: is it derived from this one
        elif a == 0x400 + 0x1a8: s.ret(s.leftout if s.x(1) == 0x23 else 1)
        elif a == 0xf00: s.ret(1)
        else: s.ret(0)
    def param(s, name, build):
        a = s.zero(0x200); u = s.u; u.mem_write(a + 0x34, b'\1'); u.mem_write(a + 0x41, b'\1\1'); u.mem_write(a + 0x15c, b'\1\1'); build(a); return a
    def case(s, k, r, out):
        u = s.u; W = lambda a, f, *v: u.mem_write(a, struct.pack('<' + f, *v)); u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0
        slots = {c for c in SLOTS if r.random() < r.choice([.2, .5])}; tags = {t for t in TAGS if r.random() < .3}; name = r.choice(NAMES); maker = r.choice([0, 0, 1, 2, 3]); pouch = int(r.random() < .3); info = 0x20 if r.random() < .3 else 0; attention = sum(1 << b for b in (4, 8, 9, 52, 0, 5, 10, 51) if r.random() < .3)
        s.leftout = r.randrange(2); bb = r.choice(['-', 0, 1]); s.flag = r.randrange(1 << 16); rate = r.choice(['-', 0, 1, 2, 3]); cure = r.choice(['-', (0, 1), (5, 1), (5, 0), (1, 1), (-1, 1)]); enemy = r.choice(['-', (0, 0), (0, 1), (1, 0), (1, 1)])
        out.append('case %d %s slots=%s tags=%s maker=%d pouch=%d info=%x attention=%x leftout=%d bb=%s flag=%d rate=%s cure=%s enemy=%s' % (k, name, ','.join(map(str, sorted(slots))) or '-', ','.join(TAGS[t] for t in sorted(tags)) or '-', maker, pouch, info, attention, s.leftout, bb, s.flag, rate, *(x if x == '-' else '%d,%d' % x for x in (cure, enemy))))
        o = s.zero(0x700); comps = s.zero(8 * 167); s.w(o, s.table(0x800)); s.w(o + 0x228, comps); s.w(o + 0x18, s.text(name)); s.w(o + 0x218, s.text(name)); W(o + 0x5ac, 'I', pouch)
        for c in slots: m = s.zero(0x200); s.w(m, s.table(0x400)); s.w(comps + 8 * c, m)
        if 38 in slots: s.w(s.q(comps + 8 * 38) + 0x70, attention)
        s.bb = 0 if bb == '-' else s.put(bytes([bb])); b = s.zero(0x40); s.w(b + 0x10, s.zero(0x200)); s.w(comps, b)
        # parameters: a list of pointers to (hash, resource), sorted
        s.dummies = Dummies(lambda n: s.param(n, lambda a: W(a + 0x3c, 'iB', 0, 1) if 'CureParam' in n else None)); l = []
        def add(h, build): res = s.zero(0x200); s.w(res + 0x150, s.param('', build)); e = s.zero(16); W(e, 'I', h); s.w(e + 8, res); l.append((h, e))
        if cure != '-': add(CURE, lambda a: W(a + 0x3c, 'iB', *cure))
        if enemy != '-': add(ENEMY, lambda a: (W(a + 0x111, 'B', enemy[0]), W(a + 0x110, 'B', enemy[1])))
        if rate != '-': add(RATE, lambda a: W(a + 0x30, 'I', rate))
        if r.random() < .5: add(0x100, lambda a: None); add(0xf0000000, lambda a: None)
        l.sort(); g = s.zero(0x80); s.w(comps + 0xa8, g); x = s.zero(0x200); s.w(x + 0x150, s.zero(0x40)); s.w(g + 0x18, x); W(g + 0x30, 'I', len(l)); s.w(g + 0x38, s.put(b''.join(struct.pack('<Q', e) for _, e in l) or bytes(8)))
        # tags: one row of bits
        m = s.q(G_TAGS); [W(m + 4 * i, 'i', i) for i in range(128)]; tb = s.zero(0x40); ta = s.zero(0x100); s.w(tb + 0x30, ta); s.w(s.q(G_TABLES), tb); bits = bytearray(32)
        for t in tags: bits[16 + (t >> 3)] |= 1 << (t & 7)
        s.w(ta + 0x68, 1); W(ta + 0x60, 'I', 128); s.w(ta + 0x70, s.put(bytes(bits)))
        def pre(layer, group): p = s.zero(0x200); f = s.zero(0x100); s.w(p + 0x18, f); W(f + 0xd0, 'i', 1); W(f + 0xbc, 'I', info); s.w(p + 0xe0, group); row = s.zero(0xa0) if layer != '-' else 0; s.w(f, row); (s.w(row + 0x30, s.text(layer)) if row else None); W(p + 0xf0, 'II', 0x7fffffff, 0x7fffffff); return p
        groups = [0, s.zero(16), s.zero(16)]; own = r.randrange(3); p = pre('-', groups[own]); s.w(o + 0x370, p); links = []; others = []; n = r.choice([0, 1, 3, 12]); arr = s.zero(0x20 * (n + 1)); lm = s.zero(0x40); W(lm + 0x20, 'I', n + 1); s.w(lm + 0x28, arr); pm = s.zero(0x300); s.w(pm + 0x240, lm); s.w(s.q(G_PRE_MGR), pm)
        for i in range(n):
            t = r.choice(['StackInfo', 'WaitCalc', 'WaitCalc', 'BasicSig', 'StackInfoX']); layer = r.choice(LAYERS + ['-', 'GroundHighRes', 'Tar']); q = r.randrange(3); x = pre(layer, groups[q]); others.append(x); a = arr + 0x20 * i; W(a, 'I', i + 1 if i + 1 < n else 0x7fffffff); s.w(a + 8, p); s.w(a + 0x10, x); s.w(a + 0x18, s.text(t)); links.append('%s:%s:%d' % (t, layer or '+', q))
        if n: W(p + 0xf0, 'I', 0)
        out.append('links %d %s' % (own, ' '.join(links) or '-')); types = []
        for guard, typ in MAKERS: W(s.q(guard), 'B', 1); types.append(s.q(typ))
        s.maker = types[maker - 1] if maker else 0; s.w(o + 0x3e8, s.put(struct.pack('<Q', s.table(0))) if maker else 0); s.w(o + 0x130, 0)
        # the scene has the loader of the maps as its component 6
        sm = s.zero(0x500); sc = s.zero(0x100); ca = s.zero(0x40); s.w(s.q(G_SCENES), sm); s.w(sm + 0x1e8, sc); W(sc + 0x50, 'I', 7); s.w(sc + 0x58, ca); bl = s.put(struct.pack('<Q', s.put(struct.pack('<Q', T + 0xf00)))); s.w(ca + 0x30, bl)
        s.call(FINISH, o, 1); i = s.i; keep = [s.q(o + 0x628 + 8 * j) for j in range(8)]
        out.append('= flags %x more %x mark %x judge %x rate %x flag %x kinds %x keepers %s' % (i(o + 0x5ac), i(o + 0x5ec) >> 3 & 1, i(o + 0x668) & 0x310ffff, i(p + 0x14), i(o + 0x534), i(o + 0x5bc), i(o + 0x5a8), ','.join(str(others.index(x)) if x else '-' for x in keep)))

class Dummies(dict):
    def __init__(s, make): s.make = make
    def __missing__(s, k): s[k] = s.make(k); return s[k]

def box(s, r, out, k):
    """The end of initializeActor_: only the lines about the box, with a table row, without one, and with one that says nothing."""
    u = s.u; u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; o, p, f, row = s.zero(0x700), s.zero(0x200), s.zero(0x100), s.zero(0x100); s.w(o + 0x370, p); s.w(p + 0x18, f); kind = r.randrange(4)
    v = [0.0] * 6 if kind == 1 else [round(r.uniform(-9, 9), 2) for _ in range(6)] if kind == 2 else [r.choice([0.0, -0.0, 0.0, 1.0]) for _ in range(6)]; u.mem_write(row + 0xcc, struct.pack('<3f', *v[:3])); u.mem_write(row + 0xc0, struct.pack('<3f', *v[3:])); s.w(f + 0xc8, row if kind else 0)
    u.reg_write(UC_ARM64_REG_X28, o); u.reg_write(UC_ARM64_REG_SP, P_STACK(s)); u.emu_start(BOX, BOX_END); out.append('box %s' % (' '.join('%08x' % x for x in struct.unpack('<6I', struct.pack('<6f', *v))) if kind else '-')); out.append('= ' + ' '.join('%08x' % x for x in struct.unpack('<6I', u.mem_read(o + 0x350, 24))))
def wake(s, r, out):
    """An actor of a prefab: is it made, and what does PreActor::ignite do with it."""
    u = s.u; u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; p, a, yes = s.zero(0x200), s.zero(0x700), s.zero(16); s.woken = 0; state = r.randrange(12); mark = r.choice([0, 0, 0, 1, 2]); has = r.random() < 0.85; flags = sum(1 << b for b in (18, 19, 20, 25, 26, 4) if r.random() < .5)
    if r.random() < .5: flags |= 0x2000000
    s.w(p + 0x20, (a | mark) if has else 0); u.mem_write(p + 0x98, struct.pack('<I', flags)); u.mem_write(a + 0x24, struct.pack('<I', state)); u.mem_write(yes, b'\1'); s.w(yes + 8, yes); s.call(MADE, yes + 8, p); made = u.mem_read(yes, 1)[0]; done = s.call(IGNITE, p) & 1
    out.append('wake %d %d %d %x' % (state, mark, has, flags)); out.append('= %d %d %x %d' % (made, done, s.i(p + 0x98), s.woken))
def place(s, r, out):
    """GameActor::initializeActor_ after that of ActorBase, up to where it makes parts for its components. What slot 31 answers is made up."""
    u = s.u; u.mem_write(s.pool0, bytes(s.pool - s.pool0)); s.pool = s.pool0; o, comps = s.zero(0x700), s.zero(8 * 167); s.w(o + 0x228, comps); own = struct.unpack('<18I', struct.pack('<18f', *[round(r.uniform(-50, 50), 2) for _ in range(18)]))
    u.mem_write(o + 0x2b4, struct.pack('<12I', *own[:12])); u.mem_write(o + 0x350, struct.pack('<6I', *own[12:])); flat, kind = r.randrange(2), r.randrange(5); v = [round(r.uniform(-900, 900), 3) for _ in range(3)]; sin, cos = (r.choice([r.uniform(-1, 1), 0.0, -0.0, 1.0]) for _ in range(2))
    if flat: s.w(comps + 8 * 128, s.zero(0x40))
    if kind: c = s.zero(0x200); s.w(comps + 8 * 31, c); s.w(c + 0x88, c if kind > 1 else 0)
    def answer():        # 2: no place, 3: an anchor, 4: a place of its own
        a = s.x(1); assert s.x(2) == c and s.x(3) == s.x(4) == 1
        if kind == 3: q = s.zero(0x100); s.w(a, q); u.mem_write(q + 0x40, struct.pack('<3f', *v))
        if kind == 4: u.mem_write(a + 8, struct.pack('<3f', *v))
        u.mem_write(a + 0x14, struct.pack('<f', sin)); u.mem_write(a + 0x1c, struct.pack('<f', cos)); s.ret(s.yes)
    s.yes = r.random() < .85; s.anchor = answer; s.bases = 0; u.reg_write(X[21], o); u.emu_start(PLACE, PLACE_END)
    f = lambda *x: ' '.join('%08x' % y for y in struct.unpack('<%dI' % len(x), struct.pack('<%df' % len(x), *x)))
    out.append('place %d %d %d %s | %s' % (flat, kind if kind > 1 and s.yes else 0, 0, f(*v, sin, cos), ' '.join('%08x' % x for x in own)))
    out.append('= ' + ' '.join('%08x' % x for x in struct.unpack('<18I', bytes(u.mem_read(o + 0x2b4, 48)) + bytes(u.mem_read(o + 0x350, 24)))))
def P_STACK(s): return s.u.reg_read(UC_ARM64_REG_SP)

if __name__ == '__main__':
    P.load_image(sys.argv[1]); n, seed = int(sys.argv[3]), int(sys.argv[4]); r = random.Random(seed); e = BeginExe(); out = []; bad = 0
    for k in range(n):
        at = len(out)
        try: e.case(k, r, out)
        except UcError as x: bad += 1; print(k, x, 'at %x' % e.u.reg_read(UC_ARM64_REG_PC), out[at][:300]); del out[at:]
    for k in range(n // 10): box(e, r, out, k)
    for k in range(n // 4): wake(e, r, out)
    e.u.mem_write(ANCHOR, RETURN); e.u.hook_add(UC_HOOK_CODE, lambda *_: e.anchor(), begin=ANCHOR, end=ANCHOR)
    for k in range(n // 4): place(e, r, out)
    with gzip.GzipFile(sys.argv[2], 'wb', 9, mtime=0) as z: z.write(('\n'.join(out) + '\n').encode())
    print(n - bad, 'cases,', bad, 'stopped')
