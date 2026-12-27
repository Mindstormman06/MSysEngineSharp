# Has the TotK 1.2.1 exe load maps of the game (engine::banc::BancEntity, and in it game::banc::InitPreActorMapData, 0x7100770cf0), and writes what it puts into each PreActor,
# for tools/MSysEngineSharp.Verify --fill. The maps are those of the romfs. Made up are the save data and the state of the scene.
# usage: fillreference.py <main121> <sdk121.bin> <infos.pickle of MSysROMSharp/tools/BancFiles> <romfs> <output .txt.gz> <maps> <seed>
import gzip, multiprocessing, os, random, struct, sys, time, zlib
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'MSysROMSharp', 'tools', 'BancFiles'))
import bancexe as B
from bancexe import *

G_SCENE = 0x710462e180; LISTS = (0xce0c4dfe, 0x9c549e51, 0xed6b585d)
HOLES, COLUMNS, ROWS, SKIES, CAVES = 41, 10, 8, 65, 202
DRAGONS = 'Scene/Component/DragonMgrParam/Default.game__scene__DragonMgrParam.bgyml'
# maps with what is rare: the actors that also calculate while the game loads, the dragons, the frame of a large dungeon, actors in a swarm of gloom
RARE = ['Banc/MainField/%s.bcett.byml' % m for m in ('H-7_Dynamic', 'Sky/Set_SkyIsland_Zora_H-4_Sky_Static', 'Cave/Cave_Hebra_0030_GroupSet_000_Dynamic', 'E-4_Static', 'LargeDungeon/LargeDungeonWind_Static', 'DeepHole/Set_DragonRail_Static',
    'LargeDungeon/Set_DragonBattleAndZeldaCatch_Static', 'F-4_Static')] + ['Banc/MinusField/E-4_Static.bcett.byml'] + ['Banc/%s_Static.bcett.byml' % m for m in ('MainField/A-8', 'MainField/C-2', 'MainField/I-4', 'MinusField/G-2')]; SKY, WIND = RARE[1], RARE[4]
FIRST_SKY = HOLES * 2 + 2 + COLUMNS * ROWS * 4; FIRST_CAVE = FIRST_SKY + SKIES * 2; FIRST_DUNGEON = FIRST_CAVE + CAVES * 2; EDGES = (0, HOLES, HOLES * 2, HOLES * 2 + 2, FIRST_SKY, FIRST_SKY + SKIES, FIRST_CAVE, FIRST_CAVE + CAVES, FIRST_DUNGEON, FIRST_DUNGEON + 5, FIRST_DUNGEON + 10, FIRST_DUNGEON + 13, FIRST_DUNGEON + 16)
MODEL = 0x2800; E = None      # MODEL: whether the renderer has room for its model. There is no renderer here

def mix(h, seed, n): return ((h ^ h >> 32 ^ seed * 0x9e3779b1) * 0x85ebca6b >> 13 & 0xffff) % n       # the same in the checker
def boolean(h, seed): v = mix(h, seed, 6); return None if v < 2 else (v < 4, bool(v & 1))               # (it is an ordinary one, its value)
def gone(h, seed): v = mix(h, seed + 7, 5); return None if v < 2 else v == 2
def listed(h, seed, k): return mix(h, seed + 11 + k, 7) == 0

