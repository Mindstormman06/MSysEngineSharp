# Runs the map loading of the TotK 1.2.1 exe in whole frames: game::scene::component::BancLoadMgr, made with its own constructor and setup from a GameBancParam of the romfs, on a made-up engine::banc::BancModule.
# The exe's own are BancLoadMgr::update with all that belongs to it, and asking for, giving back and destroying of the maps in the module.
# Made up are when a file is there and when a map is gone, what the player does, the game data, and all that lies outside: terrain, forest, caves, models, effects, and the actors that stand for the sky islands.
import sys, os, struct, json, hashlib, math
LIB = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'ParamSchema')
sys.path.insert(0, LIB)
import ppref, sdkmath
from ppref import *

A = lambda x: 0x7100000000 + x
CTOR, SETUP, UPDATE, FINISH, ON_THREAD = A(0x130227c), A(0xed3214), A(0xb12044), A(0x120176c), A(0x195d708)
G = {n: A(0x4600000 + x) for n, x in dict(module=0x2fce0, data=0x2e3d8, place=0x2f748, pre=0x2e3c8, actors=0x2e3f8, procs=0x2ded8, events=0x2e3e8, world=0x2e148, vfr=0x2df08, caves=0x30030, forest=0x30028, tera=0x2efb0, culling=0x302e0,
     cull2=0x2f668, compose=0x2e188, reset=0x2f3a0, system=0x2fd48, pool=0x2f290, size=0x2f298, rails=0x31648, areas=0x31658).items()}
NOTHING = [A(x) for x in (0xb1b3e4, 0xb1c280, 0x1956668, 0xbbcbc4 - 0, 0xbbcc34, 0xd7427c, 0x1054b28, 0x19568b8, 0xb232c4, 0x1956f4c, 0x7b6734, 0x1957d70, 0x1959800, 0x1959814, 0x1956c80, 0x1956e4c, 0x8cb22c, 0x8cb504, 0xb92780,
           0x1156f34, 0x936ebc, 0xb22298, 0xc514fc, 0xc52800, 0xc528f0, 0x823060, 0x19597e8, 0x1955c40, 0x1959754, 0x1156b98, 0x1955f80, 0x76f8f0, 0x91ee94, 0x91fcf0, 0xab91a8)]
PREFABS = ['A.bcett.json', 'Sub/B_Set.bcett.json', 'NoDot', 'Dots.in.it', 'L' * 134 + '.bcett.json', 'M' * 120 + '.bcett.json']
ENTITIES, SIZE, PLACE, NO_SET, NAN = 1011, 0xf200, 0x2e0, -0x80000000, float('nan')
BOOLS = ExtendSky, Forced, Counter, Shown = 0, 0xa10acec0, 0x363a3b6e, 0xf08c3ce0
UNIT, BODY, COVER = 0x85e858, 0x827b44, 0x8274d8       # StaticCompoundBodyMgr: isUnitLoaded, isStaticCompoundLoaded, isContainedByValidStaticCompound
AREAS = ['Banc/%s/StaticGameDataArea/%s.staticgamedataarea.byml' % (f, f) for f in ('MainField', 'MinusField')]
S0 = UC_ARM64_REG_S0
fb = lambda f: struct.unpack('<I', struct.pack('<f', f))[0]
hx = lambda *v: ' '.join('%08x' % fb(x) for x in v)

