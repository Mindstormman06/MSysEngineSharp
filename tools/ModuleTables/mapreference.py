# Makes the reference for the check of the map loading: walks over the maps of the game, and what the TotK 1.2.1 exe loads and gives back on the way (mapexe.py).
# Usage: python mapreference.py <image prefix> <documents.pkl of ../../../MSysROMSharp/tools/ParamSchema/collect.py> <romfs> <out.gz> [cases] [seed] [processes] [first]
import sys, os, gzip, random, struct, multiprocessing, zstandard
import mapexe as M
FIELD = 'Banc/GameBancParam/MainField.game__banc__GameBancParam.bgyml'
def murmur3(b):
    rot = lambda k: (k * 0xcc9e2d51 & 0xffffffff) << 15 & 0xffffffff | (k * 0xcc9e2d51 & 0xffffffff) >> 17
    h = 0; n = len(b); m = n & ~3
    for k in struct.unpack('<%dI' % (m // 4), b[:m]): h ^= rot(k) * 0x1b873593 & 0xffffffff; h = ((h << 13 | h >> 19) & 0xffffffff) * 5 + 0xe6546b64 & 0xffffffff
    h ^= (rot(int.from_bytes(b[m:], 'little')) * 0x1b873593 & 0xffffffff) ^ n; h = (h ^ h >> 16) * 0x85ebca6b & 0xffffffff; h = (h ^ h >> 13) * 0xc2b2ae35 & 0xffffffff; return h ^ h >> 16
r_name = lambda e, i: e.r.cstr(e.r.q(e.lists[0] + 0x60 * i + 8)).encode()
r_f32 = lambda r, a: struct.unpack('<f', struct.pack('<I', r.i(a) & 0xffffffff))[0]
f32 = lambda v: struct.unpack('<f', struct.pack('<f', v))[0]

class Walk:
    def __init__(s, e, seed):
        s.e = e; s.g = random.Random(seed); g = s.g; s.field = g.random() < 0.93; s.path = FIELD if s.field else g.choice(OTHERS); s.h = random.Random(seed ^ 0x77); e.begin(s.path, s.h.random() < 0.9); s.names = [murmur3(r_name(e, i)) for i in range(e.counts[0])]; s.out = []; s.gsys = s.h.choice((0, 0.02, 0.5)); r = e.r
        s.marks = [[struct.unpack('<15f', r.u.mem_read(l + 0x60 * i + 0x10, 60)) for i in range(n)] for n, l in zip(e.counts, e.lists)]; s.flags = [r.i(e.lists[3] + 0x60 * i + 0x50) & 0xffffffff for i in range(e.counts[3])]
        s.quick = g.choice((0.05, 0.2, 0.5, 1)); s.yes = g.choice((1, 0.9, 0.6)); s.at = None; s.goal = (0, 0, 0); s.steps = 0; s.bools = set(); s.base = None; s.left = 0; ev = []; s.kind = g.choice((0, 0, 0, 1, 2, 2, 2, 3, 4)); s.hides = 2; s.prefab = g.choice((0, 0, 0.05, 0.3, 1)); s.last = 0; s.ahead = g.random() < 0.25; s.dungeon = s.field and s.kind == 3 or g.random() < 0.1; s.near = {}; s.starts = random.Random(seed ^ 0x5a5a).random() < 0.6
        if s.field:
            for i in g.sample(range(e.counts[0]), g.choice((0, 3, 10))):
                for n in range(g.randint(1, 3)): ev.append('M %d %d %d' % (i, n, g.choice((0, 0, 0, 0x80, 0x100000, 0x400, 0x40000, 0x100))))
            if g.random() < 0.2: ev.append('S 6')
        for x in ev: e.event(x)
        s.out.append('case\t%s\t%s\t%d\t%s' % (s.path, ';'.join(ev), e.known, ','.join('%s=%s' % (k, '-' if v is None else M.hx(v)) for k, v in e.radii.items()))); s.bools.add(M.Shown)
    def place(s):
        g = s.g; k = s.kind if g.random() < 0.8 else 4
        if k == 4 or not s.field: s.goal = (g.uniform(-5200, 5200), g.uniform(-900, 3300), g.uniform(-4200, 4200)) if s.field else (g.uniform(-300, 300), g.uniform(-100, 200), g.uniform(-300, 300))
        else:
            i = g.choice((13, 29, 35, 1, 9, 23, 30)) if k == 2 and g.random() < 0.3 else g.randrange(s.e.counts[k]); m = s.marks[k][i]; w = g.choice((0.3, 1, 1.5)); lo = m[0:3]; hi = m[3:6]
            if g.random() < 0.3: c = (m[10], m[11], m[12]); s.goal = tuple(c[j] + g.gauss(0, 60) for j in range(3))
            else: s.goal = tuple((lo[j] + hi[j]) / 2 + g.uniform(-1, 1) * w * (hi[j] - lo[j]) / 2 for j in range(3))
            if k == 2 and g.random() < 0.5: s.goal = (s.goal[0], g.choice((-700, -300, 100, 400)) + g.uniform(-150, 150), s.goal[2])
            if k == 0 and g.random() < 0.3: s.goal = (s.goal[0], s.goal[1] - g.uniform(100, 1100), s.goal[2])
        if s.dungeon and g.random() < 0.7:      # the places that the game data knows of
            t, c = g.choice(PLACES); s.goal = tuple(t[j] + g.uniform(-1, 1) * c[j] * g.choice((0.3, 0.7, 1.1)) for j in range(3))
        if s.field and s.ahead and g.random() < 0.6:       # the places with a list of things to load ahead of time
            i = g.randrange(27); q = lambda a, k: struct.unpack('<%df' % k, s.e.u.mem_read(s.e.m + a, 4 * k)); m = q(0xc300 + 12 * i, 3) + (g.choice((50, 60, 200, 210)), 0) if i < 17 else q(0xc3d0 + 20 * (i - 17), 5)
            w = m[3] * g.choice((0.5, 1, 1, 1.75, 2)) + g.uniform(-12, 12); a = g.uniform(0, 6.2832); y = m[1] + g.choice((0, m[4], g.uniform(0, 1) * m[4])) + g.uniform(-15, 15) * g.choice((1, 1, 14)); s.goal = (m[0] + w * M.math.cos(a), y, m[2] + w * M.math.sin(a))
            if i == 26 and g.random() < 0.5: s.goal = (-250 + g.uniform(-40, 40), y, 300 + g.uniform(-40, 40))
        s.steps = g.choice((0, 0, 3, 8, 20)); s.left = s.steps + g.randint(1, 8)
        if s.field and g.random() < 0.12: s.bools ^= {s.e.extend}
        if s.field and g.random() < (0.15 if M.Forced not in s.bools else 0.7): s.bools ^= {M.Forced}
        if s.field and (s.kind == 3 or g.random() < 0.05): s.bools -= set(s.flags); s.bools |= {g.choice(s.flags)} if g.random() < 0.6 else set()
        if g.random() < 0.1: s.hides = g.choice((0, 1, 2))
    def events(s):
        e = s.e; r = e.r; g = s.g; ev = []; mem = r.u.mem_read; a = bytes(mem(e.entities, M.PLACE * M.ENTITIES))
        for i in range(M.ENTITIES):
            st = a[i * M.PLACE + 0x2d8] & 7
            if st and g.random() < s.quick: ev.append('%s %d' % ('U' if st == 5 else 'L', i))
        if not r.i(e.module + 0x250) & 8 and g.random() < s.quick: ev.append('T')
        st = r.i(e.place + 0x120)
        if 1 <= st < 6 and g.random() < max(s.quick, 0.3): ev.append('S %d' % g.choice((6, 6, st + 1)))
        for i, un in sorted(e.units.items()):
            if r.i(un) == 1 and r.q(e.m + 0xc7f8 + i * 0x58) == un and g.random() < s.quick: ev.append('F %d %d %d' % (i, g.choice((1, 2, 3, 4, 4, 4, -1)), g.randint(0, 1)))
        for i, f in sorted(e.fars.items()):
            if f and s.h.random() < 0.05: ev.append('V %d %d' % (i, s.h.choice((0, 0, 0, 1, 2, 3))))
            if f and g.random() < 0.03: ev.append('f %d %d' % (i, g.choice((1, 2, 4, 4, 5, 6, 7, 8, 9, 11))))
        if s.prefab:
            if g.random() < s.prefab / 3:
                for _ in range(g.choice((1, 1, 2, 5))): ev.append('R %d %s' % (g.randrange(len(M.PREFABS)), ' '.join(str(g.randint(-4000, 4000)) for _ in range(12)))); s.last += 1
            for _ in range(g.choice((0, 0, 1, 3))): ev.append('Q %d %d %d' % (g.choice((s.last, g.randint(-2, s.last + 1))), g.random() < 0.8, g.random() < 0.8))
            if g.random() < 0.12: ev.append('G %d %d' % (g.randint(max(-1, s.last - 4), s.last + 1), g.random() < 0.5))
            if g.random() < 0.2: ev.append('I %d' % g.randint(max(-1, s.last - 6), s.last + 1))
        if g.random() < 0.01: ev.append('X %d' % g.choice((0, 1, 2, 3, -1, -3)))
        if g.random() < 0.03: ev.append('Y %d' % (g.random() < 0.6))
        if s.dungeon:
            for i in range(4):
                if not r.q(e.m + 0xebc0 + 8 * i) and g.random() < 0.1: ev.append('D %d %d %d' % (i, g.random() < 0.7, g.random() < 0.7)); s.near[i] = ev[-1][-1] == '1'
            c = r.i(e.m + 0xebf0)
            if g.random() < (0.3 if c == 0 else 0.05):
                for _ in range(g.choice((1, 2, 3, 6, 34))): ev.append('N %d %d' % (s.look(), g.random() < 0.7))
            if g.random() < 0.005: ev.append('W')
            calm = g.random() < 0.5; q = r.q(e.m + 0xebe0)
            for i in [e.parts[p][0] for p in [r.q(e.m + 0xebc0 + 8 * i) for i in range(4)] if p] + [i + 4 for i in range(4) if s.near.get(i) and r.q(e.m + 0xebc0 + 8 * i) and i + 4 in e.ids and not any(x.startswith('D %d' % i) for x in ev)] + [e.parts[r.q(q + 8 * ((r.i(e.m + 0xebec) + k) % 32))][0] for k in range(c)]:
                if g.random() < 0.2: ev.append('O %d %d %d %d %d %d %d' % (i, g.random() < 0.5, g.random() < 0.5, g.choice((0, 1, 1, 1) if calm else (0, 1, 2)), 0x200000 | g.choice((0, 0x800)) if calm else s.look(), 4 if calm else g.choice((-1, 1, 3, 4, 4, 5, 7, 8, 9, 11)), 0 if calm else g.choice((0, 0, 0, 1, 2))))
        if s.field and s.h.random() < 0.06: q = lambda: s.h.choice((s.h.choice(s.names), s.h.choice([s.names[i] for i in e.fars] or s.names), 0x34940aa)); ev.append('H %d %d' % s.h.choice(((0, 0), (0, 0), (q(), q()), (q(), murmur3(b'')), (0, q()))))
        if s.field and s.h.random() < 0.04: ev.append('h %d' % (s.h.random() < 0.4))
        if s.field and s.h.random() < 0.05: s.bools ^= {M.Shown}
        if s.field and s.h.random() < 0.02: ev.append('K')
        for i in sorted(e.merged):
            for n in range(len(e.merged[i])):
                if g.random() < 0.15: ev.append('P %d %d %d %d %d %d %d' % (i, n, g.random() < 0.8, g.choice((0, 0, 0, 0, 0x80, 0x100000, 0x400, 0x40000, 0x100)), g.choice((-1, 1, 2, 4, 4, 4, 4, 5, 6, 7, 9)), g.random() < 0.7, g.choice((0, 0, 0, 0, 1, 2))))
        return ev
    def look(s): g = s.g; return g.choice((0, 0x800, 0x200000, 0x200000, 0x200800, 0x200800)) | g.choice((0, 0, 0, 0, 1, 2, 0x80, 0x100, 0x200, 0x400, 0x800000, 0x1000))
    def question(s):
        """About a place near where the player is, and an actor that is there and comes from one of the maps (MapExe.ask)."""
        g = s.g; c = s.e.counts; r = s.e.r; cells = r.i(s.e.m + 0xed10) * r.i(s.e.m + 0xed14); first = [0, c[2] * 2, c[2] * 2 + 2, c[2] * 2 + 2 + cells * 4]; first += [first[3] + c[0] * 2]; first += [first[4] + c[1] * 2]; first += [first[5] + 10]
        k = g.randrange(7); at = [x + g.gauss(0, 1) * g.choice((0, 5, 200)) for x in s.at]; w = g.choice((0, 0, 20, 34.9, 35.1, 49.9, 50.1, 300)); a = g.uniform(0, 6.2832)
        if s.field and g.random() < 0.3: i = g.choice((0, 1, 2, 2)); m = g.choice(s.marks[i]); at = [m[j] + g.uniform(-0.05, 1.05) * (m[3 + j] - m[j]) for j in range(3)]
        if g.random() < 0.15: at[1] = r_f32(r, s.e.m + 0xc520) + g.choice((-20, 20, 0)) + g.choice((0, 0.01, -0.01, 5, -5))
        near = [at[0] + w * M.math.cos(a), at[1], at[2] + w * M.math.sin(a)]; pick = lambda: g.choice((g.randrange(1011), first[k] + g.choice((0, 0, 1, 5, 9, 40, 80, g.randrange(300)))))
        return '%s %d %d %d %d %d %d %d %d %d' % (M.hx(*at, *near), g.choice((pick(), 0x3ff)) if g.random() < 0.3 else pick(), g.random() < 0.15, g.choice((1, 1, 0x21, 5)), g.random() < 0.8, g.random() < 0.5, g.random() < 0.5, g.randrange(4), pick(), g.random() < 0.5)
    def frame(s, n):
        g = s.g; e = s.e
        if s.left <= 0: s.place()
        s.left -= 1
        if s.steps > 0 and s.at: k = 1 / s.steps; s.at = tuple(a + (b - a) * k for a, b in zip(s.at, s.goal)); s.steps -= 1
        else: s.at = s.goal
        if g.random() < 0.01: s.base = tuple(x + g.gauss(0, 200) for x in s.goal) if s.base is None else None
        ev = s.events() if n else ['B %d %d %d' % struct.unpack('<3i', struct.pack('<3f', *s.at))] if s.starts else []
        for x in ev: e.event(x)
        an = {k: int(g.random() < s.yes) for k in ('terrain', 'stable', 'actors', 'forest', 'sky', 'mist', 'sees', 'models', 'draws')}; an['far'] = 0 if g.random() < 0.9 else g.choice((1, 2, 3, 7)); an['hides'] = s.hides; an['gsys'] = int(s.h.random() < s.gsys); an['searching'] = int(s.h.random() > max(s.yes, 0.7)); an['turning'] = int(s.h.random() > max(s.yes, 0.7))
        if s.h.random() < 0.7: an['camera'] = s.h.choice((-500, 105, 125, 165, 180, 245, 265, 285, 400, 800, 3000))
        an['makes'] = int(g.random() > max(s.yes, 0.8)); an['deletes'] = int(g.random() > max(s.yes, 0.8)); an['waits'] = g.choice((1, 3)) if g.random() > max(s.yes, 0.8) else 0
        if g.random() > max(s.yes, 0.7): an['highest'] = g.choice((-3, -2, -1, 0, 4))
        at = None if g.random() < 0.005 else tuple(map(f32, s.at)); base = s.base and tuple(map(f32, s.base)); v = dict(at=at, base=base, paused=int(g.random() < 0.02), bools=set(s.bools), counter=g.choice((0, 0, 0, -1, 1)) if g.random() < 0.02 else 0, dt=g.choice((1.0, 1.0, 1.5, 30.0)), answers=an)
        v['ask'] = s.question() if g.random() < 0.5 else ''
        p = lambda q: M.hx(*q) if q else '-'; s.out.append('> %s\t%s\t%d\t%s\t%d\t%s\t%s\t%s\t%s' % (p(at), p(base), v['paused'], ','.join('%x' % b for b in sorted(v['bools'])), v['counter'], M.hx(v['dt']), ','.join('%s=%d' % k for k in an.items()), ';'.join(ev), v['ask']))
        s.out.append(e.frame(v))
def read(romfs, path):
    sys.path.insert(0, M.LIB); from collect import sarc, plain
    z = zstandard.ZstdDecompressor(dict_data=zstandard.ZstdCompressionDict(dict(sarc(plain(os.path.join(romfs, 'Pack', 'ZsDic.pack.zs'))))['zs.zsdic'])); return z.decompress(open(os.path.join(romfs, path + '.zs'), 'rb').read(), max_output_size=1 << 24)
def begin(prefix, docs, romfs):
    global E, OTHERS, PLACES
    schema = os.path.join(M.LIB, '..', '..', 'src', 'MSysROMSharp', 'Param', 'ParamSchema-1.2.1.txt'); M.ppref.init(prefix, schema, docs); d = M.ppref.DOCS; OTHERS = sorted(k for k in d if k.endswith('.game__banc__GameBancParam.bgyml') and k != FIELD); E = M.MapExe(M.ppref.E, d, murmur3(b'ExtendSkyLoadMargin'), [read(romfs, a) for a in M.AREAS]); PLACES = [e for b in E.areas for e in places(b)]
def values(b):       # a byml with floats
    u = lambda o: struct.unpack_from('<I', b, o)[0]; keys = u(4); name = lambda i: b[keys + u(keys + 4 + 4 * i):].split(b'\0')[0].decode(); out = []
    def value(t, v):
        if t == 0xc1: n = u(v) >> 8; return {name(u(v + 4 + 8 * i) & 0xffffff): value(b[v + 7 + 8 * i], u(v + 8 + 8 * i)) for i in range(n)}
        if t == 0xc0: n = u(v) >> 8; at = v + 4 + (n + 3 & ~3); return [value(b[v + 4 + i], u(at + 4 * i)) for i in range(n)]
        if t == 0xc8: return [value(b[v + 4], u(v + 8 + 4 * i)) for i in range(u(v) >> 8)]
        if t & 0xe0 == 0x20: n = u(v) >> 8; k = (t & 15) * 4 + 4; return [value(b[v + 4 + (k + 4) * n + i], u(v + 4 + (k + 4) * i + k)) for i in range(n)]
        return struct.unpack('<f', struct.pack('<I', v))[0] if t == 0xd2 else v
    root = u(12); return value(b[root], root) if root else []
def places(b):       # Trans and Scale of all entries: any three floats that stand together under these names
    v = values(b); return [(e['Trans'], e.get('Scale', [1, 1, 1])) for e in (v.values() if isinstance(v, dict) else v)]
def work(seed):
    try:
        w = Walk(E, seed)
        for n in range(w.g.choice((20, 60, 120)) if w.field else 12): w.frame(n)
        return seed, '\n'.join(w.out) + '\n', None
    except Exception as x: return seed, None, 'lr %x ' % E.u.reg_read(M.UC_ARM64_REG_LR) + repr(x) + ' ' + str(E.r.why) + ' ' + (w.out[-1][:300] if 'w' in dir() else '')
if __name__ == '__main__':
    prefix, docs, romfs, out = sys.argv[1:5]; n, seed, procs, first = (int(sys.argv[k]) if len(sys.argv) > k else d for k, d in ((5, 400), (6, 1), (7, 8), (8, 0))); bad = 0; done = 0
    with multiprocessing.Pool(procs, begin, (prefix, docs, romfs)) as pool, gzip.GzipFile(out, 'wb', 9, mtime=0) as f:
        for i, t, why in pool.imap(work, [seed * 1000003 + k for k in range(first, first + n)]):
            if t is None:
                bad += 1
                if bad < 40: print(i, why)
            else: f.write(t.encode()); done += 1
    print(done, 'cases,', bad, 'without an end')