class Fill(Banc):
    def __init__(s, *a):
        super().__init__(*a); s.hook(DISABLE, lambda x0, *_: s.events.setdefault(x0, []).append('d')); s.hook(ENABLE, lambda x0, *_: s.events.setdefault(x0, []).append('e')); s.events = {}; s.seed = 0
        me = s.put(code(0xd65f03c0)); vt = s.put(struct.pack('<8Q', *[me] * 8)); s.scene = s.zero(0x200); s.comps = s.zero(8 * 52); s.word(s.scene + 0x50, 52); s.w(s.scene + 0x58, s.comps); m = s.zero(0x500); s.w(m + 0x1e8, s.scene); s.w(s.q(G_SCENE), m)
        b = s.loader = s.alloc(0xf200); s.w(s.comps + 0x30, b); s.vt = vt; d = s.dragons = s.zero(0x40); s.slots = s.zero(0x68 * 64); s.w(d, vt); s.w(d + 0x18, s.load(DRAGONS, s.document)); s.word(d + 0x30, 64); s.w(d + 0x38, s.slots); assert not s.absent and s.q(d + 0x18)
        s.judge = s.zero(0x200); s.w(s.judge, vt); s.w(s.q(s.q(G_ACTOR)), s.judge)
        ret = code(0xd65f03c0); s.u.mem_write(BOOL_EXP, ret); s.hook(BOOL_EXP, s._exp); s.u.ctl_flush_tb(); s.state = [(a, bytes(s.u.mem_read(a, len(d)))) for a, d in s.state]; s.end = max(s.end, s.q(s.heap + 0x40)); s.table = None
    def _exp(s, mgr, out, h, *_):
        v = boolean(h & 0xffffffff, s.seed); ok = v is not None and not v[0]
        if ok: s.u.mem_write(out, bytes([v[1]]))
        s.u.reg_write(X[0], int(ok))
    def attempt(s, data, matrix):
        """The state is put back first, so what is made up here goes in at the first call after it."""
        s.events.clear(); s.fresh = True; super().attempt(data, matrix)
    def call(s, f, *a):
        if getattr(s, 'fresh', False):
            s.fresh = False; b = s.loader; u = s.u; entity, forest, all_ = s.setting; u.mem_write(b, bytes(0xf200)); s.w(b, s.vt); s.w(s.comps + 0x10, s.dragons); u.mem_write(s.slots, bytes(0x68 * 64)); [s.w(s.slots + 0x68 * i + 0x48, s.zero(0x60)) for i in range(64)]; u.mem_write(s.judge + 0xd0, bytes([all_])); s.w(s.comps + 0x30, b if forest >= 0 else 0)
            s.word(b + 0x3da8, HOLES); s.word(b + 0xed10, COLUMNS, ROWS); s.word(b + 0x3d88, SKIES); s.word(b + 0x3d98, CAVES); u.mem_write(b + 0xed40, bytes([max(forest, 0)]))
            s.w(b + 0xebe0, s.zero(8 * 32)); s.word(b + 0xebe8, 32)
            for i in range(SKIES): l = b + 0x58 * i + 0xc808; s.w(l, l, l); s.word(l + 0x10, 0, 0)
            d = s.q(s.q(G_GAMEDATA)); u.mem_write(d, bytes(0x2000)); g, flags, names = s.made or ((), (), ())
            k = sorted((h, gone(h, s.seed)) for h in {h ^ x for h in g for x in (0, 2)} if h and gone(h, s.seed) is not None); s.word(d + 0xc58, len(k)); s.w(d + 0xc60, s.put(b''.join(struct.pack('<QIB3x', h, 0, v) for h, v in k) + bytes(16)))
            plain = [(h, boolean(h, s.seed)[1]) for h in sorted(flags) if (boolean(h, s.seed) or (0,))[0]]; own = [(1, 0)]
            s.word(d + 0x10, len(plain) + 1); s.w(d + 0x18, s.put(b''.join(struct.pack('<QQIHBx', 0, 0, 0, 0, v) for h, v in [*plain, (1, 0)]))); s.map(d + 0x20, [(h, i) for i, (h, _) in enumerate(plain)] + [(1, len(plain))])
            e = s.zero(0x20 * 3); s.word(d + 0xc10, 3); s.w(d + 0xc18, e); s.map(d + 0xc20, [(h, i) for i, h in enumerate(LISTS)])
            for i in range(3): s.word(e + 0x20 * i + 0x18, 1); s.map(e + 0x20 * i + 8, [(h, 1) for h in sorted(names) if listed(h, s.seed, i)])
        return super().call(f, *([a[0], a[1], a[2], s.setting[0], *a[4:]] if f == UNITS else a))
    def map(s, at, pairs):
        """A table with open addressing: pointer, and the size at +0xc."""
        n = 2 * len(pairs) + 3; t = [(0, 0)] * n
        for h, v in pairs:
            j = h % n
            while t[j][0]: j = (j + 1) % n
            t[j] = (h, v)
        s.w(at, s.put(b''.join(struct.pack('<II', *x) for x in t))); s.word(at + 0xc, n)
    def actors_of(s):
        n = s.i(s.group + 0x10); b = bytes(s.u.mem_read(s.units, UNIT * n)); return [(s.units + UNIT * i, b[UNIT * i:UNIT * i + UNIT]) for i in range(n)]
    def go(s, data, seed, setting):
        s.setting = (setting[0], -1, setting[2]); s.seed = seed; s.made = None; u = lambda b, o, f='I': struct.unpack_from('<' + f, b, o)[0]
        s.run(data); L = s.actors_of(); s.made = [u(b, 0x88, 'Q') for _, b in L] , s.flags_of(data), [u(b, 8) for _, b in L]; s.setting = setting
        s.run(data); L = s.actors_of(); no = {}; at = {a: i for i, (a, _) in enumerate(L)}; pool = bytes(s.u.mem_read(s.links, 0x20 * MAX_LINKS)); number = lambda p: no.setdefault(p, len(no)) if p else -1; out = []
        for i, (a, b) in enumerate(L):
            to = []; k = u(b, 0xf0)
            while k != NO_LINK:
                k, _, x, y, name = struct.unpack_from('<IIQQQ', pool, 0x20 * k)
                if x != a: break           # an actor's links end where those of the next one begin
                to.append('%d %s' % (at.get(y, -1), s.cstr(name)))
            out.append('%x %x %x %x %x %x %08x %s %08x %d %d %d %08x' % (u(b, 0x88, 'Q'), u(b, 0x98) & ~MODEL, u(b, 0x14), u(b, 0x9c, 'H'), u(b, 0x94, 'H'), u(b, 0xc), u(b, 0x10), ''.join(s.events.get(a, ())) or '-', zlib.crc32(b[0x40:0x7c]), *[number(u(b, o, 'Q')) for o in (0xd8, 0xe0, 0xe8)], zlib.crc32('|'.join(to).encode()) if to else 0))
        b = s.loader; q = s.q(b + 0xebe0); out.append('dungeon %s %s' % (','.join('%d' % at.get(s.q(b + 0xebc0 + 8 * i), -1) for i in range(4)), ','.join('%d' % at[s.q(q + 8 * i)] for i in range(s.i(b + 0xebf0))) or '-') if setting[1] >= 0 else 'dungeon none -'); return out
    def flags_of(s, data):
        """The hashes of everything that could be the name of a bool."""
        n = struct.unpack_from('<I', data, 8)[0]; size = struct.unpack_from('<I', data, n)[0] >> 8; o = struct.unpack_from('<%dI' % (size + 1), data, n + 4); t = [data[n + a:n + b - 1] for a, b in zip(o, o[1:])]; out = {murmur3(x) for x in t}
        for x in t:
            if b'/' in x: out.add(murmur3(x.rsplit(b'/', 1)[1].split(b'.')[0]))
        return out