class MapExe:
    def __init__(s, r, docs, extend, areas):
        s.areas = areas; s.r = r; s.docs = docs; u = s.u = r.u; s.extend = extend; s.miss = set(); s.log = []; s.v = {}; x = lambda i: u.reg_read(X[i]); ret = lambda v=0: u.reg_write(X[0], v & 0xffffffffffffffff); W = s.W = lambda a, f, *v: u.mem_write(a, struct.pack('<' + f, *v)); s.x = x; s.ret = ret
        try: u.mem_map(0, 0x1000)
        except UcError: pass
        sdkmath.use(r)
        for a in NOTHING: u.mem_write(a, code(0xd2800000, 0xd65f03c0))
        def on(a, f): u.mem_write(A(a), code(0xd65f03c0)); u.hook_add(UC_HOOK_CODE, lambda *_: f(), begin=A(a), end=A(a))
        s.on = on; say = s.log.append; name = lambda i: r.cstr(r.q(x(i)))
        def document():
            p = resource_path(name(1)); d = r.docs.get(p, 0); r.w(x(8), d)
            if not d and p and p not in r.absent: s.miss.add(p)
        on(0x7a395c, document); on(0xabd750, lambda: ret(s.radius(name(1))))
        def flag(): u.mem_write(x(1), bytes([(x(2) & 0xffffffff) in s.v['bools']])); ret(1)
        on(0x7aab98, flag)
        on(0x1956560, lambda: (say('mist?'), ret(s.answer('mist')), s.mist())); on(0x1955d38, lambda: ret(s.answer('sees')))
        def place(): a = x(1); say('mist at ' + hx(*struct.unpack('<3f', u.mem_read(a, 12))))
        on(0xbbcbc4, place)
        def body(on): n = name(1); (None if (n in s.bodies) == on else say('body %s %s' % ('+' if on else '-', n))); (s.bodies.add if on else s.bodies.discard)(n); ret()      # asked for again in each frame
        on(0xb1aba4, lambda: body(True)); on(0xb233ec, lambda: body(False)); on(0xb2361c, lambda: ret(s.obj))
        on(UNIT, lambda: ret(s.bodies_say[0])); on(BODY, lambda: ret(s.bodies_say[1]))
        def covered(): l = x(2); a, cap, first, n = struct.unpack('<QiiI', u.mem_read(l, 20)); s.covered = ','.join(r.cstr(r.q(a + 8 * ((first + i) % cap))) for i in range(n)) or 'none'; ret(s.bodies_say[2])
        on(COVER, covered); on(0x6a71f8, lambda: ret(s.m))         # SceneModule::getComponent<BancLoadMgr>
        on(0x106c214, lambda: (say('roads'), ret()))
        on(0x1956b40, lambda: ret(s.answer('terrain'))); on(0x1956e08, lambda: ret(s.answer('stable'))); on(0x1959a50, lambda: ret(s.answer('actors'))); on(0x922e20, lambda: ret(1 - s.answer('models')))
        on(0x1957f00, lambda: ret(s.answer('draws')))
        on(0x1959a48, lambda: ret(s.v['answers'].get('highest', -0x80000000) & 0xffffffff)); on(0x1957ec4, lambda: ret(s.v['answers'].get('waits', 0))); on(0x13e61a0, lambda: ret(s.v['answers'].get('makes', 0))); on(0x1959878, lambda: ret(s.v['answers'].get('deletes', 0)))
        on(0x115f4c4, lambda: ret(s.answer('forest'))); on(0x1156b2c, lambda: ret(1 - s.v['answers'].get('searching', 0))); on(0x1959858, lambda: ret(1 - s.v['answers'].get('turning', 0))); on(0x74adbc, lambda: ret(1)); on(0x995af8, lambda: ret(s.answer('gsys'))); on(0x2461160, lambda: ret(1))
        who = lambda: s.names.get(x(0)) or 'd%d' % s.parts[x(0)][0]; byte = lambda i: x(i) & 0xff
        on(0x7b6734, lambda: say('forest + %d' % byte(1))); on(0x1957d70, lambda: say('forest -')); on(0x1959800, lambda: say('cancel')); on(0x1956e4c, lambda: say('order')); on(0x1956c80, lambda: say('kept')); on(0x1956f4c, lambda: (say('invalid %d' % (x(1) & 0xffffffff)), ret(1)))
        on(0x936ebc, lambda: say('off ' + who())); on(0xb22298, lambda: say('on ' + who()))
        def forbid(k, n): s.forbid[k] += n
        on(0x1959754, lambda: forbid(0, 1)); on(0x1156b98, lambda: forbid(0, -1)); on(0x19597e8, lambda: forbid(1, 1)); on(0x1955c40, lambda: forbid(1, -1))
        s0 = lambda: '%08x' % (u.reg_read(S0) & 0xffffffff); on(0xe67f4c, lambda: say('alpha ' + s0())); on(0x1956668, lambda: say('chasm ' + s0())); on(0xbbcc34, lambda: say('mist ends'))
        on(0x996150, lambda: ret(s.camera if 'camera' in s.v['answers'] else 0)); on(0x1624d48, lambda: W(x(1), '3f', 0, s.v['answers']['camera'], 0))
        def unload():
            m = s.module
            if not r.i(m + 0x250) & 8: ret(0); return
            W(m + 0x250, 'I', r.i(m + 0x250) & ~8); s.w(s.task, *struct.unpack('<QQ', u.mem_read(x(1), 16))); say('thread'); ret(1)
        on(0x19598d0, unload)
        def search():
            st = r.i(s.place + 0x120); say('search %d' % (x(1) & 1)); W(s.place + 0x11c, 'I', r.i(s.place + 0x11c) & 0xffffffff | (0x800 if st in (0, 6) else 0))
            if st in (0, 6): W(s.place + 0x120, 'i', 1); ret(1)
            else: ret(0)
        on(0xb237cc, search)
        def load():
            e = x(0); i = (e - s.entities) // PLACE
            if r.b(e) & 2: ret(0); return           # as the exe's own function: something is there already
            W(e, 'B', r.b(e) | 2); say('load %d %s' % (i, name(1))); ret(1)
        on(0xb229d0, load); on(0xb1e508, lambda: (s.destroy((x(0) - s.entities) // PLACE), ret()))
        def center(): u.mem_write(x(1), bytes([1, s.answer('sky')])); say('ground ' + hx(*[struct.unpack('<f', struct.pack('<I', u.reg_read(UC_ARM64_REG_S0 + k) & 0xffffffff))[0] for k in range(3)])); ret()
        on(0xd42b40, center)
        def ahead():
            m = s.m; now = set(); P = lambda i: 'DeepHole_%d' % i if i < 41 else "DeepHole_13'" if i == 41 else 'CeilingClipper_%d' % (i - 42) if i < 59 else 'HotSpot_%d' % (i - 59); Q = lambda i: 'DeepHole_%d' % i if i < 41 else 'CeilingClipper_%d' % (i - 41)
            for k, base, n, f in ((0, 0x130 + 0x1f5, 69, P), (1, 0x1428 + 0x54d, 58, Q), (2, 0x27b8 + 0x785, 58, Q)): mem = bytes(u.mem_read(m + base, 0x40 * n)); now |= {'%d %s' % (k, f(i)) for i in range(n) if mem[0x40 * i]}
            [say('ahead %s %s' % ('+' if x in now else '-', x)) for x in now ^ s.ahead]; s.ahead = now; ret()
        on(0xb1ec34, ahead)
        # small maps that are asked for by number. What their actors do is made up here, and compared in beginreference.py
        on(0x1955f80, lambda: (say('turn %d' % (x(1) & 0xffffffff)), ret()))
        on(0x1959230, lambda: (s.asked.append('ignite %d' % (x(1) & 0xffffffff)), ret()))
        def made(): s.asked.append('made? %d' % (x(2) & 0xffffffff)); u.mem_write(r.q(x(1)), bytes([s.made.pop(0) if s.made else 1])); ret()
        on(0x1958f0c, made)
        # what the game data says about where the player is, and the large dungeons
        def note(): h, v = x(2) & 0xffffffff, x(1) & 1; (None if s.noted.get(h) == v else say('flag %08x %d' % (h, v))); s.noted[h] = v; ret()
        on(0xb20a48, note); on(0x8d433c, lambda: ret(s.parts[x(1)][1])); on(0xb2164c, lambda: ret(s.parts[x(1)][2])); on(0x802dec, lambda: (say('visible %d' % s.parts[x(1)][0]), ret()))
        def seen(): v = s.parts[x(1)][3]; u.mem_write(x(8), bytes([v & 1, v < 2])); ret()
        on(0xb223c4, seen)
        # the actors
        def far():
            sp = u.reg_read(UC_ARM64_REG_SP); i = (x(3) - s.m - 0xc7f8) // 0x58; k = s.answer('far'); at = struct.unpack('<3f', u.mem_read(x(2), 12)); say('far %d %s %s' % (i, name(1), hx(*at))); W(r.q(sp + 8), 'I', k)
            if k == 0: un = r.alloc(64); W(un, 'I', 1); s.w(x(3), un); s.units[i] = un
            ret()
        on(0xab92cc, far); on(0xd5b5fc, lambda: ret(s.actor_of[x(0)]))
        def connect(): l, a = x(0), x(1); s.w(l + 8, s.nodes[a]); W(l + 0x10, 'i', 7)
        on(0xb7cb84, connect); on(0x9de880, lambda: (s.w(x(0) + 8, s.nothing), W(x(0) + 0x10, 'i', -1), ret()))
        def alive(l): a = r.q(r.q(l + 8) + 0x40) if r.i(l + 0x10) != -1 else 0; return a if a and not 7 <= r.i(a + 0x24) <= 11 else 0
        on(0x74ad6c, lambda: ret(alive(x(0)))); on(0x753530, lambda: s.w(x(8), alive(x(0)), 0))
        on(0x86a288, lambda: (s.w(x(0), x(1)), W(x(0) + 8, 'B', 0), ret())); on(0x13f2064, lambda: (s.w(x(0), r.q(x(1)), 0), ret()))
        on(0xccc910, lambda: (say('fade %s' % s.names.get(x(0), '?')), ret())); on(0x1180fdc, lambda: (say('delete %s' % s.names.get(r.q(x(0)), '?')), ret()))
        on(0xb1a240, lambda: ret(s.valid[x(0)])); on(0xb1b154, lambda: (say('make %s' % s.names[x(0)]), W(x(0) + 0x98, 'I', r.i(x(0) + 0x98) & 0xffffffff & ~0x100000 | 0x50000), ret(0)))
        s.self = r.put(code(0xd65f03c0)); s.model_of = r.put(code(0xf9400400, 0xd65f03c0)); vt = r.put(b'\0' * 0x400); [s.w(vt + 8 * i, s.self) for i in range(128)]; s.w(vt + 0xf0, s.model_of); s.vt = vt      # ldr x0, [x0, #8]
        s.where = r.put(code(0xd65f03c0)); pv = r.put(b'\0' * 0x400); [s.w(pv + 8 * i, s.where) for i in range(128)]; s.w(pv + 0x90, s.self); s.w(pv, s.self); s.pv = pv
        u.hook_add(UC_HOOK_CODE, lambda *_: s._where(), begin=s.where, end=s.where); s.w(r.tls, vt); r.top = r.q(r.heap + 0x40); u.ctl_flush_tb(); r.reset()      # a thread of no known kind
    def w(s, a, *v): s.r.w(a, *v)
    def answer(s, n): return s.v['answers'].get(n, 1)
    def _where(s): p = s.v['at'] or (NAN, 0, 0); s.W(s.x(8), '3f', *p)      # vfunc +0x30(this, which), and the place for the answer in x8
    def mist(s):
        if s.answer('mist'): s.W(s.m + 0xf02c, 'bbhI', 0, 0, 0, 9); s.W(s.effects + 0x20, 'I', 9)
    def E(s, i): return s.entities + i * PLACE
    def destroy(s, i): e = s.E(i); s.W(e + 0x2d8, 'I', 0); s.W(e + 0x278, 'iiBB', NO_SET, 0, 0, 0); s.W(e, 'B', s.r.b(e) & ~7)
    def cell(s, n, size): o = s.r.put(b'\0' * size); s.w(s.r.q(G[n]), o); return o

    def make(s, path):
        r = s.r; W = s.W
        if not r.room(): r.reset()
        while True:
            d = r.load(path, s.docs.get); s.miss = set(); s._make(d)
            if not s.miss: break
            for p in sorted(s.miss): r.load(p, s.docs.get)
        i = r.i; m = s.m; s.counts = [i(m + o) for o in (0x3d88, 0x3d98, 0x3da8, 0x3db8)]; s.lists = [r.q(m + o) for o in (0x3d90, 0x3da0, 0x3db0, 0x3dc0)]; r.call(FINISH, m); return s
    def _make(s, d):
        r = s.r; W = s.W; u = s.u; s.log.clear(); s.bodies = set(); s.v = dict(at=None, bools=set(), answers={}); s.units = {}; s.actor_of = {}; s.nodes = {}; s.names = {}; s.valid = {}
        md = s.module = s.cell('module', 0x300); s.w(md + 0x28, d); W(md + 0x140, 'I', ENTITIES); s.entities = r.put(b'\0' * PLACE * ENTITIES); s.w(md + 0x148, s.entities); W(md + 0x250, 'I', 8); s.dump = r.put(b'\0' * 0x100)
        for k in range(ENTITIES): e = s.E(k); s.w(e + 0x28, s.dump); s.w(e + 0x138, s.dump); W(e + 0x278, 'i', NO_SET); s.w(e + 0x288, 0xffffffffffffffff)
        for n in ('procs', 'events', 'world', 'vfr', 'caves', 'forest', 'compose', 'system', 'cull2', 'reset'): setattr(s, n, s.cell(n, 0x600))
        g = r.put(bytes(0x100)); W(g + 8, 'B', 1); s.w(s.compose + 0x138, g)
        ar = s.cell('areas', 0x1000)
        for k, b in enumerate(s.areas): root = struct.unpack_from('<I', b, 12)[0]; s.w(ar + 0x988 + 16 * k, r.put(b)); W(ar + 0x990 + 16 * k, 'IB', root, b[root] if root else 0)
        s.noted = {}; s.parts = {}; s.ids = {}; s.frames = 0
        s.place = s.cell('place', 0x400); s.w(r.q(G['rails']), 0); p = s.cell('pre', 0x400); pool = r.put(b'\0' * 0x40); s.links = r.put(b'\0' * 0x20 * 8); s.w(p + 0x240, pool); s.radii = {}; s.forbid = [0, 0]; s.camera = r.put(struct.pack('<2Q', p, p)); s.infos = r.put(bytes(0xd8 * 96)); W(p + 0x70, 'I', 96); s.w(p + 0x78, s.infos); s.graphics = r.put(bytes(0x4300)); W(s.graphics + 0x42a8, 'B', 1); W(s.graphics + 0x42c4, 'I', 80); s.w(s.graphics + 0x42c8, r.put(bytes(640))); W(s.graphics + 0x42d4, 'I', 80); s.w(s.graphics + 0x42d8, r.put(bytes(640))); s.shown = {}; W(pool + 0x20, 'I', 8); s.w(pool + 0x28, s.links); s.reference = r.put(b'Reference\0'); a = r.put(b'\0' * 0x700); s.body = r.put(b'\0' * 0x100); s.w(p + 8, a); s.w(a + 0x5f8, s.body); W(s.procs + 0x424, 'I', 0)
        t = s.cell('tera', 0x100); s.w(t + 0x88, r.put(b'\0' * 0x9600)); s.w(s.caves, r.put(b'\0' * 0x100)); s.w(s.reset + 0x48, r.put(b'\0' * 64)); g = r.put(b'\0' * 0x40); s.w(g, s.pv); a = r.put(b'\0' * 0x40); s.w(a, g); s.w(r.q(G['actors']), a)
        s.w(r.q(G['culling']), 0); s.effects = r.put(b'\0' * 0x40); s.w(G['pool'], r.put(struct.pack('<Q', s.effects))); s.w(G['size'], r.put(struct.pack('<Q', 0x40)))
        g = s.data = s.cell('data', 0xd00); s.flags = r.put(b'\0' * 0x18 * 4); s.w(g + 0x18, s.flags); W(g + 0x10, 'I', 4); hs = [s.extend, Forced] + [Shown] * s.known; tab = [0] * 16
        for k, h in enumerate(hs):
            j = h % 16
            while tab[j]: j = (j + 1) % 16
            tab[j] = h | k << 32
        s.w(g + 0x20, r.put(struct.pack('<16Q', *tab))); W(g + 0x2c, 'I', 16); s.ints = r.put(b'\0' * 0x28); s.w(g + 0xd8, s.ints); W(g + 0xd0, 'I', 1); s.w(g + 0xe0, r.put(struct.pack('<Q', Counter))); W(g + 0xec, 'I', 1)
        s.obj = r.put(b'\0' * 0x200); s.w(s.obj, s.vt); comps = [0] * 64; comps[9] = comps[29] = comps[51] = s.obj; c = r.put(struct.pack('<64Q', *comps)); s.scene = r.put(b'\0' * 0x100); W(s.scene + 0x50, 'i', 64); s.w(s.scene + 0x58, c)
        s.task = r.put(b'\0' * 32); s.pause = r.put(b'\0' * 0x20); t = r.put(b'\0' * 0x40); s.w(t, r.put(struct.pack('<I', 0xc67e547e)), r.put(b'\0' * 16)); W(t + 0x14, 'I', 1); s.w(s.pause + 0x10, t)
        # the exe never sets the three words at +0xc2a0 before it reads them: what the memory held before counts. -1 is what they are when there is none
        s.nothing = r.put(b'\0' * 0x80); s.m = r.alloc(SIZE); u.mem_write(s.m, b'\0' * SIZE); r.call(CTOR, s.m, r.put(b'\0' * 16), s.scene); u.mem_write(s.m + 0xc300, bytes(u.mem_read(A(0x38234e8), 0xcc))); u.mem_write(s.m + 0xc3d0, bytes(u.mem_read(A(0x38235b4), 0xc8))); s.ahead = set(); s.W(s.m + 0xc2a0, '3i', -1, -1, -1); r.call(SETUP, s.m); s.last = {}
    # the DisplayRadius of an actor that stands for an island, made up. None: ActorInfo does not know it
    def radius(s, n):
        if n not in s.radii:
            i = len(s.radii); v = s.radii[n] = (1000.0, 3000.0, None, 6000.0, 500.5, 0.0, 9999.0)[sum(n.encode()) % 7]
            if v is not None: row = s.r.put(bytes(0x100)); s.W(row + 0xac, 'f', v); s.w(s.infos + 0xd8 * i + 200, row)
        return list(s.radii).index(n)
    # ---- a PreActor that is part of an island's far model
    def merge(s, sky, n, flags):
        r = s.r; p = r.put(b'\0' * 0x100); s.W(p + 0x98, 'I', flags); s.names[p] = 'p%d.%d' % (sky, n); s.valid[p] = 1; k = s.m + 0xc7e0 + sky * 0x58; head = k + 0x28; off = r.i(k + 0x3c); node = r.put(b'\0' * 0x40); s.w(node + 0x10, p); last = r.q(head)
        # head: prev, next. The link of a node is at off
        l = node + off; s.w(l, last, head); s.w(last + 8, l); s.w(head, l); s.W(k + 0x38, 'I', r.i(k + 0x38) + 1); return p
    def actor(s, name, state, model=False, far=False):
        r = s.r; a = r.put(b'\0' * 0x600); s.w(a, s.vt); s.W(a + 0x24, 'i', state); cs = r.put(b'\0' * 0x400); s.w(a + 0x228, cs)
        if far:
            g = r.put(b'\0' * 0x20); t = r.put(b'\0' * 0x300) if model else 0; s.w(g, s.vt, t); s.w(cs + 8, g)
            if t: s.shown[t] = name; W = s.W; W(t + 0x20, 'i', 1); s.w(t + 0x60, s.graphics)
        elif model: s.w(cs + 0x170, s.obj)
        n = r.put(b'\0' * 0x80); s.w(n + 0x40, a); s.W(n + 0x48, 'i', 7); s.nodes[a] = n; s.names[a] = name; return a

    # ---- a PreActor of a large dungeon. 0 to 3: seen from afar. 4 to 7: the one that such a one stands for. From 8 on: a part of the frame
    def part(s, i, flags, info):
        r = s.r; p = r.put(b'\0' * 0x100); f = r.put(b'\0' * 0x200); s.W(f + 0xbe, 'B', info); s.w(p + 0x18, f); s.W(p + 0x98, 'I', flags); s.W(p + 0xf0, 'II', 0x7fffffff, 0x7fffffff); s.parts[p] = [i, 0, 0, 2]; s.ids[i] = p; return p

    # ---- what happens between two frames
    def event(s, e):
        r = s.r; W = s.W; f = e.split(' '); k = f[0]; n = [int(v) for v in f[1:]]
        if k == 'L':
            e = s.E(n[0]); W(e + 0x2d8, 'I', 0)
            if r.i(e + 0x278) == NO_SET and n[0] % 11 != 5: W(e + 0x278, 'i', n[0] % 56)
        elif k == 'U': s.destroy(n[0])
        elif k == 'T': r.call(ON_THREAD, s.task); W(s.module + 0x250, 'I', r.i(s.module + 0x250) | 8)
        elif k == 'S': W(s.place + 0x120, 'i', n[0])
        elif k == 'F': un = s.units[n[0]]; W(un, 'I', 3); s.actor_of[un] = s.fars[n[0]] = s.actor('f%d' % n[0], n[1], n[2], True) if n[1] >= 0 else 0
        elif k == 'f': W(s.fars[n[0]] + 0x24, 'i', n[1]) if s.fars[n[0]] else None
        elif k == 'V':      # how far its model is: ready, none yet, given already, one that goes to the other list
            for t, x in s.shown.items():
                if x == 'f%d' % n[0]: W(t + 0x20, 'i', (1, 0, 1, 3)[n[1]]); W(t + 0x241, 'B', n[1] == 2)
        elif k == 'H': W(s.m + 0xed38, 'II', n[0], n[1])       # what ExecuteSetSkyVisible sets (0x7101dc8ed4)
        elif k == 'h': W(s.m + 0xed30, 'I', r.i(s.m + 0xed30) & 0xfff7ffff | n[0] << 19)
        elif k == 'K': W(s.effects + 0x20, 'I', 0)
        elif k == 'M': s.merged.setdefault(n[0], []).append(s.merge(n[0], n[1], n[2]))
        elif k == 'P': p = s.merged[n[0]][n[1]]; s.valid[p] = n[2]; W(p + 0x98, 'I', r.i(p + 0x98) & 1 | n[3]); a = s.actor('a%d.%d' % (n[0], n[1]), n[4], n[5]) if n[4] >= 0 else 0; s.w(p + 0x20, a | (n[6] if a else 0))
        elif k == 'R':      # a prefab: which name, and its place
            t = r.put(('Work/Banc/Scene/Prefab/' + PREFABS[n[0]]).encode() + b'\0'); p = r.put(struct.pack('<Q', t)); a = r.put(struct.pack('<12f', *[v / 4 for v in n[1:]])); s.asked.append('number %d' % (r.call(A(0x1958c8c), s.m, p, a) & 0xff)); s.prefabs = True
        elif k == 'Q': s.made = n[1:]; s.asked.append('state %d' % (r.call(A(0x1958d7c), s.m, n[0]) & 0xffffffff)); s.made = []
        elif k == 'I': r.call(A(0x19590dc), s.m, n[0])
        elif k == 'G': g = r.put(bytes(16)); r.u.reg_write(UC_ARM64_REG_X8, g); r.call(A(0x1956084), s.m, n[0] & 0xff, n[1]); g = r.i(g); s.asked.append('unload %s' % ('-' if not g >> 8 & 1 else g & 1))
        elif k == 'D':
            p = s.part(n[0], 0, 0x10 * n[1]); s.w(s.m + 0xebc0 + 8 * n[0], p); l = s.links + 0x20 * n[0]
            if n[2]: W(p + 0xf4, 'I', n[0]); W(l, 'II', 0x7fffffff, 0x7fffffff); s.w(l + 8, s.part(n[0] + 4, 0, 0), p, s.reference)
        elif k == 'N':
            c, at = r.i(s.m + 0xebf0), r.i(s.m + 0xebec)
            if c < 32: s.w(r.q(s.m + 0xebe0) + 8 * ((at + c) % 32), s.part(8 + s.frames, n[0], 2 * n[1])); W(s.m + 0xebf0, 'I', c + 1); s.frames += 1
        elif k == 'O':
            p = s.ids[n[0]]; s.parts[p][1:] = n[1:4]
            if n[0] >= 8: W(p + 0x98, 'I', n[4]); a = s.actor('d', n[5], False) if n[5] >= 0 else 0; s.w(p + 0x20, a | (n[6] if a else 0))
        elif k == 'B':      # the start, as the sequence has it (0x710128db44)
            s.log.clear(); at = r.put(struct.pack('<4I', *[v & 0xffffffff for v in n], 0)); below = r.call(A(0x128dc1c), s.m, at) & 1; r.call(A(0xb12aa0), s.m, below ^ 1, 1, r.put(struct.pack('<4f', NAN, 0, 0, 0)), 0); s.asked += sorted('start ' + x for x in s.log); s.log.clear()
        elif k == 'X':      # the forest goes, for the sequence. Which one is there is made up
            W(s.m + 0xed40, 'b', n[0]); r.call(A(0x11fbe80), s.m); s.asked.append('forest %d' % struct.unpack('b', bytes(s.u.mem_read(s.m + 0xed40, 1))))
        elif k == 'Y': s.v['answers']['forest'] = n[0]; s.asked.append('gone %d %d' % (r.call(A(0x115f468), s.m) & 1, *struct.unpack('b', bytes(s.u.mem_read(s.m + 0xed40, 1)))))
        elif k == 'W': r.call(A(0xb1fa00), s.m, r.put(struct.pack('<4f', NAN, 0, 0, 0)))
    def frame(s, v):
        r = s.r; W = s.W; s.v = v; s.log.clear(); W(s.m + 0xed20, '3f', *(v['base'] or (NAN, 0, 0))); W(s.pause, 'I', v['paused']); W(s.flags + 0x16, 'B', s.extend in v['bools']); W(s.flags + 0x18 + 0x16, 'B', Forced in v['bools']); W(s.flags + 0x30 + 0x16, 'B', Shown in v['bools']); W(s.ints + 0x1c, 'i', v['counter']); W(s.vfr + 8, 'f', v['dt'])
        W(s.place + 0x11c, 'I', 0); h = v['answers'].get('hides', 2)
        if h == 2: s.w(r.q(G['culling']), 0)
        else: s.w(r.q(G['culling']), s.hide); W(s.hide + 0x18, 'I', 0x202 if h else 0)
        r.call(UPDATE, s.m, s.pause)
        for l in (0x42c0, 0x42d0):
            for i in range(r.i(s.graphics + l)): t = r.q(r.q(s.graphics + l + 8) + 8 * i); s.log.append('draw %s' % s.shown[t]); W(t + 0x241, 'B', r.b(t + 0x241) & ~2)
            W(s.graphics + l, 'I', 0)
        return '\n'.join(sorted(s.log) + s.state() + (s.ask(v['ask'].split(' ')) if v.get('ask') else []))      # within a frame the order between different things says nothing
    def state(s):
        r = s.r; m = s.m; mem = s.u.mem_read; o = ['asked ' + x for x in s.asked]; s.asked = []; fl = r.i(m + 0xed30) & 0xffffffff; I = lambda a: r.i(m + a)
        o.append('is %08x %d %d %d %d %d %d %d %016x %016x %08x' % (fl, r.b(m + 0xed2c), I(0xc2a0), I(0xc2a4), I(0xc2a8), I(0xc2ac), I(0xc2c0), struct.unpack('<b', mem(m + 0xf03d, 1))[0], r.q(m + 0xc2f0), r.q(m + 0xc2e8), I(0xc498) & 0xffffffff))
        o.append('of %016x %016x %s %s %x %x %x' % (r.q(m + 0xc2b0), r.q(m + 0xc2b8), bytes(mem(m + 0xc2c4, 32)).hex(), bytes(mem(m + 0xc4a0, 128)).hex().rstrip('0'), r.i(s.events + 0xa8) >> 4 & 3, r.i(s.body + 0x68) >> 3 & 1, r.i(s.place + 0x11c) & 0x4800))
        a = bytes(mem(s.entities, PLACE * ENTITIES)); now = {}
        for i in range(ENTITIES):
            st = a[i * PLACE + 0x2d8] & 7; b = a[i * PLACE] >> 1 & 1
            if st or b: set_, kind = struct.unpack_from('<ii', a, i * PLACE + 0x278); now[i] = '%d.%d.%d%s' % (st if st != 5 else 50 + (a[i * PLACE + 0x2d8] >> 6), set_ if set_ != NO_SET else -1, kind, '*' if a[i * PLACE + 0x280] else '') + ('g' if a[i * PLACE + 0x281] else '')
        o.append('maps ' + ' '.join('%d:%s' % (i, now.get(i, '-')) for i in sorted(now.keys() | s.last.keys()) if now.get(i) != s.last.get(i))); s.last = now
        b = bytes(mem(m + 0xc7e0, 0x58 * 0x45)); sk = ''.join('%d' % (b[0x58 * i + 0x50] | b[0x58 * i + 0x51] << 1 | b[0x58 * i + 0x52] << 2) for i in range(s.counts[0])); o.append('skies ' + sk); 
        o.append('forbids %d %d' % tuple(s.forbid))
        if s.prefabs:
            k = min(I(0xf024), 3); a = bytes(mem(m + 0xf018, 9)); base = I(0xed10) * I(0xed14) * 4 + (I(0x3d88) + I(0x3da8) + I(0x3d98)) * 2 + 12
            o.append('prefabs %s wait %d' % (' '.join('%d.%d.%d' % (a[3 * i], struct.unpack('<b', a[3 * i + 1:3 * i + 2])[0], a[3 * i + 2]) for i in range(k)) or '-', I(0xed58)))
            o.append('places ' + ' '.join(hashlib.md5(bytes(mem(s.E(base + i) + 0x248, 48))).hexdigest()[:8] if r.b(s.E(base + i)) & 2 else '-' for i in range(6)))
        if s.ids: q = r.q(m + 0xebe0); o.append('dungeon %s %s' % (''.join('%d' % (r.q(m + 0xebc0 + 8 * i) != 0) for i in range(4)), ' '.join('%d:%x' % (s.parts[p][0], r.i(p + 0x98) & 0xffffffff) for p in (r.q(q + 8 * ((I(0xebec) + i) % 32)) for i in range(I(0xebf0))))))
        if s.merged: o.append('parts ' + ' '.join('%d' % (r.i(p + 0x98) & 1) for i in sorted(s.merged) for p in s.merged[i]))
        return o
    # ---- questions about the maps, which do not change anything
    def ask(s, q):
        """where, the place of an actor, its map, dynamic, how it is looked for, and what the collision says: is there any, its unit, its body, ground at the place, bit of a change, strict; then two maps"""
        r = s.r; m = s.m; W = s.W; q = [struct.unpack('<f', struct.pack('<I', int(x, 16)))[0] for x in q[:6]] + [int(x) for x in q[6:]]; o = []; md = s.module; d = r.q(md + 0x28); W(d + 0x164, 'I', 9)
        at = r.put(struct.pack('<4f', *q[:3], 0)); text = r.put(bytes(0x200)); b = r.put(struct.pack('<QI4x', text, 0x100)); I = lambda: r.i(b)
        n = r.put(bytes(32)); r.call(A(0xe64228), m, *[n + 4 * i for i in range(6)]); o.append('progress %d %d %d %d %d %d' % struct.unpack('<6i', s.u.mem_read(n, 24)))
        s.u.mem_write(text, bytes(0x200)); r.call(A(0xd0b028), m, b, at); path = r.cstr(text); s.u.mem_write(text, bytes(0x200)); r.call(A(0x19594b4), m, b, at); o.append('at %s|%s' % (path, r.cstr(text)))
        s.u.mem_write(text, bytes(0x200)); k = r.call(A(0x85e388), m, b, q[13]) & 1; o.append('mark %s hole %d' % (r.cstr(text) if k else '-', r.call(A(0x195827c), m, at) & 1))
        o.append('status %d set %d' % (r.call(A(0x13e614c), md) & 0xffffffff, struct.unpack('<i', struct.pack('<I', r.call(A(0x1955f14), md, q[13]) & 0xffffffff))[0]))
        o.append('field %d' % (r.call(A(0x1728f80), 1, 0) & 1))
        p = r.put(bytes(0x100)); W(p + 0x40, '3f', *q[3:6]); W(p + 0x98, 'I', q[7] << 22 | 0x10); W(p + 0x14, 'I', (q[6] & 0x3ff) << 22); W(p + 0x94, 'H', q[8]); a = r.put(bytes(0x400)); W(a + 0x2b4, '3f', *q[:3]); s.w(a + 0x370, p)
        c = r.q(s.scene + 0x58); old = r.q(c + 72); g = r.put(bytes(0xc00)); s.w(g, s.vt); W(g + 0xb61, 'B', q[12] >> 1); s.w(c + 72, g if q[9] else 0); s.bodies_say = q[10], q[11], q[12] & 1; s.covered = '-'
        k = r.call(A(0x826de0), m, a, q[14]) & 0xffffffff; s.w(c + 72, old); o.append('pause %d %s' % (k, s.covered)); return o
    def begin(s, path, known=True): s.known = known; s.fars = {}; s.merged = {}; s.asked = []; s.made = []; s.prefabs = False; s.make(path); s.hide = s.r.put(b'\0' * 0x100); return s