def start(prefix, sdk, infos, root): global E, R; P.load_image(prefix); R = Romfs(root); E = Fill(pickle.load(open(infos, 'rb')), R.tables()[0], R, open(sdk, 'rb').read())
def work(a):
    m, seed, setting = a
    try: return ['# %s|%d|%d %d %d' % (m, seed, *setting), *E.go(R(m), seed, setting)]
    except Exception as e: import traceback; return ['! %s %r %s' % (m, e, traceback.format_exc()[-300:])]
if __name__ == '__main__':
    t = time.time(); a = sys.argv[1:5]; n, seed = int(sys.argv[6]), int(sys.argv[7]); r = random.Random(seed); M = Romfs(a[3]).maps(); L = []
    big = [m for m in M if os.path.getsize('%s/%s.zs' % (a[3], m)) > 1500]; rest = [m for m in M if 'MainField' not in m and 'MinusField' not in m]      # most of the 137,000 maps are parts with next to nothing in them
    for m in sorted({*r.sample(big, min(n // 2, len(big))), *r.sample(rest, min(n // 4, len(rest))), *r.sample(M, n - n // 2 - n // 4)}): L.append((m, r.randrange(1 << 20), (r.randrange(1011), r.choice((-1, 0, 1, 2, 2, 3)), int(r.random() < .15))))
    for k, m in enumerate(RARE): L += [(m, r.randrange(1 << 20), (e, f, 0)) for e, f in ((100 + k, 1), (500 + k, 2), (1000, 0), (300, -1))]
    L += [(m, r.randrange(1 << 20), (e + d, f, 0)) for m, f in ((SKY, 2), (WIND, 1)) for e in EDGES for d in (-1, 0) if e + d >= 0]
    with multiprocessing.Pool(12, start, a) as pool: got = pool.map(work, L, 2)
    bad = [x[0] for x in got if x[0][0] == '!']; print(*bad[:5], sep='\n'); out = [y for x in got if x[0][0] == '#' for y in x]
    with gzip.GzipFile(sys.argv[5], 'wb', mtime=0) as f: f.write('\n'.join(out).encode() + b'\n')
    print(len(got), 'maps,', len(bad), 'failed,', len(out) - 2 * (len(got) - len(bad)), 'PreActors,', round(time.time() - t), 's')
